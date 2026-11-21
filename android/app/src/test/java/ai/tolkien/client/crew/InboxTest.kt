package ai.tolkien.client.crew

import ai.tolkien.client.api.Approval
import ai.tolkien.client.api.Avatar
import ai.tolkien.client.api.Bot
import ai.tolkien.client.api.BotThread
import ai.tolkien.client.api.Bucket
import ai.tolkien.client.api.LastActivity
import ai.tolkien.client.api.ReviewItem
import ai.tolkien.client.api.TaskCounts
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertNotEquals
import kotlin.test.assertTrue

/** What the Bots and Chat tabs show, worked out from what the service sent. */
class InboxTest {
    private fun bot(id: String, name: String = id.replaceFirstChar { it.uppercase() }, role: String = "", group: String = "",
                    chief: Boolean = false, status: String = "idle", threads: Int = 0, at: String? = null, preview: String = "") =
        Bot(id, name, role, chief, group, Avatar("#d98c5f", name.take(1)), status, null, "gemini", "standard", emptyList(), "",
            at?.let { LastActivity(it, "t-1", "done", preview) }, threads, TaskCounts(), Bucket(), Bucket(), "", "")

    private fun thread(id: String, updated: String, title: String = id, status: String = "done") =
        BotThread(id, title, updated, updated, 1, status, "t-$id", "preview of $id")

    private val chief = bot("chief", "TolkienAI", chief = true)
    private val wren = bot("wren", role = "drafts blog posts", group = "writing", at = "2026-11-20T09:00:00-0800", preview = "Here is the draft")
    private val ada = bot("ada", "Ada", role = "android stuff", group = "apps")
    private val quill = bot("quill", role = "proofreads", status = "waiting-review")
    private val team = listOf(wren, chief, quill, ada)

    private fun review(botId: String, isChief: Boolean = false) = ReviewItem(
        Approval("a-$botId", "pending", "command", "touch x", "", "", "", "", "", 0.0, "s", "app", "gemini", "", ""),
        botId, botId, null, isChief, "", "", "")

    // ---- Bots tab: contacts ----

    @Test fun contactsListTheChiefFirstThenBotsByName() {
        assertEquals(listOf("chief", "ada", "quill", "wren"), Contacts.rows(team, emptyList()).map { it.bot.id })
    }

    @Test fun aContactCarriesItsBlurbLastActivityAndPreview() {
        val w = Contacts.rows(team, emptyList()).first { it.bot.id == "wren" }
        assertEquals("drafts blog posts", w.blurb); assertEquals("Here is the draft", w.lastLine); assertTrue(w.lastWhen.isNotBlank())
        val a = Contacts.rows(team, emptyList()).first { it.bot.id == "ada" }
        assertEquals("No tasks yet.", a.lastLine); assertEquals("", a.lastWhen)
        assertEquals("No role yet.", Contacts.rows(listOf(bot("pip")), emptyList()).single().blurb)
    }

    @Test fun anApprovalWaitingOnABotBadgesItsRow() {
        val rows = Contacts.rows(team, listOf(review("wren"), review("wren"), review("chief", isChief = true))).associate { it.bot.id to it.pending }
        assertEquals(2, rows["wren"]); assertEquals(1, rows["chief"]); assertEquals(0, rows["ada"])
    }

    @Test fun aBotWaitingForReviewIsBadgedEvenBeforeTheReviewListArrives() {
        assertEquals(1, Contacts.rows(team, emptyList()).first { it.bot.id == "quill" }.pending)
    }

    @Test fun searchFindsContactsByNameRoleOrGroup() {
        assertEquals(listOf("wren"), Contacts.rows(team, emptyList(), "draft").map { it.bot.id })
        assertEquals(listOf("ada"), Contacts.rows(team, emptyList(), "APPS").map { it.bot.id })
        assertEquals(listOf("quill"), Contacts.rows(team, emptyList(), "qui").map { it.bot.id })
        assertTrue(Contacts.rows(team, emptyList(), "zzz").isEmpty())
    }

    // ---- Chat tab: recent threads ----

    @Test fun recentThreadsAreNewestFirstAcrossBots() {
        val byBot = mapOf(
            "wren" to listOf(thread("w1", "2026-11-18T10:00:00-0800"), thread("w2", "2026-11-20T10:00:00-0800")),
            "ada" to listOf(thread("a1", "2026-11-19T10:00:00-0800")),
        )
        val got = Inbox.recent(team, byBot)
        assertEquals(listOf("w2", "a1", "w1"), got.map { it.thread.id })
        assertEquals(listOf("wren", "ada", "wren"), got.map { it.botId })
        assertEquals("Wren", got[0].botName)
    }

    @Test fun recentThreadsLeaveOutTheChiefAndBotsThatAreGone() {
        val byBot = mapOf("chief" to listOf(thread("c1", "2026-11-20T10:00:00-0800")), "gone" to listOf(thread("g1", "2026-11-20T11:00:00-0800")),
            "ada" to listOf(thread("a1", "2026-11-19T10:00:00-0800")))
        assertEquals(listOf("a1"), Inbox.recent(team, byBot).map { it.thread.id })
    }

    @Test fun recentThreadsAreCappedAtTheLimit() {
        val many = (1..60).map { thread("t$it", "2026-11-%02dT10:00:00-0800".format(1 + it % 28)) }
        assertEquals(40, Inbox.recent(team, mapOf("ada" to many)).size)
        assertEquals(5, Inbox.recent(team, mapOf("ada" to many), limit = 5).size)
    }

    @Test fun aBotsThreadsAreReadAgainOnlyWhenItsCardChanged() {
        val same = Inbox.signature(wren)
        assertEquals(same, Inbox.signature(wren.copy(name = "Wren renamed")))        // nothing about its work changed
        assertNotEquals(same, Inbox.signature(wren.copy(status = "working")))
        assertNotEquals(same, Inbox.signature(wren.copy(threadCount = 3)))
        assertNotEquals(same, Inbox.signature(wren.copy(lastActivity = LastActivity("2026-11-21T09:00:00-0800", "t-2", "done", "x"))))
    }
}
