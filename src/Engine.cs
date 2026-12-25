using System.Text.RegularExpressions;

namespace Rcmd;

/// <summary>What the rules need to know about a window. Ids are its names, the program name first.</summary>
public interface IAppWindow
{
    IReadOnlyList<string> Ids { get; }
    /// <summary>The same for all windows of an app.</summary>
    string App { get; }
}

public enum Do { Nothing, Focus, Hide, Launch }

public record Result<T>(Do Do, T? Window = default, IReadOnlyList<T>? Windows = null);

/// <summary>
/// The letter and switching rules, ported from rcmd-kde (kwin/contents/code/main.js). Nothing here touches
/// Windows, so the tests run it against rcmd-kde's switching.json.
/// </summary>
public static partial class Engine
{
    [GeneratedRegex(@"\.desktop$")]
    private static partial Regex DesktopSuffix();

    // JetBrains Toolbox: jetbrains-webstorm-<uuid>
    [GeneratedRegex("-[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$")]
    private static partial Regex Uuid();

    public static string Norm(string? id) =>
        Uuid().Replace(DesktopSuffix().Replace((id ?? "").ToLowerInvariant(), ""), "");

    /// <summary>"org.kde.dolphin" -> "dolphin", "Microsoft.Photos" -> "photos"</summary>
    public static string ShortName(string id) => Norm(id).Split('.')[^1];

    public static bool IsAssignedApp(Assignment assignment, IReadOnlyList<string> ids)
    {
        string id = Norm(assignment.Id), other = Norm(assignment.OtherId);
        return ids.Select(Norm).Any(n => n != "" && (n == id || n == other));
    }

    public static char? AssignedLetter(IReadOnlyList<string> ids, IReadOnlyDictionary<char, Assignment> assignments)
    {
        foreach (var (letter, assignment) in assignments)
            if (IsAssignedApp(assignment, ids)) return letter;
        return null;
    }

    /// <summary>
    /// First letter of the app's name. With sharing off, letters assigned to another app are skipped.
    /// It depends only on the settings, never on what else is running, so letters do not move around.
    /// </summary>
    public static char? LetterFor(IReadOnlyList<string> ids, Settings settings)
    {
        var assigned = AssignedLetter(ids, settings.Assignments);
        if (assigned != null || !settings.AutomaticLetters) return assigned;
        foreach (char c in ShortName(ids.FirstOrDefault(i => i != "") ?? ""))
            if (c is >= 'a' and <= 'z' && (settings.ShareLetters || !settings.Assignments.ContainsKey(c))) return c;
        return null;
    }

    /// <param name="stack">Every window, from least to most recently used</param>
    /// <param name="active">The focused one of them, if any</param>
    public static Result<T> Press<T>(char letter, IReadOnlyList<T> stack, T? active, Settings settings)
        where T : class, IAppWindow
    {
        if (!settings.Enabled) return new(Do.Nothing);
        settings.Assignments.TryGetValue(letter, out var own);
        var windows = stack.Where(w => LetterFor(w.Ids, settings) == letter).ToList();

        if (active != null && windows.Contains(active))
        {
            // An own action that stays within the assigned app only applies there: from another app
            // with this letter, go to the assigned one.
            bool leaves = own?.Action is null or WhenFocused.CycleApps or WhenFocused.Adaptive;
            if (leaves || IsAssignedApp(own!, active.Ids))
                return PressAgain(windows, active, own?.Action ?? settings.WhenFocused);
        }
        // The assigned app goes first, even if another app with this letter was used more recently
        if (own != null)
        {
            var assigned = windows.LastOrDefault(w => IsAssignedApp(own, w.Ids));
            if (assigned != null) return new(Do.Focus, assigned);
            if (settings.Launch) return new(Do.Launch);
        }
        return windows.Count > 0 ? new(Do.Focus, windows[^1]) : new(Do.Nothing);
    }

    private static Result<T> PressAgain<T>(List<T> windows, T active, WhenFocused action) where T : class, IAppWindow
    {
        var sameApp = windows.Where(w => w.App == active.App).ToList();
        switch (action)
        {
            case WhenFocused.Hide:
                return new(Do.Hide, Windows: sameApp);
            case WhenFocused.CycleWindows when sameApp.Count > 1:
                return new(Do.Focus, sameApp[0]);
            case WhenFocused.CycleApps:
                // The other app whose top window was used longest ago
                var next = windows.Where(w => w.App != active.App).Reverse().DistinctBy(w => w.App).LastOrDefault();
                return next != null ? new(Do.Focus, next) : new(Do.Nothing);
            case WhenFocused.Adaptive:
                // Several windows: the bottom one is next, so repeated presses visit them all
                return windows.Count > 1 ? new(Do.Focus, windows[0]) : new(Do.Hide, Windows: sameApp);
            default:
                return new(Do.Nothing);
        }
    }
}
