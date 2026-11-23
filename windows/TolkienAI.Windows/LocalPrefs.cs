using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TolkienAI.Windows;

/// <summary>
/// What this PC remembers for itself (not the service): private mode, the brain picked for the chief's chat,
/// and which conversation with the chief is the current one. %APPDATA%\TolkienAI\desktop.json — no secrets
/// (the token stays in Credential Manager).
/// </summary>
public sealed class LocalPrefs
{
    [JsonPropertyName("private_mode")] public bool PrivateMode { get; set; }
    [JsonPropertyName("chief_brain")] public string? ChiefBrain { get; set; }
    /// <summary>After "Start fresh": the new conversation's id. Null = the first one, windows-&lt;node id&gt;.</summary>
    [JsonPropertyName("chief_session")] public string? ChiefSession { get; set; }
    /// <summary>Which System.Media.SystemSounds member plays for an alert on this PC. Null/unknown = Asterisk.</summary>
    [JsonPropertyName("alert_sound")] public string? AlertSound { get; set; }
    /// <summary>The OFF switch (workstream 8): null/missing = ON (the default). Once false, the app never checks again until this is true.</summary>
    [JsonPropertyName("auto_update_check")] public bool? AutoUpdateCheck { get; set; }
    /// <summary>A release tag the user chose "Skip this version" for; that one release stops offering until a newer one exists.</summary>
    [JsonPropertyName("skipped_update_version")] public string? SkippedUpdateVersion { get; set; }
    /// <summary>Stops a skipped first-run tutorial appearing again automatically. The owner can always open it again from app settings.</summary>
    [JsonPropertyName("walkthrough_dismissed")] public bool WalkthroughDismissed { get; set; }

    private static string File => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TolkienAI", "desktop.json");

    /// <summary>Set by the headless self-test so it never reads or writes the owner's real file.</summary>
    internal static bool InMemoryOnly { get; set; }

    public static LocalPrefs Load()
    {
        if (InMemoryOnly) return new LocalPrefs();
        try { return JsonSerializer.Deserialize<LocalPrefs>(System.IO.File.ReadAllText(File)) ?? new LocalPrefs(); }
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
