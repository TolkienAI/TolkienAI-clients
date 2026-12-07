package ai.tolkien.client.api

import kotlinx.serialization.json.JsonObject

/** Shapes from the served contract (tolkienai/docs/API-CONTRACT.md, v0.5.0; section 7 is the crew). Unknown fields ignored. */

data class PairResult(val nodeId: String, val token: String, val name: String, val capabilities: List<String>)

data class Bucket(
    val turns: Long = 0, val inputTokens: Long = 0, val outputTokens: Long = 0,
    val totalTokens: Long = 0, val estCostUsd: Double = 0.0, val turnsUsageUnknown: Long = 0,
) {
    companion object {
        fun from(o: JsonObject?) = if (o == null) Bucket() else Bucket(
            o.long("turns"), o.long("input_tokens"), o.long("output_tokens"),
            o.long("total_tokens"), o.dbl("est_cost_usd"), o.long("turns_usage_unknown"),
        )
    }
}

data class BrainStatus(
    val name: String, val label: String, val kind: String, val model: String,
    val state: String, val detail: String, val ownerAction: String,
    val supportsVision: Boolean? = null,
) {
    val ready: Boolean get() = state == "ready"
}

data class ServiceStatus(
    val version: String, val startedAt: String, val defaultBrain: String,
    val brains: List<BrainStatus>, val commandPolicy: String, val approvalsPending: Int,
    val doors: Map<String, Boolean>, val pairedNodes: Int,
    val allTime: Bucket, val sinceReset: Bucket,
    /** The chief's tools; a bot's tools are a subset of these. */
    val tools: List<String> = emptyList(),
    /** Each conversation's own bucket (the token counter's "sessions"). */
    val sessions: Map<String, Bucket> = emptyMap(),
    /** The image provider the service names for "Generate with AI", or "" when it names none. */
    val imageProvider: String = "",
) {
    companion object {
        fun from(o: JsonObject): ServiceStatus {
            val brainsObj = o.obj("brains") ?: JsonObject(emptyMap())
            val brains = brainsObj.keys.map { name ->
                val b = brainsObj.obj(name) ?: JsonObject(emptyMap())
                BrainStatus(name, b.str("label"), b.str("kind"), b.str("model"), b.str("state"),
                    b.str("detail"), b.str("owner_action"),
                    supportsVision = b.optBool("supports_vision") ?: b.optBool("vision"))
            }
            val doorsObj = o.obj("doors") ?: JsonObject(emptyMap())
            val usage = o.obj("usage")
            return ServiceStatus(
                version = o.str("version"), startedAt = o.str("started_at"),
                defaultBrain = o.str("default_brain"), brains = brains,
                commandPolicy = o.obj("policy")?.str("command_policy") ?: "",
                approvalsPending = o.long("approvals_pending").toInt(),
                doors = doorsObj.keys.associateWith { doorsObj.bool(it) },
                pairedNodes = o.long("paired_nodes").toInt(),
                allTime = Bucket.from(usage?.obj("all_time")?.obj("total")),
                sinceReset = Bucket.from(usage?.obj("since_reset")?.obj("total")),
                tools = o.strList("tools"),
                sessions = usage?.obj("sessions")?.let { m -> m.keys.associateWith { Bucket.from(m.obj(it)) } } ?: emptyMap(),
                imageProvider = (o.obj("images") ?: o.obj("image_generation"))?.anyStr("provider", "label", "name")
                    ?: o.anyStr("image_provider"),
            )
        }
    }
}

data class Approval(
    val id: String, val status: String, val kind: String, val action: String,
    val whyAsked: String, val agentReason: String, val effects: String,
    val createdAt: String, val expiresAt: String, val expiresEpoch: Double,
    val session: String, val door: String, val brain: String,
    val decidedBy: String, val jobId: String,
    val createdEpoch: Double = 0.0, val turnId: String = "", val decidedAt: String = "", val decisionNote: String = "",
    /** The bot whose task asked, when a bot's task did (GET /approvals carries the id; /review the whole bot). */
    val botId: String = "", val taskId: String = "",
) {
    val pending: Boolean get() = status == "pending"
    val isBuildMerge: Boolean get() = kind == "build_merge"
    /** Approved in any of its later states: the yes was given. */
    val wasApproved: Boolean get() = status == "approved" || status == "running" || status == "done"

    companion object {
        fun from(o: JsonObject) = Approval(
            o.str("id"), o.str("status"), o.str("kind"), o.str("action"),
            o.str("why_asked"), o.str("agent_reason"), o.str("effects"),
            o.str("created_at"), o.str("expires_at"), o.dbl("expires_epoch"),
            o.str("session"), o.str("door"), o.str("brain"),
            o.str("decided_by"), o.str("job_id"),
            o.dbl("created_epoch"), o.str("turn_id"), o.str("decided_at"), o.str("decision_note"),
            botId = o.obj("bot")?.str("id") ?: o.str("bot"),
            taskId = o.obj("task")?.str("id") ?: o.str("task_id"),
        )
    }
}

