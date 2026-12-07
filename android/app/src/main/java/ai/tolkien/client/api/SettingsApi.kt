package ai.tolkien.client.api

import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonNull
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive

/**
 * A bot's settings and files, /commands, the library and routines: the served contract, section 10
 * (tolkienai/docs/API-CONTRACT.md on branch api-bot-settings). Paths and bodies are exactly as written
 * there. A service from before that section answers [ApiException.isMissingEndpoint]; callers say so.
 */

private val EMPTY = JsonObject(emptyMap())
private fun o(vararg pairs: Pair<String, JsonElement>) = JsonObject(linkedMapOf(*pairs))
private fun strs(l: List<String>) = JsonArray(l.map(::JsonPrimitive))
private fun bools(m: Map<String, Boolean>) = JsonObject(m.mapValues { JsonPrimitive(it.value) })
private fun ApiClient.bot(id: String) = "/api/v1/bots/${enc(id)}"

suspend fun ApiClient.botSettings(token: String, id: String): BotSettings = BotSettings.from(call("GET", bot(id), token, null))

/** The look as PUT takes it: colour and glyph (the card's) plus style, shape, body, expression, features. */
internal fun lookJson(l: Avatar): JsonObject {
    val m = linkedMapOf<String, JsonElement>("color" to JsonPrimitive(l.color), "glyph" to JsonPrimitive(l.glyph))
    if (l.style.isNotBlank()) m["style"] = JsonPrimitive(l.style)
    for ((k, v) in listOf("shape" to l.shape, "body" to l.body, "expression" to l.expression, "features" to l.features))
        if (v.isNotBlank()) m[k] = JsonPrimitive(v)
    return JsonObject(m)
}

/** The PUT body: each changed part inside its section, nothing else. */
internal fun updateBody(u: BotUpdate): JsonObject {
    val body = linkedMapOf<String, JsonElement>()
    val identity = linkedMapOf<String, JsonElement>()
    u.name?.let { identity["name"] = JsonPrimitive(it) }
    u.blurb?.let { identity["blurb"] = JsonPrimitive(it) }
    u.look?.let { identity["avatar"] = lookJson(it) }
    if (identity.isNotEmpty()) body["identity"] = JsonObject(identity)
    u.soul?.let { body["soul"] = o("text" to JsonPrimitive(it)) }
    val model = linkedMapOf<String, JsonElement>()
    u.brain?.let { model["brain"] = if (it.isEmpty()) JsonNull else JsonPrimitive(it) }
    ReasoningLevels.normalize(u.reasoningLevel)?.let { model["reasoning_level"] = JsonPrimitive(it) }
    u.fastMode?.let { model["fast_mode"] = JsonPrimitive(it) }
    if (model.isNotEmpty()) body["model"] = JsonObject(model)
    val perms = linkedMapOf<String, JsonElement>()
    u.tools?.let { perms["tools"] = strs(it) }
    u.askFirst?.let { perms["ask_first"] = strs(it) }
    if (perms.isNotEmpty()) body["permissions"] = JsonObject(perms)
    val access = linkedMapOf<String, JsonElement>()
    u.doors?.let { access["doors"] = bools(it) }
    u.devices?.let { access["devices"] = it.ids?.let(::strs) ?: JsonNull }
    if (access.isNotEmpty()) body["access"] = JsonObject(access)
    val voice = linkedMapOf<String, JsonElement>()
    u.readAloud?.let { voice["read_aloud"] = JsonPrimitive(it) }
    u.voice?.let { voice["voice"] = JsonPrimitive(it) }
    u.alerts?.let { voice["alerts"] = bools(it) }
    if (voice.isNotEmpty()) body["voice"] = JsonObject(voice)
    return JsonObject(body)
}

