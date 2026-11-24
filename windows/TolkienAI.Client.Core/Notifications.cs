using System.Security;
using System.Text;

namespace TolkienAI.Client;

public enum OsNotificationKind
{
    ApprovalNeeded,
    TaskDone,
    TaskFailed,
    Test,
}

/// <summary>
/// A structured OS notification (Windows toast / Action Center banner).
/// Titles and bodies are sanitized, whitespace-normalized, and length-clamped so untrusted
/// model/task text can never inject markup or break native shell limits.
/// </summary>
public sealed record OsNotification
{
    public const int MaxTitleLength = 60;
    public const int MaxBodyLength = 220;

    public OsNotificationKind Kind { get; }
    public string Title { get; }
    public string Body { get; }
    public string BotId { get; }
    public string? TargetId { get; }

    public OsNotification(OsNotificationKind kind, string title, string body, string botId = "", string? targetId = null)
    {
        Kind = kind;
        Title = Sanitize(title, MaxTitleLength, "TolkienAI");
        Body = Sanitize(body, MaxBodyLength, "Activity update from TolkienAI.");
        BotId = botId ?? "";
        TargetId = targetId;
    }

    public bool IsUrgent => Kind is OsNotificationKind.ApprovalNeeded or OsNotificationKind.TaskFailed;

    /// <summary>Builds a strictly XML-escaped Windows Toast notification payload.</summary>
    public string BuildToastXml()
    {
        var t = SecurityElement.Escape(Title) ?? "";
        var b = SecurityElement.Escape(Body) ?? "";
        return $"<toast><visual><binding template=\"ToastGeneric\"><text>{t}</text><text>{b}</text></binding></visual></toast>";
    }

    public static string Sanitize(string? raw, int maxLength, string fallback)
    {
        if (string.IsNullOrWhiteSpace(raw)) return fallback;
        var sb = new StringBuilder(Math.Min(raw.Length, maxLength + 4));
        var lastWasSpace = true;
        foreach (var ch in raw)
        {
            if (char.IsControl(ch))
            {
                if (!lastWasSpace) { sb.Append(' '); lastWasSpace = true; }
                continue;
            }
            if (char.IsWhiteSpace(ch))
            {
                if (!lastWasSpace) { sb.Append(' '); lastWasSpace = true; }
                continue;
            }
            sb.Append(ch);
            lastWasSpace = false;
            if (sb.Length >= maxLength + 1) break;
        }
        var result = sb.ToString().Trim();
        if (result.Length == 0) return fallback;
        if (result.Length > maxLength)
            return result[..(maxLength - 1)].TrimEnd() + "\u2026";
        return result;
    }
}

/// <summary>
/// Evaluates poll snapshots to determine which structured OS notifications should fire,
/// honoring per-bot alert switches.
/// </summary>
public static class AlertEvaluator
{
    public static List<OsNotification> Evaluate(
        IReadOnlyList<Approval> currentReview,
        IReadOnlyList<Bot> currentBots,
        IReadOnlySet<string> seenReviewIds,
        IReadOnlyDictionary<string, (int Done, int Failed)> seenTaskCounts,
        Func<string, string, bool> isAlertEnabled)
    {
        var notes = new List<OsNotification>();
        var botNames = currentBots.ToDictionary(b => b.Id, b => string.IsNullOrWhiteSpace(b.Name) ? b.Id : b.Name);

        foreach (var approval in currentReview)
        {
            if (seenReviewIds.Contains(approval.Id)) continue;
            var botId = string.IsNullOrEmpty(approval.BotId) ? "chief" : approval.BotId;
            if (!isAlertEnabled(botId, "approval_needed")) continue;
            var who = botNames.TryGetValue(botId, out var name) ? name : (string.IsNullOrEmpty(approval.BotName) ? "TolkienAI" : approval.BotName);
            var action = string.IsNullOrWhiteSpace(approval.Action) ? "an action" : approval.Action;
            notes.Add(new OsNotification(
                OsNotificationKind.ApprovalNeeded,
                $"{who} needs your yes",
                $"Waiting for approval: {action}",
                botId,
                approval.Id));
        }

        foreach (var bot in currentBots)
        {
            if (!seenTaskCounts.TryGetValue(bot.Id, out var before)) continue;
            var who = string.IsNullOrWhiteSpace(bot.Name) ? bot.Id : bot.Name;
            var preview = bot.LastActivity?.Preview;

            if (bot.Tasks.Done > before.Done && isAlertEnabled(bot.Id, "task_done"))
            {
                var diff = bot.Tasks.Done - before.Done;
                var body = !string.IsNullOrWhiteSpace(preview)
                    ? preview!
                    : (diff == 1 ? $"{who} finished a task." : $"{who} finished {diff} tasks.");
                notes.Add(new OsNotification(
                    OsNotificationKind.TaskDone,
                    $"{who} finished a task",
                    body,
                    bot.Id,
                    bot.LastActivity?.TaskId));
            }

            if (bot.Tasks.Failed > before.Failed && isAlertEnabled(bot.Id, "task_failed"))
            {
                var diff = bot.Tasks.Failed - before.Failed;
                var body = !string.IsNullOrWhiteSpace(preview)
                    ? preview!
                    : (diff == 1 ? $"{who} hit an error on a task." : $"{who} had {diff} tasks fail.");
                notes.Add(new OsNotification(
                    OsNotificationKind.TaskFailed,
                    $"{who} task failed",
                    body,
                    bot.Id,
                    bot.LastActivity?.TaskId));
            }
        }

        return notes;
    }
}
