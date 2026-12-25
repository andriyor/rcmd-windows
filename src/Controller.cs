using System.ComponentModel;
using System.IO;
using System.Windows.Media;
using System.Windows.Threading;

namespace Rcmd;

/// <summary>One line of the app lists. Window is null when the app is not running.</summary>
public record AppItem(char? Letter, bool Assigned, WhenFocused? Action, IReadOnlyList<string> Ids, string Name,
    ImageSource? Icon, string Launch, AppWindow? Window)
{
    public bool Running => Window != null;
}

/// <summary>Ties the parts together: keys come in, windows move, settings are saved.</summary>
public class Controller
{
    private readonly string path;
    private readonly KeyboardHook hook;
    private readonly DispatcherTimer launchTimer;
    private (char Letter, DateTime Until, nint From)? starting; // the app being launched
    private int switches; // number of the latest switch, so an old check does not undo a newer one

    public Settings Settings { get; }
    public Desktop Desktop { get; } = new();
    public event Action? Changed;               // settings or letters
    public event Action<string, ImageSource?>? Notified;
    public event Action? TriggerHeld, TriggerReleased;

    public Controller(string path)
    {
        this.path = path;
        Settings = Settings.Load(path);
        launchTimer = new(TimeSpan.FromMilliseconds(100), DispatcherPriority.Normal, (_, _) => WaitForLaunch(), Dispatcher.CurrentDispatcher);
        launchTimer.Stop();

        hook = new();
        var ui = Dispatcher.CurrentDispatcher;
        // The hook's thread only passes the news on
        hook.Tracker.LetterPressed += (letter, assign) =>
            ui.BeginInvoke(DispatcherPriority.Send, () => { if (assign) ToggleAssigned(letter); else Press(letter); });
        hook.Tracker.Held += () => ui.BeginInvoke(DispatcherPriority.Send, () => TriggerHeld?.Invoke());
        hook.Tracker.Released += () => ui.BeginInvoke(DispatcherPriority.Send, () => TriggerReleased?.Invoke());
        UpdateKeys();
    }

    public void Start() => hook.Start();
    public void RestartHook() => hook.Restart();
    public void Stop() => hook.Dispose();
    /// <summary>The overlay is showing: releasing the trigger must not open a menu.</summary>
    public void MaskTrigger() => hook.Tracker.Mask();

    private void UpdateKeys() => hook.Tracker.Current = new(Settings.Enabled, Settings.Triggers.Contains(Trigger.RightAlt),
        Settings.Triggers.Contains(Trigger.RightWin), Settings.PassThrough);

    // ---- Settings ----