/**
 * Save part of a bot's settings. The group is not a settings field and goes through PATCH (section 7);
 * the rest goes in one PUT. A service from before PUT (405) still takes, through PATCH, the fields the
 * crew already had — name, the blurb (its "role"), colour and glyph, the soul (its "personality", up
 * to 2,000), brain and tools; anything only PUT can store is refused with the reason, before anything
 * is written.
 */
suspend fun ApiClient.saveBot(token: String, id: String, u: BotUpdate): BotSettings {
    val put = u.putPart
    if (put.isEmpty) {
        u.group?.let { editBot(token, id, BotFields(group = it)) }
        return botSettings(token, id)
    }
    try {
        val saved = BotSettings.from(call("PUT", bot(id), token, updateBody(put)))
        if (u.group == null) return saved
        editBot(token, id, BotFields(group = u.group))
        return botSettings(token, id)
    } catch (e: ApiException) {
        if (!e.isMissingEndpoint) throw e
    }
    val look = u.look
    val needsPut = buildList {
        if (look != null && (look.style == "mascot" || look.style == "image")) add("a mascot or picture")
        if (u.askFirst?.isNotEmpty() == true) add("which tools ask you first")
        if (u.doors != null || u.devices != null) add("access (doors and devices)")
        if (u.readAloud != null || u.voice != null || u.alerts != null) add("voice and alerts")
        if (u.reasoningLevel != null || u.fastMode != null) add("reasoning level and fast mode")
        if ((u.soul?.length ?: 0) > 2000) add("a soul longer than 2,000 characters")
    }
    if (needsPut.isNotEmpty()) throw ApiException(405, "not_supported",
        "Your TolkienAI service is older than this app: it cannot store ${needsPut.joinToString(", ")} yet " +
            "(it has no PUT /api/v1/bots/{id}; restart it on the bot-settings version). Nothing was saved.")
    editBot(token, id, BotFields(name = u.name, role = u.blurb, avatarColor = look?.color?.ifBlank { null },
        avatarGlyph = look?.glyph?.ifBlank { null }, personality = u.soul, brain = u.brain, tools = u.tools, group = u.group))
    return botSettings(token, id)
}

/** Per-chat reasoning override & Fast mode. Older services without this endpoint return 404/405/501 and are ignored gracefully. */
suspend fun ApiClient.setSessionReasoning(
    token: String, sessionId: String, reasoningLevel: String?, fastMode: Boolean?,
): Boolean {
    val body = linkedMapOf<String, JsonElement>()
    val norm = ReasoningLevels.normalize(reasoningLevel)
    body["reasoning_level"] = if (norm != null) JsonPrimitive(norm) else JsonNull
    if (fastMode != null) body["fast_mode"] = JsonPrimitive(fastMode)
    return try {
        call("PUT", "/api/v1/sessions/${enc(sessionId)}/reasoning", token, JsonObject(body))
        true
    } catch (e: ApiException) {
        if (e.isMissingEndpoint) false else throw e
    }
}

// ---- the uploaded picture ----

/** PUT /bots/{id}/avatar with the picture's bytes (PNG, JPEG, GIF or WebP; at most 196,608). The look becomes "image". */
suspend fun ApiClient.uploadAvatar(token: String, id: String, bytes: ByteArray): BotSettings =
    BotSettings.from(call("PUT", "${bot(id)}/avatar", token,
        o("image" to JsonPrimitive(java.util.Base64.getEncoder().encodeToString(bytes)))))

suspend fun ApiClient.removeAvatar(token: String, id: String): BotSettings =
    BotSettings.from(call("DELETE", "${bot(id)}/avatar", token, null))

/** The picture itself; [url] is the avatar's own address ("/api/v1/bots/<id>/avatar"). */
suspend fun ApiClient.avatarBytes(token: String, url: String): ByteArray {
    require(url.startsWith("/api/v1/bots/") && url.endsWith("/avatar")) { "Not an avatar address." }
    return callBytes(url, token)
}

// ---- skills ----

suspend fun ApiClient.skills(token: String, botId: String): SkillList {
    val r = call("GET", "${bot(botId)}/skills", token, null)
    return SkillList(r.objs("skills").map(Skill::from), r.str("how"))
}

