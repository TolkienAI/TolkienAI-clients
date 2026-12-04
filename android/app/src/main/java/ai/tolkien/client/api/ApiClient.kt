package ai.tolkien.client.api

import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonNull
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import java.io.IOException
import java.net.HttpURLConnection
import java.net.URL
import java.net.URLEncoder

/**
 * A non-2xx answer, or a failure to get one. [needsConfirmation] / [warning] carry the abliterated-brain
 * handshake (503 brain_blocked): nothing was sent to the brain; show [warning], and on the owner's tap
 * resend with confirm = true.
 */
class ApiException(
    val httpCode: Int, val code: String, message: String,
    val ownerAction: String = "", val needsConfirmation: Boolean = false, val warning: String = "",
) : Exception(message) {
    val isUnauthorized: Boolean get() = httpCode == 401 && code == "unauthorized"
    val isNotFound: Boolean get() = httpCode == 404

    /**
     * The service has no such endpoint at all (it is older than the call): it answers an unknown path
     * with 404 "No such page or endpoint.", a known path with an unknown verb with 405, and a verb its
     * HTTP layer has no handler for at all (PUT, before the bot-settings version) with 501. A 404 for
     * a missing *thing* (a bot, a topic) carries other words and is not this.
     */
    val isMissingEndpoint: Boolean
        get() = httpCode == 405 || httpCode == 501 || (httpCode == 404 && (message ?: "").startsWith("No such page or endpoint"))
}

/**
 * The one client for the served contract (tolkienai/docs/API-CONTRACT.md). Stateless: the token is
 * handed in per call by the caller, which reads it from TokenStore. The token is never logged and
 * never put in a URL. Pure JVM + platform HttpURLConnection, so it is unit-testable off-device.
 *
 * Open only for [setMethod]: a desktop JDK's HttpURLConnection refuses the PATCH verb (Android's
 * accepts it), so the JVM tests override that one line. Nothing else is meant to be overridden.
 */
