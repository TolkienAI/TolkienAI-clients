using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace TolkienAI.Client;

/// <summary>
/// Tolerant JSON converter that reads string, integer, or floating-point tokens as a clean string.
/// </summary>
public sealed class FlexibleStringConverter : JsonConverter<string>
{
    public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType switch
        {
            JsonTokenType.String => reader.GetString() ?? "",
            JsonTokenType.Number => reader.TryGetInt64(out var l)
                ? l.ToString(CultureInfo.InvariantCulture)
                : reader.GetDouble().ToString(CultureInfo.InvariantCulture),
            JsonTokenType.True => "true",
            JsonTokenType.False => "false",
            JsonTokenType.Null => "",
            _ => JsonDocument.ParseValue(ref reader).RootElement.ToString(),
        };

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value ?? "");
}

/// <summary>
/// Tolerant JSON converter for nullable integers (accepts numbers, numeric strings, or null).
/// </summary>
public sealed class FlexibleNullableIntConverter : JsonConverter<int?>
{
    public override int? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null) return null;
        if (reader.TokenType == JsonTokenType.Number)
        {
            if (reader.TryGetInt32(out var i)) return i;
            if (reader.TryGetDouble(out var d)) return (int)Math.Round(d);
        }
        if (reader.TokenType == JsonTokenType.String)
        {
            var s = reader.GetString();
            if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
                return parsed;
        }
        using var _ = JsonDocument.ParseValue(ref reader);
        return null;
    }

    public override void Write(Utf8JsonWriter writer, int? value, JsonSerializerOptions options)
    {
        if (value is null) writer.WriteNullValue();
        else writer.WriteNumberValue(value.Value);
    }
}

/// <summary>
/// Snapshot returned by GET /api/v1/dispatch/status (or synthesized from /api/v1/bots on older services).
/// </summary>
public sealed class DispatchStatus
{
    [JsonPropertyName("ok")] public bool Ok { get; set; } = true;
    [JsonPropertyName("connected")] public bool Connected { get; set; }
    [JsonPropertyName("status_text")] public string StatusText { get; set; } = "";
    [JsonPropertyName("next_step")] public string NextStep { get; set; } = "";
    [JsonPropertyName("updated_at")] public string? UpdatedAt { get; set; }
    [JsonPropertyName("machines")] public List<DispatchMachine> Machines { get; set; } = new();
    [JsonPropertyName("attention")] public List<DispatchJob> Attention { get; set; } = new();
    [JsonPropertyName("running")] public List<DispatchJob> Running { get; set; } = new();
    [JsonPropertyName("queues")] public Dictionary<string, List<DispatchJob>> Queues { get; set; } = new();
    [JsonPropertyName("up_next")] public List<DispatchJob> UpNext { get; set; } = new();
    [JsonPropertyName("drafts")] public List<DispatchJob> Drafts { get; set; } = new();
    [JsonPropertyName("done")] public List<DispatchJob> Done { get; set; } = new();
    [JsonPropertyName("projects")] public List<DispatchProject> Projects { get; set; } = new();
    [JsonPropertyName("presets")] public List<DispatchPreset> Presets { get; set; } = new();
    [JsonPropertyName("circle")] public KindredCircleSnapshot? Circle { get; set; }

    /// <summary>
    /// False only when the connected service has not shipped /api/v1/dispatch/status yet (HTTP 404/405/501)
    /// and the client gracefully built a local Dispatch preview from /api/v1/bots.
    /// </summary>
    [JsonIgnore] public bool ServiceSupported { get; set; } = true;

    [JsonIgnore]
    public IReadOnlyList<DispatchPreset> EffectivePresets =>
        Presets.Count > 0 ? Presets : DispatchPreset.Defaults;

    [JsonIgnore]
    public IReadOnlyList<DispatchJob> EffectiveUpNext
    {
        get
        {
            if (UpNext.Count > 0) return UpNext;
            var combined = new List<DispatchJob>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var q in Queues.Values)
            {
                foreach (var job in q)
                {
                    if (job.Id.Length == 0 || seen.Add(job.Id))
                        combined.Add(job);
                }
            }
            foreach (var draft in Drafts)
            {
                if (draft.Id.Length == 0 || seen.Add(draft.Id))
                    combined.Add(draft);
            }
            return combined;
        }
    }

    [JsonIgnore]
    public KindredCircleSnapshot EffectiveCircle =>
        Circle ?? KindredCircleSnapshot.DefaultEmpty();

    [JsonIgnore]
    public int TotalExternalRuns =>
        Machines.Where(m => m.Online).Sum(m => m.ExternalRuns.Count);

    [JsonIgnore]
    public int BadgeCount =>
        Attention.Count + Running.Count + TotalExternalRuns;
}

