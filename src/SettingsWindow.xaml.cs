using System.Windows;
using Microsoft.Win32;

namespace Rcmd;

/// <summary>Changes apply immediately.</summary>
public partial class SettingsWindow : Window
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private readonly Controller controller;
    private readonly bool loaded;
    private List<AppItem>? installed;

    public SettingsWindow(Controller controller)
    {
        this.controller = controller;
        InitializeComponent();
        var s = controller.Settings;
        Automatic.IsChecked = s.AutomaticLetters;
        Share.IsChecked = s.ShareLetters;
        Launch.IsChecked = s.Launch;
        WhenFocusedBox.ItemsSource = AppList.Actions.Select(a => a.Text).ToList();
        WhenFocusedBox.SelectedIndex = Array.FindIndex(AppList.Actions, a => a.Value == s.WhenFocused);
        RightAlt.IsChecked = s.Triggers.Contains(Trigger.RightAlt);
        RightWin.IsChecked = s.Triggers.Contains(Trigger.RightWin);
        PassThrough.Text = s.PassThrough;
        ShowOverlay.IsChecked = s.Overlay;
        Delay.Value = s.OverlayDelay;
        using (var key = Registry.CurrentUser.OpenSubKey(RunKey)) StartWithWindows.IsChecked = key?.GetValue("rcmd") != null;
        Apps.Controller = controller;
        Apps.CapturingChanged += UpdateHint;
        controller.Changed += UpdateApps;
        Closed += (_, _) => controller.Changed -= UpdateApps;
        EnableParts();
        UpdateHint();
        loaded = true;
        LoadApps();
    }

    private void OnChanged(object sender, RoutedEventArgs e)
    {
        if (!loaded) return;
        // At least one trigger, or nothing would work
        if (RightAlt.IsChecked != true && RightWin.IsChecked != true) ((System.Windows.Controls.CheckBox)sender).IsChecked = true;
        controller.Change(s =>
        {
            s.AutomaticLetters = Automatic.IsChecked == true;
            s.ShareLetters = Share.IsChecked == true;
            s.Launch = Launch.IsChecked == true;
            s.WhenFocused = AppList.Actions[WhenFocusedBox.SelectedIndex].Value!.Value;
            s.Triggers = [];
            if (RightAlt.IsChecked == true) s.Triggers.Add(Trigger.RightAlt);
            if (RightWin.IsChecked == true) s.Triggers.Add(Trigger.RightWin);
            s.PassThrough = string.Concat(PassThrough.Text.ToLowerInvariant().Where(c => c is >= 'a' and <= 'z').Distinct());
            s.Overlay = ShowOverlay.IsChecked == true;
            s.OverlayDelay = (int)Delay.Value;
        });
        PassThrough.Text = controller.Settings.PassThrough;
        EnableParts();
    }

    private void EnableParts()
    {
        Share.IsEnabled = Automatic.IsChecked == true;
        PassThrough.IsEnabled = RightAlt.IsChecked == true;
    }

    private void OnAutostart(object sender, RoutedEventArgs e)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (StartWithWindows.IsChecked == true) key.SetValue("rcmd", $"\"{Environment.ProcessPath}\"");
        else key.DeleteValue("rcmd", false);
    }

    // ---- Apps ----

    private void LoadApps()
    {
        // The shell's list needs a single-threaded apartment; it takes seconds, so not on our own thread
        var thread = new Thread(() =>
        {
            var items = ShellApps.Installed().Select(a =>
            {
                var (_, icon) = ShellApps.Describe(a.Launch, a.Name);
                string[] ids = a.Launch.StartsWith(Assignment.AppsFolder) ? [a.Id, a.Launch[Assignment.AppsFolder.Length..]] : [a.Id];
                return new AppItem(null, false, null, ids, a.Name, icon, a.Launch, null);
            }).ToList();
            Dispatcher.BeginInvoke(() =>
            {
                installed = items;
                UpdateHint();
                UpdateApps();
            });
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    private void OnSearch(object sender, RoutedEventArgs e) => UpdateApps();

    private void UpdateApps()
    {
        if (installed == null) return;
        var assignments = controller.Settings.Assignments;
        Apps.Update(installed
            .Where(a => a.Name.Contains(Search.Text.Trim(), StringComparison.CurrentCultureIgnoreCase))
            .Select(a => Engine.AssignedLetter(a.Ids, assignments) is char l
                ? a with { Letter = l, Assigned = true, Action = assignments[l].Action } : a)
            .OrderBy(a => a.Letter ?? '~')); // assigned apps first, the others stay sorted by name
    }

    private void UpdateHint() => Hint.Text = installed == null ? "Looking for installed apps…"
        : Apps.Capturing ? "Press the new letter. Backspace removes it, Esc cancels."
        : "Click a key and press a letter to assign it.";
}
