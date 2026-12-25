using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace Rcmd;

/// <summary>The list that opens from the tray icon.</summary>
public partial class Popup : Window
{
    private readonly Controller controller;
    private DateTime closed;

    public event Action? SettingsRequested;

    public Popup(Controller controller)
    {
        this.controller = controller;
        InitializeComponent();
        Apps.Controller = controller;
        Apps.Opened += app => { Hide(); controller.Open(app); };
        Apps.CapturingChanged += UpdateHint;
        controller.Changed += () => { if (IsVisible) Update(); };
        controller.Desktop.FocusChanged += () => { if (IsVisible && !Apps.Capturing) Update(); };
        Deactivated += (_, _) => { closed = DateTime.UtcNow; Hide(); };
    }

    public static string TriggerName(Settings s) =>
        string.Join(" or ", s.Triggers.Select(t => t == Trigger.RightAlt ? "right Alt" : "right Win"));

    // Clicking the tray icon while open closes the popup first: do not open it again
    public void Toggle()
    {
        if (!IsVisible && DateTime.UtcNow - closed > TimeSpan.FromMilliseconds(300)) Open();
        else Hide();
    }

    public void Open()
    {
        Update();
        Show();
        // In the corner next to the tray, on the monitor with the mouse
        Native.GetCursorPos(out var cursor);
        var work = Native.MonitorOf(Native.MonitorFromPoint(cursor, 2)).Work;
        var hwnd = new WindowInteropHelper(this).Handle;
        Native.SetWindowPos(hwnd, 0, work.Left, work.Top, 0, 0, 0x15); // takes on the monitor's scaling
        Native.GetWindowRect(hwnd, out var r);
        int gap = (r.Right - r.Left) / 32;
        Native.SetWindowPos(hwnd, 0, work.Right - (r.Right - r.Left) - gap, work.Bottom - (r.Bottom - r.Top) - gap, 0, 0, 0x15);
        Desktop.Raise(hwnd);
        Activate();
    }

    private void Update()
    {
        Enabled.Content = "Switch apps with " + TriggerName(controller.Settings);
        Enabled.IsChecked = controller.Settings.Enabled;
        Apps.Opacity = controller.Settings.Enabled ? 1 : 0.5;
        Apps.Update(controller.Apps());
    }

    private void UpdateHint() => Hint.Text = Apps.Capturing
        ? "Press the new letter. Backspace removes it, Esc cancels."
        : $"Click a letter to change it, or press {TriggerName(controller.Settings)} + Shift + letter to assign it to the focused app.";

    private void OnEnabled(object sender, RoutedEventArgs e) => controller.Change(s => s.Enabled = Enabled.IsChecked == true);
    private void OnSettings(object sender, RoutedEventArgs e) => SettingsRequested?.Invoke();

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape && !e.Handled) Hide();
    }

    protected override void OnClosing(CancelEventArgs e) // Alt+F4
    {
        e.Cancel = true;
        Hide();
    }
}