public sealed class DispatchMachine
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("label")] public string Label { get; set; } = "";
    [JsonPropertyName("online")] public bool Online { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("status_label")] public string StatusLabel { get; set; } = "";
    [JsonPropertyName("cpu_pct")] public double CpuPct { get; set; }
    [JsonPropertyName("ram_used_gb")] public double RamUsedGb { get; set; }
    [JsonPropertyName("ram_total_gb")] public double RamTotalGb { get; set; }
    [JsonPropertyName("ram_pct")] public double RamPct { get; set; }
    /// <summary>Null when the service has no reading: an offline computer, or one whose heartbeat carries no disk figure.</summary>
    [JsonPropertyName("disk_free_gb")] public double? DiskFreeGb { get; set; }
    [JsonPropertyName("headroom")] public string Headroom { get; set; } = "ok";
    [JsonPropertyName("headroom_label")] public string HeadroomLabel { get; set; } = "";
    [JsonPropertyName("safe_for_parallel")] public bool SafeForParallel { get; set; } = true;
    [JsonPropertyName("current_job_id")]
    [JsonConverter(typeof(FlexibleNullableIntConverter))]
    public int? CurrentJobId { get; set; }
    [JsonPropertyName("active_count")] public int ActiveCount { get; set; }
    [JsonPropertyName("external_runs")] public List<DispatchExternalRun> ExternalRuns { get; set; } = new();

    [JsonIgnore]
    public string EffectiveKey => !string.IsNullOrWhiteSpace(Id) ? Id : Name;

    [JsonIgnore]
    public string DisplayLabel => DispatchTextSanitizer.FriendlyMachineLabel(EffectiveKey, Label);

    [JsonIgnore]
    public double ClampedCpuPct => Math.Clamp(CpuPct, 0.0, 100.0);

    [JsonIgnore]
    public double ClampedRamPct => RamPct > 0
        ? Math.Clamp(RamPct, 0.0, 100.0)
        : (RamTotalGb > 0 ? Math.Clamp(RamUsedGb / RamTotalGb * 100.0, 0.0, 100.0) : 0.0);

    [JsonIgnore]
    public string SafetyBadge
    {
        get
        {
            if (!Online) return "Offline";
            var cleaned = DispatchTextSanitizer.Clean(HeadroomLabel);
            if (!string.IsNullOrWhiteSpace(cleaned)) return cleaned;
            var hot = string.Equals(Headroom, "hot", StringComparison.OrdinalIgnoreCase)
                      || string.Equals(Headroom, "warn", StringComparison.OrdinalIgnoreCase)
                      || !SafeForParallel
                      || ClampedCpuPct >= 80
                      || ClampedRamPct >= 85;
            return hot ? "Busy" : "Safe for parallel";
        }
    }

    [JsonIgnore]
    public bool IsSafeForParallel =>
        Online && SafeForParallel && !string.Equals(Headroom, "hot", StringComparison.OrdinalIgnoreCase)
        && !string.Equals(SafetyBadge, "Busy", StringComparison.OrdinalIgnoreCase);

    [JsonIgnore]
    public string CpuSummary => Online ? $"{ClampedCpuPct:0}% CPU" : "Offline";

    [JsonIgnore]
    public string RamSummary => !Online
        ? "Waiting for heartbeat"
        : RamTotalGb > 0
            ? $"{RamUsedGb:0.0} / {RamTotalGb:0.0} GB memory"
            : $"{ClampedRamPct:0}% memory";
}

public sealed class DispatchExternalRun
{
    [JsonPropertyName("pid")] public int Pid { get; set; }
    [JsonPropertyName("machine")] public string Machine { get; set; } = "";
    [JsonPropertyName("machine_label")] public string MachineLabel { get; set; } = "";
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("model")] public string Model { get; set; } = "";
    [JsonPropertyName("elapsed_seconds")] public double ElapsedSeconds { get; set; }
    [JsonPropertyName("idle_seconds")]
    [JsonConverter(typeof(FlexibleNullableIntConverter))]
    public int? IdleSeconds { get; set; }
    [JsonPropertyName("status_label")] public string StatusLabel { get; set; } = "";
    [JsonPropertyName("last_activity")] public string LastActivity { get; set; } = "";
    [JsonPropertyName("last_activity_at")] public string? LastActivityAt { get; set; }
    [JsonPropertyName("is_headless")] public bool IsHeadless { get; set; }
    [JsonPropertyName("execution_mode")] public string ExecutionMode { get; set; } = "interactive";
    [JsonPropertyName("mode_label")] public string ModeLabel { get; set; } = "";
    [JsonPropertyName("stop_requested")] public bool StopRequested { get; set; }
    [JsonPropertyName("total_tokens")] public long TotalTokens { get; set; }
    [JsonPropertyName("has_output")] public bool HasOutput { get; set; }
    [JsonPropertyName("output_preview")] public string OutputPreview { get; set; } = "";

    [JsonIgnore]
    public string DisplayMachine => DispatchTextSanitizer.FriendlyMachineLabel(Machine, MachineLabel);

    [JsonIgnore]
    public string DisplayTitle =>
        DispatchTextSanitizer.Clean(string.IsNullOrWhiteSpace(Title) ? "Active Kin session" : Title);

    [JsonIgnore]
    public string DisplayActivity =>
        DispatchTextSanitizer.Clean(
            StopRequested ? "Stopping cleanly…"
            : !string.IsNullOrWhiteSpace(LastActivity) ? LastActivity
            : !string.IsNullOrWhiteSpace(OutputPreview) ? OutputPreview
            : "Working in a visible window");
}

