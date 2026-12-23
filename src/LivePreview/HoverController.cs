using System.Diagnostics;
using System.Drawing;
using Windows.Win32;
using Timer = System.Windows.Forms.Timer;

namespace LivePreview;

/// <summary>Tracks the cursor, runs file queries in the background, and opens and closes the preview. Lives on the UI thread.</summary>
internal sealed class HoverController : IDisposable
{
    private const int TickMs = 50;
    private const int ActiveQueryMs = 200, RestingQueryMs = 1000, LoadTimeoutMs = 2000;
    private const int ResumeDistance = 4;
    // Offline or cloud-only: reading the file would download it.
    private const FileAttributes CloudOnly = FileAttributes.Offline | (FileAttributes)0x40000 | (FileAttributes)0x400000;

    private readonly Settings _settings;
    private readonly HoverState _state;
    private readonly PlayerClient _player;
    private readonly SynchronizationContext _ui = new WindowsFormsSynchronizationContext();
    private readonly Timer _timer = new() { Interval = TickMs };
    private readonly HashSet<string> _extensions;
    private readonly HashSet<string> _failed = new(StringComparer.OrdinalIgnoreCase);
    private readonly AutoResetEvent _queryReady = new(false);

    private Point _cursor, _lastQueryPoint, _suppressedAt;
    private Point _queryPoint;
    private bool _suppressed, _querying;
    private volatile bool _disposed;
    private int _generation;
    private long _lastQuery, _loadStarted, _lastUse;

    public event Action<string>? PlayerUnavailable;

    public HoverController(Settings settings)
    {
        _settings = settings;
        _extensions = new(settings.Extensions, StringComparer.OrdinalIgnoreCase);
        _state = new HoverState(settings.OpenDelayMs, settings.SwitchDelayMs);
        _player = new PlayerClient(_ui, Environment.ProcessPath!);
        _player.Failed += OnFailed;
        _player.Unavailable += message => { Close(); PlayerUnavailable?.Invoke(message); };
        _timer.Tick += (_, _) => OnTick();

        var thread = new Thread(ResolveLoop) { IsBackground = true, Name = "file resolver" };
        thread.SetApartmentState(ApartmentState.STA); // IShellBrowser::GetWindow cannot be called from an MTA thread
        thread.Start();
    }

    public void SetEnabled(bool enabled)
    {
        _timer.Enabled = enabled;
        if (enabled) return;
        Close();
        _player.Unload();
    }

    private static long Now => Environment.TickCount64;

    private void OnTick()
    {
        PInvoke.GetCursorPos(out _cursor);
        long now = Now;

        if (!ExplorerItemResolver.IsShellWindowAt(_cursor)) Close();
        else if (InputPressed()) { Close(); _suppressed = true; _suppressedAt = _cursor; }
        else if (_suppressed && Distance(_cursor, _suppressedAt) > ResumeDistance) _suppressed = false;
        else if (!_suppressed) Track(now);

        if (_state.Active is not null) _lastUse = now;
        else if (_player.IsRunning && now - _lastUse > _settings.UnloadAfterSeconds * 1000L) _player.Unload();
    }

    private void Track(long now)
    {
        long wait = _cursor != _lastQueryPoint ? TickMs : _state.IsIdle ? RestingQueryMs : ActiveQueryMs;
        if (!_querying && now - _lastQuery >= wait)
        {
            _querying = true;
            _lastQuery = now;
            _queryPoint = _lastQueryPoint = _cursor;
            _queryReady.Set();
        }
        Apply(_state.Tick(now));

        if (_state.Active is { } path && !_player.IsShown && now - _loadStarted > LoadTimeoutMs) OnFailed(path);
    }

    private void Apply(HoverAction action)
    {
        switch (action)
        {
            case HoverAction.Prepare:
                _lastUse = Now;
                _player.Prepare();
                break;
            case HoverAction.Load:
                _loadStarted = Now;
                _player.Load(_state.Active!);
                break;
            case HoverAction.Hide:
                _player.Stop();
                break;
        }
    }

    private void Close()
    {
        _generation++; // invalidates the result of any query in flight
        Apply(_state.Reset());
    }

    private void OnFailed(string path)
    {
        _failed.Add(path);
        if (path == _state.Active) Close();
    }

    private void ResolveLoop()
    {
        var resolver = new ExplorerItemResolver();
        while (true)
        {
            _queryReady.WaitOne();
            if (_disposed) return;
            int generation = _generation;
            string? path = null;
            try
            {
                path = resolver.Resolve(_queryPoint)?.Path;
                if (path is not null && !IsPlayable(path)) path = null;
            }
            catch (Exception e) { Debug.WriteLine(e); } // an unexpected COM error from Explorer must not close the app
            OnUi(() =>
            {
                _querying = false;
                if (generation != _generation || _suppressed || !_timer.Enabled) return;
                if (path is not null && _failed.Contains(path)) path = null;
                Apply(_state.Update(path, Now));
            });
        }
    }

    private bool IsPlayable(string path)
    {
        if (!_extensions.Contains(Path.GetExtension(path))) return false;
        try { return (File.GetAttributes(path) & (CloudOnly | FileAttributes.Directory)) == 0; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Mouse buttons and keyboard. The wheel is not included; the file is queried again after scrolling.</summary>
    private static bool InputPressed()
    {
        bool pressed = false;
        for (int key = 1; key <= 0x87; key++)
        {
            bool relevant = key is (>= 1 and <= 6 and not 3) or 8 or 9 or 0x0D or (>= 0x10 and <= 0x12) or 0x1B
                or (>= 0x20 and <= 0x5D) or >= 0x60;
            // Non-zero: pressed now, or pressed since the last check.
            if (relevant && PInvoke.GetAsyncKeyState(key) != 0) pressed = true;
        }
        return pressed;
    }

    private static int Distance(Point a, Point b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    private void OnUi(Action action)
    {
        if (_disposed) return;
        _ui.Post(_ => { if (!_disposed) action(); }, null);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _timer.Dispose();
        _player.Dispose();
        _queryReady.Set();
    }
}
