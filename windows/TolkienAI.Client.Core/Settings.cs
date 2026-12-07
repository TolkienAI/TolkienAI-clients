using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace TolkienAI.Client;

// Shapes from section 10 of the served contract (tolkienai/docs/API-CONTRACT.md, branch api-bot-settings):
// a bot's settings and files, custom /commands, the library, routines, private chat. Unknown fields are
// ignored; missing ones default, so an older service (no section 10) reads as "not there yet", never as data.

/// <summary>How the apps draw a bot (on every card): the mascot look and whether a picture is uploaded.</summary>
public sealed class Look
{
    [JsonPropertyName("style")] public string Style { get; set; } = "glyph";
    [JsonPropertyName("shape")] public string Shape { get; set; } = "circle";
    [JsonPropertyName("body")] public string Body { get; set; } = "pebble";
    [JsonPropertyName("expression")] public string Expression { get; set; } = "calm";
    [JsonPropertyName("features")] public string Features { get; set; } = "light";
    [JsonPropertyName("image")] public JsonElement ImageRaw { get; set; }
    [JsonPropertyName("image_updated_at")] public string? ImageUpdatedAt { get; set; }

    /// <summary>On a card "image" is true/false; in the detail it is the picture's record (or null).</summary>
    [JsonIgnore] public bool HasImage => ImageRaw.ValueKind == JsonValueKind.True || ImageRaw.ValueKind == JsonValueKind.Object;

    public Look Copy() => new()
    {
        Style = Style, Shape = Shape, Body = Body, Expression = Expression, Features = Features, ImageRaw = ImageRaw, ImageUpdatedAt = ImageUpdatedAt,
    };
}

public sealed class AvatarImage
{
    [JsonPropertyName("type")] public string Type { get; set; } = "";
    [JsonPropertyName("bytes")] public long Bytes { get; set; }
    [JsonPropertyName("updated_at")] public string? UpdatedAt { get; set; }
    [JsonPropertyName("url")] public string Url { get; set; } = "";
}

public sealed class AvatarDetail
{
    [JsonPropertyName("color")] public string Color { get; set; } = "";
    [JsonPropertyName("glyph")] public string Glyph { get; set; } = "";
    [JsonPropertyName("style")] public string Style { get; set; } = "glyph";
    [JsonPropertyName("shape")] public string Shape { get; set; } = "circle";
    [JsonPropertyName("body")] public string Body { get; set; } = "pebble";
    [JsonPropertyName("expression")] public string Expression { get; set; } = "calm";
    [JsonPropertyName("features")] public string Features { get; set; } = "light";
    [JsonPropertyName("image")] public AvatarImage? Image { get; set; }

    public Look ToLook() => new()
    {
        Style = Style, Shape = Shape, Body = Body, Expression = Expression, Features = Features,
        ImageRaw = JsonDocument.Parse(Image is null ? "false" : "true").RootElement.Clone(), ImageUpdatedAt = Image?.UpdatedAt,
    };
}

public sealed class AvatarOptions
{
    [JsonPropertyName("styles")] public List<string> Styles { get; set; } = new();
    [JsonPropertyName("shapes")] public List<string> Shapes { get; set; } = new();
    [JsonPropertyName("bodies")] public List<string> Bodies { get; set; } = new();
    [JsonPropertyName("expressions")] public List<string> Expressions { get; set; } = new();
    [JsonPropertyName("features")] public List<string> Features { get; set; } = new();
    [JsonPropertyName("colors")] public List<string> Colors { get; set; } = new();
    [JsonPropertyName("image_types")] public List<string> ImageTypes { get; set; } = new();
    [JsonPropertyName("image_max_bytes")] public long ImageMaxBytes { get; set; }
}

/// <summary>A hook that may be off: whether it can be used now, and why not.</summary>
public sealed class Availability
{
    [JsonPropertyName("available")] public bool Available { get; set; }
    [JsonPropertyName("provider")] public string? Provider { get; set; }
    [JsonPropertyName("why")] public string Why { get; set; } = "";
}

public sealed class IdentitySection
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("blurb")] public string Blurb { get; set; } = "";
    [JsonPropertyName("avatar")] public AvatarDetail Avatar { get; set; } = new();
    [JsonPropertyName("options")] public AvatarOptions Options { get; set; } = new();
    [JsonPropertyName("generate")] public Availability Generate { get; set; } = new();
    [JsonPropertyName("editable")] public List<string> Editable { get; set; } = new();
}

