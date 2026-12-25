using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rcmd;

/// <summary>What pressing the letter of the focused app does.</summary>
public enum WhenFocused { Adaptive, CycleApps, CycleWindows, Hide, None }

public enum Trigger { RightAlt, RightWin }

/// <param name="Id">Program name without .exe</param>
/// <param name="Launch">Path of the program, or shell:AppsFolder\(app id) for Store apps</param>
/// <param name="Action">null follows the WhenFocused setting</param>
public record Assignment(string Id, string Launch, WhenFocused? Action = null)
{
    public const string AppsFolder = @"shell:AppsFolder\";

    /// <summary>The app id of a Store app: its windows are recognized by either one.</summary>
    [JsonIgnore]
    public string OtherId { get; init; } =
        Launch.StartsWith(AppsFolder, StringComparison.OrdinalIgnoreCase) ? Launch[AppsFolder.Length..] : "";
}

public class Settings
{
    public bool Enabled { get; set; } = true;
    public List<Trigger> Triggers { get; set; } = [Trigger.RightAlt];
    /// <summary>Letters left alone with right Alt. U types ґ in the Ukrainian layout.</summary>
    public string PassThrough { get; set; } = "u";
    public bool AutomaticLetters { get; set; } = true;
    public bool ShareLetters { get; set; } = true;
    public bool Launch { get; set; } = true;
    public WhenFocused WhenFocused { get; set; } = WhenFocused.Adaptive;
    public bool Overlay { get; set; } = true;
    public int OverlayDelay { get; set; } = 300;
    public SortedDictionary<char, Assignment> Assignments { get; set; } = [];

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.KebabCaseLower) },
    };

    /// <summary>A file that cannot be read is kept as .bad, and the defaults are used.</summary>
    public static Settings Load(string path)
    {
        if (!File.Exists(path)) return new();
        try
        {
            var settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(path), Json) ?? new();
            foreach (char letter in settings.Assignments.Keys.Where(c => c is < 'a' or > 'z').ToList())
                settings.Assignments.Remove(letter);
            settings.OverlayDelay = Math.Clamp(settings.OverlayDelay, 50, 2000);
            return settings;
        }
        catch (JsonException)
        {
            File.Copy(path, path + ".bad", true);
            return new();
        }
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        // Never leaves a half-written file behind
        File.WriteAllText(path + ".new", JsonSerializer.Serialize(this, Json));
        File.Move(path + ".new", path, true);
    }

    /// <summary>One letter per app: its old letter is freed, and its action moves along.</summary>
    public void Assign(char letter, IReadOnlyList<string> ids, string launch)
    {
        WhenFocused? action = null;
        if (Engine.AssignedLetter(ids, Assignments) is char old)
        {
            action = Assignments[old].Action;
            Assignments.Remove(old);
        }
        Assignments[letter] = new(ids[0], launch, action);
    }
}
