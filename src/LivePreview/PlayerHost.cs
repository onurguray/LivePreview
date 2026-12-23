using System.Drawing;
using System.Text;
using Windows.Win32;
using Timer = System.Windows.Forms.Timer;

namespace LivePreview;

/// <summary>
/// Helper process (--player): hosts the preview window and mpv. mpv and the graphics driver do not give
/// back all of their memory when closed; ending the process does.
/// Input: "prepare", "load ID PATH", "stop". Output: "ready ID", "failed ID", "unavailable REASON".
/// </summary>
internal sealed class PlayerHost : ApplicationContext
{
    private const int FollowMs = 15, ResizeTimeoutMs = 150;

    private readonly PreviewForm _form;
    private readonly MpvPlayer _player;
    private readonly Timer _follow = new() { Interval = FollowMs };
    private readonly StreamWriter _output = new(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
    private readonly Timer _resizeTimeout = new() { Interval = ResizeTimeoutMs };
    private string? _id, _path;
    private Size _drawn;
    private bool _waiting;

    public PlayerHost(Settings settings)
    {
        _form = new PreviewForm(settings.MaxSize);
        _player = new MpvPlayer(_form.Handle, settings.StartPercent);
        _player.Ready += (path, w, h) => _form.BeginInvoke(() => OnReady(path, w, h));
        _player.Failed += path => _form.BeginInvoke(() => { if (path == _path) Send($"failed {_id}"); });
        _player.Unavailable += reason => _form.BeginInvoke(() => Send($"unavailable {reason.ReplaceLineEndings(" ")}"));
        _player.Resized += (w, h) => _form.BeginInvoke(() => { _drawn = new Size(w, h); if (_waiting && _drawn == _form.Size) Show(); });
        _resizeTimeout.Tick += (_, _) => Show(); // better a brief wrong size than no preview at all
        _follow.Tick += (_, _) => _form.Follow(Cursor());
        new Thread(ReadCommands) { IsBackground = true, Name = "commands" }.Start();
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
        // The main app quit or crashed. There is nothing to save, so do not wait for mpv to shut down.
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
                CancelWait();
                (_id, _path) = (parts[1], parts[2]);
                _player.Load(_path);
                break;
            case "stop":
                _id = _path = null;
                CancelWait();
                _follow.Stop();
                _form.HidePreview();
                _player.Stop();
                break;
        }
    }

    private void OnReady(string path, int width, int height)
    {
        if (path != _path) return; // late result for an earlier video
        Size target = _form.Prepare(Cursor(), width, height);
        if (_form.IsShown || _drawn == target) { Show(); return; }
        _waiting = true;
        _resizeTimeout.Start();
    }

    private void Show()
    {
        CancelWait();
        _form.ShowAt(Cursor());
        _follow.Start();
        Send($"ready {_id}");
    }

    private void CancelWait()
    {
        _waiting = false;
        _resizeTimeout.Stop();
    }

    private void Send(string line)
    {
        try { _output.WriteLine(line); }
        catch (IOException) { } // the main app is closing
    }
}