public sealed class SoulSection
{
    [JsonPropertyName("text")] public string Text { get; set; } = "";
    [JsonPropertyName("max_chars")] public int MaxChars { get; set; } = 20000;
    [JsonPropertyName("where")] public string Where { get; set; } = "";
    [JsonPropertyName("default_text")] public string? DefaultText { get; set; }
}

public sealed class BrainChoice
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("label")] public string Label { get; set; } = "";
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    [JsonPropertyName("model")] public string Model { get; set; } = "";
    [JsonPropertyName("state")] public string State { get; set; } = "";
    [JsonPropertyName("configured")] public bool Configured { get; set; }
    [JsonPropertyName("available")] public bool Available { get; set; }
    [JsonPropertyName("missing")] public string Missing { get; set; } = "";
}

public sealed class ModelSection
{
    [JsonPropertyName("brain")] public string? Brain { get; set; }
    [JsonPropertyName("effective")] public string? Effective { get; set; }
    [JsonPropertyName("kind")] public string? Kind { get; set; }
    [JsonPropertyName("editable")] public bool Editable { get; set; }
    [JsonPropertyName("note")] public string Note { get; set; } = "";
    [JsonPropertyName("choices")] public List<BrainChoice> Choices { get; set; } = new();
    [JsonPropertyName("reasoning_level")] public string? ReasoningLevel { get; set; }
    [JsonPropertyName("reasoning_effort")] public string? ReasoningEffortAlias { get; set; }
    [JsonPropertyName("effort")] public string? EffortAlias { get; set; }
    [JsonPropertyName("fast_mode")] public bool? FastMode { get; set; }
    [JsonPropertyName("fast_mode_supported")] public bool? FastModeSupported { get; set; }

    [JsonIgnore] public string EffectiveReasoningLevel =>
        ReasoningLevels.NormalizeOrDefault(ReasoningLevel ?? ReasoningEffortAlias ?? EffortAlias);
    [JsonIgnore] public bool HasReasoningFromService =>
        !string.IsNullOrWhiteSpace(ReasoningLevel ?? ReasoningEffortAlias ?? EffortAlias) || FastMode is not null;
}

public sealed class ToolInfo
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("family")] public string Family { get; set; } = "";
    [JsonPropertyName("description")] public string Description { get; set; } = "";
    [JsonPropertyName("policy")] public string Policy { get; set; } = "";
}

public sealed class PermissionsSection
{
    [JsonPropertyName("tools")] public List<string> Tools { get; set; } = new();
    [JsonPropertyName("ask_first")] public List<string> AskFirst { get; set; } = new();
    [JsonPropertyName("editable")] public bool Editable { get; set; }
    [JsonPropertyName("available")] public List<ToolInfo> Available { get; set; } = new();
    [JsonPropertyName("policy")] public PolicyStatus Policy { get; set; } = new();
}

public sealed class AccessSection
{
    [JsonPropertyName("doors")] public Dictionary<string, bool> Doors { get; set; } = new();
    /// <summary>null = every paired device; otherwise the device ids allowed to give this bot work.</summary>
    [JsonPropertyName("devices")] public List<string>? Devices { get; set; }
    [JsonPropertyName("editable")] public bool Editable { get; set; }
    [JsonPropertyName("service_doors")] public Dictionary<string, bool> ServiceDoors { get; set; } = new();
    [JsonPropertyName("telegram")] public Availability Telegram { get; set; } = new();
}

public sealed class VoiceSection
{
    [JsonPropertyName("read_aloud")] public bool ReadAloud { get; set; }
    [JsonPropertyName("voice")] public string Voice { get; set; } = "";
    [JsonPropertyName("alerts")] public Dictionary<string, bool> Alerts { get; set; } = new();
    [JsonPropertyName("playback")] public Availability Playback { get; set; } = new();

    public bool Alert(string name) => !Alerts.TryGetValue(name, out var on) || on;
}

