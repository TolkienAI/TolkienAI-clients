package ai.tolkien.client.settings

import ai.tolkien.client.api.ApiException
import ai.tolkien.client.api.Bot
import ai.tolkien.client.api.BrainStatus
import ai.tolkien.client.api.CustomCommand
import ai.tolkien.client.api.ReviewItem
import java.util.Locale

/**
 * How one part of a settings screen stands. [Missing] is the honest empty state: the service has no
 * such endpoint yet, so there is nothing to show and the screen says exactly that.
 */
sealed class Load<out T> {
    object Idle : Load<Nothing>()
    object Loading : Load<Nothing>()
    data class Ready<T>(val value: T) : Load<T>()
    data class Missing(val endpoint: String) : Load<Nothing>()
    data class Failed(val message: String) : Load<Nothing>()

    val valueOrNull: T? get() = (this as? Ready<T>)?.value

    companion object {
        /** Runs [block]; a missing endpoint becomes [Missing], any other refusal [Failed] (401 is re-thrown). */
        suspend fun <T> of(endpoint: String, block: suspend () -> T): Load<T> = try {
            Ready(block())
        } catch (e: ApiException) {
            when {
                e.isUnauthorized -> throw e
                e.isMissingEndpoint -> Missing(endpoint)
                else -> Failed(listOf(e.message ?: "Failed.", e.ownerAction).filter { it.isNotBlank() }.joinToString("\n"))
            }
        }
    }
}

/** The words for a missing endpoint, the same everywhere. */
fun missingNote(what: String, endpoint: String): String =
    "$what is not on your TolkienAI service yet — it has no $endpoint. Nothing is shown rather than something made up. " +
        "It fills in once the service is updated to the version with bot settings."

// ---------------------------------------------------------------- custom /commands

/** What the composer sends after reading a leading /command. */
data class Expanded(val text: String, val command: CustomCommand?)

object SlashCommands {
    private val NAME = Regex("^[a-z0-9][a-z0-9_-]{0,31}$")

    /** A command name the owner may use: lowercase letters, digits, - and _, up to 32, no slash. */
    fun validName(name: String): Boolean = NAME.matches(name.removePrefix("/"))

    /** Why a command cannot be saved, or null when it can. (The service has the last word: it refuses its own words, like /task.) */
    fun problem(name: String, description: String, prompt: String): String? {
        val n = name.trim().removePrefix("/").lowercase(Locale.ROOT)
        return when {
            n.isEmpty() -> "Give it a name."
            !validName(n) -> "Names use a–z, 0–9, - and _ only (up to 32), like /summarize."
            description.isBlank() -> "Say in one line what it does."
            prompt.isBlank() -> "Write what the bot should do."
            else -> null
        }
    }

    /** Saving under a name that exists replaces that command (the service's rule). */
    fun replaces(name: String, existing: List<CustomCommand>): Boolean =
        existing.any { it.name.equals(name.trim().removePrefix("/"), ignoreCase = true) }

    /**
     * "/name rest of line": the command's prompt with {input} replaced by the rest. A prompt without
     * {input} gets the rest on a new paragraph. Anything that is not a known command is sent as typed —
     * the service has slash words of its own (the chief's "/task").
     */
    fun expand(typed: String, commands: List<CustomCommand>): Expanded {
        val text = typed.trim()
        if (!text.startsWith("/")) return Expanded(text, null)
        val word = text.substring(1).takeWhile { !it.isWhitespace() }
        val cmd = commands.firstOrNull { it.name.equals(word, ignoreCase = true) } ?: return Expanded(text, null)
        val rest = text.substring(1 + word.length).trim()
        val out = when {
            cmd.prompt.contains("{input}") -> cmd.prompt.replace("{input}", rest)
            rest.isEmpty() -> cmd.prompt
            else -> cmd.prompt.trimEnd() + "\n\n" + rest
        }
        return Expanded(out.trim(), cmd)
    }

