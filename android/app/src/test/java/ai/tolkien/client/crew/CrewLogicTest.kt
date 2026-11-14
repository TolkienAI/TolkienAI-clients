package ai.tolkien.client.crew

import ai.tolkien.client.api.Approval
import ai.tolkien.client.api.Avatar
import ai.tolkien.client.api.Bot
import ai.tolkien.client.api.Bucket
import ai.tolkien.client.api.CrewTask
import ai.tolkien.client.api.HistoryMessage
import ai.tolkien.client.api.LastActivity
import ai.tolkien.client.api.TaskCounts
import ai.tolkien.client.api.TaskProgress
import java.time.ZoneId
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertIs
import kotlin.test.assertTrue

/** The rules of the team screens, with no service and no brain anywhere near them. */
class CrewLogicTest {
    private fun bot(id: String, name: String = id.replaceFirstChar { it.uppercase() }, role: String = "", group: String = "",
                    chief: Boolean = false, status: String = "idle", threads: Int = 0, preview: String? = null) =
        Bot(id, name, role, chief, group, Avatar(if (chief) "#6fb39f" else "#d98c5f", name.take(1)), status, null, "gemini", "standard",
            emptyList(), "", preview?.let { LastActivity("2026-11-14T07:16:39-0800", "t-1", "done", it) }, threads, TaskCounts(),
            Bucket(), Bucket(), "", "")

    private val chief = bot("chief", "TolkienAI", chief = true)
    private val wren = bot("wren", role = "drafts blog posts", group = "writing", threads = 2, preview = "draft a post — Here is…")
    private val ada = bot("ada-byte", "Ada Byte", role = "android stuff", group = "apps")
    private val quill = bot("quill", role = "proofreads", group = "Writing")
    private val loose = bot("pip", role = "odd jobs")
    private val team = listOf(chief, wren, ada, quill, loose)

    private fun approval(id: String, session: String, turn: String = "", status: String = "pending", created: Double = 0.0) =
        Approval(id, status, "command", "touch x", "why", "", "", "", "", 0.0, session, "app", "gemini", "", "",
            createdEpoch = created, turnId = turn)

    private fun task(id: String, thread: String, status: String, text: String = "do it", result: String = "", error: String = "",
                     created: String = "2026-11-14T07:00:00-0800", note: String = "queued") =
        CrewTask(id, status, "wren", "Wren", text, text, "owner", "", "explicit", "", "app", thread, "", created, "", created, created,
            "", listOf(TaskProgress(created, note)), result, error, "", if (status == "done") "gemini" else "", "", emptyList(), 110, 0.0, "")

    // ---- team list ----

    @Test fun teamCardsPutTheChiefFirstWithAvatarRoleTagPreviewAndThreadCount() {
        val cards = Team.cards(listOf(wren, chief, ada))
        assertEquals(listOf("chief", "wren", "ada-byte"), cards.map { it.id })
        assertEquals("chief", cards[0].roleTag); assertEquals("#6fb39f", cards[0].avatarColor); assertEquals("T", cards[0].avatarGlyph)
        val w = cards[1]
        assertEquals("drafts blog posts", w.roleTag); assertEquals("#d98c5f", w.avatarColor); assertEquals("W", w.avatarGlyph)
        assertEquals("draft a post — Here is…", w.preview); assertEquals(2, w.threadCount)
        assertEquals("No tasks yet.", cards[2].preview)
    }

    @Test fun aBotWaitingForReviewIsFlagged() {
        assertTrue(Team.cards(listOf(chief, wren.copy(status = "waiting-review")))[1].needsYou)
    }

    // ---- groups ----

    @Test fun departmentsAreTheOwnersGroupsChiefFirstUngroupedLast() {
        val d = Departments.of(team)
        assertEquals(listOf("Headquarters", "writing", "apps", "No group yet"), d.map { it.title })
        assertEquals(listOf("wren", "quill"), d[1].bots.map { it.id }, "group names match whatever their case")
        assertEquals(listOf("pip"), d.last().bots.map { it.id })
        assertEquals(listOf("writing", "apps"), Departments.groupNames(team))
    }

    @Test fun aGroupOnTheChiefMovesItOutOfHeadquarters() {
        val d = Departments.of(listOf(chief.copy(group = "writing"), wren))
        assertEquals(listOf("writing"), d.map { it.title }); assertEquals(listOf("chief", "wren"), d[0].bots.map { it.id })
    }

    @Test fun noBotsMeansOnlyTheChief() {
        assertEquals(listOf("Headquarters"), Departments.of(listOf(chief)).map { it.title })
        assertEquals(emptyList(), Departments.groupNames(listOf(chief)))
    }

    @Test fun searchMatchesNameRoleOrGroup() {
        assertEquals(listOf("wren", "quill"), Departments.search(team, "writ").map { it.id })
        assertEquals(listOf("ada-byte"), Departments.search(team, "ANDROID").map { it.id })
        assertEquals(listOf("chief"), Departments.search(team, "chief").map { it.id })
        assertEquals(team, Departments.search(team, "  "))
    }

