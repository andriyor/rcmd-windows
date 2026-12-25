using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Rcmd;

Console.OutputEncoding = Encoding.UTF8;
int passed = 0, failed = 0, skipped = 0;

void Check(string name, string actual, string expected)
{
    if (actual == expected) { passed++; Console.WriteLine("ok    " + name); return; }
    failed++;
    Console.WriteLine($"FAIL  {name}\n      expected {expected}\n      got      {actual}");
}

SharedCases();
Keys();
SettingsFile();
Console.WriteLine($"{passed} passed, {failed} failed, {skipped} skipped");
return failed > 0 ? 1 : 0;

// ---- rcmd-kde's switching.json, with a simulated desktop ----

void SharedCases()
{
    var cases = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "switching.json"))).RootElement;
    string Text(JsonElement e, string key, string fallback) =>
        e.TryGetProperty(key, out var v) ? v.ToString() : fallback;

    foreach (var c in cases.GetProperty("letters").EnumerateArray())
    {
        var settings = new Settings
        {
            Assignments = Assigned(Text(c, "assignments", "")),
            ShareLetters = Text(c, "share", "True") == "True",
        };
        Check("letter: " + Text(c, "name", ""), $"{Engine.LetterFor([Text(c, "app", "")], settings)}", Text(c, "letter", ""));
    }
    foreach (var c in cases.GetProperty("switching").EnumerateArray())
    {
        string name = Text(c, "name", "");
        var s = c.GetProperty("settings");
        if (Text(s, "assignments", "").Contains("|expose"))
        {
            skipped++;
            Console.WriteLine($"skip  {name} (Windows cannot show the windows of one app)");
            continue;
        }
        var settings = new Settings
        {
            Enabled = Text(s, "enabled", "true") == "true",
            AutomaticLetters = Text(s, "automaticLetters", "true") == "true",
            ShareLetters = Text(s, "shareLetters", "true") == "true",
            Launch = Text(s, "launch", "true") == "true",
            WhenFocused = Action(Text(s, "whenFocused", "adaptive"))!.Value,
            Assignments = Assigned(Text(s, "assignments", "")),
        };
        var stack = c.GetProperty("windows").EnumerateArray().Select(w => new FakeWindow(w[0].GetString()!, w[1].GetString()!)).ToList();
        var active = stack.Find(w => w.Name == Text(c, "active", ""));
        var results = new List<string>();
        foreach (char letter in Text(c, "press", ""))
        {
            var r = Engine.Press(letter, stack, active, settings);
            if (r.Do == Do.Focus)
            {
                active = r.Window!;
                stack.Remove(active);
                stack.Add(active);
            }
            if (r.Do == Do.Hide) active = null;
            results.Add(r.Do == Do.Launch ? "launch " + settings.Assignments[letter].Id : active?.Name ?? "hidden");
        }
        Check(name, string.Join("; ", results), string.Join("; ", c.GetProperty("expect").EnumerateArray()));
    }
}

WhenFocused? Action(string name) => name == "" ? null : Enum.Parse<WhenFocused>(name.Replace("-", ""), true);

// "z=app.zen|zen|hide,k=org.kde.konsole"
SortedDictionary<char, Assignment> Assigned(string text)
{
    var result = new SortedDictionary<char, Assignment>();
    foreach (var part in text.Split(','))
        if (Regex.Match(part, @"^([a-z])=([^|]+)(?:\|([^|]*))?(?:\|([^|]*))?$") is { Success: true } m)
            result[m.Groups[1].Value[0]] = new(m.Groups[2].Value, "", Action(m.Groups[4].Value)) { OtherId = m.Groups[3].Value };
    return result;
}

// ---- Keyboard ----

void Keys()
{
    const int E = 0x12, U = 0x16, L = 0x26, Two = 0x03;

    var k = new Keyboard();
    k.Down("ralt").Down(E).Up(E).Up("ralt");
    Check("right Alt + letter", k.Log, "RALT held mask E:switch e: ralt released");

    k = new Keyboard();
    k.Down("ralt").Down(E).Down(E).Down(E).Up(E).Down(E).Up(E).Up("ralt");
    Check("a held letter counts once", k.Log, "RALT held mask E:switch E: E: e: E:switch e: ralt released");

    k = new Keyboard();
    k.Down("ralt").Down(E).Up("ralt").Down(E).Up(E).Down(E);
    Check("right Alt released first: the letter is not typed", k.Log, "RALT held mask E:switch ralt released E: e: E");

    k = new Keyboard();
    k.Down("shift").Down("ralt").Down(E);
    Check("Shift assigns", k.Log, "SHIFT RALT held mask E:assign");
    k = new Keyboard();
    k.Down("ralt").Down("rctrl").Down(E);
    Check("right Ctrl assigns", k.Log, "RALT held RCTRL mask E:assign");

    k = new Keyboard();
    k.Down("ralt").Down(U).Up(U).Down(Two).Up(Two);
    Check("ґ and AltGr + digit are left alone", k.Log, "RALT held U released u 2 released 2");

    k = new Keyboard();
    k.Down(E).Up(E);
    Check("plain typing", k.Log, "E e");

    k = new Keyboard();
    k.Down("ralt").Lose("ralt").Down(E);
    Check("lost release of right Alt", k.Log, "RALT held E released");

    k = new Keyboard(enabled: false);
    k.Down("ralt").Down(E);
    Check("paused", k.Log, "RALT E");

    k = new Keyboard(win: true);
    k.Down("rwin").Down(L).Up(L).Up("rwin");
    Check("right Win + L does not lock the screen", k.Log, "RWIN:held L:switch l: rwin:released");

    k = new Keyboard(win: true);
    k.Down("rwin").Up("rwin");
    Check("right Win alone opens Start", k.Log, "RWIN:held rwin:released send(+5B -5B)");

    k = new Keyboard(win: true);
    k.Down("rwin").Down(Two).Up(Two).Up("rwin");
    Check("right Win + digit still works", k.Log, "RWIN:held 2:released send(+5B +32) 2 rwin:released send(-5B)");

    k = new Keyboard(win: true);
    k.Down("ralt").Down(E);
    Check("right Alt is free when right Win is the trigger", k.Log, "RALT E");
}