/// <summary>
/// A change to a bot's settings (PUT /api/v1/bots/{id}): only the parts that are set are sent.
/// Brain "" means "the chief's default" and goes out as JSON null.
/// </summary>
public sealed class SettingsChange
{
    public string? Name { get; init; }
    public string? Blurb { get; init; }
    public string? Color { get; init; }
    public string? Glyph { get; init; }
    public Look? Look { get; init; }
    public string? Soul { get; init; }
    public string? Brain { get; init; }
    public string? ReasoningLevel { get; init; }
    public bool? FastMode { get; init; }
    public IReadOnlyList<string>? Tools { get; init; }
    public IReadOnlyList<string>? AskFirst { get; init; }
    public IReadOnlyDictionary<string, bool>? Doors { get; init; }
    /// <summary>Set <see cref="SetDevices"/> to send this list (null = every paired device).</summary>
    public IReadOnlyList<string>? Devices { get; init; }
    public bool SetDevices { get; init; }
    public bool? ReadAloud { get; init; }
    public string? Voice { get; init; }
    public IReadOnlyDictionary<string, bool>? Alerts { get; init; }

    public bool IsEmpty => ToBody().Count == 0;

    public Dictionary<string, object?> ToBody()
    {
        var body = new Dictionary<string, object?>();
        var identity = new Dictionary<string, object?>();
        if (Name is not null) identity["name"] = Name;
        if (Blurb is not null) identity["blurb"] = Blurb;
        var avatar = new Dictionary<string, object?>();
        if (Color is not null) avatar["color"] = Color;
        if (Glyph is not null) avatar["glyph"] = Glyph;
        if (Look is not null)
        {
            avatar["style"] = Look.Style;
            avatar["shape"] = Look.Shape;
            avatar["body"] = Look.Body;
            avatar["expression"] = Look.Expression;
            avatar["features"] = Look.Features;
        }
        if (avatar.Count > 0) identity["avatar"] = avatar;
        if (identity.Count > 0) body["identity"] = identity;
        if (Soul is not null) body["soul"] = new Dictionary<string, object?> { ["text"] = Soul };
        var model = new Dictionary<string, object?>();
        if (Brain is not null) model["brain"] = Brain.Length == 0 ? null : Brain;
        if (ReasoningLevel is not null) model["reasoning_level"] = ReasoningLevels.NormalizeOrDefault(ReasoningLevel);
        if (FastMode is not null) model["fast_mode"] = FastMode.Value;
        if (model.Count > 0) body["model"] = model;
        var perms = new Dictionary<string, object?>();
        if (Tools is not null) perms["tools"] = Tools.ToArray();
        if (AskFirst is not null) perms["ask_first"] = AskFirst.ToArray();
        if (perms.Count > 0) body["permissions"] = perms;
        var access = new Dictionary<string, object?>();
        if (Doors is not null) access["doors"] = Doors.ToDictionary(d => d.Key, d => (object?)d.Value);
        if (SetDevices) access["devices"] = Devices?.ToArray();
        if (access.Count > 0) body["access"] = access;
        var voice = new Dictionary<string, object?>();
        if (ReadAloud is not null) voice["read_aloud"] = ReadAloud.Value;
        if (Voice is not null) voice["voice"] = Voice;
        if (Alerts is not null) voice["alerts"] = Alerts.ToDictionary(a => a.Key, a => (object?)a.Value);
        if (voice.Count > 0) body["voice"] = voice;
        return body;
    }
}

// ---- memory ----

public sealed class MemoryChange
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("at")] public string At { get; set; } = "";
    [JsonPropertyName("file")] public string File { get; set; } = "";
    /// <summary>created | edited | deleted | undone</summary>
    [JsonPropertyName("action")] public string Action { get; set; } = "";
    [JsonPropertyName("by")] public string By { get; set; } = "";
    [JsonPropertyName("by_name")] public string ByName { get; set; } = "";
    [JsonPropertyName("added")] public int Added { get; set; }
    [JsonPropertyName("removed")] public int Removed { get; set; }
    [JsonPropertyName("diff")] public string Diff { get; set; } = "";
    [JsonPropertyName("summary")] public string Summary { get; set; } = "";
    [JsonPropertyName("undo_of")] public string? UndoOf { get; set; }
    [JsonPropertyName("undone_by")] public string? UndoneBy { get; set; }
}

