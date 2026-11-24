package ai.tolkien.client.crew

import ai.tolkien.client.api.ApiClient
import ai.tolkien.client.api.AttachmentRules
import ai.tolkien.client.api.ChatAttachment
import ai.tolkien.client.api.ApiException
import ai.tolkien.client.api.Approval
import ai.tolkien.client.api.Bot
import ai.tolkien.client.api.BotDetail
import ai.tolkien.client.api.BotFields
import ai.tolkien.client.api.BrainStatus
import ai.tolkien.client.api.ChatReply
import ai.tolkien.client.api.Decision
import ai.tolkien.client.api.HistoryMessage
import ai.tolkien.client.api.ReviewItem
import ai.tolkien.client.api.TaskAssigned

/** Everything the team screens draw. Immutable: every change makes a new one. */
data class CrewState(
    val bots: List<Bot> = emptyList(),
    val loaded: Boolean = false,
    /** False when the service is older than 0.5.0 and has no crew: the chief is shown alone. */
    val crewAvailable: Boolean = true,
    /** Pending approvals across the whole team (the "To review" pill). */
    val review: List<ReviewItem> = emptyList(),
    val reviewCount: Int = 0,
    /** Pending and past approvals, as last read: inline cards and Approvals History come from here. */
    val approvals: List<Approval> = emptyList(),
    val openBot: BotDetail? = null,
    val openThreadId: String? = null,
    val threadHistory: List<HistoryMessage> = emptyList(),
    val chiefHistory: List<HistoryMessage> = emptyList(),
    val chiefLocal: List<LocalLine> = emptyList(),
    /** Each bot's threads as last read, for the Chat tab's inbox (see [Inbox.recent]). */
    val threadsByBot: Map<String, List<ai.tolkien.client.api.BotThread>> = emptyMap(),
    /** Each bot's tasks as last read, for the Work Board. */
    val tasksByBot: Map<String, List<ai.tolkien.client.api.CrewTask>> = emptyMap(),
    val footers: Map<String, String> = emptyMap(),
    /** The chief's own `browser` tool calls this chat, oldest first, for the Browser agent view (§7). */
    val browserActivity: List<BrowserActivity> = emptyList(),
    /** A turn with the chief is in flight (it can wait on an approval for up to ten minutes). */
    val sending: Boolean = false,
    /** The chief's tools and the configured brains, from /api/status: what Access and Model offer. */
    val tools: List<String> = emptyList(),
    val brains: List<BrainStatus> = emptyList(),
    val defaultBrain: String = "",
    /** Tokens of the conversation with the chief, from the last reply's counter. */
    val chatTokens: Long? = null,
) {
    val teamCards: List<TeamCard> get() = Team.cards(bots)
    val departments: List<Department> get() = Departments.of(bots)
    val chief: Bot? get() = bots.firstOrNull { it.isChief }
    /** Threads across bots, newest first: the inbox under the chief's conversation. */
    val recentThreads: List<RecentThread> get() = Inbox.recent(bots, threadsByBot)
    fun bot(id: String): Bot? = bots.firstOrNull { it.id == id }
    /** Approvals History: past decisions only, newest first. */
    val history: List<Approval> get() = approvals.filter { !it.pending }
        .sortedWith(compareByDescending<Approval> { Times.epoch(it.decidedAt.ifBlank { it.createdAt }) }.thenByDescending { it.createdEpoch })
}

/** Something the owner must confirm before it is sent: the abliterated-brain warning. */
class NeedsConfirmation(val warning: String) : Exception(warning)

/**
 * The team view's working parts: reads the crew from the service and carries out what the owner taps.
 * Plain Kotlin, no Android — the view-model wraps it and mirrors [state] into Compose; the acceptance
 * tests drive this same class against a real service. Calls throw [ApiException]; nothing is swallowed
 * here except where a comment says why.
 */