// ---- Settings ----

void SettingsFile()
{
    var dir = Directory.CreateTempSubdirectory("rcmd-settings-").FullName;
    try
    {
        var path = Path.Combine(dir, "sub", "settings.json");
        var s = Settings.Load(path);
        s.Assign('c', ["Calculator", "Ms.Calc_1!App"], @"shell:AppsFolder\Ms.Calc_1!App");
        s.Assignments['c'] = s.Assignments['c'] with { Action = WhenFocused.CycleWindows };
        s.Assign('q', ["other"], @"C:\Програми\other.exe");
        s.Assign('d', ["Something", "ms.calc_1!app"], @"shell:AppsFolder\Ms.Calc_1!App");
        s.Triggers = [Trigger.RightAlt, Trigger.RightWin];
        s.Save(path);
        var t = Settings.Load(path);
        Check("settings survive saving", $"{string.Join(",", t.Assignments.Keys)} {t.Assignments['q'].Launch} {string.Join(",", t.Triggers)}",
            @"d,q C:\Програми\other.exe RightAlt,RightWin");
        Check("a new letter replaces the old and keeps the action", $"{t.Assignments['d'].Action} {t.Assignments['d'].OtherId}", "CycleWindows Ms.Calc_1!App");
        File.WriteAllText(path, "{ broken");
        Check("a broken file gives defaults and is kept", $"{Settings.Load(path).Enabled} {File.Exists(path + ".bad")}", "True True");
    }
    finally { Directory.Delete(dir, true); }
}

record FakeWindow(string Id, string Name) : IAppWindow
{
    public IReadOnlyList<string> Ids => [Id];
    public string App => Engine.Norm(Id);
}

// Logs each key that gets through (DOWN, up); a colon after it means it was blocked
class Keyboard
{
    static readonly Dictionary<string, int> Modifiers = new() { ["ralt"] = 0xA5, ["rwin"] = 0x5C, ["shift"] = 0xA0, ["rctrl"] = 0xA3 };
    static readonly Dictionary<int, (string, int)> Names = new() { [0x12] = ("e", 'E'), [0x16] = ("u", 'U'), [0x26] = ("l", 'L'), [0x03] = ("2", '2') };
    readonly HashSet<int> down = [];
    readonly List<string> log = [];
    readonly KeyTracker tracker;
    string during = "";
    public string Log => string.Join(" ", log);

    public Keyboard(bool win = false, bool enabled = true)
    {
        tracker = new(vk => down.Contains(vk) || vk == 0x10 && down.Contains(0xA0),
            keys => during += keys[0].Vk == KeyTracker.MaskKey ? "mask " : $"send({string.Join(" ", keys.Select(k => $"{(k.Up ? "-" : "+")}{k.Vk:X2}"))}) ");
        tracker.Current = new(enabled, !win, win, "u");
        tracker.Held += () => during += "held ";
        tracker.Released += () => during += "released ";
        tracker.LetterPressed += (_, assign) => during += assign ? "assign " : "switch ";
    }

    public Keyboard Down(string key) => Press(key, Modifiers[key], 0, true);
    public Keyboard Up(string key) => Press(key, Modifiers[key], 0, false);
    public Keyboard Down(int scan) => Press(Names[scan].Item1, Names[scan].Item2, scan, true);
    public Keyboard Up(int scan) => Press(Names[scan].Item1, Names[scan].Item2, scan, false);
    public Keyboard Lose(string key) { down.Remove(Modifiers[key]); return this; }

    Keyboard Press(string name, int vk, int scan, bool press)
    {
        during = "";
        bool block = tracker.Handle(vk, scan, false, press);
        if (!block) { if (press) down.Add(vk); else down.Remove(vk); }
        name = press ? name.ToUpperInvariant() : name;
        var events = during.Trim();
        if (block && events.StartsWith("mask ")) { log.Add("mask"); events = events[5..]; }
        if (block) log.Add($"{name}:{events}");
        else { log.Add(name); if (events != "") log.Add(events); }
        return this;
    }
}