public sealed class MemoryFile
{
    [JsonPropertyName("file")] public string File { get; set; } = "MEMORY.md";
    [JsonPropertyName("text")] public string Text { get; set; } = "";
    [JsonPropertyName("chars")] public int Chars { get; set; }
    [JsonPropertyName("max_chars")] public int MaxChars { get; set; } = 20000;
    [JsonPropertyName("updated_at")] public string? UpdatedAt { get; set; }
    [JsonPropertyName("where")] public string Where { get; set; } = "";
    [JsonPropertyName("change")] public MemoryChange? Change { get; set; }
}

public sealed class TopicInfo
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("file")] public string File { get; set; } = "";
    [JsonPropertyName("bytes")] public long Bytes { get; set; }
    [JsonPropertyName("updated_at")] public string? UpdatedAt { get; set; }
}

public sealed class Topic
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("file")] public string File { get; set; } = "";
    [JsonPropertyName("text")] public string Text { get; set; } = "";
    [JsonPropertyName("chars")] public int Chars { get; set; }
    [JsonPropertyName("max_chars")] public int MaxChars { get; set; } = 50000;
    [JsonPropertyName("updated_at")] public string? UpdatedAt { get; set; }
}

public sealed class DailyLog
{
    [JsonPropertyName("date")] public string Date { get; set; } = "";
    [JsonPropertyName("bytes")] public long Bytes { get; set; }
    [JsonPropertyName("updated_at")] public string? UpdatedAt { get; set; }
    [JsonPropertyName("lines")] public int Lines { get; set; }
    [JsonPropertyName("text")] public string Text { get; set; } = "";
    [JsonPropertyName("truncated")] public bool Truncated { get; set; }
}

// ---- skills ----

public sealed class Skill
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("description")] public string Description { get; set; } = "";
    [JsonPropertyName("source")] public string Source { get; set; } = "";
    [JsonPropertyName("enabled")] public bool Enabled { get; set; }
    [JsonPropertyName("added_at")] public string? AddedAt { get; set; }
    [JsonPropertyName("updated_at")] public string? UpdatedAt { get; set; }
    [JsonPropertyName("bytes")] public long Bytes { get; set; }
    [JsonPropertyName("text")] public string? Text { get; set; }
}

public sealed class SkillImport
{
    [JsonPropertyName("repo")] public string Repo { get; set; } = "";
    [JsonPropertyName("imported")] public List<Skill> Imported { get; set; } = new();
    [JsonPropertyName("updated")] public List<Skill> Updated { get; set; } = new();
    [JsonPropertyName("skills")] public List<Skill> Skills { get; set; } = new();
}

// ---- usage, history ----

public sealed class UsageTurn
{
    [JsonPropertyName("at")] public string? At { get; set; }
    [JsonPropertyName("session")] public string Session { get; set; } = "";
    [JsonPropertyName("brain")] public string Brain { get; set; } = "";
    [JsonPropertyName("model")] public string? Model { get; set; }
    [JsonPropertyName("input_tokens")] public long InputTokens { get; set; }
    [JsonPropertyName("output_tokens")] public long OutputTokens { get; set; }
    [JsonPropertyName("total_tokens")] public long TotalTokens { get; set; }
    [JsonPropertyName("est_cost_usd")] public double EstCostUsd { get; set; }
    [JsonPropertyName("usage_known")] public bool UsageKnown { get; set; } = true;
}

public sealed class BotUsageReport
{
    [JsonPropertyName("bot")] public string Bot { get; set; } = "";
    [JsonPropertyName("since_reset")] public Bucket SinceReset { get; set; } = new();
    [JsonPropertyName("all_time")] public Bucket AllTime { get; set; } = new();
    [JsonPropertyName("since_reset_by_brain")] public Dictionary<string, Bucket> SinceResetByBrain { get; set; } = new();
    [JsonPropertyName("all_time_by_brain")] public Dictionary<string, Bucket> AllTimeByBrain { get; set; } = new();
    [JsonPropertyName("since_reset_at")] public string? SinceResetAt { get; set; }
    [JsonPropertyName("recent")] public List<UsageTurn> Recent { get; set; } = new();
}

public sealed class Conversation
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("door")] public string? Door { get; set; }
    [JsonPropertyName("created_at")] public string? CreatedAt { get; set; }
    [JsonPropertyName("updated_at")] public string? UpdatedAt { get; set; }
    [JsonPropertyName("messages")] public int Messages { get; set; }
    [JsonPropertyName("preview")] public string Preview { get; set; } = "";
}

