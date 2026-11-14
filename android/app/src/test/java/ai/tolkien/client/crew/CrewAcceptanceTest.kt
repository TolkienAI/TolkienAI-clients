package ai.tolkien.client.crew

import ai.tolkien.client.api.ApiException
import ai.tolkien.client.api.BotFields
import ai.tolkien.client.api.JvmApiClient
import kotlinx.coroutines.delay
import kotlinx.coroutines.runBlocking
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.jsonArray
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive
import org.testng.SkipException
import org.testng.annotations.BeforeClass
import org.testng.annotations.Test
import java.net.URL
import kotlin.test.assertEquals
import kotlin.test.assertFailsWith
import kotlin.test.assertFalse
import kotlin.test.assertIs
import kotlin.test.assertNotNull
import kotlin.test.assertTrue

/**
 * The app half of the crew spec's acceptance tests, run with the app's own code (ApiClient +
 * CrewController — the class behind every team screen) against a REAL TolkienAI 0.5.0 service:
 * the scratch rig (tools/crew_rig.py), which runs the live repo's routes, crew loop, tool gate,
 * approval queue and sandbox in a throwaway home. Only the brain is a stand-in, so no tokens are spent.
 *
 * Skipped unless TOLKIENAI_RIG_URL and TOLKIENAI_RIG_CONTROL are set; `tools/run-acceptance.sh` does both.
 */
class CrewAcceptanceTest {
    private val url = System.getenv("TOLKIENAI_RIG_URL")
    private val control = System.getenv("TOLKIENAI_RIG_CONTROL")
    private lateinit var crew: CrewController
    private var nodeId = ""

    private fun say(text: String) = println("ACCEPT  $text")
    private fun controlGet(path: String) = Json.parseToJsonElement(URL(control + path).readText()).jsonObject

    private suspend fun until(what: String, timeoutMs: Long = 20_000, check: suspend () -> Boolean) {
        val deadline = System.currentTimeMillis() + timeoutMs
        while (System.currentTimeMillis() < deadline) { if (check()) return; delay(250) }
        error("did not happen in time: $what")
    }

    @BeforeClass fun pairWithTheRig() {
        if (url.isNullOrBlank() || control.isNullOrBlank()) throw SkipException("no scratch rig configured (run tools/run-acceptance.sh)")
        val api = JvmApiClient(url)
        runBlocking {
            val health = api.health()
            val code = controlGet("/code?name=acceptance").getValue("code").jsonPrimitive.content
            val paired = api.pair(code, "Acceptance (jvm)")
            nodeId = paired.nodeId
            val token = paired.token
            crew = CrewController(api, { token }, "android-${paired.nodeId}")
            say("service ${health["version"]?.jsonPrimitive?.content} at $url · paired as ${paired.nodeId} ${paired.capabilities} (code and token not shown)")
        }
    }