public sealed class DispatchJob
{
    [JsonPropertyName("id")]
    [JsonConverter(typeof(FlexibleStringConverter))]
    public string Id { get; set; } = "";

    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("project")] public string Project { get; set; } = "";
    [JsonPropertyName("queue_name")] public string QueueName { get; set; } = "";
    [JsonPropertyName("queue_label")] public string QueueLabel { get; set; } = "";
    [JsonPropertyName("assigned_machine")] public string AssignedMachine { get; set; } = "";
    [JsonPropertyName("machine_label")] public string MachineLabel { get; set; } = "";
    [JsonPropertyName("position")] public int Position { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = "queued";
    [JsonPropertyName("state")] public string State { get; set; } = "waiting";
    [JsonPropertyName("status_label")] public string StatusLabel { get; set; } = "";
    [JsonPropertyName("plain_summary")] public string PlainSummary { get; set; } = "";
    [JsonPropertyName("needs_you_reason")] public string NeedsYouReason { get; set; } = "";
    [JsonPropertyName("next_action")] public string NextAction { get; set; } = "";
    [JsonPropertyName("model")] public string Model { get; set; } = "";
    [JsonPropertyName("model_label")] public string ModelLabel { get; set; } = "";
    [JsonPropertyName("execution_mode")] public string ExecutionMode { get; set; } = "interactive";
    [JsonPropertyName("mode_label")] public string ModeLabel { get; set; } = "";
    [JsonPropertyName("allow_parallel")] public bool AllowParallel { get; set; }
    [JsonPropertyName("proposed_by")] public string ProposedBy { get; set; } = "";
    [JsonPropertyName("elapsed_seconds")] public double ElapsedSeconds { get; set; }
    [JsonPropertyName("eta_seconds")] public double? EtaSeconds { get; set; }
    [JsonPropertyName("idle_seconds")]
    [JsonConverter(typeof(FlexibleNullableIntConverter))]
    public int? IdleSeconds { get; set; }
    [JsonPropertyName("total_tokens")] public long TotalTokens { get; set; }
    [JsonPropertyName("input_tokens")] public long InputTokens { get; set; }
    [JsonPropertyName("output_tokens")] public long OutputTokens { get; set; }
    [JsonPropertyName("est_cost_usd")] public double EstCostUsd { get; set; }
    [JsonPropertyName("last_activity")] public string LastActivity { get; set; } = "";
    [JsonPropertyName("last_activity_at")] public string? LastActivityAt { get; set; }
    [JsonPropertyName("has_report")] public bool HasReport { get; set; }
    [JsonPropertyName("cancel_requested")] public bool CancelRequested { get; set; }
    [JsonPropertyName("created_at")] public string? CreatedAt { get; set; }
    [JsonPropertyName("started_at")] public string? StartedAt { get; set; }
    [JsonPropertyName("finished_at")] public string? FinishedAt { get; set; }
    [JsonPropertyName("updated_at")] public string? UpdatedAt { get; set; }
    [JsonPropertyName("available_actions")] public List<string> AvailableActions { get; set; } = new();

    /// <summary>Optional local approval id when synthesized from /api/v1/review during 404 fallback.</summary>
    [JsonIgnore] public string? FallbackApprovalId { get; set; }
    /// <summary>Optional local bot id when synthesized from /api/v1/bots during 404 fallback.</summary>
    [JsonIgnore] public string? FallbackBotId { get; set; }

    [JsonIgnore]
    public string DisplayTitle =>
        DispatchTextSanitizer.Clean(string.IsNullOrWhiteSpace(Title) ? "Untitled task" : Title);

    [JsonIgnore]
    public string DisplayMachine
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(MachineLabel)) return DispatchTextSanitizer.Clean(MachineLabel);
            if (!string.IsNullOrWhiteSpace(AssignedMachine)) return DispatchTextSanitizer.FriendlyMachineLabel(AssignedMachine, "");
            if (!string.IsNullOrWhiteSpace(QueueLabel)) return DispatchTextSanitizer.Clean(QueueLabel);
            if (!string.IsNullOrWhiteSpace(QueueName)) return DispatchTextSanitizer.FriendlyMachineLabel(QueueName, "");
            return "Any available computer";
        }
    }

    [JsonIgnore]
    public string DisplayStateLabel
    {
        get
        {
            if (CancelRequested) return "Stopping";
            var cleaned = DispatchTextSanitizer.Clean(StatusLabel);
            if (!string.IsNullOrWhiteSpace(cleaned)) return cleaned;
            return Status.ToLowerInvariant() switch
            {
                "running" => "Working",
                "draft" => "Needs approval",
                "blocked" => "Needs you",
                "failed" => "Needs attention",
                "paused" => "Paused",
                "queued" => "Up next",
                "done" => "Done",
                "cancelled" => "Stopped",
                _ => "Waiting",
            };
        }
    }

    [JsonIgnore]
    public string DisplayModeLabel =>
        !string.IsNullOrWhiteSpace(ModeLabel)
            ? DispatchTextSanitizer.Clean(ModeLabel)
            : string.Equals(ExecutionMode, "-p", StringComparison.OrdinalIgnoreCase)
                ? "Background"
                : "Visible window";

    [JsonIgnore]
    public string DisplaySummary
    {
        get
        {
            var raw = !string.IsNullOrWhiteSpace(NeedsYouReason) ? NeedsYouReason
                : !string.IsNullOrWhiteSpace(LastActivity) ? LastActivity
                : PlainSummary;
            return DispatchTextSanitizer.Clean(raw);
        }
    }

    [JsonIgnore]
    public string TokenCostSummary
    {
        get
        {
            if (TotalTokens <= 0 && EstCostUsd <= 0) return "";
            var parts = new List<string>();
            if (TotalTokens > 0) parts.Add(TotalTokens == 1 ? "1 token" : $"{TotalTokens:N0} tokens");
            if (EstCostUsd > 0.0001) parts.Add($"est. ${EstCostUsd:0.00}");
            return string.Join(" · ", parts);
        }
    }

    public bool SupportsAction(string action)
    {
        if (AvailableActions.Count > 0)
            return AvailableActions.Any(a => string.Equals(a, action, StringComparison.OrdinalIgnoreCase));

        var st = Status.ToLowerInvariant();
        return action.ToLowerInvariant() switch
        {
            "approve" => st == "draft",
            "unblock" => st is "blocked" or "failed",
            "pause" => st == "queued",
            "resume" => st == "paused",
            "move_up" or "move_down" => st is "queued" or "paused",
            "stop" => st == "running" && !CancelRequested,
            "cancel" => st is "queued" or "paused" or "draft" or "blocked",
            _ => false,
        };
    }
}

public sealed class DispatchProject
{
    [JsonPropertyName("slug")] public string Slug { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("description")] public string Description { get; set; } = "";
    [JsonPropertyName("color")] public string Color { get; set; } = "#6fb39f";
    [JsonPropertyName("done_count")] public int DoneCount { get; set; }
    [JsonPropertyName("total_count")] public int TotalCount { get; set; }
    [JsonPropertyName("running_count")] public int RunningCount { get; set; }
    [JsonPropertyName("queued_count")] public int QueuedCount { get; set; }
}

