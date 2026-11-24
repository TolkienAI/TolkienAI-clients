using System.Text.Json;
using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

internal static class WorkBoardTests
{
    public static void Run(T t)
    {
        var bots = new List<Bot>
        {
            new() { Id = "chief", Name = "TolkienAI", IsChief = true },
            new() { Id = "wren", Name = "Wren", Role = "Writer" },
            new() { Id = "ada", Name = "Ada", Role = "Engineer" },
        };

        var tasks = new Dictionary<string, List<CrewTask>>
        {
            ["wren"] = new()
            {
                new CrewTask { Id = "t-1", Status = "queued", Bot = "wren", BotName = "Wren", Title = "Draft changelog", Thread = "th-1", UpdatedAt = "2026-11-24T08:00:00Z" },
                new CrewTask { Id = "t-2", Status = "running", Bot = "wren", BotName = "Wren", Title = "Edit post", Thread = "th-2", UpdatedAt = "2026-11-24T08:10:00Z", Progress = new() { new TaskProgress { Note = "Checking tone" } } },
                new CrewTask { Id = "t-3", Status = "done", Bot = "wren", BotName = "Wren", Title = "Outline notes", Result = "Ready to review", Thread = "th-3", UpdatedAt = "2026-11-24T07:00:00Z" },
            },
            ["ada"] = new()
            {
                new CrewTask { Id = "t-4", Status = "waiting-review", Bot = "ada", BotName = "Ada", Title = "Run migration", Thread = "th-4", ApprovalId = "ap-1", UpdatedAt = "2026-11-24T08:15:00Z" },
                new CrewTask { Id = "t-5", Status = "failed", Bot = "ada", BotName = "Ada", Title = "Build check", Error = "Missing fixture", Thread = "th-5", UpdatedAt = "2026-11-24T07:30:00Z" },
            },
        };

        var review = new List<Approval>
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

        var board = WorkBoardBuilder.Build(bots, tasks, review);
        t.Check("work board: has 4 lanes", board.Lanes.Count == 4, $"got {board.Lanes.Count}");
        t.Check("work board: To do lane has queued task",
            board.Lane(WorkBoardLaneKind.ToDo).Count == 1 && board.Lane(WorkBoardLaneKind.ToDo).Cards[0].TaskId == "t-1");
        t.Check("work board: Working lane has running task with latest progress note",
            board.Lane(WorkBoardLaneKind.Working).Count == 1 && board.Lane(WorkBoardLaneKind.Working).Cards[0].Subtitle == "Checking tone");
        t.Check("work board: Review lane deduplicates waiting-review task already represented by approval",
            board.Lane(WorkBoardLaneKind.Review).Count == 1 && board.Lane(WorkBoardLaneKind.Review).Cards[0].IsApproval && board.Lane(WorkBoardLaneKind.Review).Cards[0].ApprovalId == "ap-1");
        t.Check("work board: Done lane holds done and failed tasks with failure flag",
            board.Lane(WorkBoardLaneKind.Done).Count == 2 && board.Lane(WorkBoardLaneKind.Done).Cards.Any(c => c.TaskId == "t-5" && c.IsFailed));

        var wrenOnly = WorkBoardBuilder.Build(bots, tasks, review, filterBotId: "wren");
        t.Check("work board: bot filter restricts cards across all lanes",
            wrenOnly.TotalCards == 3 && wrenOnly.Lane(WorkBoardLaneKind.Review).Count == 0, $"got {wrenOnly.TotalCards}");

        t.Check("work board: classifies statuses accurately",
            WorkBoardBuilder.ClassifyTaskStatus("queued") == WorkBoardLaneKind.ToDo
            && WorkBoardBuilder.ClassifyTaskStatus("running") == WorkBoardLaneKind.Working
            && WorkBoardBuilder.ClassifyTaskStatus("waiting-review") == WorkBoardLaneKind.Review
            && WorkBoardBuilder.ClassifyTaskStatus("done") == WorkBoardLaneKind.Done);
    }
}
