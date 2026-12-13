using System.Text.Json;
using System.Text.Json.Serialization;

namespace TolkienAI.Client;

// Shapes from docs/API-CONTRACT.md, reconciled to the contract as served by TolkienAI 0.5.0
// (tolkienai/docs/API-CONTRACT.md; section 7 is the crew). Unknown fields are ignored; missing ones default.

public sealed class PairResult
{
    [JsonPropertyName("node_id")] public string NodeId { get; set; } = "";
    [JsonPropertyName("token")] public string Token { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("capabilities")] public List<string> Capabilities { get; set; } = new();

    // Never let the token reach a log or a debugger string.
    public override string ToString() => $"PairResult {{ NodeId = {NodeId}, Name = {Name} }}";
}

public sealed class Bucket
{
    [JsonPropertyName("turns")] public long Turns { get; set; }
    [JsonPropertyName("input_tokens")] public long InputTokens { get; set; }
    [JsonPropertyName("output_tokens")] public long OutputTokens { get; set; }
    [JsonPropertyName("total_tokens")] public long TotalTokens { get; set; }
    [JsonPropertyName("est_cost_usd")] public double EstCostUsd { get; set; }
    [JsonPropertyName("turns_usage_unknown")] public long TurnsUsageUnknown { get; set; }

    public override string ToString() =>
        $"{Turns} turns · {InputTokens} in / {OutputTokens} out / {TotalTokens} total tokens · est. ${EstCostUsd:0.0000}"
        + (TurnsUsageUnknown > 0 ? $" · {TurnsUsageUnknown} turn(s) with unknown usage" : "");
}

public sealed class BrainStatus
{
    [JsonPropertyName("label")] public string Label { get; set; } = "";
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    [JsonPropertyName("model")] public string Model { get; set; } = "";
    [JsonPropertyName("state")] public string State { get; set; } = "";
    [JsonPropertyName("detail")] public string? Detail { get; set; }
    [JsonPropertyName("owner_action")] public string? OwnerAction { get; set; }
    [JsonPropertyName("supports_vision")] public bool? SupportsVision { get; set; }
}

public sealed class PolicyStatus
{
    [JsonPropertyName("command_policy")] public string CommandPolicy { get; set; } = "";
    [JsonPropertyName("command_execution_enabled")] public bool CommandExecutionEnabled { get; set; }
    [JsonPropertyName("allowlisted_forms")] public int AllowlistedForms { get; set; }
}

public sealed class UsageScope
{
    [JsonPropertyName("total")] public Bucket Total { get; set; } = new();
}

public sealed class UsageStatus
{
    [JsonPropertyName("all_time")] public UsageScope AllTime { get; set; } = new();
    [JsonPropertyName("since_reset")] public UsageScope SinceReset { get; set; } = new();
    /// <summary>Each conversation's running total, by session id.</summary>
    [JsonPropertyName("sessions")] public Dictionary<string, Bucket> Sessions { get; set; } = new();
}

public sealed class ServiceStatus
{
    [JsonPropertyName("version")] public string Version { get; set; } = "";
    [JsonPropertyName("started_at")] public string StartedAt { get; set; } = "";
    [JsonPropertyName("default_brain")] public string DefaultBrain { get; set; } = "";
    [JsonPropertyName("brains")] public Dictionary<string, BrainStatus> Brains { get; set; } = new();
    [JsonPropertyName("policy")] public PolicyStatus Policy { get; set; } = new();
    [JsonPropertyName("approvals_pending")] public int ApprovalsPending { get; set; }
    /// <summary>Tool names as served; kept loose so a richer shape later does not break the read.</summary>
    [JsonPropertyName("tools")] public List<JsonElement> Tools { get; set; } = new();
    [JsonPropertyName("doors")] public Dictionary<string, bool> Doors { get; set; } = new();
    [JsonPropertyName("paired_nodes")] public int PairedNodes { get; set; }
    [JsonPropertyName("usage")] public UsageStatus Usage { get; set; } = new();
}

/// <summary>
/// The first-run walkthrough flag (service job #53).  Tools stay off until the
/// owner has completed the short introduction; a skipped introduction leaves
/// this state unchanged.
/// </summary>
public sealed class WalkthroughState
{
    private bool _completed;
    private bool _toolsEnabled;
    private List<string> _defaultTools = new();

    [JsonPropertyName("completed")]
    public bool Completed
    {
        get => _completed || (Nested?.Completed ?? false);
        set => _completed = value;
    }

