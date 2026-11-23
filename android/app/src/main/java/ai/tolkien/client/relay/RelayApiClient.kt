package ai.tolkien.client.relay

import ai.tolkien.client.api.ApiClient
import ai.tolkien.client.api.ApiException
import ai.tolkien.client.api.BaseUrlGuard
import ai.tolkien.client.api.long
import ai.tolkien.client.api.objs
import ai.tolkien.client.api.parseObject
import ai.tolkien.client.api.str
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import java.io.IOException
import java.net.HttpURLConnection
import java.net.URL
import java.net.URLEncoder

/**
 * Network gateway abstraction for [PhoneRelayEngine] so JVM tests can run with fakes.
 */
interface RelayGateway {
    suspend fun fetchPendingSms(relayCredential: String): List<SmsJob>
    suspend fun sendInboundSms(relayCredential: String, sms: InboundSms): String
    suspend fun fetchPendingCalls(relayCredential: String): List<CallJob>
    suspend fun reportJobResult(relayCredential: String, jobId: String, result: RelayJobResult): String
    suspend fun pushCallLog(relayCredential: String, entries: List<CallLogEntry>): Int
}

class RelayHttpException(
    val httpCode: Int,
    val errorCode: String,
    message: String,
    val retryAfterSeconds: Int? = null,
) : Exception(RelayRedactor.redact(message)) {
    val isUnauthenticated: Boolean get() = httpCode == 401
    val isApprovalMismatch: Boolean get() = httpCode == 409
    val isRateLimited: Boolean get() = httpCode == 429
}

/**
 * HTTP client for the Android Relay Contract (/relay/v1/...).
 *
 * Security invariants:
 * - Every request carries Authorization: Bearer <relayCredential>; never placed in URLs.
 * - Transport guarded by [BaseUrlGuard] (HTTPS by default; plain HTTP only on tailnet or debug loopback).
 * - Error messages and exceptions pass through [RelayRedactor.redact] — zero phone numbers or SMS bodies logged.
 * - Note on /relay/v1/calls/log: uses HTTP POST because the contract sends a JSON body {"entries":[...]}.
 */
class RelayApiClient(
    baseUrl: String,
    allowLoopback: Boolean = false,
    private val connectTimeoutMs: Int = 10_000,
    private val readTimeoutMs: Int = 20_000,
) : RelayGateway {
    private val base = BaseUrlGuard.check(baseUrl, allowLoopback)

    override suspend fun fetchPendingSms(relayCredential: String): List<SmsJob> {
        val o = call("GET", "/relay/v1/sms/pending", relayCredential, null)
        return o.objs("jobs").map(SmsJob::from)
    }

    override suspend fun sendInboundSms(relayCredential: String, sms: InboundSms): String {
        val o = call("POST", "/relay/v1/sms/inbound", relayCredential, sms.toJson())
        return o.str("message_id")
    }

    override suspend fun fetchPendingCalls(relayCredential: String): List<CallJob> {
        val o = call("GET", "/relay/v1/calls/pending", relayCredential, null)
        return o.objs("jobs").map(CallJob::from)
    }

    override suspend fun reportJobResult(relayCredential: String, jobId: String, result: RelayJobResult): String {
        val safeId = URLEncoder.encode(jobId, "UTF-8").replace("+", "%20")
        val o = call("POST", "/relay/v1/jobs/$safeId/result", relayCredential, result.toJson())
        return o.str("status", "acknowledged")
    }

    override suspend fun pushCallLog(relayCredential: String, entries: List<CallLogEntry>): Int {
        if (entries.isEmpty()) return 0
        val body = JsonObject(mapOf("entries" to JsonArray(entries.map(CallLogEntry::toJson))))
        val o = call("POST", "/relay/v1/calls/log", relayCredential, body)
        return o.long("accepted").toInt()
    }

    /**
     * Exchanges an owner-confirmed 6-digit relay pairing code for the long-lived 256-bit relay credential.
     * The returned credential must be stored immediately in [RelayCredentialStorage] and never logged.
     */
    suspend fun claimRelayPairing(code: String, deviceName: String): Pair<String, String> {
        val body = JsonObject(
            linkedMapOf(
                "code" to JsonPrimitive(code.trim()),
                "device_name" to JsonPrimitive(deviceName),
                "platform" to JsonPrimitive("android"),
            ),
        )
        val o = call("POST", "/relay/v1/pair/claim", null, body)
        val token = o.str("relay_token").ifBlank { o.str("token") }
        val deviceId = o.str("device_id").ifBlank { o.str("node_id") }
        if (token.isBlank()) throw RelayHttpException(200, "bad_response", "The service did not return a relay credential.")
        return deviceId to token
    }

    private suspend fun call(
        method: String,
        path: String,
        relayCredential: String?,
        body: JsonObject?,
    ): JsonObject = withContext(Dispatchers.IO) {
        val conn = URL(base + path).openConnection() as HttpURLConnection
        try {
            conn.requestMethod = method
            conn.connectTimeout = connectTimeoutMs
            conn.readTimeout = readTimeoutMs
            conn.instanceFollowRedirects = false
            conn.setRequestProperty("Accept", "application/json")
            if (!relayCredential.isNullOrBlank()) {
                conn.setRequestProperty("Authorization", "Bearer $relayCredential")
            }
            if (body != null) {
                conn.doOutput = true
                conn.setRequestProperty("Content-Type", "application/json")
                conn.outputStream.use { it.write(body.toString().toByteArray(Charsets.UTF_8)) }
            }
            val http = conn.responseCode
            val retryAfter = conn.getHeaderField("Retry-After")?.toIntOrNull()
            val stream = if (http in 200..299) conn.inputStream else conn.errorStream
            val raw = stream?.bufferedReader(Charsets.UTF_8)?.use { it.readText() } ?: ""
            val json = parseObject(raw)
            if (http !in 200..299) {
                val errCode = json.str("error").ifBlank { json.str("code", "http_$http") }
                val errMsg = json.str("message").ifBlank { json.str("error", "Service answered HTTP $http.") }
                throw RelayHttpException(http, errCode, RelayRedactor.redact(errMsg), retryAfter)
            }
            json
        } catch (e: RelayHttpException) {
            throw e
        } catch (e: IOException) {
            throw RelayHttpException(0, "unreachable", "Cannot reach TolkienAI relay endpoint (${e.javaClass.simpleName}).")
        } finally {
            conn.disconnect()
        }
    }
}

/**
 * Owner-authenticated connector status & relay pairing extensions on [ApiClient].
 * Status-only responses: OAuth and Slack tokens never reach the client.
 */
suspend fun ApiClient.connectorsStatus(token: String): JsonObject =
    call("GET", "/api/v1/connectors", token, null)

suspend fun ApiClient.registerRelayPairingCode(token: String, code: String, deviceName: String): JsonObject =
    call(
        "POST",
        "/api/v1/connectors/relay/pair",
        token,
        JsonObject(
            linkedMapOf(
                "code" to JsonPrimitive(code.trim()),
                "device_name" to JsonPrimitive(deviceName),
                "platform" to JsonPrimitive("android"),
            ),
        ),
    )

suspend fun ApiClient.revokeRelayCredential(token: String): JsonObject =
    call("DELETE", "/api/v1/connectors/relay/pair", token, null)

/** Helper to check if an [ApiException] simply means the service hasn't shipped connectors endpoints yet. */
fun ApiException.isUnsupportedConnectors(): Boolean = isMissingEndpoint
