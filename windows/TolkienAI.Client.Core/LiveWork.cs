namespace TolkienAI.Client;

/// <summary>How a bot stands right now, for the sidebar and Live work view.</summary>
public enum LiveBotState
{
    Idle,
    Queued,
    Working,
    WaitingReview,
    Stuck,
}

/// <summary>Status of one step inside a task's live output step list.</summary>
public enum StepState
{
    Done,
    Running,
    Failed,
}

/// <summary>One row of a task's collapsible live output step list.</summary>
public sealed record LiveStep(int Index, string Name, string Detail, StepState State, string At);

/// <summary>
/// Always-visible snapshot of one bot's live work, computed from the bot card + its tasks
/// (polled via GET /api/v1/bots/&lt;id&gt; — never a synthetic endpoint).
/// </summary>
public sealed record LiveBotSnapshot(
    string BotId,
    string BotName,
    bool IsChief,
    LiveBotState State,
    string StateLabel,
    string? TaskId,
    string TaskTitle,
    string TaskStatus,
    TimeSpan? Elapsed,
    string ElapsedText,
    string LastActivityText,
    string StepsHeader,
    IReadOnlyList<LiveStep> Steps,
    string? ResultOrError,
    bool IsErrorResult,
    string? ApprovalId,
    bool CanStop,
    TaskProgressSourceMode SourceMode = TaskProgressSourceMode.Polling);

/// <summary>Honest report of what a Stop or STOP ALL click actually halted on the service.</summary>
public sealed record StopOutcome(
    int StoppedBackgroundJobs,
    int DeniedApprovals,
    int CancelledTasks,
    int RunningUnstoppable,
    bool CancelEndpointMissing,
    string Summary);

/// <summary>
/// Pure rules for Workstream 6 (Live-work view, always-visible status, STUCK detection, and the
/// collapsible step list). Every function takes an explicit clock so unit tests are deterministic.
/// </summary>
public static class LiveWork
{
    /// <summary>
    /// A running task with no progress / updated_at movement for 5 minutes is flagged STUCK.
    /// Chosen so ordinary multi-minute model turns do not false-fire while genuinely hung runs stand out.
    /// </summary>
    public static readonly TimeSpan StuckThreshold = TimeSpan.FromMinutes(5);

    /// <summary>Elapsed time since started_at (falling back to created_at), clamped at zero.</summary>
    public static TimeSpan? Elapsed(string? startedAt, string? createdAt, DateTimeOffset now)
    {
        var start = Times.Parse(startedAt) ?? Times.Parse(createdAt);
        if (start is null) return null;
        var diff = now - start.Value;
        return diff < TimeSpan.Zero ? TimeSpan.Zero : diff;
    }

    /// <summary>Compact human duration: "4s", "2m 15s", "1h 04m".</summary>
    public static string FormatElapsed(TimeSpan? elapsed)
    {
        if (elapsed is null) return "";
        var totalSeconds = (int)Math.Floor(Math.Max(0, elapsed.Value.TotalSeconds));
        if (totalSeconds < 60) return $"{totalSeconds}s";
        var mins = totalSeconds / 60;
        var secs = totalSeconds % 60;
        if (mins < 60) return secs == 0 ? $"{mins}m" : $"{mins}m {secs}s";
        var hours = mins / 60;
        var remMins = mins % 60;
        return $"{hours}h {remMins:D2}m";
    }

    /// <summary>The latest timestamp showing activity on a task: last progress note, updated_at, started_at, or created_at.</summary>
    public static DateTimeOffset? LastUpdateOf(CrewTask? task)
    {
        if (task is null) return null;
        DateTimeOffset? best = null;
        void Consider(string? iso)
        {
            var t = Times.Parse(iso);
            if (t is not null && (best is null || t.Value > best.Value)) best = t;
        }
        if (task.Progress is { Count: > 0 })
            foreach (var p in task.Progress) Consider(p.At);
        Consider(task.UpdatedAt);
        Consider(task.StartedAt);
        Consider(task.CreatedAt);
        return best;
    }

    /// <summary>True when a task is in status "running" and has produced no update for at least <paramref name="threshold"/>.</summary>
    public static bool IsStuck(CrewTask? task, DateTimeOffset now, TimeSpan? threshold = null)
    {
        if (task is null || !string.Equals(task.Status, "running", StringComparison.OrdinalIgnoreCase)) return false;
        var last = LastUpdateOf(task);
        if (last is null) return false;
        return (now - last.Value) >= (threshold ?? StuckThreshold);
    }

