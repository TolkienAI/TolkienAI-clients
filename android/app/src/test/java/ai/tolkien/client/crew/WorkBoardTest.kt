package ai.tolkien.client.crew

import ai.tolkien.client.api.Approval
import ai.tolkien.client.api.Avatar
import ai.tolkien.client.api.Bot
import ai.tolkien.client.api.Bucket
import ai.tolkien.client.api.CrewTask
import ai.tolkien.client.api.ReviewItem
import ai.tolkien.client.api.TaskCounts
import ai.tolkien.client.api.TaskProgress
import org.testng.annotations.Test
import kotlin.test.assertEquals
import kotlin.test.assertTrue

class WorkBoardTest {
    private fun bot(
        id: String,
        name: String,
        role: String,
        chief: Boolean,
        group: String,
        color: String,
        glyph: String,
        status: String,
    ) = Bot(
        id, name, role, chief, group, Avatar(color, glyph), status, null, "gemini", "standard",
        emptyList(), "", null, 0, TaskCounts(), Bucket(), Bucket(), "", "",
    )

    private fun task(
        id: String,
        status: String,
        bot: String,
        botName: String,
        title: String,
        updatedAt: String = "2026-11-24T08:00:00Z",
        progress: List<TaskProgress> = emptyList(),
        result: String = "",
        error: String = "",
    ) = CrewTask(
        id = id, status = status, bot = bot, botName = botName, title = title, text = title,
        owner = "owner", by = "owner", how = "direct", routing = "direct", door = "android",
        thread = "th-$id", originSession = "", createdAt = updatedAt, startedAt = updatedAt,
        finishedAt = "", updatedAt = updatedAt, approvalId = "", progress = progress,
        result = result, error = error, note = "", brain = "", model = "",
        toolsUsed = emptyList(), totalTokens = 0, estCostUsd = 0.0, report = "",
    )

    @Test
    fun groupsTasksAndReviewIntoFourLanesAndDeduplicates() {
        val bots = listOf(
            bot("chief", "TolkienAI", "chief", true, "", "#C49A3D", "T", "idle"),
            bot("wren", "Wren", "Writer", false, "Writing", "#6D9B7E", "W", "working"),
            bot("ada", "Ada", "Engineer", false, "Apps", "#C49A3D", "A", "waiting-review"),
        )
        val tasksByBot = mapOf(
            "wren" to listOf(
                task("t-1", "queued", "wren", "Wren", "Draft notes"),
                task("t-2", "running", "wren", "Wren", "Edit post", progress = listOf(TaskProgress("2026-11-24T08:10:00Z", "Checking intro"))),
                task("t-3", "done", "wren", "Wren", "Published draft", result = "Saved"),
            ),
            "ada" to listOf(
                task("t-4", "waiting-review", "ada", "Ada", "Run migration"),
                task("t-5", "failed", "ada", "Ada", "Build check", error = "Missing fixture"),
            ),
        )
        val review = listOf(
            ReviewItem(
                approval = Approval(
                    id = "ap-1", status = "pending", kind = "command", action = "dotnet ef update",
                    whyAsked = "needs yes", agentReason = "", effects = "",
                    createdAt = "2026-11-24T08:15:00Z", expiresAt = "", expiresEpoch = 0.0,
                    session = "th-t-4", door = "app", brain = "gemini",
                    decidedBy = "", jobId = "", botId = "ada", taskId = "t-4",
                ),
                botId = "ada", botName = "Ada", botAvatar = null, botIsChief = false,
                taskId = "t-4", taskTitle = "Run migration", taskStatus = "waiting-review",
            ),
        )

        val board = WorkBoardBuilder.build(bots, tasksByBot, review)
        assertEquals(4, board.lanes.size)
        assertEquals(1, board.lane(WorkBoardLaneKind.ToDo).count)
        assertEquals(1, board.lane(WorkBoardLaneKind.Working).count)
        assertEquals("Checking intro", board.lane(WorkBoardLaneKind.Working).cards.first().subtitle)
        assertEquals(1, board.lane(WorkBoardLaneKind.Review).count)
        assertTrue(board.lane(WorkBoardLaneKind.Review).cards.first().isApproval)
        assertEquals(2, board.lane(WorkBoardLaneKind.Done).count)
        assertTrue(board.lane(WorkBoardLaneKind.Done).cards.any { it.taskId == "t-5" && it.isFailed })

        val wrenOnly = WorkBoardBuilder.build(bots, tasksByBot, review, filterBotId = "wren")
        assertEquals(3, wrenOnly.totalCards)
        assertEquals(0, wrenOnly.lane(WorkBoardLaneKind.Review).count)
    }
}
