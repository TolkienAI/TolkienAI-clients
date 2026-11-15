package ai.tolkien.client.api

import kotlinx.coroutines.runBlocking
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertFailsWith
import kotlin.test.assertFalse
import kotlin.test.assertNull
import kotlin.test.assertTrue

/** The crew endpoints (served contract, section 7) against a fake server: what is sent, what is read. */
class ApiClientCrewTest {
    private fun <T> withServer(block: (FakeServer, ApiClient) -> T): T = FakeServer().use { s -> block(s, JvmApiClient(s.url)) }

    private val wren = """{"id":"wren","name":"Wren","role":"drafts blog posts","is_chief":false,"group":"writing",
        "avatar":{"color":"#d98c5f","glyph":"W"},"status":"waiting-review","brain":null,"brain_effective":"gemini","brain_kind":"standard",
        "tools":["read_file"],"personality":"Dry wit.","last_activity":{"at":"2026-11-14T07:16:39-0800","task_id":"t-1a2b3c4d","status":"done","preview":"draft the post — Here is…"},
        "thread_count":2,"tasks":{"queued":1,"running":0,"waiting-review":1,"done":3,"failed":1},
        "usage":{"since_reset":{"turns":2,"total_tokens":220},"all_time":{"turns":5,"input_tokens":500,"output_tokens":50,"total_tokens":550,"est_cost_usd":0.01}},
        "created_at":"2026-11-13T10:00:00-0800","updated_at":"2026-11-14T07:00:00-0800","a_new_field":1}"""
    private val chief = """{"id":"chief","name":"TolkienAI","role":"the chief","is_chief":true,"group":"","avatar":{"color":"#6fb39f","glyph":"T"},
        "status":"idle","brain":null,"brain_effective":"gemini","brain_kind":"standard","tools":["read_file","run_command"],"last_activity":null,"thread_count":0}"""
    private val task = """{"id":"t-1a2b3c4d","status":"queued","bot":"wren","bot_name":"Wren","title":"draft the post","text":"draft the post",
        "owner":"owner","by":"node:n-1","how":"explicit","routing":"you named it","door":"app","origin_session":null,"thread":"crew-wren-t-1a2b3c4d",
        "created_at":"2026-11-14T07:16:39-0800","started_at":null,"finished_at":null,"updated_at":"2026-11-14T07:16:39-0800","approval_id":null,
        "approvals":[],"progress":[{"at":"2026-11-14T07:16:39-0800","note":"queued for Wren"}],"result":null,"error":null,"note":null,"brain":null,
        "model":null,"tools_used":[],"total_tokens":null,"est_cost_usd":null,"report":null,"reported_at":null}"""

    @Test fun botsListsTheCardsChiefFirstWithTheReviewCount() = withServer { s, c ->
        s.on("GET /api/v1/bots", 200, """{"ok":true,"bots":[$chief,$wren],"review_count":2}""")
        val list = runBlocking { c.bots("TOK") }
        assertEquals("Bearer TOK", s.seen.single().auth)
        assertTrue(list.crewAvailable); assertEquals(2, list.reviewCount)
        assertEquals(listOf("chief", "wren"), list.bots.map { it.id }); assertTrue(list.bots[0].isChief)
        val w = list.bots[1]
        assertEquals(Avatar("#d98c5f", "W"), w.avatar); assertEquals("drafts blog posts", w.role); assertEquals("writing", w.group)
        assertEquals("waiting-review", w.status); assertNull(w.brain); assertEquals("gemini", w.brainEffective)
        assertEquals(2, w.threadCount); assertEquals("draft the post — Here is…", w.lastActivity?.preview)
        assertEquals(TaskCounts(1, 0, 1, 3, 1), w.tasks); assertEquals(2, w.tasks.open)
        assertEquals(220, w.usageSinceReset.totalTokens); assertEquals(0.01, w.usageAllTime.estCostUsd)
        assertNull(list.bots[0].lastActivity, "a JSON null reads as no activity")
    }

