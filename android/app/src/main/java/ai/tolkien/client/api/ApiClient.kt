package ai.tolkien.client.api

import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import org.json.JSONObject
import java.io.IOException
import java.net.HttpURLConnection
import java.net.URL
import java.net.URLEncoder

class ApiException(val httpCode: Int, val code: String, message: String, val ownerAction: String = "") :
    Exception(message)

/**
 * The one client for docs/API-CONTRACT.md. Stateless: the base URL and token are
 * handed in per call by the caller, which reads the token from TokenStore.
 * The token is never logged and never put in a URL.
 */
class ApiClient(baseUrl: String) {
    private val base = BaseUrlGuard.check(baseUrl)

    suspend fun pair(code: String, deviceName: String): PairResult {
        val body = JSONObject().put("code", code.trim()).put("device_name", deviceName).put("platform", "android")
        val o = call("POST", "/api/v1/pair", null, body)
        val token = o.optString("token")
        if (token.isEmpty()) throw ApiException(200, "bad_response", "The server did not return a token.")
        return PairResult(o.optString("node_id"), token)
    }

    suspend fun unpair(token: String) { call("DELETE", "/api/v1/pair", token, null) }

    suspend fun health(): JSONObject = call("GET", "/api/health", null, null)

    suspend fun status(token: String?): ServiceStatus = ServiceStatus.from(call("GET", "/api/status", token, null))

    suspend fun chat(token: String, sessionId: String, text: String, brain: String?): ChatReply {
        val body = JSONObject().put("session_id", sessionId).put("text", text)
        if (!brain.isNullOrEmpty()) body.put("brain", brain)
        val o = call("POST", "/api/v1/chat", token, body, readTimeoutMs = CHAT_TIMEOUT_MS)
        val tools = o.optJSONArray("tools_used")
        val used = (0 until (tools?.length() ?: 0)).mapNotNull { i ->
            tools?.optJSONObject(i)?.let { ToolUse(it.optString("status"), it.optString("action")) }
        }
        val counter = o.optJSONObject("counter")
        return ChatReply(o.optString("turn_id"), o.optString("brain"), o.optString("text"),
            o.optStringOrEmpty("note"), used,
            Bucket.from(counter?.optJSONObject("turn")), Bucket.from(counter?.optJSONObject("session")))
    }

    suspend fun approvals(token: String, includeClosed: Boolean = false): List<Approval> {
        val o = call("GET", "/api/v1/approvals?include_closed=$includeClosed", token, null)
        val arr = o.optJSONArray("approvals") ?: return emptyList()
        return (0 until arr.length()).mapNotNull { arr.optJSONObject(it)?.let(Approval::from) }
    }

    suspend fun decide(token: String, id: String, approve: Boolean, note: String = ""): Approval {
        val verb = if (approve) "approve" else "deny"
        val path = "/api/v1/approvals/${URLEncoder.encode(id, "UTF-8")}/$verb"
        val o = call("POST", path, token, JSONObject().put("note", note))
        return Approval.from(o.optJSONObject("approval") ?: JSONObject())
    }

    private suspend fun call(
        method: String, path: String, token: String?, body: JSONObject?,
        readTimeoutMs: Int = DEFAULT_TIMEOUT_MS,
    ): JSONObject = withContext(Dispatchers.IO) {
        val conn = URL(base + path).openConnection() as HttpURLConnection
        try {
            conn.requestMethod = method
            conn.connectTimeout = CONNECT_TIMEOUT_MS
            conn.readTimeout = readTimeoutMs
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
            val text = stream?.bufferedReader(Charsets.UTF_8)?.use { it.readText() } ?: ""
            val json = try { JSONObject(text) } catch (e: Exception) { JSONObject() }
            if (http !in 200..299) {
                throw ApiException(http, json.optString("code", "http_$http"),
                    json.optString("error", "The server answered $http."), json.optStringOrEmpty("owner_action"))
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