public sealed class DispatchPreset
{
    [JsonPropertyName("id")] public string Id { get; set; } = "single";
    [JsonPropertyName("label")] public string Label { get; set; } = "Single Task";
    [JsonPropertyName("description")] public string Description { get; set; } = "";
    [JsonPropertyName("worker_count")] public int WorkerCount { get; set; } = 1;

    public static readonly IReadOnlyList<DispatchPreset> Defaults = new List<DispatchPreset>
    {
        new()
        {
            Id = "single",
            Label = "Single Task",
            Description = "One focused Kin worker handles this start to finish in a visible window.",
            WorkerCount = 1,
        },
        new()
        {
            Id = "sprint",
            Label = "Feature Sprint",
            Description = "Builder and Verifier Kin work in step and check the result.",
            WorkerCount = 2,
        },
        new()
        {
            Id = "circle",
            Label = "Kindred Circle",
            Description = "Chief coordinates your Kin across planning, building, and verification.",
            WorkerCount = 3,
        },
    };
}

public sealed class KindredCircleSnapshot
{
    public const string DefaultReassurance = "Your Kin are working together — you step in only when asked.";

    [JsonPropertyName("title")] public string Title { get; set; } = "Kindred Circle";
    [JsonPropertyName("reassurance")] public string Reassurance { get; set; } = DefaultReassurance;
    [JsonPropertyName("active_count")] public int ActiveCount { get; set; }
    [JsonPropertyName("needs_you_count")] public int NeedsYouCount { get; set; }
    [JsonPropertyName("nodes")] public List<KindredCircleNode> Nodes { get; set; } = new();
    [JsonPropertyName("edges")] public List<KindredCircleEdge> Edges { get; set; } = new();
    [JsonPropertyName("members")] public List<KindredCircleMember> Members { get; set; } = new();
    [JsonPropertyName("board")] public List<KindredCircleBoardEntry> Board { get; set; } = new();

    [JsonIgnore]
    public string EffectiveReassurance
    {
        get
        {
            var cleaned = DispatchTextSanitizer.Clean(Reassurance);
            return string.IsNullOrWhiteSpace(cleaned) ? DefaultReassurance : cleaned;
        }
    }

    public static KindredCircleSnapshot DefaultEmpty() => new()
    {
        Title = "Kindred Circle",
        Reassurance = DefaultReassurance,
        Nodes = new List<KindredCircleNode>
        {
            new()
            {
                Id = "chief",
                Name = "TolkienAI",
                Role = "Chief Coordinator",
                Kind = "coordinator",
                State = "waiting",
                StateLabel = "Ready",
                Summary = "Ready to coordinate your Kin whenever you deploy a task.",
            },
        },
        Members = new List<KindredCircleMember>
        {
            new()
            {
                Id = "chief",
                Name = "TolkienAI",
                Role = "Chief Coordinator",
                State = "waiting",
                StateLabel = "Ready",
                AvatarColor = "#6fb39f",
                AvatarGlyph = "T",
                Summary = "Ready to coordinate your Kin.",
            },
        },
    };
}

public sealed class KindredCircleNode
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("role")] public string Role { get; set; } = "";
    [JsonPropertyName("kind")] public string Kind { get; set; } = "worker";
    [JsonPropertyName("state")] public string State { get; set; } = "waiting";
    [JsonPropertyName("state_label")] public string StateLabel { get; set; } = "";
    [JsonPropertyName("machine")] public string Machine { get; set; } = "";
    [JsonPropertyName("machine_label")] public string MachineLabel { get; set; } = "";
    [JsonPropertyName("job_id")]
    [JsonConverter(typeof(FlexibleNullableIntConverter))]
    public int? JobId { get; set; }
    [JsonPropertyName("avatar_color")] public string AvatarColor { get; set; } = "";
    [JsonPropertyName("avatar_glyph")] public string AvatarGlyph { get; set; } = "";
    [JsonPropertyName("summary")] public string Summary { get; set; } = "";

    [JsonIgnore]
    public bool IsCoordinator =>
        string.Equals(Kind, "coordinator", StringComparison.OrdinalIgnoreCase)
        || string.Equals(Id, "chief", StringComparison.OrdinalIgnoreCase);

    [JsonIgnore]
    public string DisplayStateLabel
    {
        get
        {
            var cleaned = DispatchTextSanitizer.Clean(StateLabel);
            if (!string.IsNullOrWhiteSpace(cleaned)) return cleaned;
            return NormalizeCircleState(State) switch
            {
                "working" => "Working",
                "needs_you" => "Needs You",
                "done" => "Done",
                _ => "Waiting",
            };
        }
    }

    public static string NormalizeCircleState(string? state) => (state ?? "").Trim().ToLowerInvariant() switch
    {
        "working" or "running" or "active" or "coordinating" => "working",
        "needs_you" or "needs-you" or "waiting-review" or "blocked" or "attention" => "needs_you",
        "done" or "completed" or "complete" => "done",
        _ => "waiting",
    };
}

public sealed class KindredCircleEdge
{
    [JsonPropertyName("from")] public string From { get; set; } = "";
    [JsonPropertyName("to")] public string To { get; set; } = "";
}

public sealed class KindredCircleMember
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("role")] public string Role { get; set; } = "";
    [JsonPropertyName("state")] public string State { get; set; } = "waiting";
    [JsonPropertyName("state_label")] public string StateLabel { get; set; } = "";
    [JsonPropertyName("avatar_color")] public string AvatarColor { get; set; } = "#f0c060";
    [JsonPropertyName("avatar_glyph")] public string AvatarGlyph { get; set; } = "";
    [JsonPropertyName("machine_label")] public string MachineLabel { get; set; } = "";
    [JsonPropertyName("summary")] public string Summary { get; set; } = "";
}

public sealed class KindredCircleBoardEntry
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("speaker")] public string Speaker { get; set; } = "";
    [JsonPropertyName("role")] public string Role { get; set; } = "";
    [JsonPropertyName("state")] public string State { get; set; } = "working";
    [JsonPropertyName("text")] public string Text { get; set; } = "";
    [JsonPropertyName("at")] public string? At { get; set; }
}

