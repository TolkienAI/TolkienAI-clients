package ai.tolkien.client.crew

import ai.tolkien.client.api.Approval
import ai.tolkien.client.api.Avatar
import ai.tolkien.client.api.Bot
import ai.tolkien.client.api.Bucket
import ai.tolkien.client.api.FakeServer
import ai.tolkien.client.api.JvmApiClient
import ai.tolkien.client.api.LastActivity
import ai.tolkien.client.api.TaskCounts
import kotlinx.coroutines.runBlocking
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.jsonObject
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertTrue

class PauseAndStopAllTest {
    @Test
    fun botParsesPausedFlagAndPausedStatus() {
        val o1 = Json.parseToJsonElement("""{"id":"wren","name":"Wren","paused":true,"status":"idle"}""").jsonObject
        val o2 = Json.parseToJsonElement("""{"id":"sage","name":"Sage","paused":false,"status":"paused"}""").jsonObject
        val o3 = Json.parseToJsonElement("""{"id":"echo","name":"Echo","paused":false,"status":"idle"}""").jsonObject
        assertTrue(Bot.from(o1).isPaused)
        assertTrue(Bot.from(o2).isPaused)
        assertFalse(Bot.from(o3).isPaused)
    }

    @Test
    fun setBotPausedSupportsPostPatchAndGracefulDegradation() = runBlocking {
        FakeServer().use { srv ->
            srv.on("POST /api/v1/bots/wren/pause", 200, """{"ok":true,"message":"Wren paused"}""")
            srv.on("POST /api/v1/bots/wren/resume", 200, """{"ok":true,"message":"Wren resumed"}""")
            srv.on("PATCH /api/v1/bots/sage", 200, """{"bot":{"id":"sage","paused":true}}""")
            val api = JvmApiClient(srv.url)

            val r1 = api.setBotPaused("tok", "wren", true)
            assertTrue(r1.paused && r1.supportedByService)
            assertEquals("Wren paused", r1.message)

            val r2 = api.setBotPaused("tok", "wren", false)
            assertFalse(r2.paused)
            assertTrue(r2.supportedByService)

            val r3 = api.setBotPaused("tok", "sage", true)
            assertTrue(r3.paused && r3.supportedByService)

            val r4 = api.setBotPaused("tok", "legacy", true)
            assertTrue(r4.paused && !r4.supportedByService)
        }
    }

    @Test
    fun stopAllHaltsBackgroundDeniesApprovalsAndCancelsTasks() = runBlocking {
        FakeServer().use { srv ->
            srv.on("POST /api/v1/chat", 200, """{"reply":"Stopped","turn_id":"t1"}""")
            srv.on("POST /api/v1/approvals/a-1/deny", 200, """{"approval":{"id":"a-1","status":"denied"}}""")
            srv.on("POST /api/v1/tasks/task-9/cancel", 200, """{"ok":true}""")
            val api = JvmApiClient(srv.url)

            val pending = listOf(
                Approval(
                    id = "a-1", status = "pending", kind = "command", action = "rm foo",
                    whyAsked = "", agentReason = "", effects = "", createdAt = "", expiresAt = "",
                    expiresEpoch = 0.0, session = "s1", door = "", brain = "",
                    decidedBy = "", jobId = "", botId = "wren", taskId = "task-9",
                ),
            )
            val bots = listOf(
                Bot(
                    id = "wren", name = "Wren", role = "writer", isChief = false, group = "",
                    avatar = Avatar("#d98c5f", "W"), status = "working", brain = null,
                    brainEffective = "gemini", brainKind = "standard", tools = emptyList(),
                    personality = "", lastActivity = LastActivity("", "task-9", "running", "working"),
                    threadCount = 1, tasks = TaskCounts(), usageSinceReset = Bucket(),
                    usageAllTime = Bucket(), createdAt = "", updatedAt = "",
                ),
            )

            val outcome = api.stopAll("tok", "and-1", pending, bots)
            assertEquals(1, outcome.stoppedBackgroundJobs)
            assertEquals(1, outcome.deniedApprovals)
            assertEquals(1, outcome.cancelledTasks)
            assertTrue(outcome.summary.contains("STOP ALL complete"))
        }
    }
}
