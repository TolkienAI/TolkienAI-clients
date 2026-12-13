using System.Globalization;

namespace TolkienAI.Client;

/// <summary>One card in the Inbox's Needs you / Working / To review sections: an approval or a crew task.</summary>
public sealed record InboxCard(
    string Id,
    string Title,
    string Subtitle,
    string BotId,
    string BotName,
    string StatusLabel,
    bool IsFailed,
    bool IsApproval,
    string? ApprovalId,
    string? TaskId,
    string? ThreadId,
    double SortEpoch,
    string TimeLabel);

/// <summary>One row in the Inbox's Routines section.</summary>
public sealed record InboxRoutineRow(
    string Id,
    string Title,
    string ScheduleText,
    string NextRunText,
    string LastRunText,
    bool Enabled);

public sealed record InboxSection(string Title, string EmptyHint, IReadOnlyList<InboxCard> Cards)
{
    public int Count => Cards.Count;
    public bool IsEmpty => Cards.Count == 0;
}

public sealed record InboxSnapshot(
    InboxSection NeedsYou,
    InboxSection Working,
    InboxSection ToReview,
    IReadOnlyList<InboxRoutineRow> Routines)
{
    /// <summary>What the Inbox nav badge counts: open approvals plus finished work not yet looked at.</summary>
    public int UnseenCount => NeedsYou.Count + ToReview.Count;
}