    public void Change(Action<Settings> change)
    {
        change(Settings);
        try { Settings.Save(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Notified?.Invoke("Could not save the settings: " + e.Message, null);
        }
        UpdateKeys();
        Changed?.Invoke();
    }

    public void Assign(char letter, AppItem app) => Change(s => s.Assign(letter, app.Ids, app.Launch));
    public void Unassign(char letter) => Change(s => s.Assignments.Remove(letter));
    public void SetAction(char letter, WhenFocused? action) =>
        Change(s => { if (s.Assignments.TryGetValue(letter, out var a)) s.Assignments[letter] = a with { Action = action }; });

    private void ToggleAssigned(char letter)
    {
        if (Desktop.Active(Desktop.Stack()) is not { } w) return;
        var (name, icon) = ShellApps.Describe(w.Launch, w.Ids[0]);
        if (Engine.AssignedLetter(w.Ids, Settings.Assignments) == letter)
        {
            Unassign(letter);
            Notified?.Invoke($"{char.ToUpper(letter)} is no longer assigned to {name}", icon);
        }
        else
        {
            Change(s => s.Assign(letter, w.Ids, w.Launch));
            Notified?.Invoke($"{char.ToUpper(letter)} → {name}", icon);
        }
    }

    // ---- Apps ----

    /// <summary>Running and assigned apps, by letter.</summary>
    public List<AppItem> Apps()
    {
        var items = new List<AppItem>();
        foreach (var w in Desktop.Stack().AsEnumerable().Reverse().DistinctBy(w => w.App))
        {
            var assigned = Engine.AssignedLetter(w.Ids, Settings.Assignments);
            var (name, icon) = ShellApps.Describe(w.Launch, w.Ids[0]);
            items.Add(new(Engine.LetterFor(w.Ids, Settings), assigned != null,
                assigned is char l ? Settings.Assignments[l].Action : null, w.Ids, name, icon, w.Launch, w));
        }
        foreach (var (letter, a) in Settings.Assignments)
        {
            if (items.Any(i => i.Assigned && i.Letter == letter)) continue;
            var (name, icon) = ShellApps.Describe(a.Launch, a.Id);
            items.Add(new(letter, true, a.Action, a.OtherId == "" ? [a.Id] : [a.Id, a.OtherId], name, icon, a.Launch, null));
        }
        return items.OrderBy(i => i.Letter ?? '~').ThenByDescending(i => i.Assigned)
            .ThenBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public void Open(AppItem app)
    {
        if (app.Window != null && Native.IsWindow(app.Window.Handle)) Focus(app.Window);
        else StartApp(app.Launch);
    }

    // ---- Switching ----

    private void Press(char letter)
    {
        var stack = Desktop.Stack();
        var result = Engine.Press(letter, stack, Desktop.Active(stack), Settings);
        switch (result.Do)
        {
            case Do.Focus:
                RefreshPath(letter, result.Window!);
                Focus(result.Window!);
                break;
            case Do.Hide:
                switches++;
                Desktop.Hide(result.Windows!);
                break;
            case Do.Launch:
                Launch(letter);
                break;
        }
    }

    private async void Focus(AppWindow w)
    {
        int number = ++switches;
        Desktop.Focus(w);
        await Task.Delay(250);
        if (number != switches || Desktop.CameForward(w)) return;
        Desktop.Raise(w);
        await Task.Delay(250);
        if (number != switches || Desktop.CameForward(w)) return;
        Log($"{w.Ids[0]} did not come forward, {Desktop.Active(Desktop.Stack())?.Ids[0] ?? "something else"} kept the focus");
    }

    private void Launch(char letter)
    {
        if (starting?.Letter == letter || !StartApp(Settings.Assignments[letter].Launch)) return;
        starting = (letter, DateTime.UtcNow.AddSeconds(10), Native.GetForegroundWindow());
        launchTimer.Start();
    }

    private bool StartApp(string launch)
    {
        try
        {
            ShellApps.Start(launch);
            return true;
        }
        catch (Exception e) when (e is Win32Exception or IOException or InvalidOperationException)
        {
            Notified?.Invoke($"Could not launch {launch}", null);
            return false;
        }
    }

    // A launched app may open behind the current window: bring it forward, unless the user moved on
    private void WaitForLaunch()
    {
        if (starting is { } s && DateTime.UtcNow < s.Until && Native.GetForegroundWindow() == s.From
            && Settings.Assignments.TryGetValue(s.Letter, out var a))
        {
            var window = Desktop.Stack().FindLast(w => Engine.IsAssignedApp(a, w.Ids));
            if (window == null) return;
            Focus(window);
        }
        starting = null;
        launchTimer.Stop();
    }

    // Some apps, like Discord, move to a new folder with every update
    private void RefreshPath(char letter, AppWindow w)
    {
        if (Settings.Assignments.TryGetValue(letter, out var a) && a.OtherId == "" && a.Launch != w.Launch
            && !File.Exists(a.Launch) && Engine.IsAssignedApp(a, w.Ids))
            Change(s => s.Assignments[letter] = a with { Launch = w.Launch });
    }

    private void Log(string text)
    {
        try { File.AppendAllText(Path.ChangeExtension(path, ".log"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {text}\n"); }
        catch (IOException) { }
    }
}