    /** Offer commands while the draft is "/" plus a few letters and no space yet. */
    fun hints(draft: String, commands: List<CustomCommand>): List<CustomCommand> {
        if (!draft.startsWith("/") || draft.any { it.isWhitespace() }) return emptyList()
        val q = draft.substring(1).lowercase(Locale.ROOT)
        return commands.filter { it.name.lowercase(Locale.ROOT).startsWith(q) }.sortedBy { it.name }.take(6)
    }
}

// ---------------------------------------------------------------- brains

/** One row of the brain picker: available or not, and if not, exactly why. */
data class BrainOption(val name: String, val title: String, val detail: String, val available: Boolean, val why: String)

object Brains {
    /**
     * The brains the service reports, in its order. A brain that is not "ready" is unavailable and
     * carries the service's own words (detail, owner action). Nothing is listed that the service did
     * not report.
     */
    fun options(brains: List<BrainStatus>): List<BrainOption> = brains.map { b ->
        val why = listOf(b.state.takeIf { it != "ready" && it.isNotBlank() }?.let { "state: $it" } ?: "", b.detail, b.ownerAction)
            .filter { it.isNotBlank() }.joinToString(" — ")
        BrainOption(
            name = b.name, title = b.label.ifBlank { b.name },
            detail = listOf(b.name, b.model, b.kind.takeIf { it.isNotBlank() && it != "standard" } ?: "").filter { it.isNotBlank() }.joinToString(" · "),
            available = b.ready, why = if (b.ready) "" else why.ifBlank { "The service reports it as not ready." },
        )
    }
}

// ---------------------------------------------------------------- alerts

/** One alert the poll found, for one bot. */
data class AlertEvent(val botId: String, val kind: AlertKind, val title: String, val text: String, val key: String)

/**
 * The alerts, under the names the service keeps them by (voice.alerts / bot notifications). The
 * first three come from polling the team and review lists on this phone ([AlertWatcher]); a bot's
 * job finishing, a chat turn finishing, and a plain message cannot be seen that way, so they arrive
 * only from the service's own event stream (GET /api/v1/alerts, see [ai.tolkien.client.api.pollAlerts]).
 */
enum class AlertKind(val key: String) {
    NeedsYes("approval_needed"), Finished("task_done"), Failed("task_failed"),
    JobDone("job_done"), TurnDone("turn_done"), Message("message"),
}

/**
 * Compares two polls of the team and says what changed that the owner may want an alert for:
 * a new approval waiting for him, or a bot's task finishing or failing. The first poll only
 * remembers; nothing is old news twice.
 */
class AlertWatcher {
    private var seenApprovals: Set<String>? = null
    private var lastTask: Map<String, String>? = null

    fun next(bots: List<Bot>, review: List<ReviewItem>): List<AlertEvent> {
        val out = mutableListOf<AlertEvent>()
        val names = bots.associate { it.id to it.name }
        val approvals = review.map { it.approval.id }.toSet()
        val before = seenApprovals
        if (before != null) {
            for (r in review) if (r.approval.id !in before) {
                val id = r.botId.ifBlank { "chief" }
                val who = r.botName.ifBlank { names[id] ?: "TolkienAI" }
                out += AlertEvent(id, AlertKind.NeedsYes, "$who needs your yes", r.approval.action.take(140), "a-${r.approval.id}")
            }
        }
        seenApprovals = approvals
        val now = bots.associate { b -> b.id to (b.lastActivity?.let { "${it.taskId}|${it.status}" } ?: "") }
        val prev = lastTask
        if (prev != null) {
            for (b in bots) {
                val last = b.lastActivity ?: continue
                if (prev[b.id] == now[b.id] || last.taskId.isBlank()) continue
                when (last.status) {
                    "done" -> out += AlertEvent(b.id, AlertKind.Finished, "${b.name} finished a task", last.preview.take(140), "t-${last.taskId}-done")
                    "failed" -> out += AlertEvent(b.id, AlertKind.Failed, "${b.name}'s task failed", last.preview.take(140), "t-${last.taskId}-failed")
                }
            }
        }
        lastTask = now
        return out
    }
}