    [JsonPropertyName("tools_enabled")]
    public bool ToolsEnabled
    {
        get => _toolsEnabled || (Nested?.ToolsEnabled ?? false);
        set => _toolsEnabled = value;
    }

    /// <summary>Service #53 optional default interactive tool ids enabled after walkthrough completion.</summary>
    [JsonPropertyName("default_tools")]
    public List<string> DefaultTools
    {
        get => _defaultTools.Count > 0 ? _defaultTools : (Nested?.DefaultTools ?? _defaultTools);
        set => _defaultTools = value;
    }

    [JsonPropertyName("walkthrough")]
    public WalkthroughState? Nested { get; set; }
}

public sealed class Approval
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    [JsonPropertyName("action")] public string Action { get; set; } = "";
    [JsonPropertyName("why_asked")] public string? WhyAsked { get; set; }
    [JsonPropertyName("agent_reason")] public string? AgentReason { get; set; }
    [JsonPropertyName("effects")] public string? Effects { get; set; }
    [JsonPropertyName("created_at")] public string CreatedAt { get; set; } = "";
    [JsonPropertyName("expires_at")] public string ExpiresAt { get; set; } = "";
    [JsonPropertyName("expires_epoch")] public double? ExpiresEpoch { get; set; }
    [JsonPropertyName("door")] public string? Door { get; set; }
    [JsonPropertyName("brain")] public string? Brain { get; set; }
    [JsonPropertyName("session")] public string? Session { get; set; }
    [JsonPropertyName("decided_at")] public string? DecidedAt { get; set; }
    /// <summary>Served as "node:&lt;id&gt;" or "cli:&lt;user&gt;" (served contract, section 8 item 2).</summary>
    [JsonPropertyName("decided_by")] public string? DecidedBy { get; set; }
    [JsonPropertyName("decision_note")] public string? DecisionNote { get; set; }
    /// <summary>Only on kind "build_merge".</summary>
    [JsonPropertyName("job_id")] public string? JobId { get; set; }
    [JsonPropertyName("created_epoch")] public double? CreatedEpoch { get; set; }
    [JsonPropertyName("turn_id")] public string? TurnId { get; set; }
    /// <summary>
    /// Who asked. GET /approvals sends the bot's id as text (only for a bot's task); GET /review sends
    /// the whole bot: {id, name, avatar, is_chief}. Read through <see cref="BotId"/> and friends.
    /// </summary>
    [JsonPropertyName("bot")] public JsonElement BotRaw { get; set; }
    [JsonPropertyName("task_id")] public string? TaskIdRaw { get; set; }
    /// <summary>Only on GET /review: the task this request belongs to, or null.</summary>
    [JsonPropertyName("task")] public ReviewTask? Task { get; set; }

    [JsonIgnore] public bool IsPending => Status == "pending";
    /// <summary>Approved in any of its later states: the yes was given.</summary>
    [JsonIgnore] public bool WasApproved => Status is "approved" or "running" or "done";
    [JsonIgnore] public string BotId => BotRaw.ValueKind switch
    {
        JsonValueKind.String => BotRaw.GetString() ?? "",
        JsonValueKind.Object when BotRaw.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String => id.GetString() ?? "",
        _ => "",
    };
    [JsonIgnore] public string BotName => BotRaw.ValueKind == JsonValueKind.Object && BotRaw.TryGetProperty("name", out var n)
        && n.ValueKind == JsonValueKind.String ? n.GetString() ?? "" : "";
    [JsonIgnore] public bool BotIsChief => BotRaw.ValueKind == JsonValueKind.Object && BotRaw.TryGetProperty("is_chief", out var c)
        && c.ValueKind == JsonValueKind.True;
    [JsonIgnore] public Avatar? BotAvatar => BotRaw.ValueKind == JsonValueKind.Object && BotRaw.TryGetProperty("avatar", out var a)
        && a.ValueKind == JsonValueKind.Object ? a.Deserialize<Avatar>() : null;
    [JsonIgnore] public string TaskId => Task?.Id ?? TaskIdRaw ?? "";

    public string Heading => $"{Kind} · {Id}";
    public string ExpiryLine => $"Expires {ExpiresAt} — no answer means no.";
}

public sealed class ToolUse
{
    [JsonPropertyName("tool")] public string Tool { get; set; } = "";
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("action")] public string Action { get; set; } = "";
}

