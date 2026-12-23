using System.Diagnostics;
using System.Text;

namespace LivePreview;

/// <summary>Starts the helper process, sends it commands and stops it. Used on the UI thread.</summary>
internal sealed class PlayerClient(SynchronizationContext ui, string executable) : IDisposable
{
    private Process? _process;
    private string? _path;
    private int _id;

    /// <summary>The video could not be opened, or the player crashed while playing it.</summary>
    public event Action<string>? Failed;
    public event Action<string>? Unavailable;

    public bool IsRunning => _process is not null;
    public bool IsShown { get; private set; }
    public int? ProcessId => _process?.Id;

    public void Prepare()
    {
        if (_process is null) Send("prepare");
    }

    public void Load(string path)
    {
        // While switching, the old video stays on screen; IsShown turns true again when the new one is ready.
        IsShown = false;
        _path = path;
        Send($"load {++_id} {path}");
    }

    public void Stop()
    {
        IsShown = false;
        _path = null;
        if (_process is not null) Send("stop");
    }

    /// <summary>Ends the process, which returns all of its memory.</summary>
    public void Unload()
    {
        if (_process is not { } process) return;
        _process = null;
        IsShown = false;
        _path = null;
        try { process.Kill(); }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { } // already exited
        process.Dispose();
    }

    private void Send(string line)
    {
        try
        {
            _process ??= Start();
            _process.StandardInput.WriteLine(line);
        }
        catch (Exception e) when (e is IOException or InvalidOperationException) { } // crashed; Exited cleans up
        catch (System.ComponentModel.Win32Exception e) { Unavailable?.Invoke(e.Message); }
    }

    private Process Start()
    {
        var utf8 = new UTF8Encoding(false);
        var process = new Process
        {
            StartInfo = new ProcessStartInfo(executable, "--player")
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                StandardInputEncoding = utf8,
                StandardOutputEncoding = utf8,
            },
            EnableRaisingEvents = true,
        };
        process.OutputDataReceived += (_, e) => ui.Post(_ => { if (process == _process && e.Data is not null) OnMessage(e.Data); }, null);
        process.Exited += (_, _) => ui.Post(_ => { if (process == _process) OnCrashed(); }, null);
        process.Start();
        process.StandardInput.AutoFlush = true;
        process.BeginOutputReadLine();
        return process;
    }

    private void OnMessage(string line)
    {
        string[] parts = line.Split(' ', 2);
        if (parts[0] == "unavailable") { Unavailable?.Invoke(parts[1]); return; }
        if (_path is null || parts[1] != _id.ToString()) return; // late message about an earlier video
        if (parts[0] == "ready") IsShown = true;
        else if (parts[0] == "failed") Failed?.Invoke(_path);
    }

    private void OnCrashed()
    {
        string? path = _path;
        Unload();
        if (path is not null) Failed?.Invoke(path); // do not let the same file crash the player again and again
    }

    public void Dispose() => Unload();
}