    /// <summary>Turns a task's progress list (lifecycle notes today, or #47 rich tool events) into collapsible steps.</summary>
    public static List<LiveStep> StepsOf(CrewTask? task)
    {
        var steps = new List<LiveStep>();
        if (task?.Progress is not { Count: > 0 } progress) return steps;
        for (var i = 0; i < progress.Count; i++)
        {
            var p = progress[i];
            var rawNote = (p.Note ?? "").Trim();
            var rawTool = !string.IsNullOrWhiteSpace(p.Tool) ? p.Tool!.Trim()
                : !string.IsNullOrWhiteSpace(p.Command) ? p.Command!.Trim()
                : "";
            var nameSource = rawTool.Length > 0 ? rawTool : FirstLine(rawNote);
            if (nameSource.Length == 0) nameSource = $"Step {i + 1}";
            var name = Truncate(nameSource, 52);

            var detailParts = new List<string>();
            if (!string.IsNullOrWhiteSpace(p.Detail)) detailParts.Add(p.Detail!.Trim());
            if (rawNote.Length > 0 && !string.Equals(rawNote, p.Detail?.Trim(), StringComparison.Ordinal))
                detailParts.Add(rawNote);
            if (detailParts.Count == 0) detailParts.Add(nameSource);
            var detail = string.Join("\n", detailParts);

            var state = InferStepState(p.Status, i == progress.Count - 1, task.Status, rawNote);
            var at = string.IsNullOrWhiteSpace(p.At) ? "" : Times.Short(p.At);
            steps.Add(new LiveStep(i + 1, name, detail, state, at));
        }
        return steps;
    }

    private static StepState InferStepState(string? explicitStatus, bool isLast, string taskStatus, string note)
    {
        var s = (explicitStatus ?? "").Trim().ToLowerInvariant();
        if (s is "done" or "ok" or "finished" or "completed") return StepState.Done;
        if (s is "failed" or "error" or "cancelled") return StepState.Failed;
        if (s is "running" or "working" or "in_progress") return StepState.Running;

        if (!isLast) return StepState.Done;
        var ts = (taskStatus ?? "").Trim().ToLowerInvariant();
        if (ts == "failed") return StepState.Failed;
        if (ts is "running" or "queued" or "waiting-review")
        {
            if (note.Contains("failed", StringComparison.OrdinalIgnoreCase) || note.Contains("error", StringComparison.OrdinalIgnoreCase))
                return StepState.Failed;
            return StepState.Running;
        }
        return StepState.Done;
    }

    /// <summary>Collapsed header: "3 steps · Read, Edit, Bash" (or "0 steps" when none yet).</summary>
    public static string StepsHeader(IReadOnlyList<LiveStep> steps)
    {
        if (steps.Count == 0) return "0 steps";
        var count = steps.Count == 1 ? "1 step" : $"{steps.Count} steps";
        var preview = string.Join(", ", steps.Take(3).Select(s => Truncate(s.Name, 24)));
        if (steps.Count > 3) preview += "…";
        return $"{count} · {preview}";
    }

    /// <summary>Builds the always-visible live snapshot for one bot from its card and its polled tasks.</summary>
    public static LiveBotSnapshot ForBot(Bot bot, IReadOnlyList<CrewTask>? tasks, DateTimeOffset now,
        TimeSpan? stuckThreshold = null, bool chiefBusy = false,
        IReadOnlyList<LiveStep>? streamedSteps = null,
        TaskProgressSourceMode sourceMode = TaskProgressSourceMode.Polling)
    {
        var list = tasks ?? Array.Empty<CrewTask>();
        var active = list.FirstOrDefault(t => string.Equals(t.Status, "running", StringComparison.OrdinalIgnoreCase))
            ?? list.FirstOrDefault(t => string.Equals(t.Status, "waiting-review", StringComparison.OrdinalIgnoreCase))
            ?? list.FirstOrDefault(t => string.Equals(t.Status, "queued", StringComparison.OrdinalIgnoreCase));
        var shown = active ?? list.FirstOrDefault();

        LiveBotState state;
        if (active is not null)
        {
            if (IsStuck(active, now, stuckThreshold)) state = LiveBotState.Stuck;
            else state = active.Status switch
            {
                "running" => LiveBotState.Working,
                "waiting-review" => LiveBotState.WaitingReview,
                "queued" => LiveBotState.Queued,
                _ => LiveBotState.Working,
            };
        }
        else if (bot.IsChief && chiefBusy)
        {
            state = LiveBotState.Working;
        }
        else
        {
            state = bot.Status switch
            {
                "working" or "running" => LiveBotState.Working,
                "waiting-review" => LiveBotState.WaitingReview,
                "queued" => LiveBotState.Queued,
                _ => LiveBotState.Idle,
            };
        }

        var stateLabel = state switch
        {
            LiveBotState.Stuck => "STUCK",
            LiveBotState.Working => "working",
            LiveBotState.WaitingReview => "waiting for you",
            LiveBotState.Queued => "queued",
            _ => "idle",
        };

        var taskTitle = active is not null
            ? (!string.IsNullOrWhiteSpace(active.Title) ? active.Title! : Truncate(FirstLine(active.Text ?? ""), 60))
            : shown is not null
                ? (!string.IsNullOrWhiteSpace(shown.Title) ? shown.Title! : Truncate(FirstLine(shown.Text ?? ""), 60))
                : "";

        TimeSpan? elapsed = active is not null ? Elapsed(active.StartedAt, active.CreatedAt, now) : null;
        var elapsedFmt = FormatElapsed(elapsed);
        var elapsedText = state switch
        {
            LiveBotState.Stuck => elapsedFmt.Length > 0 ? $"STUCK · {elapsedFmt}" : "STUCK",
            LiveBotState.Working => elapsedFmt.Length > 0 ? $"Working · {elapsedFmt}" : "Working",
            LiveBotState.WaitingReview => elapsedFmt.Length > 0 ? $"Waiting · {elapsedFmt}" : "Waiting for you",
            LiveBotState.Queued => elapsedFmt.Length > 0 ? $"Queued · {elapsedFmt}" : "Queued",
            _ => "",
        };

        var lastIso = active?.Progress?.LastOrDefault()?.At
            ?? active?.UpdatedAt
            ?? shown?.UpdatedAt
            ?? shown?.FinishedAt
            ?? bot.LastActivity?.At
            ?? bot.UpdatedAt;
        var lastText = FormatLastActivity(lastIso, now);

        var steps = streamedSteps is { Count: > 0 } ? streamedSteps.ToList() : StepsOf(shown);
        var header = StepsHeader(steps);

        string? resultOrError = null;
        var isErr = false;
        if (shown is not null)
        {
            if (shown.Status == "failed" && !string.IsNullOrWhiteSpace(shown.Error)) { resultOrError = shown.Error; isErr = true; }
            else if (shown.Status == "done" && !string.IsNullOrWhiteSpace(shown.Result)) resultOrError = shown.Result;
        }

        return new LiveBotSnapshot(
            BotId: bot.Id,
            BotName: bot.Name,
            IsChief: bot.IsChief,
            State: state,
            StateLabel: stateLabel,
            TaskId: active?.Id ?? shown?.Id,
            TaskTitle: taskTitle,
            TaskStatus: active?.Status ?? shown?.Status ?? bot.Status,
            Elapsed: elapsed,
            ElapsedText: elapsedText,
            LastActivityText: lastText,
            StepsHeader: header,
            Steps: steps,
            ResultOrError: resultOrError,
            IsErrorResult: isErr,
            ApprovalId: active?.ApprovalId,
            CanStop: active is not null || state is LiveBotState.Working or LiveBotState.Stuck or LiveBotState.WaitingReview or LiveBotState.Queued,
            SourceMode: streamedSteps is { Count: > 0 } ? sourceMode : TaskProgressSourceMode.Polling);
    }