public sealed class ChatCounter
{
    [JsonPropertyName("turn")] public Bucket Turn { get; set; } = new();
    [JsonPropertyName("session")] public Bucket Session { get; set; } = new();
}

public sealed class ChatReply
{
    [JsonPropertyName("turn_id")] public string TurnId { get; set; } = "";
    [JsonPropertyName("brain")] public string Brain { get; set; } = "";
    [JsonPropertyName("model")] public string? Model { get; set; }
    [JsonPropertyName("text")] public string Text { get; set; } = "";
    /// <summary>"complete" on a normal turn; anything else is shown to the owner.</summary>
    [JsonPropertyName("status")] public string? Status { get; set; }
    [JsonPropertyName("note")] public string? Note { get; set; }
    [JsonPropertyName("tools_used")] public List<ToolUse> ToolsUsed { get; set; } = new();
    [JsonPropertyName("counter")] public ChatCounter Counter { get; set; } = new();
    [JsonPropertyName("switched_to")] public string? SwitchedTo { get; set; }
    [JsonPropertyName("reminder")] public ChatReminder? Reminder { get; set; }
    /// <summary>True on a private (Q&amp;A-only) turn: nothing of it was kept in the conversation.</summary>
    [JsonPropertyName("private")] public bool Private { get; set; }
    /// <summary>Set when the chief handed the message to a bot instead of answering (no brain was called).</summary>
    [JsonPropertyName("task")] public CrewTask? Task { get; set; }
    [JsonPropertyName("bot")] public Bot? Bot { get; set; }
    [JsonPropertyName("reasoning_level")] public string? ReasoningLevel { get; set; }
    [JsonPropertyName("fast_mode")] public bool? FastMode { get; set; }
}

public sealed class ChatReminder
{
    [JsonPropertyName("text")] public string Text { get; set; } = "";
    [JsonPropertyName("switch_options")] public List<string> SwitchOptions { get; set; } = new();
}

/// <summary>Present on the reply to approving a build_merge request.</summary>
public sealed class MergeHandover
{
    [JsonPropertyName("started")] public bool Started { get; set; }
    [JsonPropertyName("job_id")] public string? JobId { get; set; }
    [JsonPropertyName("note")] public string? Note { get; set; }
    [JsonPropertyName("error")] public string? Error { get; set; }
}

public sealed class Decision
{
    [JsonPropertyName("approval")] public Approval? Approval { get; set; }
    [JsonPropertyName("merge")] public MergeHandover? Merge { get; set; }
}

internal sealed class ApprovalsEnvelope
{
    [JsonPropertyName("approvals")] public List<Approval> Approvals { get; set; } = new();
}

public sealed class NodeInfo
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("platform")] public string Platform { get; set; } = "";
    [JsonPropertyName("capabilities")] public List<string> Capabilities { get; set; } = new();
    [JsonPropertyName("created_at")] public string? CreatedAt { get; set; }
    [JsonPropertyName("last_seen_at")] public string? LastSeenAt { get; set; }
}

internal sealed class MeEnvelope
{
    [JsonPropertyName("node")] public NodeInfo Node { get; set; } = new();
}

internal sealed class ErrorEnvelope
{
    [JsonPropertyName("error")] public string? Error { get; set; }
    [JsonPropertyName("code")] public string? Code { get; set; }
    [JsonPropertyName("owner_action")] public string? OwnerAction { get; set; }
    [JsonPropertyName("needs_confirmation")] public bool NeedsConfirmation { get; set; }
    [JsonPropertyName("warning")] public string? Warning { get; set; }
}

// ---- The crew (served contract, section 7; service 0.5.0) ----

/// <summary>A colour and a glyph the app draws itself. There are no image files.</summary>
public sealed class Avatar
{
    [JsonPropertyName("color")] public string Color { get; set; } = "";
    [JsonPropertyName("glyph")] public string Glyph { get; set; } = "";
}

public sealed class LastActivity
{
    [JsonPropertyName("at")] public string At { get; set; } = "";
    [JsonPropertyName("task_id")] public string TaskId { get; set; } = "";
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("preview")] public string Preview { get; set; } = "";
}

public sealed class TaskCounts
{
    [JsonPropertyName("queued")] public int Queued { get; set; }
    [JsonPropertyName("running")] public int Running { get; set; }
    [JsonPropertyName("waiting-review")] public int WaitingReview { get; set; }
    [JsonPropertyName("done")] public int Done { get; set; }
    [JsonPropertyName("failed")] public int Failed { get; set; }
    [JsonIgnore] public int Open => Queued + Running + WaitingReview;
}

