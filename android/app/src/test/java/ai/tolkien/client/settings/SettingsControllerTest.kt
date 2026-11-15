package ai.tolkien.client.settings

import ai.tolkien.client.api.ApiClientSettingsTest
import ai.tolkien.client.api.ApiException
import ai.tolkien.client.api.Bot
import ai.tolkien.client.api.BotUpdate
import ai.tolkien.client.api.FakeServer
import ai.tolkien.client.api.JvmApiClient
import ai.tolkien.client.api.MemoryFile
import ai.tolkien.client.api.Routine
import ai.tolkien.client.api.Schedule
import kotlinx.coroutines.runBlocking
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonObject
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertFailsWith
import kotlin.test.assertIs
import kotlin.test.assertNull
import kotlin.test.assertTrue

/** The settings controller against a fake service: what each screen ends up drawing. */
class SettingsControllerTest {
    private val missing = """{"ok":false,"error":"No such page or endpoint.","code":"not_found"}"""
    private val detail = ApiClientSettingsTest().detail
    private val oldDetail = """{"ok":true,"bot":{"id":"wren","name":"Wren","role":"drafts blog posts","is_chief":false,"avatar":{"color":"#d98c5f","glyph":"W"},
        "tools":[],"personality":"Dry wit.","usage":{"since_reset":{"turns":2,"total_tokens":220},"all_time":{"turns":5,"total_tokens":550}}},
        "tasks":[],"threads":[{"id":"crew-wren-t-1","title":"draft a post","created_at":"2026-11-14T08:00:00-0800","updated_at":"2026-11-14T08:01:00-0800",
        "task_count":1,"status":"done","last_task_id":"t-1","preview":"Here it is"}]}"""

    private fun <T> rig(block: suspend (FakeServer, SettingsController) -> T): T = FakeServer().use { s ->
        runBlocking { block(s, SettingsController(JvmApiClient(s.url), { "TOK" })) }
    }

    @Test fun onAnOlderServiceEverySectionSaysWhatIsMissingAndRealDataStandsInWhereItExists() = rig { s, ctl ->
        s.on("GET /api/v1/bots/wren", 200, oldDetail)
        for (p in listOf("skills", "memory", "memory/topics", "memory/logs", "memory/changes", "usage", "history"))
            s.on("GET /api/v1/bots/wren/$p", 404, missing)
        s.on("GET /api/v1/commands", 404, missing); s.on("GET /api/v1/library", 404, missing); s.on("GET /api/v1/routines", 404, missing)
        ctl.open("wren")
        val card = ctl.state.settings.valueOrNull!!.bot
        ctl.loadSkills(); ctl.loadMemory(); ctl.loadUsage(card); ctl.loadHistory(); ctl.loadCommands(); ctl.loadLibrary(); ctl.loadRoutines()
        val st = ctl.state
        assertEquals(Load.Missing("/api/v1/bots/wren/skills"), st.skills)
        assertEquals(Load.Missing("/api/v1/bots/wren/memory"), st.memory)
        assertIs<Load.Missing>(st.topics); assertIs<Load.Missing>(st.logs); assertIs<Load.Missing>(st.changes)
        assertIs<Load.Missing>(st.commands); assertIs<Load.Missing>(st.library); assertIs<Load.Missing>(st.routines)
        // Usage: the bot's own bucket from its crew card — real numbers, said to be from the card.
        assertEquals(Source.BotCard, st.usageSource); assertEquals(220, st.usage.valueOrNull!!.sinceReset.totalTokens)
        // History: the bot's threads from its crew record.
        assertEquals(Source.Threads, st.historySource)
        assertEquals("crew-wren-t-1", st.history.valueOrNull!!.single().session)
    }

    @Test fun aRefusalIsShownInTheServicesWordsNotAsMissing() = rig { s, ctl ->
        s.on("GET /api/v1/bots/wren", 200, detail)
        s.on("GET /api/v1/bots/wren/skills", 403, """{"ok":false,"error":"This device was not given the 'chat' capability.","code":"forbidden"}""")
        ctl.open("wren"); ctl.loadSkills()
        assertEquals(Load.Failed("This device was not given the 'chat' capability."), ctl.state.skills)
    }

    @Test fun aLostPairingIsNotSwallowed() = rig { s, ctl ->
        s.on("GET /api/v1/bots/wren", 401, """{"ok":false,"error":"This device is not paired.","code":"unauthorized"}""")
        assertTrue(assertFailsWith<ApiException> { ctl.open("wren") }.isUnauthorized)
    }

