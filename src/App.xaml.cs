using System.IO;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Rcmd;

/// <summary>Usage: rcmd.exe [settings file]</summary>
public partial class App : Application
{
    private Mutex? single;
    private EventWaitHandle? showRequest;
    private Controller controller = null!;
    private TrayIcon tray = null!;
    private Popup popup = null!;
    private Overlay overlay = null!;
    private Toast toast = null!;
    private SettingsWindow? settingsWindow;
    private DispatcherTimer overlayTimer = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        string path = e.Args.Length > 0
            ? Path.GetFullPath(e.Args[0])
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "rcmd", "settings.json");

        // Started again: show the running one instead. Another settings file is another instance, for the tests.
        string name = "rcmd-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(path.ToLowerInvariant())))[..16];
        showRequest = new(false, EventResetMode.AutoReset, name + "-show");
        single = new(true, name, out bool first);
        if (!first)
        {
            Native.AllowSetForegroundWindow(-1); // the running one may take the focus now
            showRequest.Set();
            Shutdown();
            return;
        }

        controller = new(path);
        popup = new(controller);
        popup.SettingsRequested += ShowSettings;
        overlay = new();
        toast = new();
        tray = new(controller);
        tray.Clicked += popup.Toggle;
        tray.SettingsRequested += ShowSettings;
        tray.ExitRequested += Shutdown;

        overlayTimer = new() { Interval = TimeSpan.FromMilliseconds(controller.Settings.OverlayDelay) };
        overlayTimer.Tick += (_, _) => ShowOverlay();
        controller.TriggerHeld += () =>
        {
            if (!controller.Settings.Overlay) return;
            overlayTimer.Interval = TimeSpan.FromMilliseconds(controller.Settings.OverlayDelay);
            overlayTimer.Start();
        };
        controller.TriggerReleased += () =>
        {
            overlayTimer.Stop();
            overlay.Hide();
        };
        controller.Changed += () => { if (overlay.IsVisible) overlay.Update(controller.Apps()); };
        controller.Notified += toast.Show;

        ThreadPool.RegisterWaitForSingleObject(showRequest, (_, _) => Dispatcher.BeginInvoke(popup.Open), null, -1, false);
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.SessionSwitch += OnSessionSwitch;
        controller.Start();
        // Icons are slow the first time: have them ready before the overlay is needed
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => controller.Apps());
    }

    private void ShowOverlay()
    {
        overlayTimer.Stop();
        var apps = controller.Apps();
        if (!apps.Any(a => a.Letter != null)) return;
        controller.MaskTrigger();
        overlay.Update(apps);
        overlay.ShowOnActiveMonitor();
    }

    private void ShowSettings()
    {
        popup.Hide();
        if (settingsWindow == null)
        {
            settingsWindow = new(controller);
            settingsWindow.Closed += (_, _) => settingsWindow = null;
            settingsWindow.Show();
        }
        settingsWindow.Activate();
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume) controller.RestartHook();
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e) => controller.RestartHook();

    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        tray?.Dispose();
        controller?.Stop();
        base.OnExit(e);
    }
}
