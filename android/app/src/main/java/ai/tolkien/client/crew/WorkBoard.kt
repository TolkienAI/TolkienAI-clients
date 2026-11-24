package ai.tolkien.client.crew

import ai.tolkien.client.api.Bot
import ai.tolkien.client.api.CrewTask
import ai.tolkien.client.api.ReviewItem

enum class WorkBoardLaneKind(val title: String, val emptyHint: String) {
    ToDo("To do", "No queued tasks right now."),
    Working("Working", "No bots actively working right now."),
    Review("Review", "Nothing waiting for your yes."),
    Done("Done", "Completed tasks will appear here."),
}

/** One card on the Work Board: either a crew task or a pending approval from the review queue. */
data class WorkBoardCard(
    val id: String,
    val lane: WorkBoardLaneKind,
    val title: String,
    val subtitle: String,
    val botId: String,
    val botName: String,
    val statusLabel: String,
    val isFailed: Boolean,
    val isApproval: Boolean,
    val approvalId: String? = null,
    val taskId: String? = null,
    val threadId: String? = null,
    val sortEpoch: Double = 0.0,
    val timeLabel: String = "",
)

data class WorkBoardLane(
    val kind: WorkBoardLaneKind,
    val title: String,
    val emptyHint: String,
    val cards: List<WorkBoardCard>,
) {
    val count: Int get() = cards.size
}

data class WorkBoardSnapshot(
    val lanes: List<WorkBoardLane>,
    val totalCards: Int,
    val filterBotId: String?,
) {
    fun lane(kind: WorkBoardLaneKind): WorkBoardLane = lanes.first { it.kind == kind }
}

/**
 * Pure builder grouping crew tasks (from GET /api/v1/bots/{id}) and pending review items
 * (from GET /api/v1/review) into four Work Board lanes: To do, Working, Review, Done.
 */
object WorkBoardBuilder {
    const val MAX_DONE_CARDS = 40

    fun classifyTaskStatus(status: String?): WorkBoardLaneKind = when ((status ?: "").trim().lowercase()) {
        "queued", "todo", "pending" -> WorkBoardLaneKind.ToDo
        "running", "working", "in_progress", "in-progress" -> WorkBoardLaneKind.Working
        "waiting-review", "waiting_review", "review", "needs-review" -> WorkBoardLaneKind.Review
        else -> WorkBoardLaneKind.Done
    }