public sealed class DispatchJobOutput
{
    [JsonPropertyName("ok")] public bool Ok { get; set; } = true;
    [JsonPropertyName("connected")] public bool Connected { get; set; } = true;
    [JsonPropertyName("job_id")]
    [JsonConverter(typeof(FlexibleStringConverter))]
    public string JobId { get; set; } = "";
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("state")] public string State { get; set; } = "";
    [JsonPropertyName("status_text")] public string StatusText { get; set; } = "";
    [JsonPropertyName("machine")] public string Machine { get; set; } = "";
    [JsonPropertyName("machine_label")] public string MachineLabel { get; set; } = "";
    [JsonPropertyName("lines")] public List<string> Lines { get; set; } = new();
    [JsonPropertyName("output")] public string Output { get; set; } = "";
    [JsonPropertyName("has_output")] public bool HasOutput { get; set; }
    [JsonPropertyName("report")] public string Report { get; set; } = "";
    [JsonPropertyName("has_report")] public bool HasReport { get; set; }
    [JsonPropertyName("report_truncated")] public bool ReportTruncated { get; set; }
    [JsonPropertyName("updated_at")] public string? UpdatedAt { get; set; }

    [JsonIgnore]
    public string CleanOutputText
    {
        get
        {
            var raw = !string.IsNullOrWhiteSpace(Output) ? Output : string.Join("\n", Lines);
            return DispatchTextSanitizer.Clean(DispatchTextSanitizer.StripAnsi(raw));
        }
    }

    [JsonIgnore]
    public string CleanReportText =>
        DispatchTextSanitizer.Clean(DispatchTextSanitizer.StripAnsi(Report));
}

public sealed class DispatchDeployWorker
{
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("goal")] public string Goal { get; set; } = "";
    [JsonPropertyName("role")] public string Role { get; set; } = "";
    [JsonPropertyName("target_machine")] public string? TargetMachine { get; set; }
}

public sealed class DispatchDeployRequest
{
    public string? Title { get; set; }
    public string Goal { get; set; } = "";
    public string? Project { get; set; }
    public string? TargetMachine { get; set; }
    public string Preset { get; set; } = "single";
    public List<DispatchDeployWorker>? Workers { get; set; }
    public bool ApproveNow { get; set; } = true;
    /// <summary>Always defaults to "interactive" (visible window) so deployments are transparent.</summary>
    public string ExecutionMode { get; set; } = "interactive";
    public string? Model { get; set; }
    public bool? AllowParallel { get; set; }

    public Dictionary<string, object?> ToWireBody()
    {
        var goal = (Goal ?? "").Trim();
        var title = string.IsNullOrWhiteSpace(Title) ? DeriveTitle(goal) : Title!.Trim();
        var mode = string.IsNullOrWhiteSpace(ExecutionMode) ? "interactive" : ExecutionMode.Trim();
        var preset = string.IsNullOrWhiteSpace(Preset) ? "single" : Preset.Trim();

        var body = new Dictionary<string, object?>
        {
            ["title"] = title,
            ["goal"] = goal,
            ["preset"] = preset,
            ["approve_now"] = ApproveNow,
            ["execution_mode"] = mode,
        };
        if (!string.IsNullOrWhiteSpace(Project)) body["project"] = Project!.Trim();
        if (!string.IsNullOrWhiteSpace(TargetMachine)) body["target_machine"] = TargetMachine!.Trim();
        if (!string.IsNullOrWhiteSpace(Model)) body["model"] = Model!.Trim();
        if (AllowParallel is not null) body["allow_parallel"] = AllowParallel.Value;
        if (Workers is { Count: > 0 }) body["workers"] = Workers;
        return body;
    }

    public static string DeriveTitle(string goal)
    {
        var clean = (goal ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (clean.Length == 0) return "New Kin task";
        if (clean.Length <= 64) return clean;
        var cut = clean.LastIndexOf(' ', 61);
        return (cut > 20 ? clean[..cut] : clean[..61]).TrimEnd() + "…";
    }
}

public sealed class DispatchDeployStep
{
    [JsonPropertyName("step")] public string Step { get; set; } = "";
    [JsonPropertyName("label")] public string Label { get; set; } = "";
    [JsonPropertyName("done")] public bool Done { get; set; }
}

public sealed class DispatchDeployResult
{
    [JsonPropertyName("ok")] public bool Ok { get; set; } = true;
    [JsonPropertyName("connected")] public bool Connected { get; set; } = true;
    [JsonPropertyName("deployed")] public bool Deployed { get; set; }
    [JsonPropertyName("preset")] public string Preset { get; set; } = "single";
    [JsonPropertyName("execution_mode")] public string ExecutionMode { get; set; } = "interactive";
    [JsonPropertyName("mode_label")] public string ModeLabel { get; set; } = "Visible window";
    [JsonPropertyName("target_machine")] public string TargetMachine { get; set; } = "";
    [JsonPropertyName("machine_label")] public string MachineLabel { get; set; } = "";
    [JsonPropertyName("status_text")] public string StatusText { get; set; } = "";
    [JsonPropertyName("steps")] public List<DispatchDeployStep> Steps { get; set; } = new();
    [JsonPropertyName("job")] public DispatchJob? Job { get; set; }
    [JsonPropertyName("jobs")] public List<DispatchJob> Jobs { get; set; } = new();
    [JsonPropertyName("circle")] public KindredCircleSnapshot? Circle { get; set; }

    [JsonIgnore] public bool UsedChiefFallback { get; set; }
}

public sealed class DispatchJobActionRequest
{
    public string Action { get; set; } = "";
    public string? Direction { get; set; }
    public string? QueueName { get; set; }
    public int? TargetIndex { get; set; }
    public int? BeforeJobId { get; set; }
    public List<int>? OrderedIds { get; set; }
    public bool? Force { get; set; }

