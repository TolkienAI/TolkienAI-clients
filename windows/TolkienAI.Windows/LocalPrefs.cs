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
    /// <summary>Which System.Media.SystemSounds member plays for an alert on this PC. Null/unknown = Asterisk.</summary>
    [JsonPropertyName("alert_sound")] public string? AlertSound { get; set; }
    /// <summary>Whether Windows OS notification banners (Action Center toasts) are shown for alerts. Null/missing = ON.</summary>
    [JsonPropertyName("os_toasts_enabled")] public bool? OsToastsEnabled { get; set; }
    /// <summary>The OFF switch (workstream 8): null/missing = ON (the default). Once false, the app never checks again until this is true.</summary>
    [JsonPropertyName("auto_update_check")] public bool? AutoUpdateCheck { get; set; }
    /// <summary>Whether a bot's avatar may play its live-state video (the faces-robot avatar only). Null/missing = ON. Off always shows the still face, even idle.</summary>
    [JsonPropertyName("animated_avatars_enabled")] public bool? AnimatedAvatarsEnabled { get; set; }
    /// <summary>A release tag the user chose "Skip this version" for; that one release stops offering until a newer one exists.</summary>
    [JsonPropertyName("skipped_update_version")] public string? SkippedUpdateVersion { get; set; }
    /// <summary>Stops a skipped first-run tutorial appearing again automatically. The owner can always open it again from app settings.</summary>
    [JsonPropertyName("walkthrough_dismissed")] public bool WalkthroughDismissed { get; set; }
    /// <summary>True once the single-machine first-run setup (phone pairing + AI model / Ollama) has been completed or skipped.</summary>
    [JsonPropertyName("first_run_setup_completed")] public bool FirstRunSetupCompleted { get; set; }
    /// <summary>True once this PC has shown the first-run 11.8 s onboarding launch video (later launches play the short 4 s splash).</summary>
    [JsonPropertyName("onboarding_launch_video_seen")] public bool OnboardingLaunchVideoSeen { get; set; }
    /// <summary>Local emoji reactions on chat messages (message key -> list of emojis). No secrets.</summary>
    [JsonPropertyName("message_reactions")] public Dictionary<string, List<string>> MessageReactions { get; set; } = new();
    /// <summary>Pinned message keys per conversation scope ("chief" or thread id). No secrets.</summary>
    [JsonPropertyName("pinned_messages")] public Dictionary<string, List<string>> PinnedMessages { get; set; } = new();
    /// <summary>Bot ids whose first-run creation card was dismissed on this PC.</summary>
    [JsonPropertyName("dismissed_first_run")] public List<string> DismissedFirstRun { get; set; } = new();
    /// <summary>Selected free TTS engine id (windows_sapi, edge_tts, piper, kokoro). No paid keys.</summary>
    [JsonPropertyName("free_tts_engine")] public string? FreeTtsEngine { get; set; }
    /// <summary>Selected free STT engine id (windows_dictation, whisper_local).</summary>
    [JsonPropertyName("free_stt_engine")] public string? FreeSttEngine { get; set; }
    /// <summary>Local read-aloud toggle on this PC using free speech engines.</summary>
    [JsonPropertyName("local_read_aloud")] public bool LocalReadAloud { get; set; }
    /// <summary>Local fallback cache of per-bot default reasoning levels (service wins when present).</summary>
    [JsonPropertyName("bot_reasoning_defaults")] public Dictionary<string, string> BotReasoningDefaults { get; set; } = new();
    /// <summary>Local fallback cache of per-bot Fast mode defaults (service wins when present).</summary>
    [JsonPropertyName("bot_fast_mode_defaults")] public Dictionary<string, bool> BotFastModeDefaults { get; set; } = new();
    /// <summary>Per-chat reasoning overrides on this PC (keyed by "chief" or thread id).</summary>
    [JsonPropertyName("chat_reasoning_overrides")] public Dictionary<string, string?> ChatReasoningOverrides { get; set; } = new();
    /// <summary>Per-chat Fast mode overrides on this PC (keyed by "chief" or thread id).</summary>
    [JsonPropertyName("chat_fast_mode_overrides")] public Dictionary<string, bool?> ChatFastModeOverrides { get; set; } = new();
    /// <summary>
    /// Memory topics marked "don't relearn" on this PC (bot id -&gt; normalized topic names). The service has no
    /// relearn-prevention flag, so this is a reminder here only, never enforced server-side.
    /// </summary>
    [JsonPropertyName("never_relearn_topics")] public Dictionary<string, List<string>> NeverRelearnTopics { get; set; } = new();

    public bool IsNeverRelearn(string botId, string name) =>
        NeverRelearnTopics.TryGetValue(botId, out var names) && names.Contains(TolkienAI.Client.NeverRelearnTopics.Normalize(name));

    public void SetNeverRelearn(string botId, string name, bool on)
    {
        var normalized = TolkienAI.Client.NeverRelearnTopics.Normalize(name);
        if (!NeverRelearnTopics.TryGetValue(botId, out var names))
        {
            if (!on) return;
            names = new List<string>();
            NeverRelearnTopics[botId] = names;
        }
        if (on) { if (!names.Contains(normalized)) names.Add(normalized); }
        else names.Remove(normalized);
        Save();
    }

    private static string File => !string.IsNullOrWhiteSpace(InstallRuntimeConfig.Current.PrefsPath)
        ? InstallRuntimeConfig.Current.PrefsPath!
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TolkienAI", "desktop.json");

    /// <summary>Set by the headless self-test so it never reads or writes the owner's real file.</summary>
    internal static bool InMemoryOnly { get; set; }

    public static LocalPrefs Load()
    {
        if (InMemoryOnly) return new LocalPrefs();
        try
        {
            var prefs = JsonSerializer.Deserialize<LocalPrefs>(System.IO.File.ReadAllText(File)) ?? new LocalPrefs();
            prefs.AvatarPicks ??= new();
            prefs.MessageReactions ??= new();
            prefs.PinnedMessages ??= new();
            prefs.DismissedFirstRun ??= new(); // a file that says "avatar_templates": null
            prefs.BotReasoningDefaults ??= new();
            prefs.BotFastModeDefaults ??= new();
            prefs.ChatReasoningOverrides ??= new();
            prefs.ChatFastModeOverrides ??= new();
            prefs.NeverRelearnTopics ??= new();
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