/** A skill's SKILL.md. */
suspend fun ApiClient.skillText(token: String, botId: String, name: String): String =
    call("GET", "${bot(botId)}/skills/${enc(name)}", token, null).obj("skill")?.str("text") ?: ""

suspend fun ApiClient.setSkillEnabled(token: String, botId: String, name: String, enabled: Boolean) {
    call("PUT", "${bot(botId)}/skills/${enc(name)}", token, o("enabled" to JsonPrimitive(enabled)))
}

/** "owner/repo", "owner/repo/path" or a github.com address. */
suspend fun ApiClient.importSkills(token: String, botId: String, repo: String): SkillImport {
    val r = call("POST", "${bot(botId)}/skills/import", token, o("repo" to JsonPrimitive(repo.trim())))
    return SkillImport(r.str("repo"), r.objs("imported").map { it.str("name") }, r.objs("updated").map { it.str("name") })
}

suspend fun ApiClient.deleteSkill(token: String, botId: String, name: String) {
    call("DELETE", "${bot(botId)}/skills/${enc(name)}", token, null)
}

// ---- memory ----

suspend fun ApiClient.memory(token: String, botId: String): MemoryFile {
    val r = call("GET", "${bot(botId)}/memory", token, null)
    return MemoryFile(r.str("file").ifEmpty { "MEMORY.md" }, r.long("chars"), r.str("updated_at"), r.str("text"),
        r.long("max_chars").toInt(), r.str("where"))
}

suspend fun ApiClient.saveMemory(token: String, botId: String, text: String) {
    call("PUT", "${bot(botId)}/memory", token, o("text" to JsonPrimitive(text)))
}

suspend fun ApiClient.topics(token: String, botId: String): List<MemoryFile> =
    call("GET", "${bot(botId)}/memory/topics", token, null).objs("topics").map(MemoryFile::from)

suspend fun ApiClient.topic(token: String, botId: String, name: String): MemoryFile =
    MemoryFile.from(call("GET", "${bot(botId)}/memory/topics/${enc(name)}", token, null).obj("topic") ?: EMPTY)

/** A new topic. The service stores the name in its own form ("My Clients" → "my-clients") and returns it. */
suspend fun ApiClient.createTopic(token: String, botId: String, name: String, text: String = ""): MemoryFile {
    val r = call("POST", "${bot(botId)}/memory/topics", token, o("name" to JsonPrimitive(name), "text" to JsonPrimitive(text)))
    return MemoryFile.from(r.obj("topic") ?: o("name" to JsonPrimitive(name), "text" to JsonPrimitive(text)))
}

suspend fun ApiClient.saveTopic(token: String, botId: String, name: String, text: String) {
    call("PUT", "${bot(botId)}/memory/topics/${enc(name)}", token, o("text" to JsonPrimitive(text)))
}

suspend fun ApiClient.deleteTopic(token: String, botId: String, name: String) {
    call("DELETE", "${bot(botId)}/memory/topics/${enc(name)}", token, null)
}

suspend fun ApiClient.dailyLogs(token: String, botId: String): LogList {
    val r = call("GET", "${bot(botId)}/memory/logs", token, null)
    return LogList(r.objs("logs").map(MemoryFile::from), r.str("how"))
}

suspend fun ApiClient.memoryChanges(token: String, botId: String): List<MemoryChange> =
    call("GET", "${bot(botId)}/memory/changes", token, null).objs("changes").map(MemoryChange::from)

/**
 * Undo one change. If the file changed again after it, the service answers 409 ("has changed since"):
 * undoing would lose the later changes too. [force] sends {"force": true} — only after the owner agreed.
 */
suspend fun ApiClient.undoChange(token: String, botId: String, changeId: String, force: Boolean = false) {
    call("POST", "${bot(botId)}/memory/changes/${enc(changeId)}/undo", token, if (force) o("force" to JsonPrimitive(true)) else EMPTY)
}