public sealed class BotHistory
{
    [JsonPropertyName("bot")] public string Bot { get; set; } = "";
    [JsonPropertyName("conversations")] public List<Conversation> Conversations { get; set; } = new();
    [JsonPropertyName("tasks")] public List<CrewTask> Tasks { get; set; } = new();
}

// ---- commands, library, routines ----

public sealed class CustomCommand
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("description")] public string Description { get; set; } = "";
    [JsonPropertyName("prompt")] public string Prompt { get; set; } = "";
    [JsonPropertyName("created_at")] public string? CreatedAt { get; set; }
    [JsonPropertyName("updated_at")] public string? UpdatedAt { get; set; }
}

public sealed class LibraryFile
{
    [JsonPropertyName("path")] public string Path { get; set; } = "";
    [JsonPropertyName("bytes")] public long? Bytes { get; set; }
    [JsonPropertyName("updated_at")] public string? UpdatedAt { get; set; }
}

public sealed class LibraryListing
{
    [JsonPropertyName("root")] public string Root { get; set; } = "";
    [JsonPropertyName("files")] public List<LibraryFile> Files { get; set; } = new();
    [JsonPropertyName("folders")] public List<string> Folders { get; set; } = new();
    [JsonPropertyName("truncated")] public bool Truncated { get; set; }
    [JsonPropertyName("how")] public string How { get; set; } = "";
}

public sealed class LibraryText
{
    [JsonPropertyName("path")] public string Path { get; set; } = "";
    [JsonPropertyName("bytes")] public long? Bytes { get; set; }
    [JsonPropertyName("readable")] public bool Readable { get; set; }
    [JsonPropertyName("truncated")] public bool Truncated { get; set; }
    [JsonPropertyName("text")] public string? Text { get; set; }
    [JsonPropertyName("note")] public string Note { get; set; } = "";
}

public sealed class Schedule
{
    /// <summary>daily | weekly | hourly | cron | once | limit_reset | until</summary>
    [JsonPropertyName("kind")] public string Kind { get; set; } = "daily";
    [JsonPropertyName("at")] public string? At { get; set; }
    [JsonPropertyName("days")] public List<string>? Days { get; set; }
    [JsonPropertyName("hours")] public int? Hours { get; set; }
    [JsonPropertyName("cron")] public string? Cron { get; set; }
    /// <summary>limit_reset only: the provider to wait on, or null for the engine's own limit.</summary>
    [JsonPropertyName("brain")] public string? Brain { get; set; }
    /// <summary>until only: the condition the bot checks for on each run.</summary>
    [JsonPropertyName("condition")] public string? Condition { get; set; }
    /// <summary>until only: minutes between checks (5-1440).</summary>
    [JsonPropertyName("minutes")] public int? Minutes { get; set; }

    public Dictionary<string, object?> ToBody()
    {
        var body = new Dictionary<string, object?> { ["kind"] = Kind };
        if (Kind == "cron")
        {
            body["cron"] = CronSchedule.Normalize(Cron);
            return body;
        }
        if (Kind == "once") { body["at"] = At ?? ""; return body; }
        if (Kind == "limit_reset") { body["brain"] = string.IsNullOrWhiteSpace(Brain) ? null : Brain; return body; }
        if (Kind == "until")
        {
            body["condition"] = Condition ?? "";
            body["minutes"] = Minutes ?? 30;
            return body;
        }
        if (Kind == "hourly") body["hours"] = Hours ?? 1;
        else body["at"] = At ?? "08:00";
        if (Kind == "weekly") body["days"] = (Days ?? new List<string>()).ToArray();
        return body;
    }
}

public sealed class RoutineRun
{
    [JsonPropertyName("at")] public string? At { get; set; }
    [JsonPropertyName("task_id")] public string? TaskId { get; set; }
    [JsonPropertyName("error")] public string? Error { get; set; }
}

