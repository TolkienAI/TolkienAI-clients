package ai.tolkien.client.api

import kotlinx.serialization.json.JsonNull
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive

/**
 * A bot's settings and the owner's tools, as the served contract writes them down
 * (tolkienai/docs/API-CONTRACT.md, section 10 — branch api-bot-settings). Unknown fields are ignored and
 * missing ones default. A settings section the service did not send is null: the screens then say so,
 * and never fill in a guess.
 */

/** First non-blank string among [keys]. */
internal fun JsonObject.anyStr(vararg keys: String): String = keys.firstNotNullOfOrNull { k -> str(k).takeIf { it.isNotBlank() } } ?: ""

/** A boolean that may be missing: null when none of [keys] is a JSON boolean. */
internal fun JsonObject.optBool(vararg keys: String): Boolean? =
    keys.firstNotNullOfOrNull { k -> (this[k] as? JsonPrimitive)?.takeIf { !it.isString && it !is JsonNull }?.content?.toBooleanStrictOrNull() }

/** The list under the first of [keys] that is an array of objects. */
internal fun JsonObject.anyObjs(vararg keys: String): List<JsonObject> =
    keys.firstNotNullOfOrNull { k -> (this[k] as? kotlinx.serialization.json.JsonArray)?.mapNotNull { it as? JsonObject } } ?: emptyList()

/** A JSON object of booleans, in the service's order. */
internal fun JsonObject.boolMap(key: String): Map<String, Boolean> {
    val m = obj(key) ?: return emptyMap()
    return m.keys.associateWith { m.bool(it) }
}

/** The avatar builder's choices, as the service offers them (identity.options). */
data class LookOptions(
    val styles: List<String>, val shapes: List<String>, val bodies: List<String>, val expressions: List<String>,
    val features: List<String>, val colors: List<String>, val imageTypes: List<String>, val imageMaxBytes: Long,
) {
    companion object {
        fun from(o: JsonObject?): LookOptions? = o?.let {
            LookOptions(it.strList("styles"), it.strList("shapes"), it.strList("bodies"), it.strList("expressions"),
                it.strList("features"), it.strList("colors"), it.strList("image_types"), it.long("image_max_bytes"))
        }
    }
}

/** identity: name, the one-line blurb, the look; [editable] names what may change ("name", "blurb", "avatar"). */
data class IdentitySettings(
    val name: String, val blurb: String, val look: Avatar, val options: LookOptions?,
    val generateAvailable: Boolean, val generateProvider: String, val generateWhy: String, val editable: List<String>,
)

data class SoulSettings(val text: String, val maxChars: Int, val where: String)

/** One brain the bot could run on. [missing] says what the owner has to do when it is not [available]. */
data class BrainChoice(
    val name: String, val label: String, val kind: String, val model: String, val state: String,
    val configured: Boolean, val available: Boolean, val missing: String,
)

data class ModelSettings(
    /** The bot's own brain; null = the chief's default. */
    val brain: String?, val effective: String, val kind: String, val editable: Boolean, val note: String,
    val choices: List<BrainChoice>,
    val reasoningLevel: String? = null,
    val fastMode: Boolean? = null,
    val fastModeSupported: Boolean = true,
) {
    val effectiveReasoningLevel: String get() = ReasoningLevels.normalizeOrDefault(reasoningLevel)
    val hasReasoningFromService: Boolean get() = ReasoningLevels.normalize(reasoningLevel) != null || fastMode != null
}

/** A tool the bot can be given, with the service's words on what runs without asking. */
data class ToolInfo(val name: String, val family: String, val description: String, val policy: String)

data class PermissionSettings(
    val tools: List<String>, val askFirst: List<String>, val editable: Boolean, val available: List<ToolInfo>,
    val commandPolicy: String,
)

data class AccessSettings(
    /** Which doors may hand this bot work: "app", "web". */
    val doors: Map<String, Boolean>,
    /** null = every paired device; else these device ids only. */
    val devices: List<String>?,
    val editable: Boolean, val serviceDoors: Map<String, Boolean>,
    val telegramAvailable: Boolean, val telegramWhy: String,
)

data class VoiceSettings(
    val readAloud: Boolean, val voice: String,
    /** approval_needed, task_done, task_failed. */
    val alerts: Map<String, Boolean>,
    val playbackAvailable: Boolean, val playbackWhy: String,
)

