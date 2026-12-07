package ai.tolkien.client.settings

import ai.tolkien.client.api.ApiException
import ai.tolkien.client.api.Approval
import ai.tolkien.client.api.Avatar
import ai.tolkien.client.api.Bot
import ai.tolkien.client.api.BrainStatus
import ai.tolkien.client.api.Bucket
import ai.tolkien.client.api.CustomCommand
import ai.tolkien.client.api.LastActivity
import ai.tolkien.client.api.MemoryFile
import ai.tolkien.client.api.ReviewItem
import ai.tolkien.client.api.Routine
import ai.tolkien.client.api.Schedule
import ai.tolkien.client.api.TaskCounts
import ai.tolkien.client.ui.TAILNET_ADDRESS
import ai.tolkien.client.api.BaseUrlGuard
import kotlinx.coroutines.runBlocking
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertFailsWith
import kotlin.test.assertFalse
import kotlin.test.assertIs
import kotlin.test.assertNull
import kotlin.test.assertTrue

/** The plain rules behind the settings screens and the composer: no service, no Android. */
class SettingsLogicTest {
    private val tldr = CustomCommand("tldr", "sum it up", "Sum this up in three bullets: {input}")
    private val standup = CustomCommand("standup", "my morning list", "List what is open across the team.")

    @Test fun aCommandFillsInputWithTheRestOfTheLine() {
        assertEquals(Expanded("Sum this up in three bullets: the owl post", tldr), SlashCommands.expand("/tldr the owl post", listOf(tldr, standup)))
        assertEquals("Sum this up in three bullets:", SlashCommands.expand("/TLDR", listOf(tldr)).text, "case does not matter; an empty input leaves the prompt")
    }

    @Test fun aPromptWithoutInputGetsTheRestAfterIt() {
        assertEquals("List what is open across the team.\n\nonly the writers", SlashCommands.expand("/standup only the writers", listOf(standup)).text)
        assertEquals("List what is open across the team.", SlashCommands.expand("/standup", listOf(standup)).text)
    }

    @Test fun anythingElseIsSentAsTyped() {
        // the service has slash words of its own ("/task" hands work to a bot by role)
        assertEquals(Expanded("/task tidy the notes", null), SlashCommands.expand("/task tidy the notes", listOf(tldr)))
        assertEquals(Expanded("just words", null), SlashCommands.expand("  just words ", listOf(tldr)))
    }

    @Test fun hintsWhileTypingTheName() {
        assertEquals(listOf(standup, tldr), SlashCommands.hints("/", listOf(tldr, standup)))
        assertEquals(listOf(tldr), SlashCommands.hints("/tl", listOf(tldr, standup)))
        assertEquals(emptyList(), SlashCommands.hints("/tldr the", listOf(tldr)), "once a space is typed, the hint goes")
        assertEquals(emptyList(), SlashCommands.hints("tl", listOf(tldr)))
    }

    @Test fun commandFormRules() {
        assertNull(SlashCommands.problem("/tldr", "one line", "x {input}"))
        assertEquals("Give it a name.", SlashCommands.problem("", "d", "p"))
        assertTrue(SlashCommands.problem("two words", "d", "p")!!.startsWith("Names use"))
        assertEquals("Say in one line what it does.", SlashCommands.problem("ok", " ", "p"))
        assertEquals("Write what the bot should do.", SlashCommands.problem("ok", "d", ""))
        assertTrue(SlashCommands.replaces("TLDR", listOf(tldr))); assertFalse(SlashCommands.replaces("new", listOf(tldr)))
    }

    @Test fun topicNamesFollowTheServicesForm() {
        assertEquals("my-clients", Topics.slug("My Clients"))
        assertEquals("cafe-notes", Topics.slug("Café notes!"))
        assertEquals("wifi", Topics.slug("wifi.md"))
        val existing = listOf(MemoryFile("clients", 10, "", null))
        assertEquals("clients already exists — tap it to edit.", Topics.problem("Clients", existing))
        assertTrue(Topics.problem("Memory", existing)!!.startsWith("MEMORY.md"))
        assertEquals("Use letters or digits in the name.", Topics.problem("!!!", existing))
        assertNull(Topics.problem("bench device", existing))
    }

    @Test fun routineFormRules() {
        val base = Routine("", "wren", "", "Summarise my inbox", Schedule("daily", "08:30"), "", true)
        assertNull(Routines.problem(base))
        assertEquals("Pick the bot that runs it.", Routines.problem(base.copy(bot = "")))
        assertTrue(Routines.problem(base.copy(schedule = Schedule("daily", "8.30")))!!.startsWith("Give the time"))
        assertNull(Routines.problem(base.copy(schedule = Schedule("daily", "8:05"))))
        assertEquals("Pick at least one day.", Routines.problem(base.copy(schedule = Schedule("weekly", "09:00"))))
        assertEquals("Every 1 to 24 hours.", Routines.problem(base.copy(schedule = Schedule("hourly", hours = 0))))
        assertEquals("every Mon, Wed at 09:00", Routines.describe(Schedule("weekly", "09:00", listOf("mon", "wed"))))
        assertEquals("every 3 hours", Routines.describe(Schedule("hourly", hours = 3)))
    }