class CrewController(
    private val api: ApiClient,
    private val token: () -> String,
    /** The session this device talks with the chief in ("android-<node id>"). */
    val chiefSession: String,
    private val onChange: (CrewState) -> Unit = {},
) {
    var state = CrewState(); private set
    private var seq = 0
    private val awaited = mutableSetOf<String>()   // tasks handed over in the chief's chat whose report has not arrived
    private var pendingOwnerKey: String? = null    // the owner's line of the turn in flight, until its turn id is known

    private fun set(next: CrewState) { state = next; onChange(next) }

    /** Each bot's look (mascot or picture), learned from GET /bots/{id}; the list only carries colour and glyph. */
    private val looks = mutableMapOf<String, ai.tolkien.client.api.Avatar>()

    private fun withLook(b: Bot): Bot = looks[b.id]?.let { l -> b.copy(avatar = l.copy(color = b.avatar.color, glyph = b.avatar.glyph)) } ?: b

    private fun learn(detail: BotDetail): BotDetail {
        if (detail.bot.avatar.style.isNotBlank()) looks[detail.bot.id] = detail.bot.avatar
        return detail.copy(bot = withLook(detail.bot))
    }

    /** A look read or saved elsewhere (the settings screens): every card of that bot draws it from now on. */
    fun setLook(id: String, look: ai.tolkien.client.api.Avatar) {
        if (look.style.isBlank()) return
        looks[id] = look
        set(state.copy(bots = state.bots.map(::withLook), openBot = state.openBot?.let { it.copy(bot = withLook(it.bot)) }))
    }

    /** The bots whose look has not been read yet. */
    fun unknownLooks(): List<String> = state.bots.map { it.id }.filter { it !in looks }
    private fun key(prefix: String) = "$prefix-${seq++}"

    // ---- reading ----

    /** The poll: bots, what is waiting for review, and (when that changed) the approvals themselves. */
    suspend fun refreshTeam(forceApprovals: Boolean = false) {
        val list = api.bots(token())
        val review = try { api.review(token()) } catch (e: ApiException) {
            // Older service (no /review), or a device without the approvals capability: fall back to the plain list.
            if (e.httpCode != 404 && e.httpCode != 403) throw e
            try { api.approvals(token()).map { ReviewItem(it, it.botId, "", null, it.botId.isEmpty(), it.taskId, "", "") } }
            catch (e2: ApiException) { if (e2.httpCode == 403) emptyList() else throw e2 }
        }
        val before = state.review.map { it.approval.id }.toSet()
        val now = review.map { it.approval.id }.toSet()
        var approvals = state.approvals
        // Read the approvals again when the waiting set changed — and while a yes is still being carried out
        // (approved → running → done), so an inline card ends on how it really ended.
        val settling = state.approvals.any { it.status == "approved" || it.status == "running" }
        if (forceApprovals || !state.loaded || settling || before != now) {
            approvals = try { api.approvals(token(), includeClosed = true) } catch (e: ApiException) {
                if (e.httpCode == 403) review.map { it.approval } else throw e
            }
        }
        set(state.copy(bots = list.bots.map(::withLook), crewAvailable = list.crewAvailable, review = review,
            reviewCount = maxOf(list.reviewCount, review.size), approvals = approvals, loaded = true))
        noteChiefApprovals()
        if (awaited.isNotEmpty()) loadChiefHistory()
    }

    private val threadSigs = mutableMapOf<String, String>()

    /**
     * The Chat tab's inbox: every bot's threads. They come from GET /bots/{id} (already served); a bot is
     * read again only when its card changed (new task, new status), so a quiet team costs no calls.
     */
    suspend fun refreshRecent() {
        val crew = state.bots.filter { !it.isChief }
        val byBot = state.threadsByBot.filterKeys { id -> crew.any { it.id == id } }.toMutableMap()
        var changed = byBot.size != state.threadsByBot.size
        for (b in crew) {
            val sig = Inbox.signature(b)
            if (threadSigs[b.id] == sig && b.id in byBot) continue
            try {
                val detail = learn(api.bot(token(), b.id)); byBot[b.id] = detail.threads
                threadSigs[b.id] = sig
                changed = true
            } catch (e: ApiException) {
                if (e.isUnauthorized) throw e   // anything else: this bot's threads just stay as they were
            }
        }
        if (changed) set(state.copy(threadsByBot = byBot))
    }

    /** Refreshes tasks across every bot (GET /api/v1/bots/{id}) for the Work Board. */
    suspend fun refreshAllTasks() {
        val byBotTasks = state.tasksByBot.toMutableMap()
        val byBotThreads = state.threadsByBot.toMutableMap()
        var changed = false
        for (b in state.bots.filter { !it.isChief }) {
            try {
                val detail = learn(api.bot(token(), b.id))
                byBotTasks[b.id] = detail.tasks
                byBotThreads[b.id] = detail.threads
                changed = true
            } catch (_: ApiException) { /* best-effort per bot */ }
        }
        if (changed) set(state.copy(tasksByBot = byBotTasks, threadsByBot = byBotThreads))
    }

    suspend fun refreshApprovals() = set(state.copy(approvals = api.approvals(token(), includeClosed = true)))

    suspend fun refreshStatus() = setBrains(api.status(token()))

    fun setBrains(s: ai.tolkien.client.api.ServiceStatus) =
        set(state.copy(tools = s.tools, brains = s.brains, defaultBrain = s.defaultBrain))

    /** History is optional in spirit: a service without it answers 404 and the chat starts empty. */
    suspend fun loadChiefHistory() {
        val history = try { api.history(token(), chiefSession, 200) } catch (e: ApiException) {
            if (e.isNotFound) emptyList() else throw e
        }
        history.filter { it.isCrewReport }.forEach { awaited.remove(it.taskId) }
        set(state.copy(chiefHistory = history))
    }

    /** A pending approval asked in the chief's chat, before the history has its turn: give it a place in the thread. */
    private fun noteChiefApprovals() {
        val turns = state.chiefHistory.map { it.turnId }.toSet()
        val known = state.chiefLocal.mapNotNull { (it.item as? ChatItem.Ask)?.approval?.id }.toSet()
        val fresh = state.approvals.filter { it.session == chiefSession && it.turnId !in turns && it.id !in known && it.pending }
        if (fresh.isEmpty()) return
        set(state.copy(chiefLocal = state.chiefLocal + fresh.sortedBy { it.createdEpoch }.map {
            LocalLine(ChatItem.Ask("a-${it.id}", it), state.chiefHistory.size, it.turnId)
        }))
    }

    /** Tap a bot: its threads and tasks. */
    suspend fun openBot(id: String) {
        val detail = learn(api.bot(token(), id))
        set(state.copy(openBot = detail, openThreadId = null, threadHistory = emptyList()))
    }

    /** Tap a thread: the chat with that bot. */
    suspend fun openThread(threadId: String) {
        val history = try { api.history(token(), threadId, 200) } catch (e: ApiException) {
            if (e.isNotFound || e.httpCode == 400) emptyList() else throw e
        }
        set(state.copy(openThreadId = threadId, threadHistory = history))
    }

    /** A new thread with the open bot: an empty chat until the first task is sent. */
    fun startThread() = set(state.copy(openThreadId = NEW_THREAD, threadHistory = emptyList()))

    fun closeThread() = set(state.copy(openThreadId = null, threadHistory = emptyList()))

    fun closeBot() = set(state.copy(openBot = null, openThreadId = null, threadHistory = emptyList()))

    /** The poll while a bot's page is open: its tasks grow `progress` while it works. */
    suspend fun refreshOpenBot() {
        val open = state.openBot ?: return
        val detail = learn(api.bot(token(), open.bot.id))
        if (state.openBot?.bot?.id == detail.bot.id) set(state.copy(openBot = detail))
    }

    // ---- what is on screen ----

    val chiefItems: List<ChatItem>
        get() = Transcript.forChief(chiefSession, state.chiefHistory, state.approvals, state.chiefLocal,
            state.bots.associate { it.id to it.name }, state.footers)

    fun threadItems(libraryPaths: List<String> = emptyList()): List<ChatItem> {
        val open = state.openBot ?: return emptyList()
        val thread = state.openThreadId ?: return emptyList()
        return Transcript.forThread(thread, open.bot.name, open.tasks, state.threadHistory, state.approvals, libraryPaths)
    }

    /** Pending approvals of the chat on screen: pinned above the composer until answered. */
    fun pinned(chief: Boolean): List<Approval> =
        Transcript.pinned(if (chief) chiefSession else state.openThreadId ?: "", state.approvals)

    // ---- sending ----

    private fun addLocal(vararg items: ChatItem, turnId: String = "") = set(state.copy(
        chiefLocal = state.chiefLocal + items.map { LocalLine(it, state.chiefHistory.size, turnId) }))

    private fun now() = System.currentTimeMillis() / 1000.0

    /**
     * Attaches a just-recorded voice note to the chief chat, right where it was recorded. Local
     * only — it is never sent to the service, so it carries no turn id and drops out of the chat
     * once the app restarts, same as any other local-only line (see [ChatItem.VoiceNote]).
     */
    fun addVoiceNote(filePath: String, durationSeconds: Int) {
        addLocal(ChatItem.VoiceNote(key("v"), filePath, durationSeconds, now()))
    }

    /**
     * A message typed in the chief's chat. A leading @tag sends it to one bot (the chief hands it
     * over), to every bot of a department, or to @everyone; anything else is a turn with the chief.
     * Throws [NeedsConfirmation] when the brain is one the owner must confirm first: nothing was sent.
     */
    suspend fun sendToChief(
        typed: String, confirmWarning: Boolean = false, brain: String? = null,
        attachments: List<ChatAttachment> = emptyList(),
        reasoningLevel: String? = null, fastMode: Boolean? = null,
    ) {
        val text = typed.trim()
        if ((text.isEmpty() && attachments.isEmpty()) || state.sending) return
        val addressed = Mentions.parse(text, state.bots)
        when (val m = addressed.mention) {
            is Mention.Unknown -> {
                addLocal(ChatItem.Note(key("n"), "Not sent — ${m.tag} is not a bot or a department here. Try @everyone, or a name from the team list."))
                return
            }
            is Mention.Group -> return fanOut(text, addressed.body, m.bots, "the ${m.name} department", confirmWarning)
            is Mention.Everyone -> return fanOut(text, addressed.body, m.bots, "everyone", confirmWarning)
            else -> Unit
        }
        if (addressed.body.isEmpty() && attachments.isEmpty()) return
        val effectiveText = addressed.body.ifEmpty {
            if (attachments.any { it.isImage }) "Please examine the attached image(s)."
            else "Please review the attached file(s)."
        }
        // One bot: the chief hands it over (the server recognises "@<bot id> …"). The chief: just the words.
        val wire = when (val m = addressed.mention) {
            is Mention.One -> "@${m.bot.id} $effectiveText"
            is Mention.Chief -> effectiveText
            else -> text.ifEmpty { effectiveText }
        }
        val display = AttachmentRules.formatOutgoingSummary(text, attachments)
        if (!confirmWarning || pendingOwnerKey == null) {
            pendingOwnerKey = key("me")
            addLocal(ChatItem.Message(pendingOwnerKey!!, true, display, now()))
        }
        set(state.copy(sending = true))
        try {
            val reply = api.chat(token(), chiefSession, wire, brain, confirmWarning, attachments = attachments,
                reasoningLevel = reasoningLevel, fastMode = fastMode)
            finishTurn(reply)
        } catch (e: ApiException) {
            if (e.needsConfirmation) throw NeedsConfirmation(e.warning.ifBlank { e.message ?: "This brain needs your confirmation." })
            pendingOwnerKey = null
            val hint = if (attachments.isNotEmpty() && e.httpCode in setOf(400, 413, 415, 422)) {
                "This service version does not accept chat attachments yet (#55) — try sending text only, or update the service."
            } else {
                "Not answered — ${e.message}"
            }
            addLocal(ChatItem.Note(key("n"), hint))
            throw e
        } finally {
            set(state.copy(sending = false))
        }
    }

    private suspend fun finishTurn(reply: ChatReply) {
        val tools = reply.toolsUsed.joinToString("\n") { "${it.tool.ifBlank { "tool" }} · ${it.status} · ${it.action}" }
        val usage = if (reply.task != null) "handed to ${reply.bot?.name ?: reply.task.botName} · no brain called"
        else "${reply.brain} · ${reply.turn.totalTokens} tokens this turn · ${reply.session.totalTokens} in session"
        val footer = listOf(reply.note, tools, reply.reminder, usage).filter { it.isNotBlank() }.joinToString("\n")
        reply.task?.let { awaited += it.id }
        // The owner's own line was added before the turn id was known: tie both lines to the turn now,
        // so they give way to the server's record once the history carries it.
        val mine = pendingOwnerKey
        pendingOwnerKey = null
        val tagged = state.chiefLocal.map { if (it.item.key == mine) it.copy(turnId = reply.turnId) else it }
        val browserActivity = (state.browserActivity + BrowserActivityParser.parse(reply.toolsUsed)).takeLast(MAX_BROWSER_ACTIVITY)
        set(state.copy(
            chiefLocal = tagged + LocalLine(ChatItem.Message(key("r"), false, reply.text.ifBlank { "(no text)" }, now(),
                footer = footer, speaker = "TolkienAI"), state.chiefHistory.size, reply.turnId),
            footers = state.footers + (reply.turnId to footer),
            browserActivity = browserActivity,
            chatTokens = reply.session.totalTokens.takeIf { it > 0 } ?: state.chatTokens))
        // The server's record now holds this turn (and any approval asked during it, in its place).
        runCatching { refreshApprovals() }
        runCatching { loadChiefHistory() }
    }

    /**
     * Private mode: a plain question to the chief in a conversation of its own ("<session>-private"), sent
     * with `private: true` so the service leaves out its tools, memory and history. No @tags, no hand-offs.
     * The lines stay on this phone only, marked private; if the service does not confirm private mode, the
     * answer says so.
     */
    suspend fun sendPrivate(
        typed: String, brain: String? = null, confirmWarning: Boolean = false,
        attachments: List<ChatAttachment> = emptyList(),
        reasoningLevel: String? = null, fastMode: Boolean? = null,
    ) {
        val text = typed.trim()
        if ((text.isEmpty() && attachments.isEmpty()) || state.sending) return
        if (text.startsWith("@")) {
            addLocal(ChatItem.Note(key("n"), "Not sent — private mode is plain Q&A, so @tags are off. Turn private mode off to hand work to a bot."))
            return
        }
        val wire = text.ifEmpty {
            if (attachments.any { it.isImage }) "Please examine the attached image(s)."
            else "Please review the attached file(s)."
        }
        val display = AttachmentRules.formatOutgoingSummary(text, attachments)
        if (!confirmWarning || pendingOwnerKey == null) {
            pendingOwnerKey = key("me")
            addLocal(ChatItem.Message(pendingOwnerKey!!, true, display, now(), footer = "private"))
        }
        set(state.copy(sending = true))
        try {
            val reply = api.chat(token(), "$chiefSession-private", wire, brain, confirmWarning, privateMode = true, attachments = attachments,
                reasoningLevel = reasoningLevel, fastMode = fastMode)
            pendingOwnerKey = null
            val honoured = when (reply.privateHonoured) {
                true -> "private · Q&A only, confirmed by the service"
                else -> "private mode was asked for, but the service did not confirm it — this answer may have used its usual prompt, tools and memory"
            }
            val footer = listOf(honoured, "${reply.brain} · ${reply.turn.totalTokens} tokens").filter { it.isNotBlank() }.joinToString("\n")
            addLocal(ChatItem.Message(key("r"), false, reply.text.ifBlank { "(no text)" }, now(), footer = footer, speaker = "TolkienAI"))
        } catch (e: ApiException) {
            if (e.needsConfirmation) throw NeedsConfirmation(e.warning.ifBlank { e.message ?: "This brain needs your confirmation." })
            pendingOwnerKey = null
            addLocal(ChatItem.Note(key("n"), "Not answered — ${e.message}"))
            throw e
        } finally {
            set(state.copy(sending = false))
        }
    }

    /** The owner said no to the warning: say so in the thread. Nothing was sent. */
    fun notSent(reason: String) {
        pendingOwnerKey = null
        addLocal(ChatItem.Note(key("n"), "Not sent — $reason"))
    }

    /** One task per bot, each a thread of its own; every report comes back to the chief's chat. */
    private suspend fun fanOut(typed: String, body: String, bots: List<Bot>, whom: String, confirmWarning: Boolean) {
        if (body.isEmpty()) return
        if (bots.isEmpty()) {
            addLocal(ChatItem.Note(key("n"), "Not sent — there are no bots in $whom yet. Make one with + New."))
            return
        }
        addLocal(ChatItem.Message(key("me"), true, typed, now()))
        val said = mutableListOf<String>()
        for (bot in bots) {
            try {
                val sent = api.assignTask(token(), bot.id, body, sessionId = chiefSession, confirmWarning = confirmWarning)
                awaited += sent.task.id
                said += sent.chief
            } catch (e: ApiException) {
                said += if (e.needsConfirmation) "${bot.name}: not sent — its brain needs your confirmation; send it to ${bot.name} alone to see the warning."
                else "${bot.name}: not sent — ${e.message}"
            }
        }
        addLocal(ChatItem.Message(key("r"), false, said.joinToString("\n"), now(),
            footer = "sent to $whom · ${bots.size} bot(s) · no brain called yet", speaker = "TolkienAI"))
        runCatching { refreshTeam() }
    }

    /**
     * A message typed in a bot's chat: a task for that bot, continuing the open thread (or starting
     * one). Returns what the chief said. Throws [NeedsConfirmation] for an unconfirmed abliterated brain.
     */
    suspend fun sendToBot(
        typed: String, confirmWarning: Boolean = false,
        attachments: List<ChatAttachment> = emptyList(), brain: String? = null,
        reasoningLevel: String? = null, fastMode: Boolean? = null,
    ): TaskAssigned? {
        val text = typed.trim()
        val open = state.openBot ?: return null
        if (text.isEmpty() && attachments.isEmpty()) return null
        val wire = text.ifEmpty {
            if (attachments.any { it.isImage }) "Please examine the attached image(s)."
            else "Please review the attached file(s)."
        }
        val thread = state.openThreadId?.takeIf { it != NEW_THREAD }
        return assign(open.bot.id, wire, thread = thread, confirmWarning = confirmWarning, attachments = attachments, brain = brain,
            reasoningLevel = reasoningLevel, fastMode = fastMode)
    }

    /** "+ New → task": for one bot, or ([botId] null) for whichever bot the chief picks by role match. */
    suspend fun newTask(botId: String?, text: String, confirmWarning: Boolean = false): TaskAssigned =
        assign(botId ?: "chief", text.trim(), delegate = botId == null, confirmWarning = confirmWarning)!!

    private suspend fun assign(
        botId: String, text: String, thread: String? = null, delegate: Boolean = false, confirmWarning: Boolean = false,
        attachments: List<ChatAttachment> = emptyList(), brain: String? = null,
        reasoningLevel: String? = null, fastMode: Boolean? = null,
    ): TaskAssigned? {
        val sent = try {
            api.assignTask(token(), botId, text, thread = thread, delegate = delegate, confirmWarning = confirmWarning,
                attachments = attachments, brain = brain, reasoningLevel = reasoningLevel, fastMode = fastMode)
        } catch (e: ApiException) {
            if (e.needsConfirmation) throw NeedsConfirmation(e.warning.ifBlank { e.message ?: "This brain needs your confirmation." })
            throw e
        }
        // Show the bot the task went to (the chief may have picked another), in the task's thread.
        val detail = learn(api.bot(token(), sent.task.bot))
        set(state.copy(openBot = detail, openThreadId = sent.task.thread,
            threadHistory = if (state.openThreadId == sent.task.thread) state.threadHistory else emptyList()))
        runCatching { refreshTeam() }
        return sent
    }

    // ---- bots ----

    suspend fun createBot(fields: BotFields): Bot {
        val bot = api.createBot(token(), fields)
        refreshTeam()
        return bot
    }

    suspend fun editBot(id: String, changes: BotFields): Bot {
        val bot = api.editBot(token(), id, changes)
        refreshTeam()
        if (state.openBot?.bot?.id == id) refreshOpenBot()
        return bot
    }

    // ---- approvals ----

    /** The owner's tap. One yes is for one exact action, once; the server's record is read back after. */
    suspend fun decide(id: String, approve: Boolean): Decision {
        try {
            return api.decide(token(), id, approve)
        } finally {
            runCatching { refreshTeam(forceApprovals = true) }
            runCatching { refreshOpenBot() }
        }
    }

    companion object {
        /** The open thread's id while a new thread has no task yet. */
        const val NEW_THREAD = "(new)"
        /** Rolling cap on [CrewState.browserActivity]: enough for the Browser agent view without growing forever. */
        const val MAX_BROWSER_ACTIVITY = 40
    }
}