/**
 * GET /api/v1/bots/{id}: the crew card, its tasks and threads, and (from the bot-settings service on)
 * six settings sections. On an older service the sections are null and the card's own fields stand in
 * where they mean the same thing (role = blurb, personality = soul, brain, tools).
 */
data class BotSettings(
    val detail: BotDetail,
    val identity: IdentitySettings?, val soul: SoulSettings?, val model: ModelSettings?,
    val permissions: PermissionSettings?, val access: AccessSettings?, val voice: VoiceSettings?,
) {
    val bot: Bot get() = detail.bot
    /** The look to draw: the card's colour and glyph with the mascot fields the settings carry. */
    val look: Avatar get() = identity?.look ?: bot.avatar
    val blurb: String get() = identity?.blurb ?: bot.role
    val soulText: String get() = soul?.text ?: bot.personality
    val brain: String? get() = if (model != null) model.brain else bot.brain
    val tools: List<String> get() = permissions?.tools ?: bot.tools
    /** The service has the settings endpoints (PUT and the six sections). */
    val modern: Boolean get() = identity != null

    companion object {
        fun from(o: JsonObject): BotSettings {
            val bot = Bot.from(o.obj("bot") ?: JsonObject(emptyMap()))
            val detail = BotDetail(bot, o.objs("tasks").map(CrewTask::from), o.objs("threads").map(::thread))
            val identity = o.obj("identity")?.let { i ->
                val g = i.obj("generate")
                IdentitySettings(i.str("name").ifEmpty { bot.name }, i.str("blurb"),
                    Avatar.from(i.obj("avatar")).let { it.copy(color = it.color.ifBlank { bot.avatar.color }, glyph = it.glyph.ifBlank { bot.avatar.glyph }) },
                    LookOptions.from(i.obj("options")), g?.bool("available") ?: false, g?.str("provider") ?: "", g?.str("why") ?: "",
                    i.strList("editable"))
            }
            val soul = o.obj("soul")?.let { SoulSettings(it.str("text"), it.long("max_chars").toInt(), it.str("where")) }
            val model = o.obj("model")?.let { m ->
                ModelSettings(m.str("brain").ifEmpty { null }, m.str("effective"), m.str("kind"), m.optBool("editable") ?: true, m.str("note"),
                    m.objs("choices").map { c ->
                        BrainChoice(c.str("name"), c.str("label"), c.str("kind"), c.str("model"), c.str("state"),
                            c.optBool("configured") ?: true, c.bool("available"), c.str("missing"))
                    },
                    reasoningLevel = ReasoningLevels.fromJson(m) ?: ReasoningLevels.fromJson(o.obj("bot")),
                    fastMode = m.optBool("fast_mode") ?: o.obj("bot")?.optBool("fast_mode"),
                    fastModeSupported = m.optBool("fast_mode_supported") ?: true)
            }
            val perms = o.obj("permissions")?.let { p ->
                PermissionSettings(p.strList("tools"), p.strList("ask_first"), p.optBool("editable") ?: true,
                    p.objs("available").map { ToolInfo(it.str("name"), it.str("family"), it.str("description"), it.str("policy")) },
                    p.obj("policy")?.str("command_policy") ?: "")
            }
            val access = o.obj("access")?.let { a ->
                val devices = a["devices"]
                AccessSettings(a.boolMap("doors"), if (devices == null || devices is JsonNull) null else a.strList("devices"),
                    a.optBool("editable") ?: true, a.boolMap("service_doors"),
                    a.obj("telegram")?.bool("available") ?: false, a.obj("telegram")?.str("why") ?: "")
            }
            val voice = o.obj("voice")?.let { v ->
                VoiceSettings(v.bool("read_aloud"), v.str("voice"), v.boolMap("alerts"),
                    v.obj("playback")?.bool("available") ?: false, v.obj("playback")?.str("why") ?: "")
            }
            return BotSettings(detail, identity, soul, model, perms, access, voice)
        }

        internal fun thread(it: JsonObject) = BotThread(it.str("id"), it.str("title"), it.str("created_at"), it.str("updated_at"),
            it.long("task_count").toInt(), it.str("status"), it.str("last_task_id"), it.str("preview"))
    }
}

/** Every paired device, or only these. */
data class DeviceRule(val ids: List<String>?)

