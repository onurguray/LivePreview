using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace LivePreview;

/// <summary>
/// libmpv sarmalayıcısı. Yalnızca yardımcı süreçte yaşar ve onunla birlikte kapanır. Bütün mpv çağrıları kendi iş parçacığında yapılır: mpv, önizleme penceresine
/// alt pencere eklerken arayüz iş parçacığının mesaj işlemesini bekler, oradan çağrılırsa kilitlenebilir.
/// </summary>
internal sealed class MpvPlayer(nint window, int startPercent)
{
    private readonly BlockingCollection<Action> _queue = [];
    private Thread? _worker;
    private volatile nint _mpv;
    // mpv yolu kendi biçimine çevirebilir; dosyalar yolla değil mpv'nin verdiği numarayla eşlenir.
    private readonly Dictionary<long, string> _paths = [];

    /// <summary>İlk kare hazır: yol, genişlik, yükseklik. Arka plan iş parçacığından gelir.</summary>
    public event Action<string, int, int>? Ready;

    /// <summary>Dosya açılamadı: yol. Arka plan iş parçacığından gelir.</summary>
    public event Action<string>? Failed;

    /// <summary>libmpv-2.dll bulunamadı veya başlatılamadı.</summary>
    public event Action<string>? Unavailable;

    /// <summary>Bekleme süresi içinde çağrılır ki ilk önizleme gecikmesin.</summary>
    public void Prepare() => Post(EnsureStarted);

    public void Load(string path) => Post(() =>
    {
        EnsureStarted();
        if (_mpv != 0) LoadFile(path);
    });

    public void Stop() => Post(() => { if (_mpv != 0) Command("stop"); });

    private void Post(Action action)
    {
        if (_worker is null)
        {
            _worker = new Thread(() => { foreach (Action a in _queue.GetConsumingEnumerable()) a(); })
            { IsBackground = true, Name = "mpv" };
            _worker.Start();
        }
        _queue.Add(action);
    }

    private void EnsureStarted()
    {
        if (_mpv != 0) return;
        nint mpv;
        try { mpv = mpv_create(); }
        catch (Exception e) when (e is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException)
        {
            Unavailable?.Invoke(e.Message);
            return;
        }
        if (mpv == 0) { Unavailable?.Invoke("mpv_create"); return; }

        // Bilinmeyen seçenek hata döndürür ama zararsızdır; eski sürümlerle de çalışsın diye bakılmaz.
        foreach (var (name, value) in new[]
        {
            ("wid", window.ToString()), ("hwdec", "auto-safe"), ("profile", "fast"),
            ("aid", "no"), ("sid", "no"), ("start", $"{startPercent}%"), ("loop-file", "inf"), ("hr-seek", "no"),
            ("idle", "yes"), ("osc", "no"), ("osd-level", "0"), ("terminal", "no"), ("load-scripts", "no"),
            ("ytdl", "no"), ("autoload-files", "no"), ("input-default-bindings", "no"), ("input-vo-keyboard", "no"),
            ("load-auto-profiles", "no"), ("clipboard-backends", ""),
            ("force-window", "immediate"), // ekran kartını Prepare sırasında hazırlar, videolar arasında açık tutar
            ("input-cursor", "no"), ("cursor-autohide", "no"),
            ("stop-screensaver", "no"), // önizleme ekranın kapanmasını engellemesin
            ("media-controls", "no"),   // ses düzeyi panelinde "çalıyor" görünmesin
            ("demuxer-max-bytes", "16MiB"), ("demuxer-max-back-bytes", "0"),
        })
            mpv_set_option_string(mpv, name, value);

        // Sorun giderme: bu ortam değişkeni bir dosya yolu içeriyorsa mpv günlüğü oraya yazılır.
        if (Environment.GetEnvironmentVariable("LIVEPREVIEW_MPV_LOG") is { Length: > 0 } log)
            mpv_set_option_string(mpv, "log-file", log);

        int error = mpv_initialize(mpv);
        if (error < 0)
        {
            mpv_terminate_destroy(mpv);
            Unavailable?.Invoke($"mpv_initialize: {error}");
            return;
        }
        _mpv = mpv;
        new Thread(() => EventLoop(mpv)) { IsBackground = true, Name = "mpv olayları" }.Start();
    }