/// <summary>
/// Pure builder for the Inbox screen. Unlike Work Board, the server already aggregates and classifies
/// these four lists (GET /api/v1/inbox) — this just turns that raw contract shape into display-ready rows.
/// </summary>
public static class InboxBuilder
{
    public static InboxSnapshot Build(
        IReadOnlyList<Approval> needsYou,
        IReadOnlyList<CrewTask> working,
        IReadOnlyList<CrewTask> toReview,
        IReadOnlyList<Routine> routines)
    {
        var needsYouCards = needsYou
            .Where(a => !string.IsNullOrWhiteSpace(a.Id))
            .Select(ApprovalCard)
            .OrderByDescending(c => c.SortEpoch).ThenBy(c => c.Id, StringComparer.Ordinal)
            .ToList();

        var workingCards = working
            .Where(t => !string.IsNullOrWhiteSpace(t.Id))
            .Select(t => TaskCard(t, string.Equals(t.Status, "queued", StringComparison.OrdinalIgnoreCase) ? "Queued" : "Running"))
            .OrderByDescending(c => c.SortEpoch).ThenBy(c => c.Id, StringComparer.Ordinal)
            .ToList();

        var toReviewCards = toReview
            .Where(t => !string.IsNullOrWhiteSpace(t.Id))
            .Select(t => TaskCard(t, string.Equals(t.Status, "failed", StringComparison.OrdinalIgnoreCase) ? "Failed" : "Done"))
            .OrderByDescending(c => c.SortEpoch).ThenBy(c => c.Id, StringComparer.Ordinal)
            .ToList();

        var routineRows = routines
            .Where(r => !string.IsNullOrWhiteSpace(r.Id))
            .Select(RoutineRow)
            .OrderBy(r => r.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new InboxSnapshot(
            NeedsYou: new InboxSection("Needs you", "Nothing waiting for your yes.", needsYouCards),
            Working: new InboxSection("Working", "No bots actively working right now.", workingCards),
            ToReview: new InboxSection("To review", "Nothing finished waiting for a look.", toReviewCards),
            Routines: routineRows);
    }

    private static InboxCard ApprovalCard(Approval a)
    {
        var botName = !string.IsNullOrWhiteSpace(a.BotName) ? a.BotName
            : string.IsNullOrWhiteSpace(a.BotId) ? "TolkienAI" : a.BotId;
        var title = !string.IsNullOrWhiteSpace(a.Task?.Title) ? a.Task!.Title!
            : !string.IsNullOrWhiteSpace(a.Action) ? a.Action : "Waiting for approval";
        var subtitle = !string.IsNullOrWhiteSpace(a.Action) ? a.Action
            : !string.IsNullOrWhiteSpace(a.WhyAsked) ? a.WhyAsked! : "Needs your approval to continue";
        var epoch = a.CreatedEpoch is > 0 ? a.CreatedEpoch.Value : Times.Epoch(a.CreatedAt);
        var taskId = a.TaskId;
        return new InboxCard(
            Id: $"approval:{a.Id}",
            Title: Clip(title, 90),
            Subtitle: Clip(subtitle, 140),
            BotId: a.BotId,
            BotName: botName,
            StatusLabel: $"Needs yes · {a.Kind}",
            IsFailed: false,
            IsApproval: true,
            ApprovalId: a.Id,
            TaskId: taskId.Length == 0 ? null : taskId,
            ThreadId: null,
            SortEpoch: epoch,
            TimeLabel: FormatTime(epoch));
    }

    private static InboxCard TaskCard(CrewTask t, string statusLabel)
    {
        var botName = !string.IsNullOrWhiteSpace(t.BotName) ? t.BotName!
            : string.IsNullOrWhiteSpace(t.Bot) ? "TolkienAI" : t.Bot;
        var title = !string.IsNullOrWhiteSpace(t.Title) ? t.Title!
            : !string.IsNullOrWhiteSpace(t.Text) ? t.Text! : $"Task {t.Id}";
        var isFailed = string.Equals(t.Status, "failed", StringComparison.OrdinalIgnoreCase);
        var ts = !string.IsNullOrWhiteSpace(t.UpdatedAt) ? t.UpdatedAt
            : !string.IsNullOrWhiteSpace(t.FinishedAt) ? t.FinishedAt
            : !string.IsNullOrWhiteSpace(t.StartedAt) ? t.StartedAt
            : t.CreatedAt;
        var epoch = Times.Epoch(ts);
        return new InboxCard(
            Id: $"task:{t.Id}",
            Title: Clip(title, 90),
            Subtitle: Clip(BuildTaskSubtitle(t), 140),
            BotId: t.Bot,
            BotName: botName,
            StatusLabel: isFailed ? "Failed" : statusLabel,
            IsFailed: isFailed,
            IsApproval: false,
            ApprovalId: t.ApprovalId,
            TaskId: t.Id,
            ThreadId: string.IsNullOrWhiteSpace(t.Thread) ? null : t.Thread,
            SortEpoch: epoch,
            TimeLabel: FormatTime(epoch));
    }

    private static string BuildTaskSubtitle(CrewTask t)
    {
        if (!string.IsNullOrWhiteSpace(t.Error)) return t.Error!;
        if (!string.IsNullOrWhiteSpace(t.Report)) return t.Report!;
        if (!string.IsNullOrWhiteSpace(t.Result)) return t.Result!;
        if (!string.IsNullOrWhiteSpace(t.Note)) return t.Note!;
        if (t.Progress is { Count: > 0 })
        {
            var last = t.Progress[^1].Note;
            if (!string.IsNullOrWhiteSpace(last)) return last!;
        }
        return t.Text ?? "";
    }

    private static InboxRoutineRow RoutineRow(Routine r)
    {
        var title = !string.IsNullOrWhiteSpace(r.Title) ? r.Title : Clip(r.Text, 60);
        var schedule = string.IsNullOrWhiteSpace(r.When) ? "Scheduled" : r.When;
        var next = string.IsNullOrWhiteSpace(r.NextRunAt) ? "" : $"Next: {r.NextRunAt}";
        var last = string.IsNullOrWhiteSpace(r.LastRunAt) ? "Never run yet" : $"Last ran {r.LastRunAt}";
        return new InboxRoutineRow(r.Id, title, schedule, next, last, r.Enabled);
    }

    private static string Clip(string? text, int max)
    {
        var single = string.Join(" ", (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (single.Length <= max) return single;
        return single[..(max - 1)] + "…";
    }

    private static string FormatTime(double epoch)
    {
        if (epoch <= 0) return "";
        try
        {
            return DateTimeOffset.FromUnixTimeSeconds((long)epoch).ToLocalTime().ToString("MMM d, h:mm tt", CultureInfo.InvariantCulture);
        }
        catch (ArgumentOutOfRangeException)
        {
            return "";
        }
    }
}
