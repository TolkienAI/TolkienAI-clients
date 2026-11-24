using System.Globalization;

namespace TolkienAI.Client;

public enum WorkBoardLaneKind
{
    ToDo,
    Working,
    Review,
    Done,
}

/// <summary>One card on the Work Board: either a crew task or a pending approval from the review queue.</summary>
public sealed record WorkBoardCard(
    string Id,
    WorkBoardLaneKind Lane,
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

public sealed record WorkBoardLane(
    WorkBoardLaneKind Kind,
    string Title,
    string EmptyHint,
    IReadOnlyList<WorkBoardCard> Cards)
{
    public int Count => Cards.Count;
}

public sealed record WorkBoardSnapshot(
    IReadOnlyList<WorkBoardLane> Lanes,
    int TotalCards,
    string? FilterBotId)
{
    public WorkBoardLane Lane(WorkBoardLaneKind kind) => Lanes.First(l => l.Kind == kind);
}

/// <summary>
/// Pure builder that groups existing crew tasks (from GET /api/v1/bots/{id}) and pending review items
/// (from GET /api/v1/review) into four Work Board lanes: To do, Working, Review, Done.
/// </summary>
public static class WorkBoardBuilder
{
    public const int MaxDoneCards = 40;

    public static WorkBoardLaneKind ClassifyTaskStatus(string? status) =>
        (status ?? "").Trim().ToLowerInvariant() switch
        {
            "queued" or "todo" or "pending" => WorkBoardLaneKind.ToDo,
            "running" or "working" or "in_progress" or "in-progress" => WorkBoardLaneKind.Working,
            "waiting-review" or "waiting_review" or "review" or "needs-review" => WorkBoardLaneKind.Review,
            _ => WorkBoardLaneKind.Done,
        };

    public static WorkBoardSnapshot Build(
        IReadOnlyList<Bot> bots,
        IReadOnlyDictionary<string, List<CrewTask>> tasksByBot,
        IReadOnlyList<Approval> reviewQueue,
        string? filterBotId = null)
    {
        var botById = bots.ToDictionary(b => b.Id, StringComparer.OrdinalIgnoreCase);
        var normalizedFilter = string.IsNullOrWhiteSpace(filterBotId) ? null : filterBotId.Trim();

        var todo = new List<WorkBoardCard>();
        var working = new List<WorkBoardCard>();
        var review = new List<WorkBoardCard>();
        var done = new List<WorkBoardCard>();

        var reviewTaskIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenApprovalIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var approval in reviewQueue)
        {
            if (string.IsNullOrWhiteSpace(approval.Id) || !seenApprovalIds.Add(approval.Id)) continue;
            var botId = approval.BotId ?? "";
            if (normalizedFilter is not null && !string.Equals(botId, normalizedFilter, StringComparison.OrdinalIgnoreCase))
                continue;

            var botName = approval.BotName;
            if (string.IsNullOrWhiteSpace(botName) && botById.TryGetValue(botId, out var matchedBot))
                botName = matchedBot.Name;
            if (string.IsNullOrWhiteSpace(botName))
                botName = string.IsNullOrWhiteSpace(botId) ? "TolkienAI" : botId;

            var taskId = approval.Task?.Id ?? approval.TaskId;
            if (!string.IsNullOrWhiteSpace(taskId)) reviewTaskIds.Add(taskId);

            var title = !string.IsNullOrWhiteSpace(approval.Task?.Title)
                ? approval.Task!.Title
                : !string.IsNullOrWhiteSpace(approval.Action) ? approval.Action : "Waiting for approval";
            var subtitle = !string.IsNullOrWhiteSpace(approval.Action)
                ? approval.Action
                : !string.IsNullOrWhiteSpace(approval.WhyAsked) ? approval.WhyAsked! : "Needs your approval to continue";

            var epoch = approval.CreatedEpoch is > 0 ? approval.CreatedEpoch.Value : Times.Epoch(approval.CreatedAt);
            review.Add(new WorkBoardCard(
                Id: $"approval:{approval.Id}",
                Lane: WorkBoardLaneKind.Review,
                Title: Clip(title, 90),
                Subtitle: Clip(subtitle, 140),
                BotId: botId,
                BotName: botName,
                StatusLabel: $"Needs yes · {approval.Kind}",
                IsFailed: false,
                IsApproval: true,
                ApprovalId: approval.Id,
                TaskId: taskId,
                ThreadId: null,
                SortEpoch: epoch,
                TimeLabel: FormatTime(epoch)));
        }

        var seenTaskIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in tasksByBot)
        {
            var botId = kv.Key;
            if (normalizedFilter is not null && !string.Equals(botId, normalizedFilter, StringComparison.OrdinalIgnoreCase))
                continue;
            botById.TryGetValue(botId, out var bot);

            foreach (var task in kv.Value)
            {
                if (string.IsNullOrWhiteSpace(task.Id) || !seenTaskIds.Add(task.Id)) continue;
                var lane = ClassifyTaskStatus(task.Status);

                // Avoid duplicate Review cards when an approval card already represents this waiting-review task.
                if (lane == WorkBoardLaneKind.Review && reviewTaskIds.Contains(task.Id))
                    continue;

                var resolvedBotId = !string.IsNullOrWhiteSpace(task.Bot) ? task.Bot : botId;
                var botName = !string.IsNullOrWhiteSpace(task.BotName)
                    ? task.BotName
                    : bot?.Name ?? (string.IsNullOrWhiteSpace(resolvedBotId) ? "TolkienAI" : resolvedBotId);
                var title = !string.IsNullOrWhiteSpace(task.Title)
                    ? task.Title
                    : !string.IsNullOrWhiteSpace(task.Text) ? task.Text : $"Task {task.Id}";
                var subtitle = BuildTaskSubtitle(task, lane);
                var isFailed = string.Equals(task.Status, "failed", StringComparison.OrdinalIgnoreCase);
                var statusLabel = lane switch
                {
                    WorkBoardLaneKind.ToDo => "Queued",
                    WorkBoardLaneKind.Working => "Running",
                    WorkBoardLaneKind.Review => "Waiting review",
                    _ => isFailed ? "Failed" : string.Equals(task.Status, "cancelled", StringComparison.OrdinalIgnoreCase) ? "Cancelled" : "Done",
                };
                var ts = !string.IsNullOrWhiteSpace(task.UpdatedAt) ? task.UpdatedAt
                    : !string.IsNullOrWhiteSpace(task.FinishedAt) ? task.FinishedAt
                    : !string.IsNullOrWhiteSpace(task.StartedAt) ? task.StartedAt
                    : task.CreatedAt;
                var epoch = Times.Epoch(ts);

                var card = new WorkBoardCard(
                    Id: $"task:{task.Id}",
                    Lane: lane,
                    Title: Clip(title, 90),
                    Subtitle: Clip(subtitle, 140),
                    BotId: resolvedBotId,
                    BotName: botName,
                    StatusLabel: statusLabel,
                    IsFailed: isFailed,
                    IsApproval: false,
                    ApprovalId: task.ApprovalId,
                    TaskId: task.Id,
                    ThreadId: string.IsNullOrWhiteSpace(task.Thread) ? null : task.Thread,
                    SortEpoch: epoch,
                    TimeLabel: FormatTime(epoch));

                switch (lane)
                {
                    case WorkBoardLaneKind.ToDo: todo.Add(card); break;
                    case WorkBoardLaneKind.Working: working.Add(card); break;
                    case WorkBoardLaneKind.Review: review.Add(card); break;
                    default: done.Add(card); break;
                }
            }
        }

        // Order each lane newest-first, and cap Done so the board stays snappy.
        var todoSorted = todo.OrderByDescending(c => c.SortEpoch).ThenBy(c => c.Id, StringComparer.Ordinal).ToList();
        var workingSorted = working.OrderByDescending(c => c.SortEpoch).ThenBy(c => c.Id, StringComparer.Ordinal).ToList();
        var reviewSorted = review.OrderByDescending(c => c.SortEpoch).ThenBy(c => c.Id, StringComparer.Ordinal).ToList();
        var doneSorted = done.OrderByDescending(c => c.SortEpoch).ThenBy(c => c.Id, StringComparer.Ordinal).Take(MaxDoneCards).ToList();

        var lanes = new List<WorkBoardLane>
        {
            new(WorkBoardLaneKind.ToDo, "To do", "No queued tasks right now.", todoSorted),
            new(WorkBoardLaneKind.Working, "Working", "No bots actively working right now.", workingSorted),
            new(WorkBoardLaneKind.Review, "Review", "Nothing waiting for your yes.", reviewSorted),
            new(WorkBoardLaneKind.Done, "Done", "Completed tasks will appear here.", doneSorted),
        };

        return new WorkBoardSnapshot(lanes, todoSorted.Count + workingSorted.Count + reviewSorted.Count + doneSorted.Count, normalizedFilter);
    }

    private static string BuildTaskSubtitle(CrewTask task, WorkBoardLaneKind lane)
    {
        if (lane == WorkBoardLaneKind.Working && task.Progress is { Count: > 0 })
        {
            var last = task.Progress[^1].Note;
            if (!string.IsNullOrWhiteSpace(last)) return last;
        }
        if (!string.IsNullOrWhiteSpace(task.Error)) return task.Error;
        if (!string.IsNullOrWhiteSpace(task.Result)) return task.Result;
        if (!string.IsNullOrWhiteSpace(task.Note)) return task.Note;
        return task.Text ?? "";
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
