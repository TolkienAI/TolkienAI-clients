package ai.tolkien.client.crew

import ai.tolkien.client.api.Approval
import ai.tolkien.client.api.Bot
import ai.tolkien.client.api.BotThread
import ai.tolkien.client.api.CrewTask
import ai.tolkien.client.api.HistoryMessage
import java.time.Instant
import java.time.OffsetDateTime
import java.time.ZoneId
import java.time.format.DateTimeFormatter
import java.util.Locale

/**
 * What the team screens show, worked out from what the service sent. Plain Kotlin with no Android in
 * it, so every rule here is unit-tested off-device.
 */

/** The avatar colours offered when making a bot: TolkienAI's own palette (sage is the chief's). */
val AvatarPalette = listOf("#6fb39f", "#d98c5f", "#7aa2d6", "#c58fc9", "#d9c35f", "#8fc97a", "#d97a8c", "#5fc9c3",
    "#b3a16f", "#9a8fd9", "#d9a05f", "#6f9fb3")

/** A department card: a group the owner named, and the bots in it. */
data class Department(val title: String, val group: String, val bots: List<Bot>)

object Departments {
    const val HEADQUARTERS = "Headquarters"
    const val UNGROUPED = "No group yet"

    /**
     * Bots sorted into the owner's groups. A group is only a field on the bot: naming one creates it.
     * The chief comes first — under "Headquarters" unless the owner gave it a group. Named groups follow
     * in the order their first bot was made; bots with no group come last.
     */
    fun of(bots: List<Bot>): List<Department> {
        val out = mutableListOf<Department>()
        val chief = bots.firstOrNull { it.isChief }
        if (chief != null && chief.group.isBlank()) out += Department(HEADQUARTERS, "", listOf(chief))
        val named = LinkedHashMap<String, MutableList<Bot>>()
        val titles = HashMap<String, String>()
        for (bot in bots) {
            if (bot.group.isBlank()) continue
            val key = bot.group.trim().lowercase(Locale.ROOT)
            titles.putIfAbsent(key, bot.group.trim())
            named.getOrPut(key) { mutableListOf() } += bot
        }
        for ((key, members) in named) out += Department(titles.getValue(key), titles.getValue(key), members)
        val loose = bots.filter { !it.isChief && it.group.isBlank() }
        if (loose.isNotEmpty()) out += Department(UNGROUPED, "", loose)
        return out
    }

    /** The group names in use, for "pick one or name a new one". */
    fun groupNames(bots: List<Bot>): List<String> = of(bots).filter { it.group.isNotEmpty() }.map { it.group }

    /** The sidebar search: a bot matches on its name, role or group. */
    fun search(bots: List<Bot>, query: String): List<Bot> {
        val q = query.trim().lowercase(Locale.ROOT)
        if (q.isEmpty()) return bots
        return bots.filter { b ->
            b.name.lowercase(Locale.ROOT).contains(q) || b.role.lowercase(Locale.ROOT).contains(q) ||
                b.group.lowercase(Locale.ROOT).contains(q) || (b.isChief && "chief".contains(q))
        }
    }
}

/** Who a message is for, read from a leading @tag. */
sealed class Mention {
    /** No tag: the message goes to whoever the chat is with. */
    object None : Mention()
    object Chief : Mention()
    data class One(val bot: Bot) : Mention()
    data class Group(val name: String, val bots: List<Bot>) : Mention()
    data class Everyone(val bots: List<Bot>) : Mention()
    /** A tag that names nobody; the message is not sent. */
    data class Unknown(val tag: String) : Mention()
}

data class Addressed(val mention: Mention, val body: String)

/** One row of the @ hint under the composer. */
data class MentionHint(val tag: String, val label: String)

object Mentions {
    private val EVERYONE = listOf("everyone", "all", "team")
    private val CHIEF = listOf("chief", "tolkienai")

    private fun dashed(s: String) = s.trim().lowercase(Locale.ROOT).replace(Regex("\\s+"), "-")

    /** Does [rest] start with [name] as a whole word? Returns the text after it, or null. */
    private fun after(rest: String, name: String): String? {
        if (name.isEmpty() || !rest.startsWith(name, ignoreCase = true)) return null
        val tail = rest.substring(name.length)
        if (tail.isNotEmpty() && !(tail[0].isWhitespace() || tail[0] == ',' || tail[0] == ':')) return null
        return tail.trimStart(',', ':', ' ', '\t', '\n', '\r')
    }