/** The service's refusal to undo past later changes (it can be forced, with the owner's yes). */
val ApiException.isUndoConflict: Boolean get() = httpCode == 409 && (message ?: "").contains("changed since")

// ---- usage and history ----

suspend fun ApiClient.botUsage(token: String, botId: String): BotUsage = BotUsage.from(call("GET", "${bot(botId)}/usage", token, null))

suspend fun ApiClient.botHistory(token: String, botId: String, limit: Int = 50): List<HistoryEntry> =
    HistoryEntry.list(call("GET", "${bot(botId)}/history?limit=$limit", token, null))

// ---- the owner's tools ----

suspend fun ApiClient.commands(token: String): List<CustomCommand> =
    call("GET", "/api/v1/commands", token, null).objs("commands").map(CustomCommand::from)

/** Creates the command, or replaces the one with that name. */
suspend fun ApiClient.saveCommand(token: String, c: CustomCommand) {
    call("POST", "/api/v1/commands", token, o("name" to JsonPrimitive(c.name.removePrefix("/")),
        "description" to JsonPrimitive(c.description), "prompt" to JsonPrimitive(c.prompt)))
}

suspend fun ApiClient.deleteCommand(token: String, name: String) {
    call("DELETE", "/api/v1/commands/${enc(name.removePrefix("/"))}", token, null)
}

suspend fun ApiClient.library(token: String): Library {
    val r = call("GET", "/api/v1/library", token, null)
    return Library(r.objs("files").map(LibraryFile::from), r.bool("truncated"), r.str("how"))
}

suspend fun ApiClient.libraryFile(token: String, path: String): LibraryText {
    val r = call("GET", "/api/v1/library/file?path=${enc(path)}", token, null)
    val text = (r["text"] as? JsonPrimitive)?.takeIf { it.isString }?.content
    return LibraryText(r.str("path").ifEmpty { path }, r.long("bytes"), r.optBool("readable") ?: (text != null), r.bool("truncated"), text, r.str("note"))
}

suspend fun ApiClient.routines(token: String, bot: String? = null): RoutineList {
    val r = call("GET", "/api/v1/routines" + (bot?.let { "?bot=${enc(it)}" } ?: ""), token, null)
    val engine = r.obj("engine")
    return RoutineList(r.objs("routines").map(Routine::from), engine?.optBool("running"), engine?.str("how") ?: "")
}

internal fun scheduleJson(s: Schedule): JsonObject = when (s.kind) {
    "cron" -> o("kind" to JsonPrimitive("cron"), "cron" to JsonPrimitive(ai.tolkien.client.settings.CronSchedule.normalize(s.cron)))
    "hourly" -> o("kind" to JsonPrimitive("hourly"), "hours" to JsonPrimitive(s.hours))
    "weekly" -> o("kind" to JsonPrimitive("weekly"), "at" to JsonPrimitive(s.at), "days" to strs(s.days))
    "once" -> o("kind" to JsonPrimitive("once"), "at" to JsonPrimitive(s.at))
    "limit_reset" -> o("kind" to JsonPrimitive("limit_reset"), "brain" to (s.brain?.takeIf { it.isNotBlank() }?.let(::JsonPrimitive) ?: JsonNull))
    "until" -> o("kind" to JsonPrimitive("until"), "condition" to JsonPrimitive(s.condition), "minutes" to JsonPrimitive(s.minutes))
    else -> o("kind" to JsonPrimitive("daily"), "at" to JsonPrimitive(s.at))
}

/** A new routine for [Routine.bot]; reports go to [Routine.sessionId] when given. */
suspend fun ApiClient.createRoutine(token: String, r: Routine): Routine {
    val body = linkedMapOf<String, JsonElement>("bot" to JsonPrimitive(r.bot), "text" to JsonPrimitive(r.text),
        "title" to JsonPrimitive(r.title), "schedule" to scheduleJson(r.schedule), "enabled" to JsonPrimitive(r.enabled))
    if (r.sessionId.isNotBlank()) body["session_id"] = JsonPrimitive(r.sessionId)
    return call("POST", "/api/v1/routines", token, JsonObject(body)).obj("routine")?.let(Routine::from) ?: r
}