/**
 * One save (PUT /api/v1/bots/{id}): only the non-null parts are sent, each inside its section.
 * [group] is not a settings field; it goes through PATCH (section 7) as before.
 */
data class BotUpdate(
    val name: String? = null, val blurb: String? = null, val look: Avatar? = null, val group: String? = null,
    val soul: String? = null,
    /** "" = the chief's default brain (sent as JSON null). */
    val brain: String? = null,
    val reasoningLevel: String? = null,
    val fastMode: Boolean? = null,
    val tools: List<String>? = null, val askFirst: List<String>? = null,
    val doors: Map<String, Boolean>? = null, val devices: DeviceRule? = null,
    val readAloud: Boolean? = null, val voice: String? = null, val alerts: Map<String, Boolean>? = null,
) {
    val isEmpty: Boolean get() = this == BotUpdate()
    val putPart: BotUpdate get() = copy(group = null)
}

/** One learned skill. */
data class Skill(
    val name: String, val description: String, val source: String, val enabled: Boolean,
    val addedAt: String = "", val updatedAt: String = "", val bytes: Long = 0,
) {
    companion object {
        fun from(o: JsonObject) = Skill(o.str("name"), o.str("description"), o.str("source"), o.optBool("enabled") ?: true,
            o.str("added_at"), o.str("updated_at"), o.long("bytes"))
    }
}

data class SkillList(val skills: List<Skill>, val how: String)

/** What an import did: the skills it added, the ones it refreshed. */
data class SkillImport(val repo: String, val imported: List<String>, val updated: List<String>)

/** MEMORY.md, a topic file or a daily log. [text] is null when the service did not send it. */
data class MemoryFile(
    val name: String, val size: Long, val modifiedAt: String, val text: String?,
    val maxChars: Int = 0, val where: String = "", val truncated: Boolean = false, val lines: Int = 0,
) {
    companion object {
        /** A topic ({name, file, bytes, updated_at, text?}) or a log ({date, bytes, updated_at, lines, text, truncated}). */
        fun from(o: JsonObject) = MemoryFile(
            name = o.anyStr("name", "date", "file"), size = o.long("bytes").takeIf { it > 0 } ?: o.long("chars"),
            modifiedAt = o.str("updated_at"),
            text = (o["text"] as? JsonPrimitive)?.takeIf { it.isString }?.content,
            maxChars = o.long("max_chars").toInt(), truncated = o.bool("truncated"), lines = o.long("lines").toInt(),
        )
    }
}

data class LogList(val logs: List<MemoryFile>, val how: String)

/** One entry of the memory change history. Undo puts [file] back as it was before it. */
data class MemoryChange(
    val id: String, val at: String, val file: String, val action: String, val by: String,
    val added: Int, val removed: Int, val diff: String, val summary: String, val undoOf: String, val undoneBy: String,
) {
    val undone: Boolean get() = undoneBy.isNotBlank()

    companion object {
        fun from(o: JsonObject) = MemoryChange(
            o.str("id"), o.str("at"), o.str("file"), o.str("action"), o.anyStr("by_name", "by"),
            o.long("added").toInt(), o.long("removed").toInt(), o.str("diff"), o.str("summary"), o.str("undo_of"), o.str("undone_by"),
        )
    }
}

/** One turn in the bot's recent usage. */
data class RecentTurn(val at: String, val session: String, val brain: String, val totalTokens: Long, val costUsd: Double, val known: Boolean)

/** A bot's own bucket in the token counter, by brain, with its latest turns. */
data class BotUsage(
    val sinceReset: Bucket, val allTime: Bucket,
    val byBrain: List<Pair<String, Bucket>> = emptyList(),
    val recent: List<RecentTurn> = emptyList(),
    val sinceResetAt: String = "",
) {
    companion object {
        fun from(o: JsonObject): BotUsage {
            val brains = o.obj("since_reset_by_brain")
            return BotUsage(
                Bucket.from(o.obj("since_reset")), Bucket.from(o.obj("all_time")),
                brains?.keys?.map { it to Bucket.from(brains.obj(it)) } ?: emptyList(),
                o.objs("recent").map {
                    RecentTurn(it.str("at"), it.str("session"), it.str("brain"), it.long("total_tokens"), it.dbl("est_cost_usd"),
                        it.optBool("usage_known") ?: true)
                },
                o.str("since_reset_at"),
            )
        }
    }
}

