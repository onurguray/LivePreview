using System.Drawing;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.HiDpi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace LivePreview;

/// <summary>Preview window that never takes focus or shows in the taskbar. mpv draws into it.</summary>
internal sealed class PreviewForm : Form
{
    private const int CursorGap = 16;
    private readonly int _maxSize;
    private Size _video;
    private Point _lastCursor;

    public PreviewForm(int maxSize)
    {
        _maxSize = maxSize;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        BackColor = Color.Black;
        Bounds = new Rectangle(0, 0, 320, 180);
    }

    /// <summary>Not the WinForms Visible value: the window is shown and hidden directly through Win32.</summary>
    public bool IsShown { get; private set; }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams p = base.CreateParams;
            p.ExStyle |= (int)(WINDOW_EX_STYLE.WS_EX_NOACTIVATE | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW | WINDOW_EX_STYLE.WS_EX_TOPMOST);
            return p;
        }
    }

    protected override unsafe void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        var corner = DWM_WINDOW_CORNER_PREFERENCE.DWMWCP_ROUND;
        PInvoke.DwmSetWindowAttribute((HWND)Handle, DWMWINDOWATTRIBUTE.DWMWA_WINDOW_CORNER_PREFERENCE, &corner, sizeof(int));
    }

    /// <summary>
    /// Prepares the window for a video. If its size changes, the window hides until <see cref="ShowAt"/>,
    /// because the old picture would look squashed until mpv redraws. Returns the new size.
    /// </summary>
    public Size Prepare(Point cursor, int videoWidth, int videoHeight)
    {
        _video = new Size(videoWidth, videoHeight);
        if (Measure(cursor).Size != Size) HidePreview();
        MoveTo(cursor, 0);
        return Size;
    }

    public void ShowAt(Point cursor)
    {
        IsShown = true;
        MoveTo(cursor, SET_WINDOW_POS_FLAGS.SWP_SHOWWINDOW);
    }

    public void Follow(Point cursor)
    {
        if (IsShown && cursor != _lastCursor) MoveTo(cursor, 0);
    }

    public void HidePreview()
    {
        if (!IsShown) return;
        IsShown = false;
        PInvoke.ShowWindow((HWND)Handle, SHOW_WINDOW_CMD.SW_HIDE);
    }

    private Rectangle Measure(Point cursor)
    {
        HMONITOR monitor = PInvoke.MonitorFromPoint(cursor, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
        PInvoke.GetDpiForMonitor(monitor, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out uint dpi, out _);
        double scale = dpi / 96.0;
        Size size = PreviewPlacer.Fit(_video.Width, _video.Height, (int)(_maxSize * scale));
        return PreviewPlacer.Place(cursor, size, Screen.FromPoint(cursor).WorkingArea, (int)(CursorGap * scale));
    }

    private void MoveTo(Point cursor, SET_WINDOW_POS_FLAGS extra)
    {
        _lastCursor = cursor;
        Rectangle r = Measure(cursor);
        PInvoke.SetWindowPos((HWND)Handle, (HWND)(nint)(-1), r.X, r.Y, r.Width, r.Height,
            SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | extra);
    }

    protected override void WndProc(ref Message m)
    {
        const int WM_MOUSEACTIVATE = 0x21, MA_NOACTIVATE = 3;
        if (m.Msg == WM_MOUSEACTIVATE) { m.Result = MA_NOACTIVATE; return; }
        base.WndProc(ref m);
    }
}
