using System.Text.Json;
using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

internal static class InboxTests
{
    public static async Task RunAsync(T t)
    {
        var needsYou = new List<Approval>
        {
            new()
            {
                Id = "ap-1",
                Status = "pending",
                Kind = "command",
                Action = "dotnet ef database update",
                CreatedEpoch = 1795421700,
                BotRaw = JsonDocument.Parse("""{"id":"ada","name":"Ada"}""").RootElement.Clone(),
                Task = new ReviewTask { Id = "t-4", Title = "Run migration", Status = "waiting-review" },
            },
        };
        var working = new List<CrewTask>
        {
            new() { Id = "t-1", Status = "queued", Bot = "wren", BotName = "Wren", Title = "Draft changelog", Thread = "th-1", UpdatedAt = "2026-11-24T08:00:00Z" },
            new() { Id = "t-2", Status = "running", Bot = "wren", BotName = "Wren", Title = "Edit post", Thread = "th-2", UpdatedAt = "2026-11-24T08:10:00Z", Progress = new() { new TaskProgress { Note = "Checking tone" } } },
        };
        var toReview = new List<CrewTask>
        {
            new() { Id = "t-3", Status = "done", Bot = "wren", BotName = "Wren", Title = "Outline notes", Result = "Ready to review", Thread = "th-3", UpdatedAt = "2026-11-24T07:00:00Z", SeenAt = null },
            new() { Id = "t-5", Status = "failed", Bot = "ada", BotName = "Ada", Title = "Build check", Error = "Missing fixture", Thread = "th-5", UpdatedAt = "2026-11-24T07:30:00Z", SeenAt = "2026-11-24T07:35:00Z" },
        };
        var routines = new List<Routine>
        {
            new() { Id = "r-1", Title = "Morning digest", When = "Weekdays at 8am", Enabled = true, NextRunAt = "2026-11-25T08:00:00-0800", LastRunAt = "2026-11-24T08:00:00-0800" },
            new() { Id = "r-2", Title = "", Text = "check inbox", When = "", Enabled = false },
        };

        var inbox = InboxBuilder.Build(needsYou, working, toReview, routines);

        Console.WriteLine("--- inbox builder (pure)");
        t.Equal("needs you holds the open approval", 1, inbox.NeedsYou.Count);
        t.Check("…as an approval card pointing at the task behind it",
            inbox.NeedsYou.Cards[0].IsApproval && inbox.NeedsYou.Cards[0].ApprovalId == "ap-1" && inbox.NeedsYou.Cards[0].TaskId == "t-4"
            && inbox.NeedsYou.Cards[0].Title == "Run migration");
        t.Equal("working holds the queued and running tasks, newest first", 2, inbox.Working.Count);
        t.Check("…the running task's subtitle is its latest progress note",
            inbox.Working.Cards.First(c => c.TaskId == "t-2").Subtitle == "Checking tone" && inbox.Working.Cards[0].TaskId == "t-2");
        t.Equal("to review holds the finished tasks, failed flagged", 2, inbox.ToReview.Count);
        t.Check("…the failed one is flagged and shows its error",
            inbox.ToReview.Cards.First(c => c.TaskId == "t-5").IsFailed && inbox.ToReview.Cards.First(c => c.TaskId == "t-5").Subtitle == "Missing fixture");
        t.Equal("routines are carried through, sorted by title, with a text fallback for an untitled one", 2, inbox.Routines.Count);
        t.Seq("…titles", new[] { "check inbox", "Morning digest" }, inbox.Routines.Select(r => r.Title));
        t.Check("…enabled state and last/next run text come through", inbox.Routines.Single(r => r.Id == "r-1").Enabled
            && inbox.Routines.Single(r => r.Id == "r-1").NextRunText.Contains("2026-11-25T08:00:00-0800")
            && !inbox.Routines.Single(r => r.Id == "r-2").Enabled);
        t.Equal("the nav badge counts needs-you plus to-review, not working", 3, inbox.UnseenCount);

        Console.WriteLine("--- inbox: empty sections");
        var empty = InboxBuilder.Build(new List<Approval>(), new List<CrewTask>(), new List<CrewTask>(), new List<Routine>());
        t.Check("every section is empty with its own hint, and the badge is zero",
            empty.NeedsYou.IsEmpty && empty.NeedsYou.EmptyHint.Length > 0
            && empty.Working.IsEmpty && empty.Working.EmptyHint.Length > 0
            && empty.ToReview.IsEmpty && empty.ToReview.EmptyHint.Length > 0
            && empty.Routines.Count == 0
            && empty.UnseenCount == 0);

        Console.WriteLine("--- seen_at round-trip on a to-review task");
        var jsonOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        var unseenJson = """{"id":"t-9","status":"done","bot":"wren","title":"Unseen"}""";
        var seenJson = """{"id":"t-10","status":"done","bot":"wren","title":"Seen","seen_at":"2026-11-24T09:00:00Z"}""";
        var unseenTask = JsonSerializer.Deserialize<CrewTask>(unseenJson, jsonOptions)!;
        var seenTask = JsonSerializer.Deserialize<CrewTask>(seenJson, jsonOptions)!;
        t.Check("absent seen_at parses to null", unseenTask.SeenAt is null);
        t.Equal("a present seen_at parses through as-is", "2026-11-24T09:00:00Z", seenTask.SeenAt);

        Console.WriteLine("--- GET /api/v1/inbox (canned server)");
        var canned = new Canned().On("GET /api/v1/inbox", 200, """
            {"needs_you":[{"id":"ap-1","status":"pending","kind":"command","action":"dotnet ef database update",
              "bot":{"id":"ada","name":"Ada"},"task":{"id":"t-4","title":"Run migration","status":"waiting-review"}}],
             "working":[{"id":"t-1","status":"queued","bot":"wren","bot_name":"Wren","title":"Draft changelog"}],
             "to_review":[{"id":"t-3","status":"done","bot":"wren","bot_name":"Wren","title":"Outline notes","result":"Ready to review","seen_at":null}],
             "routines":[{"id":"r-1","title":"Morning digest","when":"Weekdays at 8am","enabled":true}]}
            """);
        using var api = new ApiClient("https://example.ts.net:8443", canned);
        var snapshot = await api.InboxAsync("TOK");
        t.Equal("GET /inbox sends the bearer token", "Bearer TOK", canned.Seen[^1].Auth);
        t.Equal("…and reads all four sections through the same builder", (1, 1, 1, 1),
            (snapshot.NeedsYou.Count, snapshot.Working.Count, snapshot.ToReview.Count, snapshot.Routines.Count));

        Console.WriteLine("--- the session (canned server)");
        var session = new CrewSession(api, () => "TOK", "windows-n-1");
        await session.RefreshInboxAsync();
        t.Check("the session holds the inbox after a refresh", session.Inbox is not null && session.Inbox.UnseenCount == 2);

        using var older = new ApiClient("https://example.ts.net:8443", new Canned());
        var olderSession = new CrewSession(older, () => "TOK", "windows-n-1");
        await olderSession.RefreshInboxAsync();
        t.Check("a service without the route yet leaves the inbox null, not a crash", olderSession.Inbox is null);
    }
}