    @Test fun savingReplacesTheSettingsWithTheServicesReply() = rig { s, ctl ->
        s.on("GET /api/v1/bots/wren", 200, detail)
        ctl.open("wren")
        s.on("PUT /api/v1/bots/wren", 200, detail.replace(""""blurb":"drafts blog posts"""", """"blurb":"drafts posts""""))
        ctl.save(BotUpdate(blurb = "drafts posts"))
        assertEquals("drafts posts", ctl.state.settings.valueOrNull!!.blurb)
    }

    @Test fun aNewTopicOpensUnderTheNameTheServiceGaveIt() = rig { s, ctl ->
        s.on("GET /api/v1/bots/wren", 200, detail)
        s.on("GET /api/v1/bots/wren/memory", 200, """{"ok":true,"file":"MEMORY.md","text":"","chars":0,"max_chars":20000}""")
        s.on("GET /api/v1/bots/wren/memory/topics", 200, """{"ok":true,"topics":[{"name":"clients","bytes":9}]}""")
        s.on("GET /api/v1/bots/wren/memory/logs", 200, """{"ok":true,"logs":[],"how":""}""")
        s.on("GET /api/v1/bots/wren/memory/changes", 200, """{"ok":true,"changes":[]}""")
        s.on("POST /api/v1/bots/wren/memory/topics", 200, """{"ok":true,"topic":{"name":"bench-device","text":""}}""")
        s.on("GET /api/v1/bots/wren/memory/topics/bench-device", 200, """{"ok":true,"topic":{"name":"bench-device","text":"","max_chars":50000}}""")
        ctl.open("wren"); ctl.loadMemory()
        assertFailsWith<IllegalArgumentException> { ctl.createTopic("Clients") }   // already there: refused before sending
        assertEquals("bench-device", ctl.createTopic("Bench Device"))
        assertEquals("bench-device", ctl.state.topic.valueOrNull!!.name)
        ctl.closeTopic(); assertIs<Load.Idle>(ctl.state.topic)
    }

    @Test fun viewersShowTheTextOrSayWhyThereIsNone() = rig { s, ctl ->
        s.on("GET /api/v1/library/file", 200, """{"ok":true,"path":"pic.png","bytes":9000,"readable":false,"truncated":false,"text":null,"note":"Not UTF-8 text."}""")
        ctl.viewFile("pic.png")
        assertEquals(Load.Failed("Not UTF-8 text."), ctl.state.viewer!!.body)
        s.on("GET /api/v1/library/file", 200, """{"ok":true,"path":"a.md","bytes":3,"readable":true,"truncated":true,"text":"abc","note":""}""")
        ctl.viewFile("a.md")
        assertEquals(Load.Ready("abc"), ctl.state.viewer!!.body); assertEquals("3 bytes · shortened by the service", ctl.state.viewer!!.meta)
        ctl.viewLog(MemoryFile("2026-11-14", 268, "", "08:00 owls — done", truncated = false, lines = 1))
        assertEquals(Load.Ready("08:00 owls — done"), ctl.state.viewer!!.body); assertEquals("1 line", ctl.state.viewer!!.meta)
        ctl.closeViewer(); assertNull(ctl.state.viewer)
    }

    @Test fun routinesAndCommandsAreCheckedBeforeTheyAreSent() = rig { s, ctl ->
        assertFailsWith<IllegalArgumentException> { ctl.createRoutine(Routine("", "wren", "", "x", Schedule("weekly", "09:00"), "", true)) }
        assertFailsWith<IllegalArgumentException> { ctl.saveCommand("two words", "d", "p") }
        assertTrue(s.seen.isEmpty(), "nothing was sent")
        s.on("POST /api/v1/commands", 409, """{"ok":false,"error":"/task is one of TolkienAI's own words; pick another name.","code":"bad_request"}""")
        val e = assertFailsWith<ApiException> { ctl.saveCommand("task", "d", "p") }
        assertEquals("/task is one of TolkienAI's own words; pick another name.", e.message)
    }

    @Test fun aPictureTooBigAfterShrinkingIsRefusedHere() = rig { s, ctl ->
        s.on("GET /api/v1/bots/wren", 200, detail)
        ctl.open("wren")
        assertFailsWith<IllegalArgumentException> { ctl.uploadPicture(ByteArray(200_000), 196_608) }
        assertTrue(s.seen.none { it.method == "PUT" })
    }

    @Test fun aTranscriptReadsAsWhoSaidWhat() {
        val msgs = listOf(ai.tolkien.client.api.HistoryMessage(true, "hello", "", ""), ai.tolkien.client.api.HistoryMessage(false, "hi Errin", "", "gemini"))
        assertEquals("You\nhello\n\nTolkienAI\nhi Errin", SettingsController.transcript(msgs))
        assertEquals("This conversation has no messages.", SettingsController.transcript(emptyList()))
        // keep the JSON helpers honest: the detail fixture parses
        assertIs<JsonObject>(Json.parseToJsonElement(detail))
        assertIs<Bot>(ai.tolkien.client.api.BotSettings.from(Json.parseToJsonElement(detail) as JsonObject).bot)
    }
}