    /// <summary>Compact always-visible status line for the sidebar bot list.</summary>
    public static string SummaryLine(LiveBotSnapshot s)
    {
        var dur = FormatElapsed(s.Elapsed);
        var task = Truncate(s.TaskTitle, 36);
        return s.State switch
        {
            LiveBotState.Stuck => JoinParts("STUCK", dur, task),
            LiveBotState.Working => JoinParts("working", dur, task),
            LiveBotState.WaitingReview => JoinParts("waiting for you", task),
            LiveBotState.Queued => JoinParts("queued", task),
            _ => s.LastActivityText.Length > 0 ? $"idle · {s.LastActivityText}" : "idle",
        };
    }

    /// <summary>Orders bots for the Live work screen: STUCK first, then working, waiting, queued, idle.</summary>
    public static List<LiveBotSnapshot> OrderForView(IEnumerable<LiveBotSnapshot> snaps) =>
        snaps.OrderBy(s => s.State switch
            {
                LiveBotState.Stuck => 0,
                LiveBotState.Working => 1,
                LiveBotState.WaitingReview => 2,
                LiveBotState.Queued => 3,
                _ => 4,
            })
            .ThenByDescending(s => s.IsChief)
            .ThenBy(s => s.BotName, StringComparer.OrdinalIgnoreCase)
            .ToList();

    public static string SourceBadge(TaskProgressSourceMode mode) => mode switch
    {
        TaskProgressSourceMode.Stream => "◉ Live stream",
        TaskProgressSourceMode.Stub => "◇ Stub preview (#47)",
        _ => "↻ Polling fallback",
    };

    public static int ActiveCount(IEnumerable<LiveBotSnapshot> snaps) => snaps.Count(s => s.State != LiveBotState.Idle);
    public static int StuckCount(IEnumerable<LiveBotSnapshot> snaps) => snaps.Count(s => s.State == LiveBotState.Stuck);

    private static string FormatLastActivity(string? iso, DateTimeOffset now)
    {
        var parsed = Times.Parse(iso);
        if (parsed is null) return "";
        var age = now - parsed.Value;
        if (age < TimeSpan.Zero) age = TimeSpan.Zero;
        if (age.TotalSeconds < 60) return $"last {(int)age.TotalSeconds}s ago";
        if (age.TotalMinutes < 60) return $"last {(int)age.TotalMinutes}m ago";
        if (age.TotalHours < 24) return $"last {(int)age.TotalHours}h ago";
        return $"last {Times.Short(iso, now)}";
    }

    private static string JoinParts(params string[] parts) =>
        string.Join(" · ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));

    private static string FirstLine(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "";
        var idx = s.IndexOfAny(new[] { '\r', '\n' });
        return (idx >= 0 ? s[..idx] : s).Trim();
    }

    private static string Truncate(string s, int max) =>
        s.Length <= max ? s : s[..(max - 1)].TrimEnd() + "…";
}