public sealed class BotUsage
{
    [JsonPropertyName("since_reset")] public Bucket SinceReset { get; set; } = new();
    [JsonPropertyName("all_time")] public Bucket AllTime { get; set; } = new();
}

/// <summary>One bot card. The chief is always the first one: id "chief", IsChief true.</summary>
public sealed class Bot
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("role")] public string Role { get; set; } = "";
    [JsonPropertyName("is_chief")] public bool IsChief { get; set; }
    [JsonPropertyName("group")] public string? GroupRaw { get; set; }
    [JsonPropertyName("avatar")] public Avatar? AvatarRaw { get; set; }
    /// <summary>How the apps draw it (section 10): glyph, mascot or picture. Null from an older service.</summary>
    [JsonPropertyName("look")] public Look? LookRaw { get; set; }
    /// <summary>idle | queued | working | waiting-review</summary>
    [JsonPropertyName("status")] public string Status { get; set; } = "idle";
    [JsonPropertyName("paused")] public bool Paused { get; set; }
    [JsonIgnore] public bool IsPaused => Paused || string.Equals(Status, "paused", StringComparison.OrdinalIgnoreCase);
    /// <summary>The bot's own preference; null means the chief's default brain.</summary>
    [JsonPropertyName("brain")] public string? Brain { get; set; }
    [JsonPropertyName("brain_effective")] public string? BrainEffective { get; set; }
    [JsonPropertyName("brain_kind")] public string? BrainKind { get; set; }
    [JsonPropertyName("reasoning_level")] public string? ReasoningLevel { get; set; }
    [JsonPropertyName("reasoning_effort")] public string? ReasoningEffortAlias { get; set; }
    [JsonPropertyName("fast_mode")] public bool? FastMode { get; set; }
    [JsonPropertyName("tools")] public List<string> Tools { get; set; } = new();
    /// <summary>Basic abilities map from the service (e.g. web_search: false — OFF by default).</summary>
    [JsonPropertyName("abilities")] public Dictionary<string, bool>? AbilitiesRaw { get; set; }
    /// <summary>True on a non-chief bot that has not run a task yet (triggers the first-run setup card).</summary>
    [JsonPropertyName("first_run")] public bool FirstRun { get; set; }
    /// <summary>Only on the detail reply (GET /bots/{id}, create, edit).</summary>
    [JsonPropertyName("personality")] public string? Personality { get; set; }
    [JsonPropertyName("last_activity")] public LastActivity? LastActivity { get; set; }
    [JsonPropertyName("thread_count")] public int ThreadCount { get; set; }
    [JsonPropertyName("tasks")] public TaskCounts? TasksRaw { get; set; }
    [JsonPropertyName("usage")] public BotUsage? UsageRaw { get; set; }
    [JsonPropertyName("created_at")] public string? CreatedAt { get; set; }
    [JsonPropertyName("updated_at")] public string? UpdatedAt { get; set; }

    [JsonIgnore] public string Group => GroupRaw ?? "";
    [JsonIgnore] public Avatar Avatar => AvatarRaw ?? new Avatar();
    [JsonIgnore] public Look Look => LookRaw ?? new Look();
    [JsonIgnore] public TaskCounts Tasks => TasksRaw ?? new TaskCounts();
    [JsonIgnore] public BotUsage Usage => UsageRaw ?? new BotUsage();
    [JsonIgnore] public Dictionary<string, bool> Abilities => AbilitiesRaw ?? new Dictionary<string, bool>();
    [JsonIgnore] public string EffectiveReasoningLevel => ReasoningLevels.NormalizeOrDefault(ReasoningLevel ?? ReasoningEffortAlias);

    /// <summary>What an app shows when the service is older than 0.5.0: the chief alone.</summary>
    public static Bot ChiefOnly() => new()
    {
        Id = "chief", Name = "TolkienAI", Role = "the chief", IsChief = true,
        AvatarRaw = new Avatar { Color = "#6fb39f", Glyph = "T" },
    };
}

/// <summary>CrewAvailable is false when the service has no /api/v1/bots (older than 0.5.0).</summary>
public sealed class BotList
{
    [JsonPropertyName("bots")] public List<Bot> Bots { get; set; } = new();
    [JsonPropertyName("review_count")] public int ReviewCount { get; set; }
    [JsonIgnore] public bool CrewAvailable { get; set; } = true;
}