    @Test(priority = 1) fun teamListRendersTheBotsWithAvatarsRolesAndThreadCounts() = runBlocking {
        say("")
        say("=== 1. Team list renders the bots with avatars, roles, thread counts ===")
        crew.refreshTeam(); crew.refreshStatus()
        assertEquals(listOf("chief"), crew.state.teamCards.map { it.id }, "a fresh service ships with no built-in bots")
        say("fresh service: ${crew.state.teamCards.map { it.name }} — no built-in bots, the chief alone")

        // The owner makes the bots from the app (+ New → bot). A group is created by naming it.
        crew.createBot(BotFields(name = "Wren", role = "drafts blog posts", group = "writing", personality = "Dry wit. Short sentences."))
        crew.createBot(BotFields(name = "Ada", role = "android builds", group = "apps", avatarGlyph = "A", avatarColor = "#7aa2d6",
            tools = listOf("run_command")))
        crew.createBot(BotFields(name = "Quill", role = "proofreads copy", group = "writing"))
        crew.newTask("wren", "draft a post about owls")
        until("Wren's first task is done") { crew.refreshTeam(); crew.state.bot("wren")?.tasks?.done == 1 }
        crew.closeBot()

        val cards = crew.state.teamCards
        cards.forEach { say("card  [${it.avatarGlyph} ${it.avatarColor}]  ${it.name.padEnd(10)} role tag: ${it.roleTag.padEnd(18)} threads: ${it.threadCount}  status: ${it.status.padEnd(5)} preview: ${it.preview}") }
        assertEquals(listOf("TolkienAI", "Wren", "Ada", "Quill"), cards.map { it.name }, "the chief is the first card")
        assertTrue(cards[0].isChief); assertEquals("chief", cards[0].roleTag); assertEquals("#6fb39f", cards[0].avatarColor); assertEquals("T", cards[0].avatarGlyph)
        assertEquals(listOf("drafts blog posts", "android builds", "proofreads copy"), cards.drop(1).map { it.roleTag })
        assertEquals("A" to "#7aa2d6", cards[2].avatarGlyph to cards[2].avatarColor, "the avatar the owner chose")
        assertTrue(cards.all { it.avatarColor.matches(Regex("#[0-9a-f]{6}")) && it.avatarGlyph.isNotBlank() }, "every card has a colour and a glyph to draw")
        assertEquals(listOf(0, 1, 0, 0), cards.map { it.threadCount })
        assertTrue(cards[1].preview.startsWith("draft a post about owls — "), cards[1].preview)
        say("sidebar groups: " + crew.state.departments.joinToString(" | ") { d -> "${d.title}: ${d.bots.joinToString { it.name }}" })
        assertEquals(listOf("Headquarters", "writing", "apps"), crew.state.departments.map { it.title })
        assertEquals(listOf("Wren", "Quill"), crew.state.departments[1].bots.map { it.name })
        assertFailsWith<ApiException> { crew.createBot(BotFields(name = "wren")) }.also { say("a second Wren is refused: ${it.httpCode} ${it.message}") }
        say("PASS 1")
    }

    @Test(priority = 2) fun tappingABotShowsItsThreadsAndTappingAThreadOpensChat() = runBlocking {
        say("")
        say("=== 2. Tapping a bot shows its threads; tapping a thread opens chat ===")
        crew.openBot("wren")
        val open = assertNotNull(crew.state.openBot)
        say("tap Wren → ${open.threads.size} thread(s), ${open.tasks.size} task(s); soul: \"${open.bot.personality}\"")
        open.threads.forEach { say("thread  ${it.id}  \"${it.title}\"  ${Team.threadLine(it).substringBeforeLast(" · ")}  preview: ${it.preview}") }
        val thread = open.threads.single()
        assertEquals("draft a post about owls", thread.title); assertEquals("done", thread.status); assertEquals(1, thread.taskCount)
        assertEquals("Dry wit. Short sentences.", open.bot.personality)

        crew.openThread(thread.id)
        val items = crew.threadItems
        items.forEach { m -> m as ChatItem.Message; say("chat  ${if (m.fromOwner) "you ▸" else "${m.speaker} ▸"} ${m.text}   (${Times.short(m.epoch)}${if (m.footer.isBlank()) "" else " · " + m.footer})") }
        assertEquals(2, items.size)
        val (mine, theirs) = items.map { it as ChatItem.Message }
        assertTrue(mine.fromOwner); assertEquals("draft a post about owls", mine.text)
        assertFalse(theirs.fromOwner); assertEquals("Wren", theirs.speaker); assertEquals("Wren here. You said: draft a post about owls", theirs.text)
        assertTrue(mine.epoch > 0 && theirs.epoch >= mine.epoch, "bubbles carry timestamps")
        assertEquals(2, crew.state.threadHistory.size, "the same thread read through GET /chat/history")
        say("PASS 2")
    }