suspend fun ApiClient.setRoutineEnabled(token: String, id: String, enabled: Boolean) {
    call("PUT", "/api/v1/routines/${enc(id)}", token, o("enabled" to JsonPrimitive(enabled)))
}

suspend fun ApiClient.deleteRoutine(token: String, id: String) {
    call("DELETE", "/api/v1/routines/${enc(id)}", token, null)
}

/**
 * Trigger one routine right now (POST /api/v1/routines/{id}/run).
 * Returns unsupportedEndpoint=true cleanly on 404/405/501 so callers can fall back to assigning the task directly.
 */
suspend fun ApiClient.runRoutine(token: String, id: String): ai.tolkien.client.settings.RunRoutineResult = try {
    val r = call("POST", "/api/v1/routines/${enc(id)}/run", token, EMPTY)
    val taskId = r.str("task_id").ifBlank { r.obj("task")?.str("id") ?: "" }
    val msg = r.str("message").ifBlank { "Routine started now." }
    ai.tolkien.client.settings.RunRoutineResult(started = true, message = msg, taskId = taskId, unsupportedEndpoint = false)
} catch (e: ApiException) {
    if (e.httpCode in setOf(404, 405, 501)) {
        ai.tolkien.client.settings.RunRoutineResult(
            started = false,
            message = "Service does not expose /routines/{id}/run yet.",
            unsupportedEndpoint = true,
        )
    } else {
        throw e
    }
}

/**
 * Saves one secret directly to the TolkienAI vault (PUT /api/v1/settings/keys).
 * Sends { provider, key } for registered providers or { name, key } for named secrets.
 */
suspend fun ApiClient.saveVaultKey(token: String, providerId: String, key: String, secretName: String? = null) {
    val body = if (!secretName.isNullOrBlank()) {
        o("name" to JsonPrimitive(secretName), "key" to JsonPrimitive(key))
    } else {
        o("provider" to JsonPrimitive(providerId), "key" to JsonPrimitive(key))
    }
    call("PUT", "/api/v1/settings/keys", token, body)
}

/**
 * Ask a bot for advice (POST /api/v1/bots/{id}/consult): one question, one answer in the response —
 * consult-only, no task is created and nothing is polled. The service replies
 * {"ok":true,"consulted":{"name":...,"answer":...}}. 405/501 mean the endpoint isn't supported yet;
 * 404 means the bot doesn't exist, not that the endpoint is missing.
 */
suspend fun ApiClient.consultBot(token: String, id: String, question: String): ai.tolkien.client.settings.ConsultResult = try {
    val r = call("POST", "${bot(id)}/consult", token, o("question" to JsonPrimitive(question)))
    val consulted = r.obj("consulted") ?: r
    val answer = consulted.str("answer").ifBlank { consulted.str("message") }
    val botName = consulted.str("name").ifBlank { null }
    ai.tolkien.client.settings.ConsultResult(answered = true, answer = answer, botName = botName, unsupportedEndpoint = false)
} catch (e: ApiException) {
    when (e.httpCode) {
        404 -> ai.tolkien.client.settings.ConsultResult(answered = false, answer = "", botNotFound = true)
        405, 501 -> ai.tolkien.client.settings.ConsultResult(answered = false, answer = "", unsupportedEndpoint = true)
        else -> throw e
    }
}

/** The paired devices (for Access → devices). */
suspend fun ApiClient.nodes(token: String): List<NodeInfo> =
    call("GET", "/api/v1/nodes", token, null).objs("nodes").map { NodeInfo(it.str("id"), it.str("name"), it.str("platform"), it.strList("capabilities")) }