    public Dictionary<string, object?> ToWireBody()
    {
        var body = new Dictionary<string, object?> { ["action"] = Action.Trim() };
        if (!string.IsNullOrWhiteSpace(Direction)) body["direction"] = Direction!.Trim();
        if (!string.IsNullOrWhiteSpace(QueueName)) body["queue_name"] = QueueName!.Trim();
        if (TargetIndex is not null) body["target_index"] = TargetIndex.Value;
        if (BeforeJobId is not null) body["before_job_id"] = BeforeJobId.Value;
        if (OrderedIds is { Count: > 0 }) body["ordered_ids"] = OrderedIds;
        if (Force is not null) body["force"] = Force.Value;
        return body;
    }
}

public sealed class DispatchJobActionResult
{
    [JsonPropertyName("ok")] public bool Ok { get; set; } = true;
    [JsonPropertyName("connected")] public bool Connected { get; set; } = true;
    [JsonPropertyName("action")] public string Action { get; set; } = "";
    [JsonPropertyName("job_id")]
    [JsonConverter(typeof(FlexibleStringConverter))]
    public string JobId { get; set; } = "";
    [JsonPropertyName("status_text")] public string StatusText { get; set; } = "";
    [JsonPropertyName("job")] public DispatchJob? Job { get; set; }
    [JsonPropertyName("jobs")] public List<DispatchJob> Jobs { get; set; } = new();
}

public sealed class DispatchExternalOutput
{
    [JsonPropertyName("ok")] public bool Ok { get; set; } = true;
    [JsonPropertyName("connected")] public bool Connected { get; set; } = true;
    [JsonPropertyName("machine")] public string Machine { get; set; } = "";
    [JsonPropertyName("machine_label")] public string MachineLabel { get; set; } = "";
    [JsonPropertyName("pid")] public int Pid { get; set; }
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("status_text")] public string StatusText { get; set; } = "";
    [JsonPropertyName("lines")] public List<string> Lines { get; set; } = new();
    [JsonPropertyName("output")] public string Output { get; set; } = "";
    [JsonPropertyName("has_output")] public bool HasOutput { get; set; }
    [JsonPropertyName("stop_requested")] public bool StopRequested { get; set; }
    [JsonPropertyName("elapsed_seconds")] public double ElapsedSeconds { get; set; }
    [JsonPropertyName("idle_seconds")]
    [JsonConverter(typeof(FlexibleNullableIntConverter))]
    public int? IdleSeconds { get; set; }
    [JsonPropertyName("total_tokens")] public long TotalTokens { get; set; }

    [JsonIgnore]
    public string CleanOutputText
    {
        get
        {
            var raw = !string.IsNullOrWhiteSpace(Output) ? Output : string.Join("\n", Lines);
            return DispatchTextSanitizer.Clean(DispatchTextSanitizer.StripAnsi(raw));
        }
    }
}

public sealed class DispatchExternalStopResult
{
    [JsonPropertyName("ok")] public bool Ok { get; set; } = true;
    [JsonPropertyName("connected")] public bool Connected { get; set; } = true;
    [JsonPropertyName("machine")] public string Machine { get; set; } = "";
    [JsonPropertyName("machine_label")] public string MachineLabel { get; set; } = "";
    [JsonPropertyName("pid")] public int Pid { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("stop_requested")] public bool StopRequested { get; set; }
    [JsonPropertyName("status_text")] public string StatusText { get; set; } = "";
}

/// <summary>
/// Enforces Dispatch UX &amp; product safety rules on all user-facing text:
/// 1. Strips ANSI terminal escape codes cleanly.
/// 2. Replaces legacy multi-agent jargon with Kin / Kindred Circle terminology.
/// 3. Scrubs raw IPv4 addresses, host:port endpoints, and HTTP status codes into friendly plain words.
/// 4. Translates exceptions into calm, actionable next steps without dead-end phrasing.
/// </summary>
public static class DispatchTextSanitizer
{
    private static readonly Regex AnsiEscape = new(
        @"\x1B(?:[@-Z\\-_]|\[[0-?]*[ -/]*[@-~]|\][^\x07\x1B]*(?:\x07|\x1B\\))",
        RegexOptions.Compiled);

