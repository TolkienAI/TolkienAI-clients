package ai.tolkien.client.crew

import ai.tolkien.client.api.ApiClient
import ai.tolkien.client.api.ApiException
import ai.tolkien.client.api.Approval
import ai.tolkien.client.api.Bot
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import java.net.URLEncoder

data class BotPauseResult(
    val paused: Boolean,
    val message: String,
    val supportedByService: Boolean,
)

data class StopAllOutcome(
    val stoppedBackgroundJobs: Int,
    val deniedApprovals: Int,
    val cancelledTasks: Int,
    val summary: String,
)

private fun encSeg(s: String): String = URLEncoder.encode(s, "UTF-8").replace("+", "%20")

/**
 * Pause or resume one bot via POST /api/v1/bots/{id}/pause or /resume, with graceful
 * PATCH /api/v1/bots/{id} {"paused": ...} fallback and clean 404/405/501 degradation.
 */
suspend fun ApiClient.setBotPaused(token: String, botId: String, paused: Boolean): BotPauseResult {
    val action = if (paused) "pause" else "resume"
    return try {
        val raw = call("POST", "/api/v1/bots/${encSeg(botId)}/$action", token, JsonObject(emptyMap()))
        val msg = (raw["message"] as? JsonPrimitive)?.content?.takeIf { it.isNotBlank() }
            ?: if (paused) "Bot paused." else "Bot resumed."
        BotPauseResult(paused = paused, message = msg, supportedByService = true)
    } catch (e: ApiException) {
        if (e.httpCode !in setOf(404, 405, 501)) throw e
        try {
            call("PATCH", "/api/v1/bots/${encSeg(botId)}", token, JsonObject(mapOf("paused" to JsonPrimitive(paused))))
            BotPauseResult(paused = paused, message = if (paused) "Bot paused." else "Bot resumed.", supportedByService = true)
        } catch (e2: ApiException) {
            if (e2.httpCode !in setOf(400, 404, 405, 501)) throw e2
            BotPauseResult(
                paused = paused,
                message = if (paused) "Paused on this phone (service does not persist bot pause yet)."
                else "Resumed on this phone.",
                supportedByService = false,
            )
        }
    }
}

/** Cancel a queued/active crew task (POST /api/v1/tasks/{id}/cancel). Returns false on 404/405/501. */
suspend fun ApiClient.cancelTaskIfSupported(token: String, taskId: String): Boolean = try {
    call("POST", "/api/v1/tasks/${encSeg(taskId)}/cancel", token, JsonObject(emptyMap()))
    true
} catch (e: ApiException) {
    if (e.httpCode in setOf(404, 405, 501)) false else throw e
}

/**
 * STOP ALL (parity with Windows CrewSession.StopAllAsync):
 * 1. Sends /stop to halt background jobs on the service.
 * 2. Denies all pending approvals so waiting bots stop waiting.
 * 3. Cancels queued/active tasks where supported by the service.
 */
suspend fun ApiClient.stopAll(
    token: String,
    sessionId: String,
    pendingReview: List<Approval>,
    bots: List<Bot>,
): StopAllOutcome {
    var stoppedBg = 0
    try {
        chat(token, sessionId, "/stop")
        stoppedBg = 1
    } catch (_: ApiException) {
        // Older or busy service: continue denying approvals & cancelling tasks.
    }

    var denied = 0
    for (a in pendingReview.filter { it.pending }) {
        try {
            decide(token, a.id, approve = false, note = "Stopped by STOP ALL")
            denied++
        } catch (_: ApiException) {
            // Best-effort across pending items.
        }
    }

    var cancelled = 0
    val taskIds = bots.mapNotNull { it.lastActivity?.taskId?.takeIf { id -> id.isNotBlank() } }.distinct()
    for (tid in taskIds) {
        try {
            if (cancelTaskIfSupported(token, tid)) cancelled++
        } catch (_: ApiException) {
        }
    }

    val parts = buildList {
        if (stoppedBg > 0) add("sent /stop")
        if (denied > 0) add("denied $denied pending approval${if (denied == 1) "" else "s"}")
        if (cancelled > 0) add("cancelled $cancelled task${if (cancelled == 1) "" else "s"}")
    }
    val summary = if (parts.isEmpty()) "STOP ALL sent — nothing active was waiting."
    else "STOP ALL complete: ${parts.joinToString(", ")}."
    return StopAllOutcome(stoppedBg, denied, cancelled, summary)
}