open class ApiClient(
    baseUrl: String,
    allowLoopback: Boolean = false,
    private val connectTimeoutMs: Int = CONNECT_TIMEOUT_MS,
    private val readTimeoutMs: Int = DEFAULT_TIMEOUT_MS,
    private val chatTimeoutMs: Int = CHAT_TIMEOUT_MS,
) {
    private val base = BaseUrlGuard.check(baseUrl, allowLoopback)

    suspend fun pair(code: String, deviceName: String): PairResult {
        val body = JsonObject(mapOf(
            "code" to JsonPrimitive(code.trim()),
            "device_name" to JsonPrimitive(deviceName),
            "platform" to JsonPrimitive("android"),
        ))
        val o = call("POST", "/api/v1/pair", null, body)
        val token = o.str("token")
        if (token.isEmpty()) throw ApiException(200, "bad_response", "The server did not return a token.")
        return PairResult(o.str("node_id"), token, o.str("name"), o.strList("capabilities"))
    }

    suspend fun unpair(token: String) { call("DELETE", "/api/v1/pair", token, null) }

    suspend fun me(token: String): NodeInfo {
        val n = call("GET", "/api/v1/me", token, null).obj("node") ?: JsonObject(emptyMap())
        return NodeInfo(n.str("id"), n.str("name"), n.str("platform"), n.strList("capabilities"))
    }

    suspend fun health(): JsonObject = call("GET", "/api/health", null, null)

    suspend fun status(token: String?): ServiceStatus = ServiceStatus.from(call("GET", "/api/status", token, null))

    suspend fun chat(
        token: String, sessionId: String, text: String, brain: String? = null, confirmWarning: Boolean = false,
        privateMode: Boolean = false, attachments: List<ChatAttachment> = emptyList(),
        reasoningLevel: String? = null, fastMode: Boolean? = null,
    ): ChatReply {
        val fields = linkedMapOf<String, kotlinx.serialization.json.JsonElement>(
            "session_id" to JsonPrimitive(sessionId), "text" to JsonPrimitive(text))
        if (!brain.isNullOrEmpty()) fields["brain"] = JsonPrimitive(brain)
        if (confirmWarning) fields["confirm_warning"] = JsonPrimitive(true) // a JSON true; nothing else counts
        if (privateMode) fields["private"] = JsonPrimitive(true)
        ReasoningLevels.normalize(reasoningLevel)?.let { fields["reasoning_level"] = JsonPrimitive(it) }
        fastMode?.let { fields["fast_mode"] = JsonPrimitive(it) }
        // Service #55 attachments stub contract: only included when attachments are staged.
        if (attachments.isNotEmpty()) fields["attachments"] = JsonArray(attachments.map(ChatAttachment::toJson))
        val o = call("POST", "/api/v1/chat", token, JsonObject(fields), timeoutMs = chatTimeoutMs)
        val used = o.objs("tools_used").map { ToolUse(it.str("tool"), it.str("status"), it.str("action")) }
        val counter = o.obj("counter")
        return ChatReply(
            o.str("turn_id"), o.str("brain"), o.str("model"), o.str("text"), o.str("status"), o.str("note"),
            used, Bucket.from(counter?.obj("turn")), Bucket.from(counter?.obj("session")),
            o.obj("reminder")?.str("text") ?: "",
            task = o.obj("task")?.let(CrewTask::from), bot = o.obj("bot")?.let(Bot::from),
            privateHonoured = o.optBool("private"),
            reasoningLevel = ReasoningLevels.fromJson(o),
            fastMode = o.optBool("fast_mode"),
        )
    }

    suspend fun history(token: String, sessionId: String, limit: Int = 100): List<HistoryMessage> {
        val q = "session_id=${enc(sessionId)}&limit=$limit"
        return call("GET", "/api/v1/chat/history?$q", token, null).objs("messages").map {
            HistoryMessage(it.str("role") == "user", it.str("text"), it.str("at"), it.str("brain"),
                it.str("turn_id"), it.str("status"), it.str("kind"), it.str("task_id"), it.str("bot"))
        }
    }

    // ---- The crew (section 7 of the served contract; service 0.5.0) ----

    /**
     * Every bot, the chief first, plus how many approvals are waiting. A service older than 0.5.0 has
     * no such endpoint (404): the answer is then the chief alone, with [BotList.crewAvailable] false.
     */
    suspend fun bots(token: String): BotList = try {
        val o = call("GET", "/api/v1/bots", token, null)
        BotList(o.objs("bots").map(Bot::from), o.long("review_count").toInt())
    } catch (e: ApiException) {
        if (!e.isNotFound) throw e
        BotList(listOf(Bot.chiefOnly()), 0, crewAvailable = false)
    }

    suspend fun bot(token: String, id: String): BotDetail {
        val o = call("GET", "/api/v1/bots/${enc(id)}", token, null)
        // From the bot-settings service on, the reply also carries the look (identity.avatar): draw that.
        val card = Bot.from(o.obj("bot") ?: JsonObject(emptyMap()))
        val look = o.obj("identity")?.obj("avatar")?.let(Avatar::from)
        val bot = if (look == null) card else card.copy(avatar = look.copy(color = card.avatar.color, glyph = card.avatar.glyph))
        return BotDetail(bot,
            o.objs("tasks").map(CrewTask::from), o.objs("threads").map {
                BotThread(it.str("id"), it.str("title"), it.str("created_at"), it.str("updated_at"),
                    it.long("task_count").toInt(), it.str("status"), it.str("last_task_id"), it.str("preview"))
            })
    }

    /** Create a bot. Only [BotFields.name] is required; the rest take the server's defaults. */
    suspend fun createBot(token: String, fields: BotFields): Bot =
        Bot.from(call("POST", "/api/v1/bots", token, botBody(fields)).obj("bot") ?: JsonObject(emptyMap()))

    /** Change some of a bot's fields; only the non-null ones are sent. Returns the bot as it is now. */
    suspend fun editBot(token: String, id: String, changes: BotFields): Bot =
        Bot.from(call("PATCH", "/api/v1/bots/${enc(id)}", token, botBody(changes)).obj("bot") ?: JsonObject(emptyMap()))

    private fun botBody(f: BotFields): JsonObject {
        val body = linkedMapOf<String, JsonElement>()
        f.name?.let { body["name"] = JsonPrimitive(it) }
        f.role?.let { body["role"] = JsonPrimitive(it) }
        if (f.avatarColor != null || f.avatarGlyph != null) {
            val avatar = linkedMapOf<String, JsonElement>()
            f.avatarColor?.let { avatar["color"] = JsonPrimitive(it) }
            f.avatarGlyph?.let { avatar["glyph"] = JsonPrimitive(it) }
            body["avatar"] = JsonObject(avatar)
        }
        f.personality?.let { body["personality"] = JsonPrimitive(it) }
        f.brain?.let { body["brain"] = if (it.isEmpty()) JsonNull else JsonPrimitive(it) } // "" = the chief's default
        f.tools?.let { body["tools"] = JsonArray(it.map(::JsonPrimitive)) }
        f.group?.let { body["group"] = JsonPrimitive(it) }
        return JsonObject(body)
    }

    /**
     * Give a bot a task. [sessionId] is the conversation the chief's report is written into; [thread]
     * continues one of that bot's threads. [delegate] (the chief only) lets the chief pick the bot by
     * role match. The reply comes at once, before any brain is called.
     */
    suspend fun assignTask(
        token: String, botId: String, text: String, sessionId: String? = null, thread: String? = null,
        delegate: Boolean = false, confirmWarning: Boolean = false,
        attachments: List<ChatAttachment> = emptyList(), brain: String? = null,
        reasoningLevel: String? = null, fastMode: Boolean? = null,
    ): TaskAssigned {
        val body = linkedMapOf<String, JsonElement>("text" to JsonPrimitive(text))
        if (!sessionId.isNullOrEmpty()) body["session_id"] = JsonPrimitive(sessionId)
        if (!thread.isNullOrEmpty()) body["thread"] = JsonPrimitive(thread)
        if (delegate) body["delegate"] = JsonPrimitive(true)
        if (confirmWarning) body["confirm_warning"] = JsonPrimitive(true)
        if (!brain.isNullOrEmpty()) body["brain"] = JsonPrimitive(brain)
        ReasoningLevels.normalize(reasoningLevel)?.let { body["reasoning_level"] = JsonPrimitive(it) }
        fastMode?.let { body["fast_mode"] = JsonPrimitive(it) }
        // Service #55 attachments stub contract: only included when attachments are staged.
        if (attachments.isNotEmpty()) body["attachments"] = JsonArray(attachments.map(ChatAttachment::toJson))
        val o = call("POST", "/api/v1/bots/${enc(botId)}/tasks", token, JsonObject(body))
        return TaskAssigned(CrewTask.from(o.obj("task") ?: JsonObject(emptyMap())), o.str("chief"),
            Bot.from(o.obj("bot") ?: JsonObject(emptyMap())))
    }

    /** Every pending approval across the whole crew: what the "To review" pill counts and opens. */
    suspend fun review(token: String): List<ReviewItem> =
        call("GET", "/api/v1/review", token, null).objs("review").map(ReviewItem::from)

    suspend fun approvals(token: String, includeClosed: Boolean = false): List<Approval> =
        call("GET", "/api/v1/approvals?include_closed=$includeClosed", token, null)
            .objs("approvals").map(Approval::from)

    suspend fun decide(token: String, id: String, approve: Boolean, note: String = ""): Decision {
        val verb = if (approve) "approve" else "deny"
        val o = call("POST", "/api/v1/approvals/${enc(id)}/$verb", token,
            JsonObject(mapOf("note" to JsonPrimitive(note))))
        val merge = o.obj("merge")
        return Decision(Approval.from(o.obj("approval") ?: JsonObject(emptyMap())),
            merge?.bool("started"), merge?.str("note") ?: "")
    }

    // ---- Rooms: a named group chat the Chief always leads (section above the crew in the contract) ----

    private fun roomPath(id: String) = "/api/v1/rooms/${enc(id)}"

    /** GET /api/v1/rooms. */
    suspend fun rooms(token: String): List<Room> = call("GET", "/api/v1/rooms", token, null).objs("rooms").map(Room::from)

    /** GET /api/v1/rooms/{id}. */
    suspend fun room(token: String, id: String): Room =
        Room.from(call("GET", roomPath(id), token, null).obj("room") ?: JsonObject(emptyMap()))

    /** POST /api/v1/rooms {name, members, mode?}. [members] are bot ids; the Chief is never sent, it is always the lead. */
    suspend fun createRoom(token: String, name: String, members: List<String>, mode: String = "manual"): Room {
        val body = JsonObject(mapOf(
            "name" to JsonPrimitive(name),
            "members" to JsonArray(members.map(::JsonPrimitive)),
            "mode" to JsonPrimitive(mode),
        ))
        return Room.from(call("POST", "/api/v1/rooms", token, body).obj("room") ?: JsonObject(emptyMap()))
    }

    /** PUT /api/v1/rooms/{id}: send only what changes. */
    suspend fun editRoom(token: String, id: String, name: String? = null, members: List<String>? = null, mode: String? = null): Room {
        val body = linkedMapOf<String, JsonElement>()
        name?.let { body["name"] = JsonPrimitive(it) }
        members?.let { body["members"] = JsonArray(it.map(::JsonPrimitive)) }
        mode?.let { body["mode"] = JsonPrimitive(it) }
        return Room.from(call("PUT", roomPath(id), token, JsonObject(body)).obj("room") ?: JsonObject(emptyMap()))
    }

    /** DELETE /api/v1/rooms/{id}. */
    suspend fun deleteRoom(token: String, id: String) { call("DELETE", roomPath(id), token, null) }

    /** POST /api/v1/rooms/{id}/messages {text}: who answers — named, /task, Auto pick, or the lead. */
    suspend fun sendRoomMessage(token: String, id: String, text: String): RoomMessageResult =
        RoomMessageResult.from(call(
            "POST", roomPath(id) + "/messages", token, JsonObject(mapOf("text" to JsonPrimitive(text))), timeoutMs = chatTimeoutMs,
        ))

    internal fun enc(s: String) = URLEncoder.encode(s, "UTF-8").replace("+", "%20")

    /** Android's HttpURLConnection takes every verb the contract uses, PATCH included. */
    protected open fun setMethod(conn: HttpURLConnection, method: String) { conn.requestMethod = method }

    internal suspend fun call(
        method: String, path: String, token: String?, body: JsonObject?, timeoutMs: Int = readTimeoutMs,
    ): JsonObject = withContext(Dispatchers.IO) {
        val conn = URL(base + path).openConnection() as HttpURLConnection
        try {
            setMethod(conn, method)
            conn.connectTimeout = connectTimeoutMs
            conn.readTimeout = timeoutMs
            conn.instanceFollowRedirects = false // a redirect could lead off the tailnet
            conn.setRequestProperty("Accept", "application/json")
            if (token != null) conn.setRequestProperty("Authorization", "Bearer $token")
            if (body != null) {
                conn.doOutput = true
                conn.setRequestProperty("Content-Type", "application/json")
                conn.outputStream.use { it.write(body.toString().toByteArray(Charsets.UTF_8)) }
            }
            val http = conn.responseCode
            val stream = if (http in 200..299) conn.inputStream else conn.errorStream
            val json = parseObject(stream?.bufferedReader(Charsets.UTF_8)?.use { it.readText() } ?: "")
            if (http !in 200..299) {
                throw ApiException(
                    http, json.str("code", "http_$http"), json.str("error", "The server answered $http."),
                    ownerAction = json.str("owner_action"),
                    needsConfirmation = json.bool("needs_confirmation"), warning = json.str("warning"),
                )
            }
            json
        } catch (e: IOException) {
            throw ApiException(0, "unreachable", "Cannot reach TolkienAI. Is Tailscale on? (${e.javaClass.simpleName})")
        } finally {
            conn.disconnect()
        }
    }

    /** A GET whose answer is bytes (an uploaded avatar picture), not JSON. Errors are read as JSON as usual. */
    internal suspend fun callBytes(path: String, token: String, maxBytes: Int = 512 * 1024): ByteArray = withContext(Dispatchers.IO) {
        val conn = URL(base + path).openConnection() as HttpURLConnection
        try {
            setMethod(conn, "GET")
            conn.connectTimeout = connectTimeoutMs
            conn.readTimeout = readTimeoutMs
            conn.instanceFollowRedirects = false
            conn.setRequestProperty("Authorization", "Bearer $token")
            val http = conn.responseCode
            if (http !in 200..299) {
                val json = parseObject(conn.errorStream?.bufferedReader(Charsets.UTF_8)?.use { it.readText() } ?: "")
                throw ApiException(http, json.str("code", "http_$http"), json.str("error", "The server answered $http."))
            }
            conn.inputStream.use { input ->
                val out = java.io.ByteArrayOutputStream()
                val buf = ByteArray(8192)
                while (true) {
                    val n = input.read(buf); if (n < 0) break
                    out.write(buf, 0, n)
                    if (out.size() > maxBytes) throw ApiException(200, "too_large", "The picture is larger than expected.")
                }
                out.toByteArray()
            }
        } catch (e: IOException) {
            throw ApiException(0, "unreachable", "Cannot reach TolkienAI. Is Tailscale on? (${e.javaClass.simpleName})")
        } finally {
            conn.disconnect()
        }
    }

    companion object {
        const val CONNECT_TIMEOUT_MS = 10_000
        const val DEFAULT_TIMEOUT_MS = 20_000
        /** A turn can wait up to 600 s on an approval; see the contract. */
        const val CHAT_TIMEOUT_MS = 660_000
    }
}