    @Test(priority = 3) fun assigningATaskFromTheAppWorksEndToEnd() = runBlocking {
        say("")
        say("=== 3. Assigning a task from the app works end to end ===")
        // (a) in the open thread with Wren: the composer continues that thread
        val sent = assertNotNull(crew.sendToBot("now tighten the first paragraph [slow]"))
        say("composer in Wren's thread → chief: \"${sent.chief}\"")
        assertTrue(sent.chief.startsWith("Handing this to Wren (drafts blog posts). Task ${sent.task.id}."))
        assertEquals(crew.state.openThreadId, sent.task.thread, "it continued the open thread")
        until("the bot is seen working") { crew.refreshOpenBot(); crew.state.openBot!!.tasks.first { it.id == sent.task.id }.status == "running" }
        val working = assertIs<ChatItem.Working>(crew.threadItems.last())
        say("while it runs the chat shows: [${Transcript.statusWord(working.status)}] ${working.note}")
        until("the task is done") { crew.refreshOpenBot(); crew.state.openBot!!.tasks.first { it.id == sent.task.id }.status == "done" }
        crew.threadItems.forEach { m -> m as ChatItem.Message; say("chat  ${if (m.fromOwner) "you ▸" else "${m.speaker} ▸"} ${m.text}") }
        assertEquals(listOf("draft a post about owls", "Wren here. You said: draft a post about owls", "now tighten the first paragraph [slow]",
            "Wren here. You said: now tighten the first paragraph [slow]"), crew.threadItems.map { (it as ChatItem.Message).text })
        val done = crew.state.openBot!!.tasks.first { it.id == sent.task.id }
        say("task ${done.id}: ${done.status} · ${done.brain} · ${done.totalTokens} tokens · report: \"${done.report.lines().first()}\"")
        assertEquals(110, done.totalTokens); assertTrue(done.report.startsWith("Wren (drafts blog posts) finished task ${done.id}"))
        crew.refreshTeam()
        assertEquals(220, crew.state.bot("wren")!!.usageSinceReset.totalTokens, "Wren's own token bucket (Usage section)")
        say("Wren's usage bucket: ${crew.state.bot("wren")!!.usageSinceReset.turns} turns · ${crew.state.bot("wren")!!.usageSinceReset.totalTokens} tokens")

        // (b) + New → task → "let the chief pick": role match, the chief names the bot
        val picked = crew.newTask(null, "proofreads this page please")
        say("+ New → task, chief picks → \"${picked.chief}\"")
        assertEquals("quill", picked.task.bot); assertEquals("quill", crew.state.openBot!!.bot.id, "the app opens the bot the chief picked")
        until("Quill's task is done") { crew.refreshOpenBot(); crew.state.openBot!!.tasks.first().status == "done" }
        assertEquals("Quill here. You said: proofreads this page please", (crew.threadItems.last() as ChatItem.Message).text)

        // (c) in the chief's chat: @one bot, then a department — reports come back into that chat
        crew.closeBot(); crew.loadChiefHistory()
        crew.sendToChief("@wren give me a title")
        val handoff = crew.chiefItems.filterIsInstance<ChatItem.Message>().first { !it.fromOwner && !it.isReport }
        say("chief chat: \"@wren give me a title\" → \"${handoff.text}\"  (${handoff.footer})")
        assertTrue(handoff.text.startsWith("Handing this to Wren"), handoff.text)
        assertEquals("handed to Wren · no brain called", handoff.footer)
        crew.sendToChief("@writing say hello")
        say("chief chat: \"@writing say hello\" → " + crew.chiefItems.filterIsInstance<ChatItem.Message>()
            .last { !it.fromOwner && !it.isReport }.text.replace("\n", " / "))
        until("three reports arrive in the chief's chat") { crew.refreshTeam(); crew.chiefItems.count { it is ChatItem.Message && it.isReport } == 3 }
        crew.chiefItems.forEach { if (it is ChatItem.Message) say("chief chat  ${if (it.fromOwner) "you ▸" else "${it.speaker} ▸"} ${it.text.lines().first()}") }
        val texts = crew.chiefItems.filterIsInstance<ChatItem.Message>()
        assertEquals(listOf("@wren give me a title", "@writing say hello"), texts.filter { it.fromOwner }.map { it.text.lowercase() })
        assertEquals(1, crew.chiefItems.count { it is ChatItem.Message && it.text.startsWith("Handing this to Wren (drafts blog posts). Task") && !it.text.contains("\n") },
            "the hand-over line shows once: the local copy gave way to the server's record")
        assertEquals(setOf("TolkienAI · report on Wren", "TolkienAI · report on Quill"), texts.filter { it.isReport }.map { it.speaker }.toSet())
        crew.sendToChief("@nobody do a thing")
        say("an unknown tag: " + (crew.chiefItems.last() as ChatItem.Note).text)
        say("PASS 3")
    }

