using System.Windows;
using System.Windows.Interop;

namespace Rcmd;

/// <summary>Shown above everything, but never takes the focus or a click.</summary>
public class OsdWindow : Window
{
    /// <summary>Where the middle goes: 0 is the top of the monitor, 1 the bottom.</summary>
    protected double Height01 { get; init; } = 0.5;

    public OsdWindow()
    {
        ThemeMode = ThemeMode.None; // dark in both themes, and Fluent windows cannot be see-through
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent;
        ShowActivated = false;
        ShowInTaskbar = false;
        Topmost = true;
        Focusable = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            // WS_EX_TRANSPARENT, WS_EX_TOOLWINDOW, WS_EX_NOACTIVATE
            Native.SetWindowLong(hwnd, -20, Native.GetWindowLong(hwnd, -20) | 0x20 | 0x80 | 0x08000000);
        };
        SizeChanged += (_, _) => { if (IsVisible) Center(); };
    }

    private nint monitor;

    public void ShowOnActiveMonitor()
    {
        monitor = Native.MonitorFromWindow(Native.GetForegroundWindow(), 2);
        var hwnd = new WindowInteropHelper(this).EnsureHandle();
        var work = Native.MonitorOf(monitor).Work;
        Native.SetWindowPos(hwnd, 0, work.Left, work.Top, 0, 0, 0x15); // takes on the monitor's scaling
        Show();
        UpdateLayout();
        Center();
    }

    private void Center()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        var work = Native.MonitorOf(monitor).Work;
        Native.GetWindowRect(hwnd, out var r);
        int width = r.Right - r.Left, height = r.Bottom - r.Top;
        Native.SetWindowPos(hwnd, -1, work.Left + (work.Right - work.Left - width) / 2,
            work.Top + (int)((work.Bottom - work.Top) * Height01) - height / 2, 0, 0, 0x11); // no size, no activation
    }
}