public sealed class BotThread
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("created_at")] public string? CreatedAt { get; set; }
    [JsonPropertyName("updated_at")] public string? UpdatedAt { get; set; }
    [JsonPropertyName("task_count")] public int TaskCount { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("last_task_id")] public string? LastTaskId { get; set; }
    [JsonPropertyName("preview")] public string? Preview { get; set; }
}

public sealed class TaskProgress
{
    [JsonPropertyName("at")] public string? At { get; set; }
    [JsonPropertyName("note")] public string? Note { get; set; }
    /// <summary>Rich progress fields (service job #47 contract): optional today, populated when tool events stream.</summary>
    [JsonPropertyName("tool")] public string? Tool { get; set; }
    [JsonPropertyName("command")] public string? Command { get; set; }
    /// <summary>Optional explicit step status: running | done | failed.</summary>
    [JsonPropertyName("status")] public string? Status { get; set; }
    [JsonPropertyName("detail")] public string? Detail { get; set; }
}

public sealed class CrewTask
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    /// <summary>queued | running | waiting-review | done | failed</summary>
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("bot")] public string Bot { get; set; } = "";
    [JsonPropertyName("bot_name")] public string? BotName { get; set; }
    [JsonPropertyName("title")] public string? Title { get; set; }
    [JsonPropertyName("text")] public string? Text { get; set; }
    [JsonPropertyName("how")] public string? How { get; set; }
    [JsonPropertyName("routing")] public string? Routing { get; set; }
    [JsonPropertyName("thread")] public string Thread { get; set; } = "";
    [JsonPropertyName("origin_session")] public string? OriginSession { get; set; }
    [JsonPropertyName("created_at")] public string? CreatedAt { get; set; }
    [JsonPropertyName("started_at")] public string? StartedAt { get; set; }
    [JsonPropertyName("finished_at")] public string? FinishedAt { get; set; }
    [JsonPropertyName("updated_at")] public string? UpdatedAt { get; set; }
    [JsonPropertyName("approval_id")] public string? ApprovalId { get; set; }
    [JsonPropertyName("progress")] public List<TaskProgress>? Progress { get; set; }
    [JsonPropertyName("result")] public string? Result { get; set; }
    [JsonPropertyName("error")] public string? Error { get; set; }
    [JsonPropertyName("note")] public string? Note { get; set; }
    [JsonPropertyName("brain")] public string? Brain { get; set; }
    [JsonPropertyName("model")] public string? Model { get; set; }
    [JsonPropertyName("tools_used")] public List<ToolUse>? ToolsUsed { get; set; }
    [JsonPropertyName("total_tokens")] public long? TotalTokens { get; set; }
    [JsonPropertyName("est_cost_usd")] public double? EstCostUsd { get; set; }
    [JsonPropertyName("report")] public string? Report { get; set; }
    /// <summary>Set the first time the owner opened this task's detail/history (Inbox "to review" slice). Null means unseen.</summary>
    [JsonPropertyName("seen_at")] public string? SeenAt { get; set; }

    [JsonIgnore] public bool IsOpen => Status is "queued" or "running" or "waiting-review";
}

/// <summary>
/// GET /api/v1/bots/{id}: the bot with its personality, its tasks (newest first) and its threads — and (section 10)
/// its settings. The settings sections are null when the service is older than the bot-settings slice.
/// </summary>
public sealed class BotDetail
{
    [JsonPropertyName("bot")] public Bot Bot { get; set; } = new();
    [JsonPropertyName("tasks")] public List<CrewTask> Tasks { get; set; } = new();
    [JsonPropertyName("threads")] public List<BotThread> Threads { get; set; } = new();
    [JsonPropertyName("identity")] public IdentitySection? Identity { get; set; }
    [JsonPropertyName("soul")] public SoulSection? Soul { get; set; }
    [JsonPropertyName("model")] public ModelSection? Model { get; set; }
    [JsonPropertyName("permissions")] public PermissionsSection? Permissions { get; set; }
    [JsonPropertyName("access")] public AccessSection? Access { get; set; }
    [JsonPropertyName("voice")] public VoiceSection? Voice { get; set; }
    /// <summary>Only on the reply to PUT /api/v1/bots/{id}: which parts changed.</summary>
    [JsonPropertyName("changed")] public List<string> Changed { get; set; } = new();

    /// <summary>False against a service without section 10: the settings screens say so instead of guessing.</summary>
    [JsonIgnore] public bool HasSettings => Identity is not null && Soul is not null;
}