    /**
     * "@wren draft it" is for one bot, "@writing …" for a department, "@everyone …" for every bot.
     * A bot's name wins over a group of the same name; the longest name wins. Names with spaces can be
     * typed as they are or with dashes.
     */
    fun parse(typed: String, bots: List<Bot>): Addressed {
        val text = typed.trim()
        if (!text.startsWith("@")) return Addressed(Mention.None, text)
        val rest = text.substring(1)
        for (word in EVERYONE) after(rest, word)?.let { return Addressed(Mention.Everyone(bots.filter { b -> !b.isChief }), it) }
        for (word in CHIEF) after(rest, word)?.let { return Addressed(Mention.Chief, it) }
        val crew = bots.filter { !it.isChief }
        val botNames = crew.flatMap { b -> listOf(b.name, b.id, dashed(b.name)).map { it to b } }
            .sortedByDescending { it.first.length }
        for ((name, bot) in botNames) after(rest, name)?.let { return Addressed(Mention.One(bot), it) }
        val groups = Departments.of(bots).filter { it.group.isNotEmpty() }
            .flatMap { d -> listOf(d.group, dashed(d.group)).map { it to d } }.sortedByDescending { it.first.length }
        for ((name, dept) in groups) after(rest, name)?.let { return Addressed(Mention.Group(dept.group, dept.bots.filter { b -> !b.isChief }), it) }
        val tag = "@" + rest.takeWhile { !it.isWhitespace() }.trimEnd(',', ':')
        return Addressed(Mention.Unknown(tag), text)
    }

    /** What to offer while the owner is typing a tag (the draft is "@" plus a few letters, no space yet). */
    fun hints(draft: String, bots: List<Bot>): List<MentionHint> {
        if (!draft.startsWith("@") || draft.any { it.isWhitespace() }) return emptyList()
        val q = draft.substring(1).lowercase(Locale.ROOT)
        val all = mutableListOf<MentionHint>()
        bots.filter { !it.isChief }.forEach { all += MentionHint("@" + dashed(it.name), "${it.name} · ${it.role.ifBlank { "bot" }}") }
        Departments.of(bots).filter { it.group.isNotEmpty() }.forEach {
            all += MentionHint("@" + dashed(it.group), "department · ${it.bots.count { b -> !b.isChief }} bot(s)")
        }
        if (bots.any { !it.isChief }) all += MentionHint("@everyone", "every bot on the team")
        return all.filter { it.tag.substring(1).startsWith(q) }.distinctBy { it.tag }.take(6)
    }
}

object Times {
    private val ISO_NO_COLON = DateTimeFormatter.ofPattern("yyyy-MM-dd'T'HH:mm:ssZ")

    /** Seconds since the epoch for the service's timestamps ("2026-11-14T07:16:39-0800"), or 0 if unreadable. */
    fun epoch(iso: String): Double {
        if (iso.isBlank()) return 0.0
        return try { OffsetDateTime.parse(iso, ISO_NO_COLON).toEpochSecond().toDouble() } catch (e: Exception) {
            try { OffsetDateTime.parse(iso).toEpochSecond().toDouble() } catch (e2: Exception) { 0.0 }
        }
    }

    /** "7:16 AM" today, "Nov 13, 7:16 AM" otherwise; the raw text if it cannot be read. */
    fun short(iso: String, zone: ZoneId = ZoneId.systemDefault(), nowEpoch: Double = System.currentTimeMillis() / 1000.0): String {
        val e = epoch(iso)
        if (e == 0.0) return iso
        return short(e, zone, nowEpoch)
    }

    fun short(epoch: Double, zone: ZoneId = ZoneId.systemDefault(), nowEpoch: Double = System.currentTimeMillis() / 1000.0): String {
        val t = Instant.ofEpochSecond(epoch.toLong()).atZone(zone)
        val today = Instant.ofEpochSecond(nowEpoch.toLong()).atZone(zone).toLocalDate()
        val clock = DateTimeFormatter.ofPattern("h:mm a", Locale.US)
        return if (t.toLocalDate() == today) t.format(clock) else t.format(DateTimeFormatter.ofPattern("MMM d, h:mm a", Locale.US))
    }
}

/** One thing in a chat pane, top to bottom. */
sealed class ChatItem {
    abstract val key: String

    /** A bubble. [fromOwner] bubbles sit on the right. [speaker] names who answered ("" for the owner). */
    data class Message(
        override val key: String, val fromOwner: Boolean, val text: String, val epoch: Double,
        val footer: String = "", val speaker: String = "", val isReport: Boolean = false, val isError: Boolean = false,
    ) : ChatItem()

