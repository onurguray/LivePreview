using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace LivePreview;

/// <summary>
/// libmpv wrapper. Lives only in the helper process and dies with it. All mpv calls run on a dedicated thread:
/// mpv waits for the UI thread to pump messages while it adds its child window, so calling it from there can deadlock.
/// </summary>
internal sealed class MpvPlayer(nint window, int startPercent)
{
    private readonly BlockingCollection<Action> _queue = [];
    private Thread? _worker;
    private volatile nint _mpv;
    // mpv may normalize paths, so files are matched by the entry id mpv assigns, not by path.
    private readonly Dictionary<long, string> _paths = [];

    /// <summary>First frame is ready: path, width, height. Raised on a background thread.</summary>
    public event Action<string, int, int>? Ready;

    /// <summary>mpv now draws at this window size: width, height. Raised on a background thread.</summary>
    public event Action<int, int>? Resized;

    /// <summary>The file could not be opened: path. Raised on a background thread.</summary>
    public event Action<string>? Failed;

    /// <summary>libmpv-2.dll is missing or failed to start.</summary>
    public event Action<string>? Unavailable;

    /// <summary>Called during the hover delay so that the first preview is not late.</summary>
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

        // Unknown options return a harmless error, ignored so that older versions work too.
        foreach (var (name, value) in new[]
        {
            ("wid", window.ToString()), ("hwdec", "auto-safe"), ("profile", "fast"),
            ("aid", "no"), ("sid", "no"), ("start", $"{startPercent}%"), ("loop-file", "inf"), ("hr-seek", "no"),
            ("idle", "yes"), ("osc", "no"), ("osd-level", "0"), ("terminal", "no"), ("load-scripts", "no"),
            ("ytdl", "no"), ("autoload-files", "no"), ("input-default-bindings", "no"), ("input-vo-keyboard", "no"),
            ("load-auto-profiles", "no"), ("clipboard-backends", ""),
            ("force-window", "immediate"), // sets up the GPU during Prepare and keeps it open between videos
            ("input-cursor", "no"), ("cursor-autohide", "no"),
            ("stop-screensaver", "no"), // a preview must not keep the display awake
            ("media-controls", "no"),   // do not appear as "now playing" in the volume flyout
            ("demuxer-max-bytes", "16MiB"), ("demuxer-max-back-bytes", "0"),
        })
            mpv_set_option_string(mpv, name, value);

        // Troubleshooting: if this environment variable holds a file path, the mpv log is written there.
        if (Environment.GetEnvironmentVariable("LIVEPREVIEW_MPV_LOG") is { Length: > 0 } log)
            mpv_set_option_string(mpv, "log-file", log);

        int error = mpv_initialize(mpv);
        if (error < 0)
        {
            mpv_terminate_destroy(mpv);
            Unavailable?.Invoke($"mpv_initialize: {error}");
            return;
        }
        mpv_observe_property(mpv, 0, "osd-dimensions", 0);
        _mpv = mpv;
        new Thread(() => EventLoop(mpv)) { IsBackground = true, Name = "mpv events" }.Start();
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
                    // Fires again on every loop; the receiver ignores repeats.
                    if (int.TryParse(GetProperty(mpv, "dwidth"), out int w) &&
                        int.TryParse(GetProperty(mpv, "dheight"), out int h) && w > 0 && h > 0)
                        Ready?.Invoke(path, w, h);
                    else
                        Failed?.Invoke(path); // file without video
                    break;
                case EventPropertyChange:
                    if (int.TryParse(GetProperty(mpv, "osd-width"), out int drawnW) &&
                        int.TryParse(GetProperty(mpv, "osd-height"), out int drawnH))
                        Resized?.Invoke(drawnW, drawnH);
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
        lock (_paths) // keeps the event loop from looking up the id before the path is stored
        {
            MpvNode result = default;
            nint[] pointers = [Marshal.StringToCoTaskMemUTF8("loadfile"), Marshal.StringToCoTaskMemUTF8(path), 0];
            try { if (mpv_command_ret(_mpv, pointers, ref result) < 0) return; }
            finally { foreach (nint p in pointers) Marshal.FreeCoTaskMem(p); }

            // The result is a map with a single key: { playlist_entry_id: int64 }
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
        // .NET cannot marshal an array of UTF-8 strings, so build the null-terminated pointer array by hand.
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

    private const int EventStartFile = 6, EventEndFile = 7, EventPlaybackRestart = 21, EventPropertyChange = 22;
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
    [DllImport(Dll, CallingConvention = C)]
    private static extern int mpv_observe_property(nint mpv, ulong userData, [MarshalAs(Utf8)] string name, int format);
    [DllImport(Dll, CallingConvention = C)] private static extern void mpv_free(nint data);
    [DllImport(Dll, CallingConvention = C)]
    private static extern int mpv_set_option_string(nint mpv, [MarshalAs(Utf8)] string name, [MarshalAs(Utf8)] string value);
    [DllImport(Dll, CallingConvention = C)]
    private static extern nint mpv_get_property_string(nint mpv, [MarshalAs(Utf8)] string name);
    [DllImport(Dll, CallingConvention = C)]
    private static extern int mpv_command(nint mpv, nint[] args);
}