/// <summary>The reply to assigning a task: queued at once, before any brain is called. Chief names the bot.</summary>
public sealed class TaskAssigned
{
    [JsonPropertyName("task")] public CrewTask Task { get; set; } = new();
    [JsonPropertyName("chief")] public string Chief { get; set; } = "";
    [JsonPropertyName("bot")] public Bot Bot { get; set; } = new();
}

public sealed class ReviewTask
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("title")] public string? Title { get; set; }
    [JsonPropertyName("status")] public string? Status { get; set; }
}

internal sealed class ReviewEnvelope
{
    [JsonPropertyName("review")] public List<Approval> Review { get; set; } = new();
}

/// <summary>GET /api/v1/inbox: approvals, running/queued tasks, unseen finished tasks, and routines, aggregated server-side.</summary>
internal sealed class InboxEnvelope
{
    [JsonPropertyName("needs_you")] public List<Approval> NeedsYou { get; set; } = new();
    [JsonPropertyName("working")] public List<CrewTask> Working { get; set; } = new();
    [JsonPropertyName("to_review")] public List<CrewTask> ToReview { get; set; } = new();
    [JsonPropertyName("routines")] public List<Routine> Routines { get; set; } = new();
}

internal sealed class BotEnvelope
{
    [JsonPropertyName("bot")] public Bot Bot { get; set; } = new();
}

public sealed class HistoryMessage
{
    [JsonPropertyName("role")] public string Role { get; set; } = "";
    [JsonPropertyName("text")] public string Text { get; set; } = "";
    [JsonPropertyName("at")] public string? At { get; set; }
    [JsonPropertyName("turn_id")] public string? TurnId { get; set; }
    [JsonPropertyName("brain")] public string? Brain { get; set; }
    [JsonPropertyName("status")] public string? Status { get; set; }
    /// <summary>"crew_report" marks the chief's report on a bot's finished task; then task_id and bot are set.</summary>
    [JsonPropertyName("kind")] public string? Kind { get; set; }
    [JsonPropertyName("task_id")] public string? TaskId { get; set; }
    [JsonPropertyName("bot")] public string? Bot { get; set; }

    [JsonIgnore] public bool FromOwner => Role == "user";
    [JsonIgnore] public bool IsCrewReport => Kind == "crew_report";
}

internal sealed class HistoryEnvelope
{
    [JsonPropertyName("messages")] public List<HistoryMessage> Messages { get; set; } = new();
}

/// <summary>
/// The fields of a bot the owner can set (POST /bots, PATCH /bots/{id}). A null field is left out of the
/// request: on create the server picks its default, on edit the field is not changed. Brain is special:
/// "" means "the chief's default brain" and is sent as JSON null.
/// </summary>
public sealed record BotFields(string? Name = null, string? Role = null, string? AvatarColor = null, string? AvatarGlyph = null,
    string? Personality = null, string? Brain = null, IReadOnlyList<string>? Tools = null, string? Group = null)
{
    public bool IsEmpty => this == new BotFields() && Tools is null;

    public Dictionary<string, object?> ToBody()
    {
        var body = new Dictionary<string, object?>();
        if (Name is not null) body["name"] = Name;
        if (Role is not null) body["role"] = Role;
        if (AvatarColor is not null || AvatarGlyph is not null)
        {
            var avatar = new Dictionary<string, object?>();
            if (AvatarColor is not null) avatar["color"] = AvatarColor;
            if (AvatarGlyph is not null) avatar["glyph"] = AvatarGlyph;
            body["avatar"] = avatar;
        }
        if (Personality is not null) body["personality"] = Personality;
        if (Brain is not null) body["brain"] = Brain.Length == 0 ? null : Brain;
        if (Tools is not null) body["tools"] = Tools.ToArray();
        if (Group is not null) body["group"] = Group;
        return body;
    }
}

/// <summary>POST /api/v1/pair/code: a short-lived one-time pairing code generated for another device.</summary>
public sealed class PairCodeResult
{
    [JsonPropertyName("code")] public string Code { get; set; } = "";
    [JsonPropertyName("expires_at")] public string ExpiresAt { get; set; } = "";
    [JsonPropertyName("ttl_s")] public int TtlSeconds { get; set; } = 600;
    [JsonPropertyName("name")] public string Name { get; set; } = "";
}

public sealed record BotPauseResult(bool Paused, string Message, bool SupportedByService);