/** Reply to approve/deny. [mergeNote] is set for build_merge approvals (the contract's `merge` object). */
data class Decision(val approval: Approval, val mergeStarted: Boolean?, val mergeNote: String)

data class ToolUse(val tool: String, val status: String, val action: String)

data class ChatReply(
    val turnId: String, val brain: String, val model: String, val text: String, val status: String,
    val note: String, val toolsUsed: List<ToolUse>, val turn: Bucket, val session: Bucket,
    val reminder: String,
    /** Set when the chief handed the message to a bot instead of answering (no brain was called). */
    val task: CrewTask? = null, val bot: Bot? = null,
    /** The service's own word on a private-mode turn: true = it was Q&A only; null = it did not say. */
    val privateHonoured: Boolean? = null,
    val reasoningLevel: String? = null,
    val fastMode: Boolean? = null,
)

data class HistoryMessage(
    val fromOwner: Boolean, val text: String, val at: String, val brain: String,
    val turnId: String = "", val status: String = "",
    /** "crew_report" marks the chief's report on a bot's finished task; then [taskId] and [bot] are set. */
    val kind: String = "", val taskId: String = "", val bot: String = "",
) {
    val isCrewReport: Boolean get() = kind == "crew_report"
}

data class NodeInfo(val id: String, val name: String, val platform: String, val capabilities: List<String>)

// ---- The crew (served contract, section 7; service 0.5.0) ----

/**
 * How a bot looks; the app draws it. [color] + [glyph] is the card avatar every service has. From the
 * bot-settings service on, GET /bots/{id} adds the look: [style] is what to draw — "glyph" (the letter
 * tile), "mascot" ([body] with an [expression] and [features] ink, inside [shape]) or "image" (the
 * uploaded picture, fetched with the token from [imageUrl]; [imageStamp] changes when it is replaced).
 */
data class Avatar(
    val color: String, val glyph: String,
    val style: String = "", val shape: String = "", val body: String = "", val expression: String = "", val features: String = "",
    val imageUrl: String = "", val imageStamp: String = "",
) {
    val isMascot: Boolean get() = style == "mascot" && body.isNotBlank()
    val hasImage: Boolean get() = style == "image" && imageUrl.isNotBlank()
    /** The key an uploaded picture is cached under on this phone. */
    val imageKey: String get() = "$imageUrl#$imageStamp"

    companion object {
        fun from(o: JsonObject?): Avatar {
            if (o == null) return Avatar("", "")
            val image = o.obj("image")
            return Avatar(o.str("color"), o.str("glyph"), o.str("style"), o.str("shape"), o.str("body"), o.str("expression"),
                o.str("features"), image?.str("url") ?: "", image?.anyStr("updated_at", "bytes") ?: "")
        }
    }
}

data class LastActivity(val at: String, val taskId: String, val status: String, val preview: String)

data class TaskCounts(val queued: Int = 0, val running: Int = 0, val waitingReview: Int = 0, val done: Int = 0, val failed: Int = 0) {
    val open: Int get() = queued + running + waitingReview
    val total: Int get() = open + done + failed

    companion object {
        fun from(o: JsonObject?) = if (o == null) TaskCounts() else TaskCounts(
            o.long("queued").toInt(), o.long("running").toInt(), o.long("waiting-review").toInt(),
            o.long("done").toInt(), o.long("failed").toInt())
    }
}

/**
 * The card's avatar, plus the look when the card carries one (the bot-settings service adds a "look"
 * beside "avatar": style, shape, body, expression, features, and whether a picture is stored).
 */
