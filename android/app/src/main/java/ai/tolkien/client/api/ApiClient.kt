package ai.tolkien.client.api

import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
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
}

/**
 * The one client for the served contract (tolkienai/docs/API-CONTRACT.md). Stateless: the token is
 * handed in per call by the caller, which reads it from TokenStore. The token is never logged and
 * never put in a URL. Pure JVM + platform HttpURLConnection, so it is unit-testable off-device.
 */
class ApiClient(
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
    ): ChatReply {
        val fields = linkedMapOf<String, kotlinx.serialization.json.JsonElement>(
            "session_id" to JsonPrimitive(sessionId), "text" to JsonPrimitive(text))
        if (!brain.isNullOrEmpty()) fields["brain"] = JsonPrimitive(brain)
        if (confirmWarning) fields["confirm_warning"] = JsonPrimitive(true) // a JSON true; nothing else counts
        val o = call("POST", "/api/v1/chat", token, JsonObject(fields), timeoutMs = chatTimeoutMs)
        val used = o.objs("tools_used").map { ToolUse(it.str("tool"), it.str("status"), it.str("action")) }
        val counter = o.obj("counter")
        return ChatReply(
            o.str("turn_id"), o.str("brain"), o.str("model"), o.str("text"), o.str("status"), o.str("note"),
            used, Bucket.from(counter?.obj("turn")), Bucket.from(counter?.obj("session")),
            o.obj("reminder")?.str("text") ?: "",
        )
    }

    suspend fun history(token: String, sessionId: String, limit: Int = 100): List<HistoryMessage> {
        val q = "session_id=${enc(sessionId)}&limit=$limit"
        return call("GET", "/api/v1/chat/history?$q", token, null).objs("messages").map {
            HistoryMessage(it.str("role") == "user", it.str("text"), it.str("at"), it.str("brain"))
        }
    }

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

    private fun enc(s: String) = URLEncoder.encode(s, "UTF-8")

    private suspend fun call(
        method: String, path: String, token: String?, body: JsonObject?, timeoutMs: Int = readTimeoutMs,
    ): JsonObject = withContext(Dispatchers.IO) {
        val conn = URL(base + path).openConnection() as HttpURLConnection
        try {
            conn.requestMethod = method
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

    companion object {
        const val CONNECT_TIMEOUT_MS = 10_000
        const val DEFAULT_TIMEOUT_MS = 20_000
        /** A turn can wait up to 600 s on an approval; see the contract. */
        const val CHAT_TIMEOUT_MS = 660_000
    }
}