/**
 * One past conversation or task. A conversation ([isTask] false) is one of the chief's chats; [session]
 * is its id. A task's [session] is its thread.
 */
data class HistoryEntry(
    val isTask: Boolean, val id: String, val title: String, val at: String, val status: String,
    val preview: String, val session: String, val count: Int, val door: String = "",
) {
    companion object {
        /** GET /bots/{id}/history: {conversations, tasks}, merged newest first. */
        fun list(o: JsonObject): List<HistoryEntry> {
            val chats = o.objs("conversations").map {
                HistoryEntry(false, it.str("id"), it.str("preview").ifBlank { it.str("id") }, it.anyStr("updated_at", "created_at"), "",
                    it.str("preview"), it.str("id"), it.long("messages").toInt(), it.str("door"))
            }
            val tasks = o.objs("tasks").map(CrewTask::from).map { t ->
                HistoryEntry(true, t.id, t.title.ifBlank { t.text }, t.finishedAt.ifBlank { t.updatedAt.ifBlank { t.createdAt } }, t.status,
                    (t.result.ifBlank { t.error }).take(200), t.thread, 0, t.door)
            }
            return (chats + tasks).sortedByDescending { ai.tolkien.client.crew.Times.epoch(it.at) }
        }
    }
}

/** A custom /command: typed as /name in any chat; [prompt] has {input} where the rest of the line goes. */
data class CustomCommand(val name: String, val description: String, val prompt: String) {
    companion object {
        fun from(o: JsonObject) = CustomCommand(o.str("name").removePrefix("/"), o.str("description"), o.str("prompt"))
    }
}

/** A workspace file. */
data class LibraryFile(val path: String, val size: Long, val modifiedAt: String) {
    val name: String get() = path.substringAfterLast('/')

    companion object {
        fun from(o: JsonObject) = LibraryFile(o.str("path"), o.long("bytes"), o.str("updated_at"))
    }
}

data class Library(val files: List<LibraryFile>, val truncated: Boolean, val how: String)

/** GET /api/v1/library/file: [text] is null for a file that is not UTF-8 text; [note] says why. */
data class LibraryText(val path: String, val size: Long, val readable: Boolean, val truncated: Boolean, val text: String?, val note: String)

/**
 * When a routine runs: daily at [at], weekly at [at] on [days], every [hours] hours, 5-field [cron],
 * [once] at [at], when a usage limit resets ([brain] = the provider to wait on, null for this engine's own),
 * or [until] [condition] is true, checked every [minutes].
 */
data class Schedule(
    val kind: String, val at: String = "", val days: List<String> = emptyList(), val hours: Int = 0, val cron: String = "",
    val brain: String? = null, val condition: String = "", val minutes: Int = 30,
) {
    companion object {
        val DAYS = listOf("mon", "tue", "wed", "thu", "fri", "sat", "sun")
        fun from(o: JsonObject?) = Schedule(
            o?.str("kind") ?: "",
            o?.str("at") ?: "",
            o?.strList("days") ?: emptyList(),
            (o?.long("hours") ?: 0).toInt(),
            o?.anyStr("cron", "expression") ?: "",
            o?.optStr("brain"),
            o?.str("condition") ?: "",
            if (o?.containsKey("minutes") == true) o.long("minutes").toInt() else 30,
        )
    }
}

/** A routine: a task the service hands a bot on a schedule. [whenText] is the service's own words. */
data class Routine(
    val id: String, val bot: String, val title: String, val text: String, val schedule: Schedule, val whenText: String,
    val enabled: Boolean, val sessionId: String = "", val nextRunAt: String = "", val lastRunAt: String = "",
    val runs: Int = 0, val lastError: String = "",
) {
    companion object {
        fun from(o: JsonObject) = Routine(
            o.str("id"), o.str("bot"), o.str("title"), o.str("text"), Schedule.from(o.obj("schedule")), o.str("when"),
            o.optBool("enabled") ?: true, o.str("session_id"), o.str("next_run_at"), o.str("last_run_at"),
            o.long("runs").toInt(), o.str("last_error"),
        )
    }
}

/** GET /api/v1/routines: the routines and the engine that runs them ([running] null = the service did not say). */
data class RoutineList(val routines: List<Routine>, val running: Boolean?, val how: String)