    private void EventLoop(nint mpv)
    {
        long current = 0;
        while (true)
        {
            var e = Marshal.PtrToStructure<MpvEvent>(mpv_wait_event(mpv, -1));
            switch (e.Id)
            {
                case EventStartFile:
                    current = Marshal.ReadInt64(e.Data);
                    break;
                case EventPlaybackRestart when PathOf(current) is { } path:
                    // Döngüde tekrar gelir; alıcı aynı dosyayı yok sayar.
                    if (int.TryParse(GetProperty(mpv, "dwidth"), out int w) &&
                        int.TryParse(GetProperty(mpv, "dheight"), out int h) && w > 0 && h > 0)
                        Ready?.Invoke(path, w, h);
                    else
                        Failed?.Invoke(path); // görüntüsüz dosya
                    break;
                case EventEndFile:
                    // struct { int reason; int error; int64 playlist_entry_id; ... }
                    long ended = Marshal.ReadInt64(e.Data, 8);
                    if (Marshal.ReadInt32(e.Data) == EndFileError && PathOf(ended) is { } bad) Failed?.Invoke(bad);
                    lock (_paths) _paths.Remove(ended);
                    break;
            }
        }
    }

    private string? PathOf(long id) { lock (_paths) return _paths.GetValueOrDefault(id); }

    private void LoadFile(string path)
    {
        lock (_paths) // olay döngüsü numarayı, yol kaydedilmeden aramasın
        {
            MpvNode result = default;
            nint[] pointers = [Marshal.StringToCoTaskMemUTF8("loadfile"), Marshal.StringToCoTaskMemUTF8(path), 0];
            try { if (mpv_command_ret(_mpv, pointers, ref result) < 0) return; }
            finally { foreach (nint p in pointers) Marshal.FreeCoTaskMem(p); }

            // Sonuç tek anahtarlı bir eşlemdir: { playlist_entry_id: int64 }
            if (result.Format == FormatNodeMap)
            {
                nint values = Marshal.ReadIntPtr(result.Value, 8); // struct { int num; mpv_node *values; char **keys; }
                _paths[Marshal.ReadInt64(values)] = path;
            }
            mpv_free_node_contents(ref result);
        }
    }

    private void Command(params string[] args)
    {
        // .NET, UTF-8 dizgi dizisini kendisi aktaramaz; sonu null olan işaretçi dizisi elle kurulur.
        nint[] pointers = [.. args.Select(Marshal.StringToCoTaskMemUTF8), 0];
        try { mpv_command(_mpv, pointers); }
        finally { foreach (nint p in pointers) Marshal.FreeCoTaskMem(p); }
    }

    private static string? GetProperty(nint mpv, string name)
    {
        nint text = mpv_get_property_string(mpv, name);
        if (text == 0) return null;
        string? value = Marshal.PtrToStringUTF8(text);
        mpv_free(text);
        return value;
    }

    private const int EventStartFile = 6, EventEndFile = 7, EventPlaybackRestart = 21;
    private const int EndFileError = 4, FormatNodeMap = 8;

    [StructLayout(LayoutKind.Sequential)]
    private struct MpvEvent
    {
        public int Id;
        public int Error;
        public ulong UserData;
        public nint Data;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MpvNode
    {
        public nint Value;
        public int Format;
    }

    private const string Dll = "libmpv-2";
    private const CallingConvention C = CallingConvention.Cdecl;
    private const UnmanagedType Utf8 = UnmanagedType.LPUTF8Str;

    [DllImport(Dll, CallingConvention = C)] private static extern nint mpv_create();
    [DllImport(Dll, CallingConvention = C)] private static extern int mpv_initialize(nint mpv);
    [DllImport(Dll, CallingConvention = C)] private static extern void mpv_terminate_destroy(nint mpv);
    [DllImport(Dll, CallingConvention = C)] private static extern nint mpv_wait_event(nint mpv, double timeout);
    [DllImport(Dll, CallingConvention = C)] private static extern int mpv_command_ret(nint mpv, nint[] args, ref MpvNode result);
    [DllImport(Dll, CallingConvention = C)] private static extern void mpv_free_node_contents(ref MpvNode node);
    [DllImport(Dll, CallingConvention = C)] private static extern void mpv_free(nint data);
    [DllImport(Dll, CallingConvention = C)]
    private static extern int mpv_set_option_string(nint mpv, [MarshalAs(Utf8)] string name, [MarshalAs(Utf8)] string value);
    [DllImport(Dll, CallingConvention = C)]
    private static extern nint mpv_get_property_string(nint mpv, [MarshalAs(Utf8)] string name);
    [DllImport(Dll, CallingConvention = C)]
    private static extern int mpv_command(nint mpv, nint[] args);
}
