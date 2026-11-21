package ai.tolkien.client.crew

import ai.tolkien.client.api.Avatar
import ai.tolkien.client.api.Bot
import ai.tolkien.client.api.BotThread
import ai.tolkien.client.api.ReviewItem
import java.util.Locale

/** One thread in the Chat tab's inbox: which bot it is with, and the thread itself. */
data class RecentThread(val botId: String, val botName: String, val avatar: Avatar, val thread: BotThread)

/** One row of the Bots tab: the contact, how many approvals wait on it, and what it last did. */
data class ContactRow(val bot: Bot, val pending: Int, val blurb: String, val lastWhen: String, val lastLine: String)

/**
 * What the Chat and Bots tabs show, worked out from what the service already sends. Plain Kotlin, no Android.
 */
object Inbox {
    /** What changes when a bot's thread list may have changed: the app re-reads that bot's threads only then. */
    fun signature(b: Bot): String =
        listOf(b.lastActivity?.at.orEmpty(), b.lastActivity?.status.orEmpty(), b.threadCount, b.tasks.total, b.status).joinToString("|")

    /** Threads across every bot, newest first. The chief has no threads: it has the conversation above the list. */
    fun recent(bots: List<Bot>, byBot: Map<String, List<BotThread>>, limit: Int = 40): List<RecentThread> =
        bots.filter { !it.isChief }
            .flatMap { b -> byBot[b.id].orEmpty().map { RecentThread(b.id, b.name, b.avatar, it) } }
            .sortedWith(compareByDescending<RecentThread> { Times.epoch(it.thread.updatedAt) }.thenBy { it.botName.lowercase(Locale.ROOT) }.thenBy { it.thread.id })
            .take(limit)
}

object Contacts {
    /** Approvals waiting on [bot]: the chief's are the ones not asked by a bot. */
    fun pending(bot: Bot, review: List<ReviewItem>): Int {
        val n = review.count { if (bot.isChief) it.botIsChief || it.botId == "chief" || it.botId.isBlank() else it.botId == bot.id }
        return if (n == 0 && bot.status == "waiting-review") 1 else n
    }

    /** The bot list as contacts: the chief first, then the bots by name; [query] filters by name, role or group. */
    fun rows(bots: List<Bot>, review: List<ReviewItem>, query: String = ""): List<ContactRow> =
        Departments.search(bots, query)
            .sortedWith(compareByDescending<Bot> { it.isChief }.thenBy { it.name.lowercase(Locale.ROOT) })
            .map { b ->
                ContactRow(
                    bot = b, pending = pending(b, review),
                    blurb = b.role.ifBlank { if (b.isChief) "Talks with you, hands out the work." else "No role yet." },
                    lastWhen = b.lastActivity?.at?.takeIf { it.isNotBlank() }?.let { Times.short(it) }.orEmpty(),
                    lastLine = b.lastActivity?.preview?.takeIf { it.isNotBlank() } ?: if (b.isChief) "Your private agent." else "No tasks yet.",
                )
            }
}
