using System.Text.Json.Serialization;

namespace TolkienAI.Client;

// Shapes from docs/API-CONTRACT.md. Unknown fields are ignored; missing ones default.

public sealed record PairResult(
    [property: JsonPropertyName("node_id")] string NodeId,
    [property: JsonPropertyName("token")] string Token);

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
    [JsonPropertyName("door")] public string? Door { get; set; }
    [JsonPropertyName("brain")] public string? Brain { get; set; }

    public string Heading => $"{Kind} · {Id}";
    public string ExpiryLine => $"Expires {ExpiresAt} — no answer means no.";
}

public sealed class ToolUse
{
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
    [JsonPropertyName("text")] public string Text { get; set; } = "";
    [JsonPropertyName("note")] public string? Note { get; set; }
    [JsonPropertyName("tools_used")] public List<ToolUse> ToolsUsed { get; set; } = new();
    [JsonPropertyName("counter")] public ChatCounter Counter { get; set; } = new();
}

internal sealed class ApprovalsEnvelope
{
    [JsonPropertyName("approvals")] public List<Approval> Approvals { get; set; } = new();
}

internal sealed class ApprovalEnvelope
{
    [JsonPropertyName("approval")] public Approval? Approval { get; set; }
}

internal sealed class ErrorEnvelope
{
    [JsonPropertyName("error")] public string? Error { get; set; }
    [JsonPropertyName("code")] public string? Code { get; set; }
    [JsonPropertyName("owner_action")] public string? OwnerAction { get; set; }
}
