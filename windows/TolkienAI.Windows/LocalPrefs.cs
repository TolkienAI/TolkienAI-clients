using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TolkienAI.Windows;

/// <summary>
/// What this PC remembers for itself (not the service): private mode, the brain picked for the chief's chat,
/// which conversation with the chief is the current one, Simple or Advanced, each bot's avatar template, and
/// app-level settings like the open-threads cap. %APPDATA%\TolkienAI\desktop.json — no secrets (the token
/// stays in Credential Manager).
/// </summary>
public sealed class LocalPrefs
{
    [JsonPropertyName("chief_brain")] public string? ChiefBrain { get; set; }
    /// <summary>The private tab's close warning said "don't ask again" — skip it from then on.</summary>
    [JsonPropertyName("private_tab_skip_close_warning")] public bool PrivateTabSkipCloseWarning { get; set; }
    /// <summary>After "Start fresh": the new conversation's id. Null = the first one, windows-&lt;node id&gt;.</summary>
    [JsonPropertyName("chief_session")] public string? ChiefSession { get; set; }
    /// <summary>"simple" or "advanced" (UiModes). Nothing saved = a fresh install = Simple.</summary>
    [JsonPropertyName("ui_mode")] public string? UiMode { get; set; }
    /// <summary>
    /// Each bot's avatar template on this PC (bot id → template id, or "letter"). The service keeps the picture
    /// and the colour; it has no field for a template yet, so the pick lives here.
    /// </summary>
    [JsonPropertyName("avatar_templates")] public Dictionary<string, string> AvatarPicks { get; set; } = new();
    /// <summary>Threads a bot may have open at once before "New thread" is blocked. Settings, default 3.</summary>
    [JsonPropertyName("max_open_threads")] public int MaxOpenThreads { get; set; } = 3;

    private static string File => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TolkienAI", "desktop.json");

    /// <summary>Set by the headless self-test so it never reads or writes the owner's real file.</summary>
    internal static bool InMemoryOnly { get; set; }

    public static LocalPrefs Load()
    {
        if (InMemoryOnly) return new LocalPrefs();
        try
        {
            var prefs = JsonSerializer.Deserialize<LocalPrefs>(System.IO.File.ReadAllText(File)) ?? new LocalPrefs();
            prefs.AvatarPicks ??= new(); // a file that says "avatar_templates": null
            return prefs;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return new LocalPrefs(); }
    }

    public void Save()
    {
        if (InMemoryOnly) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(File)!);
            System.IO.File.WriteAllText(File, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* a preference that cannot be kept is only lost on restart */ }
    }
}