private fun withCardLook(o: JsonObject): Avatar {
    val a = Avatar.from(o.obj("avatar"))
    val look = o.obj("look") ?: return a
    val hasPicture = look.bool("image")
    return a.copy(style = look.str("style"), shape = look.str("shape"), body = look.str("body"), expression = look.str("expression"),
        features = look.str("features"),
        imageUrl = if (hasPicture) "/api/v1/bots/${o.str("id")}/avatar" else "", imageStamp = if (hasPicture) look.str("image_updated_at") else "")
}

/** One bot card. The chief is always the first one: id "chief", [isChief] true. */
data class Bot(
    val id: String, val name: String, val role: String, val isChief: Boolean, val group: String,
    val avatar: Avatar,
    /** idle | queued | working | waiting-review */
    val status: String,
    /** The bot's own preference; null means the chief's default brain. */
    val brain: String?, val brainEffective: String, val brainKind: String,
    val tools: List<String>,
    /** Only on the detail reply (GET /bots/{id}, create, edit); empty on list cards. */
    val personality: String,
    val lastActivity: LastActivity?, val threadCount: Int, val tasks: TaskCounts,
    val usageSinceReset: Bucket, val usageAllTime: Bucket,
    val createdAt: String, val updatedAt: String,
    val reasoningLevel: String? = null,
    val fastMode: Boolean? = null,
    val paused: Boolean = false,
    /** Which basic abilities (the "web family" and any others the service reports) are on for this bot. */
    val abilities: Map<String, Boolean> = emptyMap(),
    /** True for a bot (never the chief) that has never completed a task yet: show the one-time setup card. */
    val firstRun: Boolean = false,
) {
    val effectiveReasoningLevel: String get() = ReasoningLevels.normalizeOrDefault(reasoningLevel)
    val isPaused: Boolean get() = paused || status.equals("paused", ignoreCase = true)

    companion object {
        fun from(o: JsonObject): Bot {
            val last = o.obj("last_activity")
            val usage = o.obj("usage")
            return Bot(
                id = o.str("id"), name = o.str("name"), role = o.str("role"), isChief = o.bool("is_chief"),
                group = o.str("group"), avatar = withCardLook(o), status = o.str("status", "idle"),
                brain = o.str("brain").ifEmpty { null }, brainEffective = o.str("brain_effective"),
                brainKind = o.str("brain_kind"), tools = o.strList("tools"), personality = o.str("personality"),
                lastActivity = last?.let { LastActivity(it.str("at"), it.str("task_id"), it.str("status"), it.str("preview")) },
                threadCount = o.long("thread_count").toInt(), tasks = TaskCounts.from(o.obj("tasks")),
                usageSinceReset = Bucket.from(usage?.obj("since_reset")), usageAllTime = Bucket.from(usage?.obj("all_time")),
                createdAt = o.str("created_at"), updatedAt = o.str("updated_at"),
                reasoningLevel = ReasoningLevels.fromJson(o),
                fastMode = o.optBool("fast_mode"),
                paused = o.bool("paused") || o.str("status").equals("paused", ignoreCase = true),
                abilities = o.boolMap("abilities"),
                firstRun = o.bool("first_run"),
            )
        }

        /** What an app shows when the service is older than 0.5.0: the chief alone. */
        fun chiefOnly() = Bot("chief", "TolkienAI", "the chief", true, "", Avatar("#6fb39f", "T"), "idle", null, "", "",
            emptyList(), "", null, 0, TaskCounts(), Bucket(), Bucket(), "", "",
            abilities = emptyMap(), firstRun = false)
    }
}

/** [crewAvailable] is false when the service has no /api/v1/bots (older than 0.5.0). */
data class BotList(val bots: List<Bot>, val reviewCount: Int, val crewAvailable: Boolean = true)

data class BotThread(
    val id: String, val title: String, val createdAt: String, val updatedAt: String,
    val taskCount: Int, val status: String, val lastTaskId: String, val preview: String,
)

data class TaskProgress(val at: String, val note: String)