object Topics {
    /** The name as the service stores it: "My Clients" → "my-clients" (a–z, 0–9, . - _). */
    fun slug(raw: String): String {
        val ascii = java.text.Normalizer.normalize(raw, java.text.Normalizer.Form.NFKD).filter { it.code < 128 }.trim().lowercase(Locale.ROOT)
        return ascii.replace(Regex("[^a-z0-9._-]+"), "-").trim('-', '.', '_').removeSuffix(".md").take(48)
    }

    fun problem(raw: String, existing: List<ai.tolkien.client.api.MemoryFile>): String? {
        val n = slug(raw)
        return when {
            raw.isBlank() -> "Name the topic first, e.g. clients."
            n.isEmpty() -> "Use letters or digits in the name."
            n == "memory" -> "MEMORY.md is the main memory file; pick another name."
            existing.any { it.name.equals(n, ignoreCase = true) } -> "$n already exists — tap it to edit."
            else -> null
        }
    }
}

object Routines {
    private val TIME = Regex("^([01]?\\d|2[0-3]):([0-5]\\d)$")
    private val ONCE_AT = Regex("^\\d{4}-\\d{2}-\\d{2}[T ]([01]?\\d|2[0-3]):[0-5]\\d$")

    /** Why a routine cannot be saved yet, or null. */
    fun problem(r: ai.tolkien.client.api.Routine): String? = when {
        r.bot.isBlank() -> "Pick the bot that runs it."
        r.text.isBlank() -> "Say what the bot should do."
        r.schedule.kind == "cron" -> CronSchedule.validate(r.schedule.cron)
        r.schedule.kind == "hourly" && r.schedule.hours !in 1..24 -> "Every 1 to 24 hours."
        r.schedule.kind == "once" && !ONCE_AT.matches(r.schedule.at) -> "Give the date and time as YYYY-MM-DD HH:MM."
        r.schedule.kind == "until" && r.schedule.condition.isBlank() -> "Say what the bot should check for."
        r.schedule.kind == "until" && r.schedule.minutes !in 5..1440 -> "Check every 5 to 1440 minutes."
        r.schedule.kind !in setOf("hourly", "once", "limit_reset", "until") && !TIME.matches(r.schedule.at) ->
            "Give the time as HH:MM on a 24-hour clock, e.g. 08:30."
        r.schedule.kind == "weekly" && r.schedule.days.isEmpty() -> "Pick at least one day."
        else -> null
    }

    /** The schedule in words, for the form's preview. */
    fun describe(s: ai.tolkien.client.api.Schedule): String = when (s.kind) {
        "cron" -> CronSchedule.describe(s.cron)
        "hourly" -> if (s.hours == 1) "every hour" else "every ${s.hours} hours"
        "weekly" -> "every ${s.days.joinToString(", ") { it.replaceFirstChar { c -> c.titlecase(Locale.ROOT) } }} at ${s.at}"
        "once" -> "once, at ${s.at}"
        "limit_reset" -> s.brain?.takeIf { it.isNotBlank() }?.let { "once, when $it's usage limit resets" } ?: "once, when this engine's usage limit resets"
        "until" -> "every ${s.minutes} minutes until ${s.condition}"
        else -> "every day at ${s.at}"
    }

    /**
     * What a disabled one-shot routine's status chip should say: "once"/"limit_reset" always
     * disable themselves in the same step they fire, so a disabled one with runs > 0 means it
     * already did its job, not that the owner switched it off. "until" disables only when its
     * bot calls resolve, so a disabled "until" with runs > 0 means its condition was met. A
     * disabled routine with no runs — the only way one-shot kinds reach that state — was
     * switched off by hand. Returns null when the routine is enabled (caller shows "next" instead).
     */
    fun disabledStatus(r: ai.tolkien.client.api.Routine): String? {
        if (r.enabled) return null
        if (r.runs > 0) {
            if (r.schedule.kind == "until") return "resolved — the condition was met"
            if (r.schedule.kind == "once" || r.schedule.kind == "limit_reset") return "done — it already ran"
        }
        return "switched off — it will not run"
    }
}