    @Test fun aServiceOlderThanTheCrewShowsTheChiefAlone() = withServer { s, c ->
        // no route registered: the fake answers 404 not_found, as service 0.4.0 does
        val list = runBlocking { c.bots("T") }
        assertFalse(list.crewAvailable); assertEquals(listOf("chief"), list.bots.map { it.id }); assertEquals("TolkienAI", list.bots[0].name)
    }

    @Test fun botsPassesOtherErrorsOn() = withServer { s, c ->
        s.on("GET /api/v1/bots", 403, """{"ok":false,"error":"This device was not given the 'chat' capability.","code":"forbidden"}""")
        assertEquals("forbidden", assertFailsWith<ApiException> { runBlocking { c.bots("T") } }.code)
    }

    @Test fun botDetailCarriesPersonalityTasksAndThreads() = withServer { s, c ->
        s.on("GET /api/v1/bots/wren", 200, """{"ok":true,"bot":$wren,"tasks":[$task],
            "threads":[{"id":"crew-wren-t-1a2b3c4d","title":"draft the post","created_at":"2026-11-14T07:16:39-0800","task_count":1,
                        "status":"queued","updated_at":"2026-11-14T07:16:40-0800","last_task_id":"t-1a2b3c4d","preview":"queued for Wren"}]}""")
        val d = runBlocking { c.bot("T", "wren") }
        assertEquals("Dry wit.", d.bot.personality); assertEquals(listOf("read_file"), d.bot.tools)
        val t = d.tasks.single()
        assertEquals("queued", t.status); assertTrue(t.open); assertEquals("crew-wren-t-1a2b3c4d", t.thread)
        assertEquals("", t.result, "JSON null reads as empty"); assertEquals("queued for Wren", t.progress.single().note)
        assertEquals(BotThread("crew-wren-t-1a2b3c4d", "draft the post", "2026-11-14T07:16:39-0800", "2026-11-14T07:16:40-0800", 1,
            "queued", "t-1a2b3c4d", "queued for Wren"), d.threads.single())
    }

    @Test fun createBotSendsOnlyWhatWasGiven() = withServer { s, c ->
        s.on("POST /api/v1/bots", 200, """{"ok":true,"bot":$wren}""")
        val made = runBlocking { c.createBot("T", BotFields(name = "Wren", role = "drafts blog posts", avatarGlyph = "W", group = "writing")) }
        assertEquals("wren", made.id)
        val body = s.seen.single().body
        assertEquals("""{"name":"Wren","role":"drafts blog posts","avatar":{"glyph":"W"},"group":"writing"}""", body)
    }

    @Test fun createBotNameTakenIsAConflictWithTheServersWords() = withServer { s, c ->
        s.on("POST /api/v1/bots", 409, """{"ok":false,"error":"There is already a bot called 'Wren'.","code":"conflict"}""")
        val e = assertFailsWith<ApiException> { runBlocking { c.createBot("T", BotFields(name = "Wren")) } }
        assertEquals(409, e.httpCode); assertEquals("There is already a bot called 'Wren'.", e.message)
    }

    @Test fun editBotIsAPatchWithOnlyTheChangesAndDefaultBrainAsNull() = withServer { s, c ->
        s.on("PATCH /api/v1/bots/wren", 200, """{"ok":true,"changed":["brain","tools","personality"],"bot":$wren}""")
        runBlocking { c.editBot("T", "wren", BotFields(personality = "Dry wit.", brain = "", tools = listOf("read_file"), avatarColor = "#7aa2d6")) }
        val req = s.seen.single()
        assertEquals("PATCH", req.method); assertEquals("/api/v1/bots/wren", req.path)
        assertEquals("""{"avatar":{"color":"#7aa2d6"},"personality":"Dry wit.","brain":null,"tools":["read_file"]}""", req.body)
    }

