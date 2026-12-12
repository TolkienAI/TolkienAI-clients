package ai.tolkien.client.api

import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive

/**
 * The alerts poll and a bot's notification prefs: the served contract (parity batch 1, Dec 11 2026,
 * recovered verbatim from thread cdecec8b / message bcca2b90). Paths and bodies are exactly as
 * agreed there. A service from before these routes answers [ApiException.isMissingEndpoint];
 * callers stop polling rather than retry forever.
 */

private fun o(vararg pairs: Pair<String, kotlinx.serialization.json.JsonElement>) = JsonObject(linkedMapOf(*pairs))
private fun bools(m: Map<String, Boolean>) = JsonObject(m.mapValues { JsonPrimitive(it.value) })
private fun ApiClient.botPath(id: String) = "/api/v1/bots/${enc(id)}"

/** One alert the service recorded, from GET /api/v1/alerts. */
data class ServerAlert(
    val id: String, val event: String, val bot: String,
    val title: String, val body: String, val at: String,
    val taskId: String, val approvalId: String,
) {
    companion object {
        fun from(o: JsonObject) = ServerAlert(
            id = o.str("id"), event = o.str("event"), bot = o.str("bot"),
            title = o.str("title"), body = o.str("body"), at = o.str("at"),
            taskId = o.str("task_id"), approvalId = o.str("approval_id"),
        )
    }
}

data class AlertsPoll(val alerts: List<ServerAlert>, val nextSince: String)

/**
 * GET /api/v1/alerts?since=<cursor>&bot=<id> — the event stream a phone polls for notifications.
 * [since] is the previous call's [AlertsPoll.nextSince] ("" the first time); [botId] null polls
 * across every bot the owner can see. There is no streaming primitive server-side, so this is
 * polled on an interval, not held open.
 */
suspend fun ApiClient.pollAlerts(token: String, since: String, botId: String? = null): AlertsPoll {
    val qs = buildString {
        append("?since=").append(enc(since))
        botId?.let { append("&bot=").append(enc(it)) }
    }
    val r = call("GET", "/api/v1/alerts$qs", token, null)
    return AlertsPoll(r.objs("alerts").map(ServerAlert::from), r.str("next_since"))
}

/** A bot's notification prefs: GET/PUT /api/v1/bots/<id>/notifications. */
data class BotNotifications(
    val muteInterfaceSounds: Boolean, val completionSound: String, val alerts: Map<String, Boolean>,
) {
    companion object {
        fun from(o: JsonObject) = BotNotifications(
            o.bool("mute_interface_sounds"), o.str("completion_sound"), o.boolMap("alerts"),
        )
    }
}

suspend fun ApiClient.botNotifications(token: String, id: String): BotNotifications =
    BotNotifications.from(call("GET", "${botPath(id)}/notifications", token, null))

suspend fun ApiClient.setBotNotifications(token: String, id: String, prefs: BotNotifications): BotNotifications {
    val body = o(
        "mute_interface_sounds" to JsonPrimitive(prefs.muteInterfaceSounds),
        "completion_sound" to JsonPrimitive(prefs.completionSound),
        "alerts" to bools(prefs.alerts),
    )
    return BotNotifications.from(call("PUT", "${botPath(id)}/notifications", token, body))
}