    /** A task that is still open: queued, running, or waiting for the owner's yes. */
    data class Working(override val key: String, val taskId: String, val status: String, val note: String) : ChatItem()

    /** An approval request, shown inline where it was asked. Pending or decided. */
    data class Ask(override val key: String, val approval: Approval) : ChatItem()

    /** A small local line that is not a message ("not sent", "sent to 3 bots"). */
    data class Note(override val key: String, val text: String) : ChatItem()

    /**
     * A recorded voice memo, local only: never sent to the service (no audio endpoint exists),
     * so it has no turn id and never appears in server history — it lives only for this chat
     * session, same as [Note]. [filePath] is a file in the app's own cache.
     */
    data class VoiceNote(override val key: String, val filePath: String, val durationSeconds: Int, val epoch: Double) : ChatItem()

    /** A file in the workspace library that a finished task's own answer named: shown as a card to open, not just text. */
    data class Deliverable(override val key: String, val path: String) : ChatItem()
}

/**
 * A line the app adds itself while the chief's chat is open, before the server's history carries it.
 * [anchor] is how many history messages existed when it was added: it is drawn after that many, so
 * the order never depends on the phone's clock agreeing with the server's. Once the history carries
 * [turnId], the line is dropped in favour of the server's record.
 */
data class LocalLine(val item: ChatItem, val anchor: Int, val turnId: String = "")

object Transcript {
    fun statusWord(status: String): String = when (status) {
        "queued" -> "queued"
        "running" -> "working"
        "working" -> "working"
        "waiting-review" -> "waiting for your yes"
        "done" -> "done"
        "failed" -> "failed"
        "idle" -> "idle"
        else -> status
    }

    private fun taskFooter(t: CrewTask): String {
        val tools = t.toolsUsed.joinToString("\n") { "${it.tool.ifBlank { "tool" }} · ${it.status} · ${it.action}" }
        val usage = if (t.brain.isBlank()) "" else "${t.brain} · ${t.totalTokens} tokens"
        return listOf(t.note, tools, usage).filter { it.isNotBlank() }.joinToString("\n")
    }

    /**
     * A bot's thread. Each task is the owner's words, then any approval it asked for (right where it
     * was asked), then how it stands: the answer, the failure, or what the bot is doing now. Older
     * turns that the task list no longer carries come from the thread's history.
     */
    fun forThread(
        threadId: String, botName: String, tasks: List<CrewTask>, history: List<HistoryMessage>, approvals: List<Approval>,
        libraryPaths: List<String> = emptyList(),
    ): List<ChatItem> {
        // The service sends tasks newest first; two made in the same second keep the order they were made in.
        val mine = tasks.filter { it.thread == threadId }.reversed().sortedBy { Times.epoch(it.createdAt) }
        val covered = mine.map { "task-${it.id}" }.toSet()
        val out = mutableListOf<ChatItem>()
        history.filter { it.turnId !in covered }.forEachIndexed { i, m ->
            out += ChatItem.Message("h$i-${m.turnId}", m.fromOwner, m.text, Times.epoch(m.at),
                footer = if (m.fromOwner) "" else m.brain, speaker = if (m.fromOwner) "" else botName)
        }
        for (t in mine) {
            out += ChatItem.Message("t-${t.id}-ask", true, t.text, Times.epoch(t.createdAt))
            approvals.filter { it.session == threadId && (it.turnId == "task-${t.id}" || it.taskId == t.id) }
                .sortedBy { it.createdEpoch }.forEach { out += ChatItem.Ask("a-${it.id}", it) }
            when {
                t.status == "done" -> {
                    out += ChatItem.Message("t-${t.id}-result", false, t.result.ifBlank { "(no answer text)" },
                        Times.epoch(t.finishedAt), footer = taskFooter(t), speaker = botName)
                    Deliverables.named(t.result, libraryPaths).forEach { path ->
                        out += ChatItem.Deliverable("t-${t.id}-file-$path", path)
                    }
                }
                t.status == "failed" -> out += ChatItem.Message("t-${t.id}-result", false, t.error.ifBlank { "It failed." },
                    Times.epoch(t.finishedAt), footer = "Nothing more ran.", speaker = botName, isError = true)
                else -> out += ChatItem.Working("t-${t.id}-working", t.id, t.status, t.progress.lastOrNull()?.note ?: "")
            }
        }
        return out
    }