    fun build(
        bots: List<Bot>,
        tasksByBot: Map<String, List<CrewTask>>,
        reviewQueue: List<ReviewItem>,
        filterBotId: String? = null,
    ): WorkBoardSnapshot {
        val botById = bots.associateBy { it.id.lowercase() }
        val normalizedFilter = filterBotId?.trim()?.takeIf { it.isNotEmpty() }

        val todo = mutableListOf<WorkBoardCard>()
        val working = mutableListOf<WorkBoardCard>()
        val review = mutableListOf<WorkBoardCard>()
        val done = mutableListOf<WorkBoardCard>()

        val reviewTaskIds = mutableSetOf<String>()
        val seenApprovalIds = mutableSetOf<String>()

        for (item in reviewQueue) {
            val aid = item.approval.id
            if (aid.isBlank() || !seenApprovalIds.add(aid.lowercase())) continue
            val botId = item.botId.ifBlank { item.approval.botId }
            if (normalizedFilter != null && !botId.equals(normalizedFilter, ignoreCase = true)) continue

            val botName = item.botName.ifBlank {
                botById[botId.lowercase()]?.name ?: botId.ifBlank { "TolkienAI" }
            }
            if (item.taskId.isNotBlank()) reviewTaskIds.add(item.taskId.lowercase())

            val title = item.taskTitle.ifBlank {
                item.approval.action.ifBlank { "Waiting for approval" }
            }
            val subtitle = item.approval.action.ifBlank {
                item.approval.whyAsked.ifBlank { "Needs your approval to continue" }
            }
            val epoch: Double = if (item.approval.createdEpoch > 0.0) item.approval.createdEpoch
                else Times.epoch(item.approval.createdAt)

            review += WorkBoardCard(
                id = "approval:$aid",
                lane = WorkBoardLaneKind.Review,
                title = clip(title, 90),
                subtitle = clip(subtitle, 140),
                botId = botId,
                botName = botName,
                statusLabel = "Needs yes \u00b7 ${item.approval.kind}",
                isFailed = false,
                isApproval = true,
                approvalId = aid,
                taskId = item.taskId.ifBlank { null },
                threadId = null,
                sortEpoch = epoch,
                timeLabel = if (epoch > 0.0) Times.short(epoch) else "",
            )
        }

        val seenTaskIds = mutableSetOf<String>()
        for ((botIdKey, list) in tasksByBot) {
            if (normalizedFilter != null && !botIdKey.equals(normalizedFilter, ignoreCase = true)) continue
            val bot = botById[botIdKey.lowercase()]
            for (task in list) {
                if (task.id.isBlank() || !seenTaskIds.add(task.id.lowercase())) continue
                val lane = classifyTaskStatus(task.status)
                if (lane == WorkBoardLaneKind.Review && task.id.lowercase() in reviewTaskIds) continue

                val resolvedBotId = task.bot.ifBlank { botIdKey }
                val botName = task.botName.ifBlank { bot?.name ?: resolvedBotId.ifBlank { "TolkienAI" } }
                val title = task.title.ifBlank { task.text.ifBlank { "Task ${task.id}" } }
                val subtitle = buildTaskSubtitle(task, lane)
                val isFailed = task.status.equals("failed", ignoreCase = true)
                val statusLabel = when (lane) {
                    WorkBoardLaneKind.ToDo -> "Queued"
                    WorkBoardLaneKind.Working -> "Running"
                    WorkBoardLaneKind.Review -> "Waiting review"
                    WorkBoardLaneKind.Done -> when {
                        isFailed -> "Failed"
                        task.status.equals("cancelled", ignoreCase = true) -> "Cancelled"
                        else -> "Done"
                    }
                }
                val ts = task.updatedAt.ifBlank { task.finishedAt.ifBlank { task.startedAt.ifBlank { task.createdAt } } }
                val epoch = Times.epoch(ts)
                val card = WorkBoardCard(
                    id = "task:${task.id}",
                    lane = lane,
                    title = clip(title, 90),
                    subtitle = clip(subtitle, 140),
                    botId = resolvedBotId,
                    botName = botName,
                    statusLabel = statusLabel,
                    isFailed = isFailed,
                    isApproval = false,
                    approvalId = task.approvalId.ifBlank { null },
                    taskId = task.id,
                    threadId = task.thread.ifBlank { null },
                    sortEpoch = epoch,
                    timeLabel = if (epoch > 0.0) Times.short(epoch) else "",
                )
                when (lane) {
                    WorkBoardLaneKind.ToDo -> todo += card
                    WorkBoardLaneKind.Working -> working += card
                    WorkBoardLaneKind.Review -> review += card
                    WorkBoardLaneKind.Done -> done += card
                }
            }
        }

        val cmp = compareByDescending<WorkBoardCard> { it.sortEpoch }.thenBy { it.id }
        val todoSorted = todo.sortedWith(cmp)
        val workingSorted = working.sortedWith(cmp)
        val reviewSorted = review.sortedWith(cmp)
        val doneSorted = done.sortedWith(cmp).take(MAX_DONE_CARDS)

        val lanes = listOf(
            WorkBoardLane(WorkBoardLaneKind.ToDo, WorkBoardLaneKind.ToDo.title, WorkBoardLaneKind.ToDo.emptyHint, todoSorted),
            WorkBoardLane(WorkBoardLaneKind.Working, WorkBoardLaneKind.Working.title, WorkBoardLaneKind.Working.emptyHint, workingSorted),
            WorkBoardLane(WorkBoardLaneKind.Review, WorkBoardLaneKind.Review.title, WorkBoardLaneKind.Review.emptyHint, reviewSorted),
            WorkBoardLane(WorkBoardLaneKind.Done, WorkBoardLaneKind.Done.title, WorkBoardLaneKind.Done.emptyHint, doneSorted),
        )
        return WorkBoardSnapshot(
            lanes = lanes,
            totalCards = todoSorted.size + workingSorted.size + reviewSorted.size + doneSorted.size,
            filterBotId = normalizedFilter,
        )
    }

    private fun buildTaskSubtitle(task: CrewTask, lane: WorkBoardLaneKind): String {
        if (lane == WorkBoardLaneKind.Working && task.progress.isNotEmpty()) {
            val note = task.progress.last().note
            if (note.isNotBlank()) return note
        }
        return task.error.ifBlank { task.result.ifBlank { task.note.ifBlank { task.text } } }
    }

    private fun clip(text: String, max: Int): String {
        val single = text.trim().split(Regex("\\s+")).filter { it.isNotBlank() }.joinToString(" ")
        return if (single.length <= max) single else single.take(max - 1) + "\u2026"
    }
}