    @Test(priority = 4) fun toReviewShowsAPendingApprovalAndTheTapApprovesOrDeniesIt() = runBlocking {
        say("")
        say("=== 4. \"To review\" shows a pending approval and the tap approves/denies it ===")
        crew.refreshTeam()
        assertEquals(0, crew.state.reviewCount); say("To review pill: ${crew.state.reviewCount}")

        // --- approve ---
        crew.openBot("ada"); crew.startThread()
        val sent = assertNotNull(crew.sendToBot("make the marker. run: touch app-approved.txt"))
        until("the approval is waiting") { crew.refreshTeam(); crew.state.reviewCount == 1 }
        crew.refreshOpenBot()
        val item = crew.state.review.single()
        say("To review pill: ${crew.state.reviewCount} → ${item.botName} asks [${item.approval.kind}] \"${item.approval.action}\" for task \"${item.taskTitle}\" (${item.taskStatus})")
        say("   why: ${item.approval.whyAsked} · the brain says (unverified): ${item.approval.agentReason}")
        assertEquals("touch app-approved.txt", item.approval.action); assertEquals("Ada", item.botName); assertEquals("waiting-review", item.taskStatus)
        assertEquals("waiting-review", crew.state.bot("ada")!!.status); assertTrue(crew.state.teamCards.first { it.id == "ada" }.needsYou)
        val pinned = crew.pinned(chief = false)
        assertEquals(listOf(item.approval.id), pinned.map { it.id }, "pinned above the composer of the chat where it was asked")
        val inline = crew.threadItems.filterIsInstance<ChatItem.Ask>().single()
        assertEquals(item.approval.id, inline.approval.id)
        say("inline in Ada's chat, in order: " + crew.threadItems.joinToString(" → ") { it::class.simpleName!! } + " · pinned: ${pinned.map { it.id }}")
        assertFalse(controlGet("/state").getValue("workspace").jsonArray.any { it.jsonPrimitive.content == "app-approved.txt" }, "nothing ran while it waited")

        val yes = crew.decide(item.approval.id, approve = true)
        say("tap Approve → ${yes.approval.status} by ${yes.approval.decidedBy}")
        assertEquals("approved", yes.approval.status); assertEquals("node:$nodeId", yes.approval.decidedBy)
        until("Ada's task finishes") { crew.refreshOpenBot(); crew.state.openBot!!.tasks.first { it.id == sent.task.id }.status == "done" }
        crew.refreshTeam(forceApprovals = true)
        assertTrue(controlGet("/state").getValue("workspace").jsonArray.any { it.jsonPrimitive.content == "app-approved.txt" }, "it ran — once")
        assertEquals(0, crew.state.reviewCount); assertTrue(crew.pinned(chief = false).isEmpty())
        val after = crew.threadItems.filterIsInstance<ChatItem.Ask>().single().approval
        say("To review pill: ${crew.state.reviewCount} · the file exists on the service · the inline card now reads: ${Transcript.outcome(after).substringBefore(" · 2")}")
        assertTrue(after.wasApproved)
        assertEquals(409, assertFailsWith<ApiException> { crew.decide(item.approval.id, approve = true) }.httpCode, "one yes, one action, once")

        // --- deny ---
        val second = assertNotNull(crew.sendToBot("and another. run: touch app-denied.txt"))
        until("the second approval is waiting") { crew.refreshTeam(); crew.state.reviewCount == 1 }
        val ask = crew.state.review.single()
        say("To review pill: ${crew.state.reviewCount} → ${ask.botName} asks \"${ask.approval.action}\"")
        val no = crew.decide(ask.approval.id, approve = false)
        say("tap Deny → ${no.approval.status} by ${no.approval.decidedBy}")
        assertEquals("denied", no.approval.status)
        until("the denied task finishes") { crew.refreshOpenBot(); crew.state.openBot!!.tasks.first { it.id == second.task.id }.status == "done" }
        val denied = crew.state.openBot!!.tasks.first { it.id == second.task.id }
        say("the task ends \"${denied.status}\" with the tool ${denied.toolsUsed.map { it.status }} — the bot was told no: \"${denied.result}\"")
        assertEquals(listOf("denied"), denied.toolsUsed.map { it.status })
        assertFalse(controlGet("/state").getValue("workspace").jsonArray.any { it.jsonPrimitive.content == "app-denied.txt" }, "nothing ran")

        // Past decisions live in Approvals History (and nowhere "live").
        crew.refreshTeam(forceApprovals = true)
        val history = crew.state.history
        history.forEach { say("Approvals History  ${it.id}  \"${it.action}\"  ${Transcript.outcome(it).substringBefore(" · 2")}") }
        assertEquals(listOf("touch app-denied.txt", "touch app-approved.txt"), history.map { it.action })
        assertEquals(0, crew.state.reviewCount)
        say("PASS 4")
    }
}