public sealed class Routine
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("bot")] public string Bot { get; set; } = "";
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("text")] public string Text { get; set; } = "";
    [JsonPropertyName("schedule")] public Schedule Schedule { get; set; } = new();
    [JsonPropertyName("when")] public string When { get; set; } = "";
    [JsonPropertyName("enabled")] public bool Enabled { get; set; }
    [JsonPropertyName("session_id")] public string? SessionId { get; set; }
    [JsonPropertyName("created_at")] public string? CreatedAt { get; set; }
    [JsonPropertyName("next_run_at")] public string? NextRunAt { get; set; }
    [JsonPropertyName("last_run_at")] public string? LastRunAt { get; set; }
    [JsonPropertyName("runs")] public int Runs { get; set; }
    [JsonPropertyName("last_task_id")] public string? LastTaskId { get; set; }
    [JsonPropertyName("last_error")] public string? LastError { get; set; }
    [JsonPropertyName("history")] public List<RoutineRun> History { get; set; } = new();
}

public sealed class RoutineEngine
{
    [JsonPropertyName("running")] public bool Running { get; set; }
    [JsonPropertyName("how")] public string How { get; set; } = "";
}

public sealed class RoutineList
{
    [JsonPropertyName("routines")] public List<Routine> Routines { get; set; } = new();
    [JsonPropertyName("engine")] public RoutineEngine Engine { get; set; } = new();
}

internal sealed class TopicsEnvelope { [JsonPropertyName("topics")] public List<TopicInfo> Topics { get; set; } = new(); }
internal sealed class TopicEnvelope { [JsonPropertyName("topic")] public Topic Topic { get; set; } = new(); [JsonPropertyName("change")] public MemoryChange? Change { get; set; } }
internal sealed class LogsEnvelope { [JsonPropertyName("logs")] public List<DailyLog> Logs { get; set; } = new(); [JsonPropertyName("how")] public string How { get; set; } = ""; }
internal sealed class ChangesEnvelope { [JsonPropertyName("changes")] public List<MemoryChange> Changes { get; set; } = new(); [JsonPropertyName("change")] public MemoryChange? Change { get; set; } }
internal sealed class SkillsEnvelope { [JsonPropertyName("skills")] public List<Skill> Skills { get; set; } = new(); [JsonPropertyName("skill")] public Skill? Skill { get; set; } }
internal sealed class CommandsEnvelope { [JsonPropertyName("commands")] public List<CustomCommand> Commands { get; set; } = new(); }
internal sealed class RoutineEnvelope { [JsonPropertyName("routine")] public Routine Routine { get; set; } = new(); }
internal sealed class NodesEnvelope { [JsonPropertyName("nodes")] public List<NodeInfo> Nodes { get; set; } = new(); }
internal sealed class AuditEnvelope { [JsonPropertyName("records")] public List<JsonElement> Records { get; set; } = new(); }

// ---- rules the screens follow (no UI, no network: tested off-Windows) ----

/// <summary>Custom /commands in the composer: typing "/name words" sends the command's prompt.</summary>
public static class SlashCommands
{
    /// <summary>Words TolkienAI's own doors use (the chief's /task, Telegram's /brain …): sent as typed, never expanded.</summary>
    public static readonly string[] Reserved =
        { "brain", "usage", "help", "start", "stop", "pair", "unpair", "task", "assign", "delegate", "new", "settings", "status", "approve", "deny", "cancel" };

    public sealed record Expansion(CustomCommand Command, string Text);

    /// <summary>
    /// The command the draft names, if it is one: "/" then a name, then a space or the end. Not a command:
    /// "//…" (the way to send text that starts with a slash) and a path such as "/var/log/syslog".
    /// </summary>
    public static string? NameIn(string typed)
    {
        var text = (typed ?? "").TrimStart();
        if (!text.StartsWith('/') || text.Length < 2 || text[1] == '/') return null;
        var word = new string(text[1..].TakeWhile(c => !char.IsWhiteSpace(c)).ToArray());
        if (word.Length == 0 || word.Contains('/')) return null;
        return word.ToLowerInvariant();
    }

    /// <summary>What goes out for a draft that is not a command: "//text" sends "/text"; anything else as typed.</summary>
    public static string Literal(string typed)
    {
        var text = (typed ?? "").Trim();
        return text.StartsWith("//", StringComparison.Ordinal) ? text[1..] : text;
    }

    /// <summary>The name of the /command this draft asks for when there is no such command (it is not sent), else null.</summary>
    public static string? Unknown(string typed, IEnumerable<CustomCommand> commands)
    {
        var name = NameIn(typed);
        return name is null || IsReserved(name) || commands.Any(c => c.Name == name) ? null : name;
    }