    // ---- @ mentions ----

    @Test fun aPlainMessageIsForWhoeverTheChatIsWith() {
        assertEquals(Addressed(Mention.None, "hello there"), Mentions.parse("  hello there ", team))
        assertEquals(Mention.None, Mentions.parse("mail me @ home", team).mention)
    }

    @Test fun oneBotByNameIdOrDashedName() {
        assertEquals(Addressed(Mention.One(wren), "draft it"), Mentions.parse("@wren draft it", team))
        assertEquals(Addressed(Mention.One(wren), "draft it"), Mentions.parse("@Wren, draft it", team))
        assertEquals(Addressed(Mention.One(ada), "fix the build"), Mentions.parse("@Ada Byte fix the build", team))
        assertEquals(Addressed(Mention.One(ada), "fix the build"), Mentions.parse("@ada-byte: fix the build", team))
    }

    @Test fun aDepartmentTagsEveryBotInIt() {
        val a = Mentions.parse("@writing tighten the intro", team)
        assertEquals(Addressed(Mention.Group("writing", listOf(wren, quill)), "tighten the intro"), a)
    }

    @Test fun everyoneIsEveryBotButNotTheChief() {
        val m = Mentions.parse("@everyone status please", team)
        assertEquals("status please", m.body)
        assertEquals(listOf("wren", "ada-byte", "quill", "pip"), assertIs<Mention.Everyone>(m.mention).bots.map { it.id })
    }

    @Test fun chiefTagIsJustTheChief() {
        assertEquals(Addressed(Mention.Chief, "hello"), Mentions.parse("@chief hello", team))
        assertEquals(Addressed(Mention.Chief, "hello"), Mentions.parse("@TolkienAI hello", team))
    }

    @Test fun anUnknownTagIsNotSentAnywhere() {
        assertEquals(Mention.Unknown("@nobody"), Mentions.parse("@nobody do it", team).mention)
        assertEquals(Mention.Unknown("@wrenfield"), Mentions.parse("@wrenfield do it", team).mention, "a longer word is not the bot")
    }

    @Test fun aBotNameWinsOverAGroupOfTheSameName() {
        val apps = bot("apps", role = "app stuff")
        assertEquals(Mention.One(apps), Mentions.parse("@apps go", team + apps).mention)
    }

    @Test fun hintsOfferBotsDepartmentsAndEveryoneWhileATagIsTyped() {
        assertEquals(listOf("@wren", "@writing"), Mentions.hints("@wr", team).map { it.tag })
        assertTrue(Mentions.hints("@", team).map { it.tag }.containsAll(listOf("@wren", "@ada-byte", "@quill")))
        assertEquals(listOf("@everyone"), Mentions.hints("@ev", team).map { it.tag })
        assertEquals(emptyList(), Mentions.hints("@wren draft", team), "the hint goes away once the tag is done")
        assertEquals(emptyList(), Mentions.hints("@", listOf(chief)), "no bots, nothing to tag")
    }

    // ---- time ----

    @Test fun serviceTimestampsAreReadWithAndWithoutAColonInTheOffset() {
        assertEquals(1794669399.0, Times.epoch("2026-11-14T07:16:39-0800"))
        assertEquals(1794669399.0, Times.epoch("2026-11-14T07:16:39-08:00"))
        assertEquals(0.0, Times.epoch("")); assertEquals(0.0, Times.epoch("yesterday"))
        val la = ZoneId.of("America/Los_Angeles")
        assertEquals("7:16 AM", Times.short("2026-11-14T07:16:39-0800", la, nowEpoch = 1794669399.0 + 3600))
        assertEquals("Nov 14, 7:16 AM", Times.short("2026-11-14T07:16:39-0800", la, nowEpoch = 1794669399.0 + 86400 * 2))
        assertEquals("soon", Times.short("soon", la))
    }

    // ---- a bot's thread ----

    @Test fun aThreadIsEachTaskAskedThenItsApprovalThenHowItStands() {
        val th = "crew-wren-t-1"
        val tasks = listOf( // the service sends newest first
            task("t-3", th, "waiting-review", "run it", created = "2026-11-14T07:10:00-0800", note = "waiting for your yes/no (a-9): touch x"),
            task("t-2", th, "failed", "second", error = "The brain failed.", created = "2026-11-14T07:05:00-0800"),
            task("t-1", th, "done", "first", result = "Here it is.", created = "2026-11-14T07:00:00-0800"),
            task("t-0", "crew-wren-t-0", "done", "another thread", result = "x"),
        )
        val asks = listOf(approval("a-9", th, "task-t-3"), approval("a-1", "android-n-1", "t-77"))
        val items = Transcript.forThread(th, "Wren", tasks, emptyList(), asks)
        assertEquals(listOf("first", "Here it is.", "second", "The brain failed.", "run it"),
            items.filterIsInstance<ChatItem.Message>().map { it.text })
        assertEquals(listOf(true, false, true, false, true), items.filterIsInstance<ChatItem.Message>().map { it.fromOwner })
        assertTrue(items.filterIsInstance<ChatItem.Message>()[3].isError)
        assertEquals("a-9", assertIs<ChatItem.Ask>(items[5]).approval.id, "the approval sits right after the task that asked")
        val working = assertIs<ChatItem.Working>(items[6])
        assertEquals("waiting-review", working.status); assertTrue(working.note.contains("a-9"))
        assertEquals(listOf("a-9"), Transcript.pinned(th, asks).map { it.id })
    }

