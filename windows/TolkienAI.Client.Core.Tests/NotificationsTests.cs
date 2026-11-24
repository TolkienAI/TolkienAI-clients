using System.Text.Json;
using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

public static class NotificationsTests
{
    public static void Run(T t)
    {
        // Sanitization & XML escaping
        var evil = new OsNotification(
            OsNotificationKind.ApprovalNeeded,
            "Bot <script>alert('x')</script> & \"co\"",
            "Run\r\n\tcommand `rm -rf` <xml>&\"'",
            "wren",
            "a-1");
        var xml = evil.BuildToastXml();
        t.Check("notifications: XML escapes angle brackets", !xml.Contains("<script>") && xml.Contains("&lt;script&gt;"));
        t.Check("notifications: XML escapes ampersand and quotes", xml.Contains("&amp;") && xml.Contains("&quot;"));
        t.Check("notifications: control chars collapsed to spaces", !evil.Body.Contains('\r') && !evil.Body.Contains('\n') && !evil.Body.Contains('\t'));
        t.Check("notifications: title length clamped <= 60", evil.Title.Length <= OsNotification.MaxTitleLength);
        t.Check("notifications: body length clamped <= 220", evil.Body.Length <= OsNotification.MaxBodyLength);

        var longNote = new OsNotification(OsNotificationKind.TaskDone, new string('A', 120), new string('B', 400));
        t.Check("notifications: long title clamped with ellipsis",
            longNote.Title.Length == OsNotification.MaxTitleLength && longNote.Title.EndsWith("\u2026"));
        t.Check("notifications: long body clamped with ellipsis",
            longNote.Body.Length == OsNotification.MaxBodyLength && longNote.Body.EndsWith("\u2026"));

        // AlertEvaluator
        var botJson = """{"id":"wren","name":"Wren","tasks":{"done":2,"failed":1},"last_activity":{"task_id":"t-9","preview":"Drafted the post"}}""";
        var wren = JsonSerializer.Deserialize<Bot>(botJson)!;
        var approvalJson = """{"id":"a-7","status":"pending","action":"send email to team","bot":"wren"}""";
        var approval = JsonSerializer.Deserialize<Approval>(approvalJson)!;

        var seenReview = new HashSet<string> { "a-old" };
        var seenTasks = new Dictionary<string, (int Done, int Failed)> { ["wren"] = (1, 0) };

        var allOn = AlertEvaluator.Evaluate(new[] { approval }, new[] { wren }, seenReview, seenTasks, (_, _) => true);
        t.Equal("notifications: emits 3 events (approval, done, failed)", 3, allOn.Count);
        t.Check("notifications: approval notification mentions bot and action",
            allOn.Any(n => n.Kind == OsNotificationKind.ApprovalNeeded && n.Title.Contains("Wren") && n.Body.Contains("send email")));
        t.Check("notifications: task done notification uses preview",
            allOn.Any(n => n.Kind == OsNotificationKind.TaskDone && n.Body.Contains("Drafted the post")));
        t.Check("notifications: task failed notification emitted",
            allOn.Any(n => n.Kind == OsNotificationKind.TaskFailed && n.IsUrgent));

        // Already seen items do not re-fire
        var seenNow = new HashSet<string> { "a-7" };
        var seenTasksNow = new Dictionary<string, (int Done, int Failed)> { ["wren"] = (2, 1) };
        var none = AlertEvaluator.Evaluate(new[] { approval }, new[] { wren }, seenNow, seenTasksNow, (_, _) => true);
        t.Equal("notifications: already seen items do not re-fire", 0, none.Count);

        // Per-bot switch suppresses disabled alerts
        var onlyApproval = AlertEvaluator.Evaluate(new[] { approval }, new[] { wren }, seenReview, seenTasks, (_, key) => key == "approval_needed");
        t.Equal("notifications: honors per-bot alert switches", 1, onlyApproval.Count);
        t.Equal("notifications: only enabled alert kind emitted", OsNotificationKind.ApprovalNeeded, onlyApproval[0].Kind);
    }
}