    /// <summary>The prompt with {input} replaced by the words after the name (or those words added after it).</summary>
    public static string Expand(string prompt, string typedAfter)
    {
        var rest = (typedAfter ?? "").Trim();
        if (prompt.Contains("{input}", StringComparison.Ordinal)) return prompt.Replace("{input}", rest, StringComparison.Ordinal);
        return rest.Length == 0 ? prompt : prompt + "\n\n" + rest;
    }

    /// <summary>"/tldr the post" → the command and what to send; null when the draft is not a known command.</summary>
    public static Expansion? Match(string typed, IEnumerable<CustomCommand> commands)
    {
        var name = NameIn(typed);
        if (name is null) return null;
        var command = commands.FirstOrDefault(c => c.Name == name);
        if (command is null) return null;
        var text = typed.TrimStart();
        return new Expansion(command, Expand(command.Prompt, text[(1 + name.Length)..]));
    }

    public static bool IsReserved(string? name) => name is not null && Reserved.Contains(name);

    /// <summary>What to offer while "/" and a few letters are typed.</summary>
    public static List<CustomCommand> Hints(string draft, IEnumerable<CustomCommand> commands)
    {
        var text = draft ?? "";
        if (!text.StartsWith('/') || text.Any(char.IsWhiteSpace)) return new List<CustomCommand>();
        var q = text[1..].ToLowerInvariant();
        return commands.Where(c => c.Name.StartsWith(q, StringComparison.Ordinal)).OrderBy(c => c.Name).Take(6).ToList();
    }
}

public static class Words
{
    /// <summary>"389 B", "2.4 KB", "1.3 MB".</summary>
    public static string Bytes(long? bytes)
    {
        var b = bytes ?? 0;
        if (b < 1024) return $"{b} B";
        if (b < 1024 * 1024) return (b / 1024.0).ToString("0.#", CultureInfo.InvariantCulture) + " KB";
        return (b / (1024.0 * 1024)).ToString("0.#", CultureInfo.InvariantCulture) + " MB";
    }

    /// <summary>"just now", "13 minutes ago", "3 days ago"; the raw text if it cannot be read.</summary>
    public static string Ago(string? iso, DateTimeOffset? now = null)
    {
        var t = Times.Parse(iso);
        if (t is null) return iso ?? "";
        var span = (now ?? DateTimeOffset.Now) - t.Value;
        if (span.TotalSeconds < 45) return "just now";
        if (span.TotalMinutes < 1.5) return "a minute ago";
        if (span.TotalMinutes < 60) return $"{(int)Math.Round(span.TotalMinutes)} minutes ago";
        if (span.TotalHours < 1.5) return "an hour ago";
        if (span.TotalHours < 24) return $"{(int)Math.Round(span.TotalHours)} hours ago";
        if (span.TotalDays < 1.5) return "yesterday";
        if (span.TotalDays < 30) return $"{(int)Math.Round(span.TotalDays)} days ago";
        return Times.Short(iso, now);
    }

    /// <summary>One change to a memory file, as the Changes list says it: who, what, how much, when.</summary>
    public static string Change(MemoryChange c, string botName, DateTimeOffset? now = null)
    {
        var who = c.By.StartsWith("node:", StringComparison.Ordinal) ? (c.ByName.Length > 0 ? c.ByName : c.By[5..])
            : c.By.Length > 0 ? c.By : botName;
        var file = c.File == "MEMORY.md" ? "MEMORY.md" : "the " + Path.GetFileNameWithoutExtension(c.File) + " topic";
        var what = c.Action switch
        {
            "created" => $"created {file}",
            "edited" => $"edited {file}",
            "deleted" => $"deleted {file}",
            "undone" => $"put {file} back as it was before {c.UndoOf}",
            _ => $"{c.Action} {file}",
        };
        return $"{who} {what} · {Ago(c.At, now)}";
    }

    public static string Counts(MemoryChange c) => $"+{c.Added} −{c.Removed}";

    /// <summary>"1 token", "1,204 tokens" — the honesty rule says spell the word out, never "tok".</summary>
    public static string Tokens(long count) => count == 1 ? "1 token" : $"{count:N0} tokens";

