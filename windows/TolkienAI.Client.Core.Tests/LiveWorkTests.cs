using System.Net;
using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

internal static class LiveWorkTests
{
    public static async Task RunAsync(T t)
    {
        Console.WriteLine("--- live work: status, STUCK detection, elapsed clock, collapsible steps");

        var now = new DateTimeOffset(2026, 11, 22, 16, 30, 0, TimeSpan.FromHours(-8));
        var bot = new Bot { Id = "wren", Name = "Wren", Role = "writer", Status = "working", UpdatedAt = "2026-11-22T16:29:40-0800" };
        var runningTask = new CrewTask
        {
            Id = "t-1",
            Status = "running",
            Bot = "wren",
            Title = "Draft beta release notes",
            StartedAt = "2026-11-22T16:29:15-0800",
            CreatedAt = "2026-11-22T16:29:10-0800",
            UpdatedAt = "2026-11-22T16:29:50-0800",
            Progress = new List<TaskProgress>
            {
                new() { At = "2026-11-22T16:29:15-0800", Tool = "Read", Status = "done", Detail = "Read CHANGELOG.md", Note = "Read CHANGELOG.md" },
                new() { At = "2026-11-22T16:29:35-0800", Tool = "Edit", Status = "done", Detail = "Updated release-notes.md" },
                new() { At = "2026-11-22T16:29:50-0800", Tool = "Bash", Status = "running", Detail = "Running pytest" },
            }
        };

        var snap = LiveWork.ForBot(bot, new[] { runningTask }, now);
        t.Equal("running bot is working", LiveBotState.Working, snap.State);
        t.Equal("elapsed uses started_at (45s, not created_at 50s)", "Working · 45s", snap.ElapsedText);
        t.Equal("last activity is 10s ago from latest progress note", "last 10s ago", snap.LastActivityText);
        t.Equal("steps header summarizes count and first steps", "3 steps · Read, Edit, Bash", snap.StepsHeader);
        t.Seq("step states read done, done, running", new[] { StepState.Done, StepState.Done, StepState.Running }, snap.Steps.Select(s => s.State));
        t.Check("running bot summary line shows state, elapsed, and task", LiveWork.SummaryLine(snap) == "working · 45s · Draft beta release notes");
        t.Check("running bot can be stopped", snap.CanStop);

        var stuckTask = new CrewTask
        {
            Id = "t-2",
            Status = "running",
            Bot = "wren",
            Title = "Run full build",
            StartedAt = "2026-11-22T16:20:00-0800",
            UpdatedAt = "2026-11-22T16:24:00-0800",
            Progress = new List<TaskProgress> { new() { At = "2026-11-22T16:24:00-0800", Note = "Wren started" } }
        };
        t.Check("running task silent for 6 minutes is STUCK", LiveWork.IsStuck(stuckTask, now));
        var stuckSnap = LiveWork.ForBot(bot, new[] { stuckTask }, now);
        t.Equal("stuck snapshot state is Stuck", LiveBotState.Stuck, stuckSnap.State);
        t.Equal("stuck elapsed text shows STUCK and 10m", "STUCK · 10m", stuckSnap.ElapsedText);
        t.Equal("lifecycle-only note infers running state on active task", StepState.Running, stuckSnap.Steps[0].State);

        var idleBot = new Bot { Id = "ada", Name = "Ada", Role = "ops", Status = "idle", UpdatedAt = "2026-11-22T16:25:00-0800" };
        var doneTask = new CrewTask
        {
            Id = "t-3",
            Status = "done",
            Bot = "ada",
            Title = "Check disk",
            FinishedAt = "2026-11-22T16:25:00-0800",
            Result = "42 GB free",
            Progress = new List<TaskProgress>
            {
                new() { At = "2026-11-22T16:24:50-0800", Note = "Ada started" },
                new() { At = "2026-11-22T16:25:00-0800", Note = "finished" },
            }
        };
        var idleSnap = LiveWork.ForBot(idleBot, new[] { doneTask }, now);
        t.Equal("idle bot state is Idle", LiveBotState.Idle, idleSnap.State);
        t.Check("idle bot cannot be stopped", !idleSnap.CanStop);
        t.Equal("idle bot keeps last result for pop-out inspection", "42 GB free", idleSnap.ResultOrError);
        t.Seq("finished task lifecycle notes are all Done", new[] { StepState.Done, StepState.Done }, idleSnap.Steps.Select(s => s.State));

        var waitingBot = new Bot { Id = "quill", Name = "Quill", Status = "waiting-review" };
        var waitingSnap = LiveWork.ForBot(waitingBot, Array.Empty<CrewTask>(), now);
        var ordered = LiveWork.OrderForView(new[] { idleSnap, waitingSnap, snap, stuckSnap });
        t.Seq("Live work orders STUCK, working, waiting-review, idle",
            new[] { LiveBotState.Stuck, LiveBotState.Working, LiveBotState.WaitingReview, LiveBotState.Idle },
            ordered.Select(s => s.State));
        t.Equal("active count excludes idle", 3, LiveWork.ActiveCount(ordered));
        t.Equal("stuck count counts only stuck", 1, LiveWork.StuckCount(ordered));

        t.Equal("format seconds", "9s", LiveWork.FormatElapsed(TimeSpan.FromSeconds(9)));
        t.Equal("format minutes+seconds", "2m 5s", LiveWork.FormatElapsed(TimeSpan.FromSeconds(125)));
        t.Equal("format hours+minutes", "1h 04m", LiveWork.FormatElapsed(TimeSpan.FromMinutes(64)));

        Console.WriteLine("--- live work: polling GET /api/v1/bots/<id> and Stop / STOP ALL (canned server)");
        var canned = new Canned()
            .On("GET /api/v1/bots", 200, """{"ok":true,"bots":[{"id":"chief","name":"TolkienAI","role":"chief","is_chief":true,"status":"idle"},{"id":"wren","name":"Wren","role":"writer","is_chief":false,"status":"working"}],"review_count":1}""")
            .On("GET /api/v1/review", 200, """{"ok":true,"count":1,"review":[{"id":"a-1","status":"pending","action":"rm temp.txt","bot":{"id":"wren","name":"Wren"},"task":{"id":"t-1","status":"waiting-review","title":"Cleanup"}}]}""")
            .On("GET /api/v1/approvals", 200, """{"ok":true,"approvals":[{"id":"a-1","status":"pending","action":"rm temp.txt","bot":"wren","task_id":"t-1"}]}""")
            .On("GET /api/v1/bots/wren", 200, """{"ok":true,"bot":{"id":"wren","name":"Wren","role":"writer","status":"working"},"tasks":[{"id":"t-1","status":"running","bot":"wren","title":"Draft notes","started_at":"2026-11-22T16:29:00-0800","updated_at":"2026-11-22T16:29:50-0800","progress":[{"at":"2026-11-22T16:29:00-0800","note":"Wren started"}]}],"threads":[]}""")
            .On("POST /api/v1/chat", 200, """{"ok":true,"text":"Stopped 1 background job(s). 1 crew task(s) are running.","brain":"chief"}""")
            .On("POST /api/v1/approvals/a-1/deny", 200, """{"ok":true,"approval":{"id":"a-1","status":"denied"}}""")
            .On("POST /api/v1/tasks/t-1/cancel", 404, """{"ok":false,"error":"No such page or endpoint.","code":"not_found"}""");

        using var api = new ApiClient("http://100.64.0.1:8765", canned);
        var session = new CrewSession(api, () => "T", "windows-n-1");
        await session.RefreshTeamAsync();
        await session.RefreshLiveWorkAsync();
        t.Check("RefreshLiveWorkAsync polls GET /api/v1/bots/wren", canned.Seen.Any(x => x.Method == "GET" && x.PathAndQuery == "/api/v1/bots/wren"));
        t.Equal("cached tasks for Wren include started_at", "2026-11-22T16:29:00-0800", session.TasksFor("wren")[0].StartedAt);

        var stopAll = await session.StopAllAsync();
        t.Check("STOP ALL sends /stop to /api/v1/chat", canned.Seen.Any(x => x.Method == "POST" && x.PathAndQuery == "/api/v1/chat" && x.Body.Contains("/stop")));
        t.Equal("STOP ALL parses stopped background jobs", 1, stopAll.StoppedBackgroundJobs);
        t.Equal("STOP ALL denies pending approvals", 1, stopAll.DeniedApprovals);
        t.Check("STOP ALL reports honestly when HTTP task-cancel returns 404", stopAll.CancelEndpointMissing && stopAll.RunningUnstoppable == 1);
    }
}