    /**
     * The conversation with the chief: the server's history with this app's own lines slotted in where
     * they were added. An approval sits right after the message that led to it. [footers] holds the
     * small print the app saw when a reply arrived (tokens, tools); [botNames] names a report's bot.
     */
    fun forChief(
        sessionId: String, history: List<HistoryMessage>, approvals: List<Approval>, local: List<LocalLine>,
        botNames: Map<String, String> = emptyMap(), footers: Map<String, String> = emptyMap(),
    ): List<ChatItem> {
        val mine = approvals.filter { it.session == sessionId }
        val byId = mine.associateBy { it.id }
        val turns = history.map { it.turnId }.filter { it.isNotEmpty() }.toSet()
        val live = local.filter { it.turnId.isEmpty() || it.turnId !in turns }
        val out = mutableListOf<ChatItem>()
        fun emitLocal(at: Int, last: Boolean) {
            live.filter { if (last) it.anchor >= at else it.anchor == at }.forEach { line ->
                val item = line.item
                out += if (item is ChatItem.Ask) item.copy(approval = byId[item.approval.id] ?: item.approval) else item
            }
        }
        history.forEachIndexed { i, m ->
            emitLocal(i, last = false)
            val speaker = when {
                m.fromOwner -> ""
                m.isCrewReport -> botNames[m.bot]?.let { "TolkienAI · report on $it" } ?: "TolkienAI · report"
                else -> "TolkienAI"
            }
            val footer = if (m.fromOwner || m.isCrewReport) "" else footers[m.turnId] ?: m.brain
            out += ChatItem.Message("h$i-${m.turnId}", m.fromOwner, m.text, Times.epoch(m.at), footer = footer,
                speaker = speaker, isReport = m.isCrewReport)
            if (m.fromOwner && m.turnId.isNotEmpty())
                mine.filter { it.turnId == m.turnId }.sortedBy { it.createdEpoch }.forEach { out += ChatItem.Ask("a-${it.id}", it) }
        }
        emitLocal(history.size, last = true)
        return out
    }

    /** The pending approvals of one conversation: these stay pinned above the composer. */
    fun pinned(sessionId: String, approvals: List<Approval>): List<Approval> =
        approvals.filter { it.pending && it.session == sessionId }.sortedBy { it.createdEpoch }

    /** How a closed approval ended, in plain words. */
    fun outcome(a: Approval): String {
        val verb = when (a.status) {
            "approved" -> "Approved"
            "running" -> "Approved — running"
            "done" -> "Approved — done"
            "denied" -> "Denied — nothing ran"
            "expired" -> "Expired with no answer — nothing ran"
            "abandoned" -> "Abandoned — nothing ran"
            else -> a.status
        }
        val by = if (a.decidedBy.isBlank()) "" else " · by ${a.decidedBy}"
        val at = if (a.decidedAt.isBlank()) "" else " · ${Times.short(a.decidedAt)}"
        return verb + by + at
    }
}

/** The team list card, exactly as it is drawn: one per bot, the chief first. */
data class TeamCard(
    val id: String, val name: String, val roleTag: String, val avatarColor: String, val avatarGlyph: String,
    val preview: String, val threadCount: Int, val status: String, val isChief: Boolean, val needsYou: Boolean,
    /** The whole look (mascot fields included), with the colour and glyph above filled in. */
    val avatar: ai.tolkien.client.api.Avatar = ai.tolkien.client.api.Avatar(avatarColor, avatarGlyph),
)

object Team {
    fun cards(bots: List<Bot>): List<TeamCard> = bots.sortedByDescending { it.isChief }.map { b ->
        TeamCard(
            id = b.id, name = b.name, roleTag = if (b.isChief) "chief" else b.role.ifBlank { "bot" },
            avatarColor = b.avatar.color.ifBlank { AvatarPalette[0] }, avatarGlyph = b.avatar.glyph.ifBlank { b.name.take(1).uppercase() },
            preview = b.lastActivity?.preview ?: if (b.isChief) "Talks with you, hands out the work, reports back." else "No tasks yet.",
            threadCount = b.threadCount, status = b.status, isChief = b.isChief, needsYou = b.status == "waiting-review",
            avatar = b.avatar.copy(color = b.avatar.color.ifBlank { AvatarPalette[0] }, glyph = b.avatar.glyph.ifBlank { b.name.take(1).uppercase() }),
        )
    }

    /** Thread rows for a bot's page, most recently active first (the server's order). */
    fun threadLine(t: BotThread): String =
        "${Transcript.statusWord(t.status)} · ${t.taskCount} task${if (t.taskCount == 1) "" else "s"} · ${Times.short(t.updatedAt)}"
}
