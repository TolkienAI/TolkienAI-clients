package ai.tolkien.client.settings

import ai.tolkien.client.api.FakeServer
import ai.tolkien.client.api.JvmApiClient
import ai.tolkien.client.api.Routine
import ai.tolkien.client.api.Schedule
import ai.tolkien.client.api.consultBot
import ai.tolkien.client.api.runRoutine
import ai.tolkien.client.api.scheduleJson
import kotlinx.coroutines.runBlocking
import kotlinx.serialization.json.jsonPrimitive
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertNotNull
import kotlin.test.assertNull
import kotlin.test.assertTrue

class CronScheduleTest {
    @Test
    fun validates5FieldCronExpressions() {
        assertNull(CronSchedule.validate("0 9 * * 1-5"))
        assertNull(CronSchedule.validate("*/15 * * * *"))
        assertNull(CronSchedule.validate("30 8 * * mon-fri"))
        assertNotNull(CronSchedule.validate(""))
        assertNotNull(CronSchedule.validate("0 9 * *"))
        assertNotNull(CronSchedule.validate("0 0 9 * * 1-5"))
        assertNotNull(CronSchedule.validate("0 25 * * *"))
        assertNotNull(CronSchedule.validate("0 9 * * 5-1"))
        assertNotNull(CronSchedule.validate("*/0 * * * *"))
    }

    @Test
    fun describesCommonCronPatternsInPlainEnglish() {
        val wk = CronSchedule.describe("0 9 * * 1-5")
        assertTrue(wk.contains("Weekdays") && wk.contains("09:00"))
        assertEquals("Every 15 minutes", CronSchedule.describe("*/15 * * * *"))
        assertEquals("Every hour on the hour", CronSchedule.describe("0 * * * *"))
        assertEquals("Every day at 08:30", CronSchedule.describe("30 8 * * *"))
        assertEquals("Every Mon at 09:00", CronSchedule.describe("0 9 * * 1"))
    }

    @Test
    fun routinesProblemAndScheduleJsonSupportCron() {
        val good = Routine("", "wren", "Digest", "Summarize PRs", Schedule(kind = "cron", cron = " 0  9 * * 1-5 "), "", true)
        assertNull(Routines.problem(good))
        val bad = good.copy(schedule = Schedule(kind = "cron", cron = "bad"))
        assertNotNull(Routines.problem(bad))
        val json = scheduleJson(good.schedule)
        assertEquals("cron", json["kind"]?.jsonPrimitive?.content)
        assertEquals("0 9 * * 1-5", json["cron"]?.jsonPrimitive?.content)
    }

    @Test
    fun scheduleJsonCoversOnceLimitResetAndUntil() {
        val once = scheduleJson(Schedule("once", at = "2026-01-01 08:00"))
        assertEquals("once", once["kind"]?.jsonPrimitive?.content)
        assertEquals("2026-01-01 08:00", once["at"]?.jsonPrimitive?.content)

        val limitReset = scheduleJson(Schedule("limit_reset", brain = "anthropic"))
        assertEquals("limit_reset", limitReset["kind"]?.jsonPrimitive?.content)
        assertEquals("anthropic", limitReset["brain"]?.jsonPrimitive?.content)
        assertEquals(kotlinx.serialization.json.JsonNull, scheduleJson(Schedule("limit_reset"))["brain"], "blank brain goes out as null")

        val until = scheduleJson(Schedule("until", condition = "the deploy finished", minutes = 15))
        assertEquals("until", until["kind"]?.jsonPrimitive?.content)
        assertEquals("the deploy finished", until["condition"]?.jsonPrimitive?.content)
        assertEquals("15", until["minutes"]?.jsonPrimitive?.content)
    }

    @Test
    fun runRoutineHandles200And404Fallback() = runBlocking {
        FakeServer().use { srv ->
            srv.on("POST /api/v1/routines/r-1/run", 200, """{"ok":true,"task_id":"t-42","message":"Started now"}""")
            srv.on("POST /api/v1/routines/r-old/run", 404, """{"ok":false,"error":"not found"}""")
            val api = JvmApiClient(srv.url)

            val ok = api.runRoutine("tok", "r-1")
            assertTrue(ok.started)
            assertFalse(ok.unsupportedEndpoint)
            assertEquals("t-42", ok.taskId)
            assertEquals("Started now", ok.message)

            val missing = api.runRoutine("tok", "r-old")
            assertFalse(missing.started)
            assertTrue(missing.unsupportedEndpoint)
        }
    }

    @Test
    fun consultBotHandles200And404And501() = runBlocking {
        FakeServer().use { srv ->
            srv.on("POST /api/v1/bots/wren/consult", 200, """{"ok":true,"consulted":{"name":"Wren","answer":"Try the smaller branch first."}}""")
            srv.on("POST /api/v1/bots/old-bot/consult", 404, """{"ok":false,"error":"not found"}""")
            srv.on("POST /api/v1/bots/legacy/consult", 501, """{"ok":false,"error":"not implemented"}""")
            val api = JvmApiClient(srv.url)

            val ok = api.consultBot("tok", "wren", "Which branch should I merge first?")
            assertTrue(ok.answered)
            assertFalse(ok.unsupportedEndpoint)
            assertFalse(ok.botNotFound)
            assertEquals("Try the smaller branch first.", ok.answer)
            assertEquals("Wren", ok.botName)

            // 404 means the bot doesn't exist, not that the endpoint is unsupported.
            val missing = api.consultBot("tok", "old-bot", "Any advice?")
            assertFalse(missing.answered)
            assertFalse(missing.unsupportedEndpoint)
            assertTrue(missing.botNotFound)

            // 501 means the service doesn't support consult at all.
            val unsupported = api.consultBot("tok", "legacy", "Any advice?")
            assertFalse(unsupported.answered)
            assertTrue(unsupported.unsupportedEndpoint)
            assertFalse(unsupported.botNotFound)
        }
    }
}