    @Test fun editBotCanEmptyTheToolsToChatOnly() = withServer { s, c ->
        s.on("PATCH /api/v1/bots/wren", 200, """{"ok":true,"changed":["tools"],"bot":$wren}""")
        runBlocking { c.editBot("T", "wren", BotFields(tools = emptyList(), brain = "chatgpt")) }
        assertEquals("""{"brain":"chatgpt","tools":[]}""", s.seen.single().body)
    }

    @Test fun assignTaskSendsTheTextAndOnlyTheOptionsUsed() = withServer { s, c ->
        s.on("POST /api/v1/bots/wren/tasks", 200,
            """{"ok":true,"chief":"Handing this to Wren (drafts blog posts). Task t-1a2b3c4d. I will report back when it is done.","task":$task,"bot":$wren}""")
        val sent = runBlocking { c.assignTask("T", "wren", "draft the post") }
        assertEquals("""{"text":"draft the post"}""", s.seen.single().body)
        assertTrue(sent.chief.startsWith("Handing this to Wren")); assertEquals("t-1a2b3c4d", sent.task.id); assertEquals("wren", sent.bot.id)
        runBlocking { c.assignTask("T", "wren", "more", sessionId = "android-n-1", thread = "crew-wren-t-1a2b3c4d", confirmWarning = true) }
        assertEquals("""{"text":"more","session_id":"android-n-1","thread":"crew-wren-t-1a2b3c4d","confirm_warning":true}""", s.seen.last().body)
    }

    @Test fun delegateGoesToTheChiefAsAJsonTrue() = withServer { s, c ->
        s.on("POST /api/v1/bots/chief/tasks", 200, """{"ok":true,"chief":"I picked Wren (drafts blog posts) for this: its role matches \"post\".","task":$task,"bot":$wren}""")
        val sent = runBlocking { c.assignTask("T", "chief", "draft a post", delegate = true) }
        assertEquals("""{"text":"draft a post","delegate":true}""", s.seen.single().body)
        assertEquals("wren", sent.task.bot, "the chief picked the bot")
    }

    @Test fun anAbliteratedBotAsksForConfirmationAndNothingIsQueued() = withServer { s, c ->
        s.on("POST /api/v1/bots/wren/tasks", 503, """{"ok":false,"error":"Wren runs on an abliterated brain — not confirmed, so nothing was queued or sent.",
            "code":"brain_blocked","needs_confirmation":true,"warning":"Abliterated brain selected. Short jobs only."}""")
        val e = assertFailsWith<ApiException> { runBlocking { c.assignTask("T", "wren", "x") } }
        assertTrue(e.needsConfirmation); assertEquals("Abliterated brain selected. Short jobs only.", e.warning)
    }

    @Test fun reviewItemsAreApprovalsWithTheirBotAndTask() = withServer { s, c ->
        s.on("GET /api/v1/review", 200, """{"ok":true,"count":2,"review":[
            {"id":"a-1cb0e17f","status":"pending","kind":"command","action":"touch probe.txt","why_asked":"not one of the approved exact command forms",
             "agent_reason":"you asked","effects":"in a sandbox","created_at":"2026-11-14T07:16:58-0800","created_epoch":1794669418.8,
             "expires_at":"2026-11-14T07:26:58-0800","expires_epoch":1794670018.8,"session":"crew-ada-t-774a1e24","turn_id":"task-t-774a1e24",
             "door":"crew","brain":"gemini","decided_at":null,"decided_by":null,"decision_note":"",
             "bot":{"id":"ada","name":"Ada","avatar":{"color":"#7aa2d6","glyph":"A"},"is_chief":false},
             "task":{"id":"t-774a1e24","title":"make the marker","status":"waiting-review"}},
            {"id":"a-2","status":"pending","kind":"build_merge","action":"merge build-1","session":"android-n-1","turn_id":"t9","job_id":"build-20261114-x",
             "bot":{"id":"chief","name":"TolkienAI","avatar":null,"is_chief":true},"task":null}]}""")
        val items = runBlocking { c.review("T") }
        val a = items[0]
        assertEquals("a-1cb0e17f", a.approval.id); assertTrue(a.approval.pending); assertEquals("touch probe.txt", a.approval.action)
        assertEquals("crew-ada-t-774a1e24", a.approval.session); assertEquals("task-t-774a1e24", a.approval.turnId)
        assertEquals(1794669418.8, a.approval.createdEpoch); assertEquals("ada", a.approval.botId); assertEquals("t-774a1e24", a.approval.taskId)
        assertEquals("Ada", a.botName); assertEquals(Avatar("#7aa2d6", "A"), a.botAvatar); assertEquals("waiting-review", a.taskStatus)
        val b = items[1]
        assertTrue(b.botIsChief); assertNull(b.botAvatar); assertEquals("", b.taskId); assertTrue(b.approval.isBuildMerge)
    }

