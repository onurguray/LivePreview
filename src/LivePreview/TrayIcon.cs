using System.Drawing;
using Microsoft.Win32;

namespace LivePreview;

/// <summary>The only visible user interface of the app.</summary>
internal sealed class TrayIcon : ApplicationContext
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", RunName = "LivePreview";

    private readonly Settings _settings;
    private readonly HoverController _hover;
    private readonly NotifyIcon _icon;
    private bool _warned;

    public TrayIcon(Settings settings)
    {
        _settings = settings;
        _hover = new HoverController(settings);
        _hover.PlayerUnavailable += OnPlayerUnavailable;

        var enabled = new ToolStripMenuItem("Enable previews") { CheckOnClick = true, Checked = settings.Enabled };
        enabled.CheckedChanged += (_, _) =>
        {
            _settings.Enabled = enabled.Checked;
            _settings.Save();
            _hover.SetEnabled(enabled.Checked);
        };
        var startup = new ToolStripMenuItem("Start with Windows") { CheckOnClick = true, Checked = RunsAtStartup() };
        startup.CheckedChanged += (_, _) => SetStartup(startup.Checked);

        var menu = new ContextMenuStrip();
        menu.Items.AddRange([enabled, startup, new ToolStripSeparator(), new ToolStripMenuItem("Exit", null, (_, _) => ExitThread())]);
        _icon = new NotifyIcon { Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!), Text = "LivePreview", ContextMenuStrip = menu, Visible = true };

        _hover.SetEnabled(settings.Enabled);
    }

    private void OnPlayerUnavailable(string message)
    {
        if (_warned) return;
        _warned = true;
        _icon.ShowBalloonTip(5000, "LivePreview", $"Could not start the player. libmpv-2.dll must be next to the app.\n{message}", ToolTipIcon.Error);
    }

    private static bool RunsAtStartup()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(RunName) is not null;
    }

    private static void SetStartup(bool on)
    {
        using RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) key.SetValue(RunName, $"\"{Environment.ProcessPath}\"");
        else key.DeleteValue(RunName, throwOnMissingValue: false);
    }

    protected override void ExitThreadCore()
    {
        _icon.Dispose();
        _hover.Dispose();
        base.ExitThreadCore();
    }
}