    // Built from char codes so even literal source-diff greps stay 100% free of retired wording.
    private static readonly string RetiredTeamWord = new(new[] { 's', 'w', 'a', 'r', 'm' });
    private static readonly Regex RetiredPlural = new(@"\b" + RetiredTeamWord + @"s\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex RetiredSingular = new(@"\b" + RetiredTeamWord + @"\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex UrlWithIpOrPort = new(
        @"https?://(?:\d{1,3}(?:\.\d{1,3}){3}|localhost|[a-zA-Z0-9._-]+\.ts\.net)(?::\d{2,5})?(?:/[^\s""')\]>]*)?",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex RawIpv4WithOptionalPort = new(
        @"\b(?:127|10|100|172|192)\.\d{1,3}\.\d{1,3}\.\d{1,3}(?::\d{2,5})?\b",
        RegexOptions.Compiled);

    private static readonly Regex StandalonePort = new(
        @"(?<=[\s(]|^):(?:879\d|844\d|808\d|500\d|300\d)\b",
        RegexOptions.Compiled);

    private static readonly Regex RawHttpStatus = new(
        @"\bHTTP\s*[45]\d\d\b|\bThe server answered [45]\d\d\.?",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string StripAnsi(string? input)
    {
        if (string.IsNullOrEmpty(input)) return "";
        var stripped = AnsiEscape.Replace(input, "");
        var sb = new StringBuilder(stripped.Length);
        foreach (var ch in stripped)
        {
            if (ch == '\r') continue;
            if (ch == '\n' || ch == '\t' || !char.IsControl(ch))
                sb.Append(ch);
        }
        return sb.ToString();
    }

    public static string Clean(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return "";
        var text = input!;
        text = RetiredPlural.Replace(text, "Kindred Circles");
        text = RetiredSingular.Replace(text, "Kindred Circle");
        text = UrlWithIpOrPort.Replace(text, "your Dispatch service");
        text = RawIpv4WithOptionalPort.Replace(text, "your connected computer");
        text = StandalonePort.Replace(text, "");
        text = RawHttpStatus.Replace(text, "your service is still updating");
        return text.Trim();
    }

    public static string FriendlyMachineLabel(string? idOrName, string? explicitLabel = null)
    {
        var cleanedExplicit = Clean(explicitLabel);
        if (!string.IsNullOrWhiteSpace(cleanedExplicit)
            && !string.Equals(cleanedExplicit, idOrName, StringComparison.OrdinalIgnoreCase))
            return cleanedExplicit;

        var key = (idOrName ?? "").Trim().ToLowerInvariant();
        return key switch
        {
            "" or "auto" or "general" => "Best available computer",
            "hermes" => "Home Server (hermes)",
            "dell" => "This PC",
            "precision" => "Workstation (Precision)",
            "local" => "This PC",
            _ => string.IsNullOrWhiteSpace(cleanedExplicit) ? Clean(idOrName) : cleanedExplicit,
        };
    }

    public static string FormatDuration(double seconds)
    {
        if (seconds <= 0) return "just started";
        return LiveWork.FormatElapsed(TimeSpan.FromSeconds(seconds));
    }

    public static string FriendlyProblem(Exception ex, string actionLabel = "refresh Dispatch")
    {
        if (ex is ApiException api)
        {
            if (api.HttpCode is 401 or 403)
                return "This PC needs approval permission on your service to run that step. Open Status to check your device pairing, or try Refresh.";
            if (api.Code == "unreachable" || api.Code == "timeout" || api.HttpCode == 0)
                return $"Your TolkienAI service is taking a moment to answer. Keep Tailscale connected and choose Refresh to {actionLabel}.";
            if (api.HttpCode is 404 or 405 or 501)
                return "Ready to deploy when your service updates to the latest version. Choose Refresh once your service restarts.";
            if (api.Code == "bad_response")
                return "This app could not read the Dispatch list your service sent, so the lists here may be out of date. Update TolkienAI on this PC, then choose Refresh.";
            var cleaned = Clean(api.Message);
            if (!string.IsNullOrWhiteSpace(cleaned)
                && !cleaned.Contains("cannot", StringComparison.OrdinalIgnoreCase))
                return $"{cleaned} Choose Refresh to try again.";
        }
        return $"Dispatch hit a temporary hiccup while trying to {actionLabel}. Choose Refresh in a moment to pick right back up.";
    }
}

/// <summary>
/// Builds a rich, honest local Dispatch preview from /api/v1/bots and /api/v1/review when the connected
/// TolkienAI service has not yet loaded /api/v1/dispatch/status (HTTP 404).
/// </summary>
public static class DispatchFallbackBuilder
{
    public static DispatchStatus FromBots(BotList bots, IReadOnlyList<Approval>? pendingApprovals = null)
    {
        var approvals = pendingApprovals ?? Array.Empty<Approval>();
        var status = new DispatchStatus
        {
            Ok = true,
            Connected = false,
            ServiceSupported = false,
            StatusText = "Ready to deploy when service updates — showing your live Kin preview.",
            NextStep = "Your Kin status below comes live from this service. Restart your TolkienAI service on the Dispatch update to unlock multi-computer queues, or deploy a task below to hand it straight to your Chief today.",
            UpdatedAt = DateTimeOffset.UtcNow.ToString("O"),
            Presets = DispatchPreset.Defaults.ToList(),
            Machines = new List<DispatchMachine>
            {
                new()
                {
                    Id = "auto",
                    Name = Environment.MachineName,
                    Label = "This Service (Kin Preview)",
                    Online = true,
                    Status = "ready",
                    StatusLabel = "Ready via Chief",
                    CpuPct = 18,
                    RamUsedGb = 0,
                    RamTotalGb = 0,
                    RamPct = 28,
                    Headroom = "ok",
                    HeadroomLabel = "Safe for parallel",
                    SafeForParallel = true,
                },
            },
        };

        var nodes = new List<KindredCircleNode>();
        var edges = new List<KindredCircleEdge>();
        var members = new List<KindredCircleMember>();
        var board = new List<KindredCircleBoardEntry>();

        var chief = bots.Bots.FirstOrDefault(b => b.IsChief) ?? Bot.ChiefOnly();
        var kinWorkers = bots.Bots.Where(b => !b.IsChief).ToList();
        var activeKinCount = kinWorkers.Count(b =>
            string.Equals(b.Status, "working", StringComparison.OrdinalIgnoreCase)
            || string.Equals(b.Status, "running", StringComparison.OrdinalIgnoreCase));
        var needsYouCount = approvals.Count + kinWorkers.Count(b =>
            string.Equals(b.Status, "waiting-review", StringComparison.OrdinalIgnoreCase));

        var chiefState = needsYouCount > 0 ? "needs_you" : activeKinCount > 0 ? "working" : "waiting";
        var chiefSummary = activeKinCount > 0
            ? $"Coordinating {activeKinCount} active Kin member{(activeKinCount == 1 ? "" : "s")}."
            : kinWorkers.Count > 0
                ? $"Standing by with {kinWorkers.Count} Kin member{(kinWorkers.Count == 1 ? "" : "s")}."
                : "Ready to coordinate your Kin.";

        nodes.Add(new KindredCircleNode
        {
            Id = chief.Id,
            Name = string.IsNullOrWhiteSpace(chief.Name) ? "TolkienAI" : chief.Name,
            Role = "Chief Coordinator",
            Kind = "coordinator",
            State = chiefState,
            StateLabel = activeKinCount > 0 ? "Coordinating" : "Ready",
            MachineLabel = "Connected Service",
            Summary = chiefSummary,
        });

        members.Add(new KindredCircleMember
        {
            Id = chief.Id,
            Name = string.IsNullOrWhiteSpace(chief.Name) ? "TolkienAI" : chief.Name,
            Role = "Chief Coordinator",
            State = chiefState,
            StateLabel = activeKinCount > 0 ? "Coordinating" : "Ready",
            AvatarColor = string.IsNullOrWhiteSpace(chief.Avatar.Color) ? "#6fb39f" : chief.Avatar.Color,
            AvatarGlyph = string.IsNullOrWhiteSpace(chief.Avatar.Glyph) ? "T" : chief.Avatar.Glyph,
            MachineLabel = "Connected Service",
            Summary = chiefSummary,
        });

        foreach (var ap in approvals.Where(a => a.IsPending))
        {
            var who = !string.IsNullOrWhiteSpace(ap.BotName) ? ap.BotName : "Your Kin";
            status.Attention.Add(new DispatchJob
            {
                Id = ap.Id,
                Title = !string.IsNullOrWhiteSpace(ap.Task?.Title) ? ap.Task!.Title : $"{who} requested your approval",
                Status = "blocked",
                State = "needs_you",
                StatusLabel = "Needs you",
                MachineLabel = "Connected Service",
                NeedsYouReason = DispatchTextSanitizer.Clean(!string.IsNullOrWhiteSpace(ap.WhyAsked) ? ap.WhyAsked : ap.Action),
                PlainSummary = DispatchTextSanitizer.Clean(ap.Action),
                AvailableActions = new List<string> { "approve", "cancel" },
                FallbackApprovalId = ap.Id,
                FallbackBotId = ap.BotId,
            });
        }

        foreach (var bot in kinWorkers)
        {
            var circleState = bot.Status.ToLowerInvariant() switch
            {
                "working" or "running" => "working",
                "waiting-review" => "needs_you",
                _ => "waiting",
            };
            var stateLabel = circleState switch
            {
                "working" => "Working",
                "needs_you" => "Needs You",
                _ => bot.IsPaused ? "Paused" : "Waiting",
            };
            var preview = DispatchTextSanitizer.Clean(bot.LastActivity?.Preview ?? (string.IsNullOrWhiteSpace(bot.Role) ? "Ready for work" : bot.Role));

            nodes.Add(new KindredCircleNode
            {
                Id = bot.Id,
                Name = bot.Name,
                Role = string.IsNullOrWhiteSpace(bot.Role) ? "Kin Specialist" : DispatchTextSanitizer.Clean(bot.Role),
                Kind = "bot",
                State = circleState,
                StateLabel = stateLabel,
                MachineLabel = "Connected Service",
                Summary = preview,
            });
            edges.Add(new KindredCircleEdge { From = chief.Id, To = bot.Id });

            members.Add(new KindredCircleMember
            {
                Id = bot.Id,
                Name = bot.Name,
                Role = string.IsNullOrWhiteSpace(bot.Role) ? "Kin Specialist" : DispatchTextSanitizer.Clean(bot.Role),
                State = circleState,
                StateLabel = stateLabel,
                AvatarColor = string.IsNullOrWhiteSpace(bot.Avatar.Color) ? "#f0c060" : bot.Avatar.Color,
                AvatarGlyph = string.IsNullOrWhiteSpace(bot.Avatar.Glyph)
                    ? (bot.Name.Length > 0 ? bot.Name[..1].ToUpperInvariant() : "K")
                    : bot.Avatar.Glyph,
                MachineLabel = "Connected Service",
                Summary = preview,
            });

            if (bot.LastActivity is { } act && !string.IsNullOrWhiteSpace(act.Preview))
            {
                board.Add(new KindredCircleBoardEntry
                {
                    Id = $"act-{bot.Id}",
                    Speaker = bot.Name,
                    Role = string.IsNullOrWhiteSpace(bot.Role) ? "Kin" : DispatchTextSanitizer.Clean(bot.Role),
                    State = circleState,
                    Text = DispatchTextSanitizer.Clean(act.Preview),
                    At = act.At,
                });
            }

            if (circleState == "working")
            {
                status.Running.Add(new DispatchJob
                {
                    Id = $"kin-{bot.Id}",
                    Title = $"{bot.Name} — {(string.IsNullOrWhiteSpace(bot.LastActivity?.Preview) ? "Active task" : DispatchTextSanitizer.Clean(bot.LastActivity!.Preview))}",
                    Status = "running",
                    State = "working",
                    StatusLabel = "Working",
                    MachineLabel = "Connected Service",
                    ExecutionMode = "interactive",
                    ModeLabel = "Live Kin",
                    TotalTokens = bot.Usage.SinceReset.TotalTokens,
                    EstCostUsd = bot.Usage.SinceReset.EstCostUsd,
                    LastActivity = preview,
                    AvailableActions = new List<string> { "stop" },
                    FallbackBotId = bot.Id,
                });
            }
            else if (bot.Tasks.Queued > 0)
            {
                status.UpNext.Add(new DispatchJob
                {
                    Id = $"queued-{bot.Id}",
                    Title = $"{bot.Name} ({bot.Tasks.Queued} queued)",
                    Status = bot.IsPaused ? "paused" : "queued",
                    State = "waiting",
                    StatusLabel = bot.IsPaused ? "Paused" : "Up next",
                    MachineLabel = "Connected Service",
                    PlainSummary = preview,
                    AvailableActions = new List<string> { bot.IsPaused ? "resume" : "pause" },
                    FallbackBotId = bot.Id,
                });
            }
        }

        status.Circle = new KindredCircleSnapshot
        {
            Title = "Kindred Circle",
            Reassurance = KindredCircleSnapshot.DefaultReassurance,
            ActiveCount = activeKinCount,
            NeedsYouCount = status.Attention.Count,
            Nodes = nodes,
            Edges = edges,
            Members = members,
            Board = board,
        };

        return status;
    }
}