    @Test fun plainApprovalsFromABotsTaskCarryTheBotIdAsText() = withServer { s, c ->
        s.on("GET /api/v1/approvals", 200, """{"ok":true,"approvals":[{"id":"a-1","status":"denied","kind":"command","action":"rm x",
            "session":"crew-ada-t-1","turn_id":"task-t-1","bot":"ada","task_id":"t-1","decided_at":"2026-11-14T07:20:00-0800","decided_by":"node:n-1","decision_note":"no"}]}""")
        val a = runBlocking { c.approvals("T", includeClosed = true) }.single()
        assertEquals("ada", a.botId); assertEquals("t-1", a.taskId); assertEquals("no", a.decisionNote); assertFalse(a.pending)
        assertTrue(s.seen.single().path.endsWith("include_closed=true"))
    }

    @Test fun theChiefsHandOverReplyCarriesTheTaskAndTheBot() = withServer { s, c ->
        s.on("POST /api/v1/chat", 200, """{"ok":true,"turn_id":"handoff-t-1a2b3c4d","session_id":"android-n-1","brain":"chief","model":"",
            "text":"Handing this to Wren (drafts blog posts). Task t-1a2b3c4d. I will report back when it is done.","status":"complete","note":"",
            "tools_used":[],"counter":{"turn":{"total_tokens":0},"session":{"total_tokens":40}},"task":$task,"bot":$wren}""")
        val r = runBlocking { c.chat("T", "android-n-1", "@wren draft the post") }
        assertEquals("t-1a2b3c4d", r.task?.id); assertEquals("Wren", r.bot?.name); assertEquals("chief", r.brain)
    }

    @Test fun historyCarriesTheCrewReportFields() = withServer { s, c ->
        s.on("GET /api/v1/chat/history", 200, """{"ok":true,"session_id":"android-n-1","messages":[
            {"role":"user","text":"@wren draft","at":"2026-11-14T07:00:00-0800","turn_id":"handoff-t-1"},
            {"role":"assistant","text":"Wren finished task t-1","at":"2026-11-14T07:01:00-0800","kind":"crew_report","task_id":"t-1","bot":"wren","brain":"gemini"}]}""")
        val h = runBlocking { c.history("T", "android-n-1") }
        assertEquals("handoff-t-1", h[0].turnId); assertFalse(h[0].isCrewReport)
        assertTrue(h[1].isCrewReport); assertEquals("t-1", h[1].taskId); assertEquals("wren", h[1].bot)
    }

    @Test fun statusCarriesTheChiefsTools() = withServer { s, c ->
        s.on("GET /api/status", 200, """{"ok":true,"version":"0.5.0","tools":["read_file","write_file","run_command","fetch_url"]}""")
        assertEquals(listOf("read_file", "write_file", "run_command", "fetch_url"), runBlocking { c.status("T") }.tools)
    }
}