    @Test fun routineFormRulesCoverOnceLimitResetAndUntil() {
        val base = Routine("", "wren", "", "Summarise my inbox", Schedule("daily", "08:30"), "", true)
        assertEquals("Give the date and time as YYYY-MM-DD HH:MM.", Routines.problem(base.copy(schedule = Schedule("once", "not a date"))))
        assertNull(Routines.problem(base.copy(schedule = Schedule("once", "2026-01-01 08:00"))))
        assertEquals("once, at 2026-01-01 08:00", Routines.describe(Schedule("once", "2026-01-01 08:00")))

        assertNull(Routines.problem(base.copy(schedule = Schedule("limit_reset"))), "brain is optional")
        assertEquals("once, when this engine's usage limit resets", Routines.describe(Schedule("limit_reset")))
        assertEquals("once, when anthropic's usage limit resets", Routines.describe(Schedule("limit_reset", brain = "anthropic")))

        assertEquals("Say what the bot should check for.", Routines.problem(base.copy(schedule = Schedule("until", minutes = 30))))
        assertEquals("Check every 5 to 1440 minutes.", Routines.problem(base.copy(schedule = Schedule("until", condition = "the deploy finished", minutes = 2))))
        assertNull(Routines.problem(base.copy(schedule = Schedule("until", condition = "the deploy finished", minutes = 30))))
        assertEquals("every 30 minutes until the deploy finished", Routines.describe(Schedule("until", condition = "the deploy finished", minutes = 30)))
    }

    @Test fun disabledStatusTellsApartDoneFromSwitchedOff() {
        val once = Routine("", "wren", "", "ping me", Schedule("once", "2026-01-01 08:00"), "", enabled = false, runs = 0)
        assertEquals("switched off — it will not run", Routines.disabledStatus(once), "never ran yet, so a person turned it off")
        assertEquals("done — it already ran", Routines.disabledStatus(once.copy(runs = 1)), "once/limit_reset auto-disable the moment they fire")

        val untilPending = Routine("", "wren", "", "watch the deploy", Schedule("until", condition = "deploy finished"), "", enabled = true, runs = 3)
        assertNull(Routines.disabledStatus(untilPending), "still enabled: caller shows the next check-in instead")

        val untilResolved = untilPending.copy(enabled = false)
        assertEquals("resolved — the condition was met", Routines.disabledStatus(untilResolved))

        val neverRanUntil = Routine("", "wren", "", "watch the deploy", Schedule("until", condition = "deploy finished"), "", enabled = false, runs = 0)
        assertEquals("switched off — it will not run", Routines.disabledStatus(neverRanUntil))
    }

    @Test fun brainsThatAreNotReadySayWhy() {
        val opts = Brains.options(listOf(
            BrainStatus("gemini", "Gemini (free API tier)", "standard", "gemini-flash-latest", "ready", "", ""),
            BrainStatus("chatgpt", "ChatGPT", "standard", "", "signed_out", "The Codex CLI is not signed in.", "Run: codex login"),
        ))
        assertTrue(opts[0].available); assertEquals("", opts[0].why)
        assertFalse(opts[1].available); assertEquals("state: signed_out — The Codex CLI is not signed in. — Run: codex login", opts[1].why)
    }

    private fun bot(id: String, last: LastActivity?) = Bot(id, id.replaceFirstChar { it.uppercase() }, "", false, "", Avatar("#d98c5f", "W"), "idle",
        null, "gemini", "standard", emptyList(), "", last, 0, TaskCounts(), Bucket(), Bucket(), "", "")

    private fun ask(id: String, botId: String) = ReviewItem(Approval(id, "pending", "command", "touch x", "", "", "", "", "", 0.0, "", "", "", "", ""),
        botId, botId.replaceFirstChar { it.uppercase() }, null, false, "t-1", "make it", "waiting-review")

    @Test fun alertsComeOnlyForWhatChangedAfterTheFirstPoll() {
        val w = AlertWatcher()
        val doneBefore = LastActivity("2026-11-14T08:00:00-0800", "t-0", "done", "old news")
        assertEquals(emptyList(), w.next(listOf(bot("wren", doneBefore)), listOf(ask("a-1", "wren"))), "the first poll only remembers")
        assertEquals(emptyList(), w.next(listOf(bot("wren", doneBefore)), listOf(ask("a-1", "wren"))), "nothing new")
        val events = w.next(listOf(bot("wren", LastActivity("2026-11-14T09:00:00-0800", "t-1", "done", "Here is the post"))),
            listOf(ask("a-1", "wren"), ask("a-2", "ada")))
        assertEquals(listOf(AlertKind.NeedsYes to "ada", AlertKind.Finished to "wren"), events.map { it.kind to it.botId })
        assertEquals("Ada needs your yes", events[0].title); assertEquals("Wren finished a task", events[1].title)
        val failed = w.next(listOf(bot("wren", LastActivity("2026-11-14T09:05:00-0800", "t-2", "failed", "brain_error"))), emptyList())
        assertEquals(listOf(AlertKind.Failed), failed.map { it.kind })
        assertEquals("task_failed", AlertKind.Failed.key, "the service's own name")
    }

    @Test fun loadOfTurnsAMissingEndpointIntoAnHonestEmptyState() = runBlocking {
        assertIs<Load.Missing>(Load.of("/x") { throw ApiException(404, "not_found", "No such page or endpoint.") })
        assertIs<Load.Missing>(Load.of("/x") { throw ApiException(405, "bad_request", "PUT is not supported on /x.") })
        assertEquals(Load.Failed("There is no bot called 'nobody'."), Load.of("/x") { throw ApiException(404, "not_found", "There is no bot called 'nobody'.") })
        assertEquals(Load.Ready(3), Load.of("/x") { 3 })
        assertFailsWith<ApiException> { Load.of("/x") { throw ApiException(401, "unauthorized", "not paired") } }
        Unit
    }

    @Test fun thePairingAddressIsTheTailnetOneAndPassesTheReleaseGuard() {
        assertEquals("https://example-server.tailnet.ts.net:8443", TAILNET_ADDRESS)
        assertEquals(TAILNET_ADDRESS, BaseUrlGuard.check(TAILNET_ADDRESS, allowLoopback = false))
    }
}
