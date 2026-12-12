package ai.tolkien.client.api

import kotlinx.coroutines.runBlocking
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertTrue

/**
 * The alerts poll and a bot's notification prefs against a fake service answering the shapes agreed
 * in the parity-batch-1 contract (thread cdecec8b / message bcca2b90, Dec 11 2026): what the app
 * sends, and what it reads.
 */
class AlertsApiTest {
    private fun <T> withServer(block: (FakeServer, ApiClient) -> T): T = FakeServer().use { s -> block(s, JvmApiClient(s.url)) }

    @Test fun pollAlertsReadsEveryField() = withServer { s, c ->
        s.on("GET /api/v1/alerts", 200, """{"ok":true,"alerts":[
            {"id":"a1","event":"job_done","bot":"wren","title":"Wren finished a job","body":"Daily digest sent.","at":"2026-12-11T19:00:00Z","task_id":"t1","approval_id":""},
            {"id":"a2","event":"message","bot":"wren","title":"Wren","body":"Here's the draft.","at":"2026-12-11T19:05:00Z","task_id":"","approval_id":""}
        ],"next_since":"a2"}""")
        val poll = runBlocking { c.pollAlerts("T", "", "wren") }
        assertEquals("a2", poll.nextSince)
        assertEquals(2, poll.alerts.size)
        assertEquals(ServerAlert("a1", "job_done", "wren", "Wren finished a job", "Daily digest sent.", "2026-12-11T19:00:00Z", "t1", ""), poll.alerts[0])
        assertEquals("message", poll.alerts[1].event)
    }

    @Test fun pollAlertsSendsTheCursorBack() = withServer { s, c ->
        s.on("GET /api/v1/alerts", 200, """{"ok":true,"alerts":[],"next_since":"a2"}""")
        val poll = runBlocking { c.pollAlerts("T", "a2") }
        assertTrue(poll.alerts.isEmpty())
        assertEquals("a2", poll.nextSince)
        assertEquals("GET", s.seen.last().method)
        assertTrue(s.seen.last().path.contains("since=a2"))
    }

    @Test fun pollAlertsMissingEndpointIsRecognisable() = withServer { s, c ->
        s.on("GET /api/v1/alerts", 404, """{"ok":false,"error":"No such page or endpoint.","code":"not_found"}""")
        val e = kotlin.runCatching { runBlocking { c.pollAlerts("T", "") } }.exceptionOrNull() as ApiException
        assertTrue(e.isMissingEndpoint)
    }

    @Test fun botNotificationsReadsAndWritesTheSameShape() = withServer { s, c ->
        s.on("GET /api/v1/bots/wren/notifications", 200,
            """{"ok":true,"mute_interface_sounds":false,"completion_sound":"chime","alerts":{"approval_needed":true,"task_done":true,"task_failed":false,"turn_done":false,"job_done":true,"message":true}}""")
        val prefs = runBlocking { c.botNotifications("T", "wren") }
        assertEquals("chime", prefs.completionSound)
        assertEquals(mapOf("approval_needed" to true, "task_done" to true, "task_failed" to false, "turn_done" to false, "job_done" to true, "message" to true), prefs.alerts)

        s.on("PUT /api/v1/bots/wren/notifications", 200,
            """{"ok":true,"mute_interface_sounds":true,"completion_sound":"","alerts":{"message":false}}""")
        val saved = runBlocking { c.setBotNotifications("T", "wren", BotNotifications(true, "", mapOf("message" to false))) }
        assertTrue(saved.muteInterfaceSounds)
        assertEquals(mapOf("message" to false), saved.alerts)
    }
}