data class CrewTask(
    val id: String,
    /** queued | running | waiting-review | done | failed */
    val status: String,
    val bot: String, val botName: String, val title: String, val text: String,
    val owner: String, val by: String, val how: String, val routing: String, val door: String,
    val thread: String, val originSession: String,
    val createdAt: String, val startedAt: String, val finishedAt: String, val updatedAt: String,
    val approvalId: String, val progress: List<TaskProgress>,
    val result: String, val error: String, val note: String,
    val brain: String, val model: String, val toolsUsed: List<ToolUse>,
    val totalTokens: Long, val estCostUsd: Double, val report: String,
) {
    val open: Boolean get() = status == "queued" || status == "running" || status == "waiting-review"

    companion object {
        fun from(o: JsonObject) = CrewTask(
            o.str("id"), o.str("status"), o.str("bot"), o.str("bot_name"), o.str("title"), o.str("text"),
            o.str("owner"), o.str("by"), o.str("how"), o.str("routing"), o.str("door"),
            o.str("thread"), o.str("origin_session"),
            o.str("created_at"), o.str("started_at"), o.str("finished_at"), o.str("updated_at"),
            o.str("approval_id"), o.objs("progress").map { TaskProgress(it.str("at"), it.str("note")) },
            o.str("result"), o.str("error"), o.str("note"), o.str("brain"), o.str("model"),
            o.objs("tools_used").map { ToolUse(it.str("tool"), it.str("status"), it.str("action")) },
            o.long("total_tokens"), o.dbl("est_cost_usd"), o.str("report"),
        )
    }
}

/** GET /api/v1/bots/{id}: the bot with its personality, its tasks (newest first) and its threads. */
data class BotDetail(val bot: Bot, val tasks: List<CrewTask>, val threads: List<BotThread>)

/** The reply to assigning a task: queued at once, before any brain is called. [chief] names the bot. */
data class TaskAssigned(val task: CrewTask, val chief: String, val bot: Bot)

/** One item of GET /api/v1/review: a pending approval, who asked, and for which task. */
data class ReviewItem(
    val approval: Approval, val botId: String, val botName: String, val botAvatar: Avatar?, val botIsChief: Boolean,
    val taskId: String, val taskTitle: String, val taskStatus: String,
) {
    companion object {
        fun from(o: JsonObject): ReviewItem {
            val bot = o.obj("bot")
            val task = o.obj("task")
            return ReviewItem(
                Approval.from(o), bot?.str("id") ?: "", bot?.str("name") ?: "",
                bot?.obj("avatar")?.let(Avatar::from), bot?.bool("is_chief") ?: false,
                task?.str("id") ?: "", task?.str("title") ?: "", task?.str("status") ?: "",
            )
        }
    }
}

/**
 * The fields of a bot the owner can set (POST /bots, PATCH /bots/{id}). A null field is left out of
 * the request: on create the server picks its default, on edit the field is not changed.
 * [brain] is special: "" means "the chief's default brain" and is sent as JSON null.
 */
data class BotFields(
    val name: String? = null, val role: String? = null, val avatarColor: String? = null, val avatarGlyph: String? = null,
    val personality: String? = null, val brain: String? = null, val tools: List<String>? = null, val group: String? = null,
) {
    val isEmpty: Boolean get() = this == BotFields()
}

// ---- Rooms (tolkienai/router/rooms.py + web/router_routes.py): a named group chat with a member-bot
// list, a mode (manual | auto) and a lead (always the Chief, id "chief"). GET needs "chat"; create/
// edit/delete need "approvals" — the service answers 403 for a device that lacks it, surfaced as any
// other ApiException. [members] never includes the lead. ----

data class Room(
    val id: String, val name: String, val members: List<String>,
    /** manual | auto */
    val mode: String, val lead: String, val createdAt: String,
) {
    val isAuto: Boolean get() = mode.equals("auto", ignoreCase = true)

    companion object {
        fun from(o: JsonObject) = Room(
            o.str("id"), o.str("name"), o.strList("members"),
            o.str("mode", "manual"), o.str("lead", "chief"), o.str("created_at"),
        )
    }
}

/**
 * Who answered a room message, and why: [how] is one of mention | task | auto | lead (never raises; an
 * unreachable decision layer or no clear fit falls back to the lead). The server never echoes the
 * message itself — [said] is only the chief's own statement about a hand-off (set when [how] isn't
 * "lead"); show the locally-typed message, not [said], as what was sent. [task] is set when the room's
 * /task routing created a task.
 */
data class RoomMessageResult(
    val bot: String, val name: String, val how: String, val why: String,
    val said: String?, val task: CrewTask?,
) {
    companion object {
        fun from(o: JsonObject) = RoomMessageResult(
            o.str("answered_by"), o.str("name"), o.str("how"), o.str("why"),
            o.optStr("said"), o.obj("task")?.let(CrewTask::from),
        )
    }
}
