using System.Drawing;
using System.Text;
using Windows.Win32;
using Timer = System.Windows.Forms.Timer;

namespace LivePreview;

/// <summary>
/// Yardımcı süreç (--player): önizleme penceresi ile mpv burada yaşar. mpv ve ekran sürücüsü kapatılınca
/// belleği tam geri vermez; süreç kapanınca hepsi geri döner.
/// Girdi: "prepare", "load ID YOL", "stop". Çıktı: "ready ID", "failed ID", "unavailable NEDEN".
/// </summary>
internal sealed class PlayerHost : ApplicationContext
{
    private const int FollowMs = 15;

    private readonly PreviewForm _form;
    private readonly MpvPlayer _player;
    private readonly Timer _follow = new() { Interval = FollowMs };
    private readonly StreamWriter _output = new(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
    private string? _id, _path;

    public PlayerHost(Settings settings)
    {
        _form = new PreviewForm(settings.MaxSize);
        _player = new MpvPlayer(_form.Handle, settings.StartPercent);
        _player.Ready += (path, w, h) => _form.BeginInvoke(() => OnReady(path, w, h));
        _player.Failed += path => _form.BeginInvoke(() => { if (path == _path) Send($"failed {_id}"); });
        _player.Unavailable += reason => _form.BeginInvoke(() => Send($"unavailable {reason.ReplaceLineEndings(" ")}"));
        _follow.Tick += (_, _) => _form.Follow(Cursor());
        new Thread(ReadCommands) { IsBackground = true, Name = "komutlar" }.Start();
    }

    private static Point Cursor()
    {
        PInvoke.GetCursorPos(out Point cursor);
        return cursor;
    }

    private void ReadCommands()
    {
        using var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
        while (input.ReadLine() is { } line) _form.BeginInvoke(() => Handle(line));
        // Ana uygulama kapattı veya çöktü. Saklanacak bir şey yok; mpv'nin kapanmasını beklemek gereksiz.
        System.Diagnostics.Process.GetCurrentProcess().Kill();
    }

    private void Handle(string line)
    {
        string[] parts = line.Split(' ', 3);
        switch (parts[0])
        {
            case "prepare":
                _player.Prepare();
                break;
            case "load":
                (_id, _path) = (parts[1], parts[2]);
                _player.Load(_path);
                break;
            case "stop":
                _id = _path = null;
                _follow.Stop();
                _form.HidePreview();
                _player.Stop();
                break;
        }
    }

    private void OnReady(string path, int width, int height)
    {
        if (path != _path) return; // geç gelen eski video
        _form.ShowAt(Cursor(), width, height);
        _follow.Start();
        Send($"ready {_id}");
    }

    private void Send(string line)
    {
        try { _output.WriteLine(line); }
        catch (IOException) { } // ana uygulama kapanıyor
    }
}