    @Test fun olderTurnsComeFromHistoryAndAreNotShownTwice() {
        val th = "crew-wren-t-1"
        val history = listOf(
            HistoryMessage(true, "ancient ask", "2026-11-01T07:00:00-0800", "", "task-t-old"),
            HistoryMessage(false, "ancient answer", "2026-11-01T07:00:00-0800", "gemini", "task-t-old"),
            HistoryMessage(true, "first", "2026-11-14T07:00:00-0800", "", "task-t-1"),
            HistoryMessage(false, "Here it is.", "2026-11-14T07:00:00-0800", "gemini", "task-t-1"),
        )
        val items = Transcript.forThread(th, "Wren", listOf(task("t-1", th, "done", "first", result = "Here it is.")), history, emptyList())
        assertEquals(listOf("ancient ask", "ancient answer", "first", "Here it is."), items.map { (it as ChatItem.Message).text })
    }

    // ---- the chief's chat ----

    @Test fun theChiefsChatWeavesApprovalsAndLocalLinesIntoHistory() {
        val s = "android-n-1"
        val history = listOf(
            HistoryMessage(true, "run the thing", "2026-11-14T07:00:10-0800", "", "t1"),
            HistoryMessage(false, "Done.", "2026-11-14T07:00:10-0800", "gemini", "t1"),
            HistoryMessage(false, "Wren finished task t-5", "2026-11-14T07:02:00-0800", "gemini", "", kind = "crew_report", taskId = "t-5", bot = "wren"),
        )
        val asks = listOf(approval("a-1", s, "t1", status = "done", created = 5.0), approval("a-2", s, "t2", created = 9.0),
            approval("a-x", "crew-wren-t-1", "task-t-1"))
        val local = listOf(
            LocalLine(ChatItem.Message("me-0", true, "old local copy of turn t1", 0.0), anchor = 0, turnId = "t1"),
            LocalLine(ChatItem.Message("me-1", true, "now run another", 0.0), anchor = 3),
            LocalLine(ChatItem.Ask("a-a-2", approval("a-2", s, "t2", status = "pending")), anchor = 3, turnId = "t2"),
        )
        val items = Transcript.forChief(s, history, asks, local, mapOf("wren" to "Wren"), mapOf("t1" to "gemini · 12 tok"))
        assertEquals(listOf("msg:run the thing", "ask:a-1", "msg:Done.", "msg:Wren finished task t-5", "msg:now run another", "ask:a-2"),
            items.map { if (it is ChatItem.Ask) "ask:${it.approval.id}" else "msg:${(it as ChatItem.Message).text}" })
        val msgs = items.filterIsInstance<ChatItem.Message>()
        assertEquals("gemini · 12 tok", msgs[1].footer, "the small print seen when the reply arrived is kept")
        assertTrue(msgs[2].isReport); assertEquals("TolkienAI · report on Wren", msgs[2].speaker)
        assertEquals(listOf("a-2"), Transcript.pinned(s, asks).map { it.id })
    }

    @Test fun aLocalLineAddedMidHistoryStaysWhereItWasAdded() {
        val history = listOf(HistoryMessage(true, "one", "", "", "t1"), HistoryMessage(false, "two", "", "g", "t1"),
            HistoryMessage(false, "late report", "", "g", "", kind = "crew_report", taskId = "t-9", bot = "ada"))
        val local = listOf(LocalLine(ChatItem.Note("n-0", "sent to everyone"), anchor = 2))
        val items = Transcript.forChief("s", history, emptyList(), local)
        assertEquals(listOf("one", "two", "sent to everyone", "late report"),
            items.map { if (it is ChatItem.Note) it.text else (it as ChatItem.Message).text })
    }

    @Test fun outcomesReadInPlainWords() {
        assertEquals("Denied — nothing ran · by node:n-1", Transcript.outcome(approval("a", "s", status = "denied").copy(decidedBy = "node:n-1")))
        assertEquals("Expired with no answer — nothing ran", Transcript.outcome(approval("a", "s", status = "expired")))
        assertEquals("Approved — done", Transcript.outcome(approval("a", "s", status = "done")))
    }
}
