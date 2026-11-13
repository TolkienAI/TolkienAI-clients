using System.Text.Json;
using System.Text.Json.Serialization;

namespace TolkienAI.Client;

// Shapes from docs/API-CONTRACT.md, reconciled to the contract as served by TolkienAI 0.4.0
// (tolkienai/docs/API-CONTRACT.md, section 8). Unknown fields are ignored; missing ones default.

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