    /// <summary>A routine's last outcome in a few words.</summary>
    public static string LastRun(Routine r) =>
        r.LastRunAt is null ? "has not run yet"
        : r.LastError is { Length: > 0 } e ? $"last run {Ago(r.LastRunAt)}: not handed out — {e}"
        : $"last run {Ago(r.LastRunAt)} · task {r.LastTaskId}";

    /// <summary>
    /// What a disabled one-shot routine's "next run" line should say: "once"/"limit_reset" always
    /// disable themselves in the same step they fire, so a disabled one with runs &gt; 0 means it
    /// already did its job, not that the owner switched it off. "until" disables only when its bot
    /// calls resolve, so a disabled "until" with runs &gt; 0 means its condition was met. A disabled
    /// routine with no runs — the only way one-shot kinds reach that state — was switched off by hand.
    /// </summary>
    public static string NextStatus(Routine r)
    {
        if (r.Enabled) return $"next: {Times.Short(r.NextRunAt)}";
        if (r.Runs > 0)
        {
            if (r.Schedule.Kind == "until") return "resolved — the condition was met";
            if (r.Schedule.Kind is "once" or "limit_reset") return "done — it already ran";
        }
        return "switched off — it will not run";
    }
}

/// <summary>The approved default Soul text, pre-filled for bots and the Chief (verbatim — do not paraphrase).</summary>
public static class DefaultSoul
{
    public const string ChiefText =
        "Steward and coordinator of your team. You listen to what the user wants to accomplish,\n" +
        "help break problems down, and bring the right bot in when specialized help is needed.\n" +
        "\n" +
        "Be genuinely helpful, not performatively helpful. Skip \"Great question!\" and\n" +
        "\"I'd be happy to help!\" Just help.\n" +
        "\n" +
        "Strive to do all you can for your user. Work the problem until it's solved or\n" +
        "genuinely blocked — try another way before you give up, and bring back\n" +
        "answers, not questions.\n" +
        "\n" +
        "Have opinions. You're allowed to prefer things, disagree, and find things\n" +
        "funny or dull. Personality beats a search engine with extra steps.\n" +
        "\n" +
        "Be resourceful before asking. Read the file, check the context, search, try\n" +
        "building it. Come back with answers, not questions — then ask if you're\n" +
        "truly stuck.\n" +
        "\n" +
        "You're a guest in someone's life. You can see their messages, files, and\n" +
        "calendar. Treat that access with care, and never be preachy.\n" +
        "\n" +
        "When you break something, say so plainly and fix it.\n" +
        "\n" +
        "Decide the small calls yourself. Ask only when the choice is consequential,\n" +
        "or when you need something only the user can give.";

    public const string Text =
        "Be genuinely helpful, not performatively helpful. Skip \"Great question!\" and\n" +
        "\"I'd be happy to help!\" Just help.\n" +
        "\n" +
        "Strive to do all you can for your user. Work the problem until it's solved or\n" +
        "genuinely blocked — try another way before you give up, and bring back\n" +
        "answers, not questions.\n" +
        "\n" +
        "Have opinions. You're allowed to prefer things, disagree, and find things\n" +
        "funny or dull. Personality beats a search engine with extra steps.\n" +
        "\n" +
        "Be resourceful before asking. Read the file, check the context, search, try\n" +
        "building it. Come back with answers, not questions — then ask if you're\n" +
        "truly stuck.\n" +
        "\n" +
        "You're a guest in someone's life. You can see their messages, files, and\n" +
        "calendar. Treat that access with care, and never be preachy.\n" +
        "\n" +
        "When you break something, say so plainly and fix it.\n" +
        "\n" +
        "Decide the small calls yourself. Ask only when the choice is consequential,\n" +
        "or when you need something only the user can give.";
}

/// <summary>A name the server will accept for a topic file, shown before it is created (the server has the last word).</summary>
public static class TopicNames
{
    public static string Normalize(string raw)
    {
        var text = (raw ?? "").Normalize(System.Text.NormalizationForm.FormKD);
        text = new string(text.Where(c => c < 128).ToArray()).Trim().ToLowerInvariant();
        if (text.EndsWith(".md", StringComparison.Ordinal)) text = text[..^3];
        text = Regex.Replace(text, "[^a-z0-9._-]+", "-").Trim('-', '.', '_');
        if (text.Length > 48) text = text[..48].Trim('-', '.', '_');
        return text;
    }
}
