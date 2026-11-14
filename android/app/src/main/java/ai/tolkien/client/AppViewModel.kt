package ai.tolkien.client

import ai.tolkien.client.api.ApiClient
import ai.tolkien.client.api.ApiException
import ai.tolkien.client.api.Approval
import ai.tolkien.client.api.BotFields
import ai.tolkien.client.api.ServiceStatus
import ai.tolkien.client.auth.TokenStore
import ai.tolkien.client.crew.ChatItem
import ai.tolkien.client.crew.CrewController
import ai.tolkien.client.crew.CrewState
import ai.tolkien.client.crew.NeedsConfirmation
import android.app.Application
import android.os.Build
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.viewModelScope
import kotlinx.coroutines.delay
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch

/** Where the owner is. The team list is home once paired; Back walks towards it. */
enum class Screen { Team, Chief, Bot, Thread, TeamMap, History, Status }

/** What "+ New" is showing: the choice, the new-bot form, or the new-task form. */
sealed class NewSheet {
    object Choice : NewSheet()
    data class NewBot(val group: String = "") : NewSheet()
    data class NewTask(val botId: String? = null) : NewSheet()
}

/**
 * A send the owner must confirm first (the abliterated-brain handshake): nothing has been sent.
 * [retry] sends it again with the confirmation; it runs only on the owner's tap.
 */
class PendingConfirm(val warning: String, val retry: () -> Unit, val cancelled: () -> Unit = {})

/** One view-model for the whole app: pairing state plus the three screens' data. */
class AppViewModel(app: Application) : AndroidViewModel(app) {
    private val store = TokenStore(app)
    private var client: ApiClient? = store.baseUrl?.let { runCatching { newClient(it) }.getOrNull() }

    var paired by mutableStateOf(store.isPaired && client != null); private set
    var busy by mutableStateOf(false); private set
    var error by mutableStateOf<String?>(null); private set

    /** The team: bots, threads, approvals, the chief's chat. Mirrored from [controller] on every change. */
    var crew by mutableStateOf(CrewState()); private set
    var screen by mutableStateOf(Screen.Team); private set
    /** The bot whose detail panel is open on the right, if any. */
    var panelBotId by mutableStateOf<String?>(null); private set
    var reviewOpen by mutableStateOf(false); private set
    var newSheet by mutableStateOf<NewSheet?>(null); private set
    /** The chief's words about the last task handed over ("Handing this to Wren…"), shown once. */
    var notice by mutableStateOf<String?>(null); private set
    /** A save or an assignment is on its way. */
    var working by mutableStateOf(false); private set
    var confirm by mutableStateOf<PendingConfirm?>(null); private set
    var status by mutableStateOf<ServiceStatus?>(null); private set
    var statusError by mutableStateOf<String?>(null); private set
    var reachable by mutableStateOf<Boolean?>(null); private set
    val baseUrl: String get() = store.baseUrl ?: ""
    val nodeId: String get() = store.nodeId ?: ""
    val sending: Boolean get() = crew.sending

    /** Set by the activity: polling only runs while the app is on screen. */
    var foreground = false

    private val sessionId: String get() = "android-" + (store.nodeId ?: "unpaired")
    private var controller: CrewController? = null
    private var pollJob: kotlinx.coroutines.Job? = null

    init { if (paired) startSession() }

    // Each of these reads [crew] first, so a screen that draws them is redrawn when the team changes.
    val chiefItems: List<ChatItem> get() = crew.let { controller?.chiefItems ?: emptyList() }
    val threadItems: List<ChatItem> get() = crew.let { controller?.threadItems ?: emptyList() }
    fun pinned(chief: Boolean): List<Approval> = crew.let { controller?.pinned(chief) ?: emptyList() }

    private fun newClient(url: String) = ApiClient(url, allowLoopback = BuildConfig.ALLOW_LOOPBACK)

    fun clearError() { error = null }
    fun clearStatusError() { statusError = null }

    fun pair(url: String, code: String) = run(setBusy = true, isPairing = true) {
        val c = try { newClient(url) } catch (e: IllegalArgumentException) {
            throw ApiException(0, "bad_address", e.message ?: "Bad address.")
        }
        val result = c.pair(code, "${Build.MANUFACTURER} ${Build.MODEL}")
        store.save(url.trim().trimEnd('/'), result.nodeId, result.token)
        client = c
        paired = true
        startSession()
    }

    fun unpair() = run(setBusy = true) {
        val token = store.token()
        // Best effort: forget locally even if the server cannot be told.
        runCatching { if (token != null) client?.unpair(token) }
        forgetPairing()
    }

    private fun forgetPairing() {
        pollJob?.cancel()
        store.clear()
        client = null
        controller = null
        crew = CrewState(); screen = Screen.Team; panelBotId = null; reviewOpen = false; newSheet = null; notice = null
        status = null; statusError = null; confirm = null; working = false; reachable = null
        paired = false
    }

    private fun startSession() {
        val c = client ?: return
        controller = CrewController(c, ::token, sessionId) { crew = it }
        screen = Screen.Team
        run(quiet = true) { ctl().loadChiefHistory() }
        refreshTeam()
        refreshStatus(quiet = true)
        pollJob?.cancel()
        pollJob = viewModelScope.launch {
            var tick = 1
            while (isActive) {
                delay(5_000) // the contract's poll interval
                if (foreground && paired) {
                    refreshTeam(quiet = true)
                    if (screen == Screen.Bot || screen == Screen.Thread || panelBotId != null) run(quiet = true) { ctl().refreshOpenBot() }
                    if (tick % 3 == 0) refreshStatus(quiet = true)
                    tick++
                }
            }
        }
    }

    private fun ctl(): CrewController = controller ?: throw ApiException(0, "not_paired", "This phone is not paired.")

    // ---- the team ----

    fun refreshTeam(quiet: Boolean = false) = run(quiet = quiet) { ctl().refreshTeam() }

    fun refreshApprovals(quiet: Boolean = false) = run(quiet = quiet) { ctl().refreshTeam(forceApprovals = true) }

    // ---- getting around ----

    fun go(to: Screen) { screen = to; if (to == Screen.History) refreshApprovals(quiet = true) }

    /** Tap the chief: straight into its chat. */
    fun openChief() { screen = Screen.Chief }

    /** Tap a bot: its threads and tasks. (The chief opens its chat instead.) */
    fun openBot(id: String) {
        if (crew.bot(id)?.isChief == true) return openChief()
        run { ctl().openBot(id); screen = Screen.Bot }
    }

    /** Tap a thread: the chat with that bot. [botId] is given when the tap comes from outside the bot's page. */
    fun openThread(threadId: String, botId: String? = null) = run {
        if (botId != null && crew.openBot?.bot?.id != botId) ctl().openBot(botId)
        ctl().openThread(threadId)
        panelBotId = null
        screen = Screen.Thread
    }

    fun newThread() { controller?.startThread(); screen = Screen.Thread }

    /** Back: thread → the bot's threads → the team. False when already home (the activity then leaves). */
    fun back(): Boolean {
        when {
            panelBotId != null -> panelBotId = null
            screen == Screen.Thread -> { controller?.closeThread(); screen = Screen.Bot }
            screen == Screen.Bot -> { controller?.closeBot(); screen = Screen.Team }
            screen != Screen.Team -> screen = Screen.Team
            else -> return false
        }
        return true
    }

    /** The right-hand panel for one bot: its card with the personality, tasks and threads. */
    fun openPanel(botId: String) = run {
        if (crew.openBot?.bot?.id != botId) {
            ctl().openBot(botId)
            if (screen == Screen.Bot || screen == Screen.Thread) screen = Screen.Team // the page under the panel was another bot's
        }
        panelBotId = botId
    }

    fun closePanel() { panelBotId = null }

    fun showReview(open: Boolean) { reviewOpen = open; if (open) refreshTeam(quiet = true) }
    fun showNew(sheet: NewSheet?) { newSheet = sheet }
    fun clearNotice() { notice = null }

    // ---- sending ----

    /** A message in the chief's chat. A leading @tag hands it to a bot, a department or @everyone. */
    fun sendChief(text: String, confirmWarning: Boolean = false) {
        run(onNeedsConfirmation = { warning ->
            PendingConfirm(warning, retry = { sendChief(text, confirmWarning = true) }, cancelled = { controller?.notSent(warning) })
        }) { ctl().sendToChief(text, confirmWarning) }
    }

    /** A message in a bot's chat: a task for that bot, continuing the open thread or starting one. */
    fun sendBot(text: String, confirmWarning: Boolean = false) {
        if (text.isBlank() || working) return
        working = true
        run(onDone = { working = false }, onNeedsConfirmation = { warning ->
            PendingConfirm(warning, retry = { sendBot(text, confirmWarning = true) })
        }) {
            val sent = ctl().sendToBot(text, confirmWarning)
            if (sent != null) { notice = sent.chief; screen = Screen.Thread }
        }
    }

    /** "+ New → task": for one bot, or (null) for whichever bot the chief picks. Opens the task's thread. */
    fun newTask(botId: String?, text: String, confirmWarning: Boolean = false) {
        if (text.isBlank() || working) return
        working = true
        run(onDone = { working = false }, onNeedsConfirmation = { warning ->
            PendingConfirm(warning, retry = { newTask(botId, text, confirmWarning = true) })
        }) {
            val sent = ctl().newTask(botId, text, confirmWarning)
            newSheet = null; notice = sent.chief; panelBotId = null; screen = Screen.Thread
        }
    }

    /** "+ New → bot". Opens the new bot's page. */
    fun createBot(fields: BotFields) {
        if (working) return
        working = true
        run(onDone = { working = false }) {
            val bot = ctl().createBot(fields)
            newSheet = null
            ctl().openBot(bot.id); screen = Screen.Bot
        }
    }

    /** Save changes from the bot panel. [done] runs after the server has taken them. */
    fun editBot(id: String, changes: BotFields, done: () -> Unit = {}) {
        if (working || changes.isEmpty) return
        working = true
        run(onDone = { working = false }) { ctl().editBot(id, changes); done() }
    }

    fun answerConfirm(yes: Boolean) {
        val c = confirm ?: return
        confirm = null
        if (yes) c.retry() else c.cancelled()
    }

    /** The owner's tap on an approval, wherever it is shown. One yes is for one exact action, once. */
    fun decide(id: String, approve: Boolean) = run(setBusy = true) {
        val d = ctl().decide(id, approve)
        if (d.mergeNote.isNotBlank()) error = d.mergeNote
    }

    fun refreshStatus(quiet: Boolean = false) = run(setBusy = !quiet, quiet = quiet, onError = { e ->
        if (e.isUnauthorized) false else { statusError = e.message; reachable = e.code != "unreachable"; true }
    }) {
        status = (client ?: throw ApiException(0, "not_paired", "This phone is not paired.")).status(token()); statusError = null; reachable = true
    }

    private fun token(): String = store.token()
        ?: throw ApiException(0, "not_paired", "The saved pairing is unreadable. Pair again.")

    /**
     * Runs [block] on the view-model scope. [onError] may claim an ApiException (return true) before the
     * default handling. A 401 on an ordinary call means the owner unpaired this phone (or the token died):
     * forget it locally and go back to the pairing screen. During pairing a 401 just means a bad code.
     * [onNeedsConfirmation] turns the abliterated-brain warning into a dialog; without it the warning is an error.
     */
    private fun run(
        setBusy: Boolean = false, quiet: Boolean = false, isPairing: Boolean = false,
        onDone: () -> Unit = {}, onError: (ApiException) -> Boolean = { false },
        onNeedsConfirmation: ((String) -> PendingConfirm)? = null,
        block: suspend () -> Unit,
    ) {
        viewModelScope.launch {
            if (setBusy) busy = true
            try {
                block()
            } catch (e: NeedsConfirmation) {
                if (onNeedsConfirmation != null) confirm = onNeedsConfirmation(e.warning) else if (!quiet) error = e.warning
            } catch (e: ApiException) {
                when {
                    onError(e) -> Unit
                    e.isUnauthorized && !isPairing && paired -> {
                        forgetPairing()
                        error = "This phone is no longer paired (the owner unpaired it, or the token expired). Pair again."
                    }
                    !quiet -> error = listOf(e.message ?: "Failed.", e.ownerAction).filter { it.isNotBlank() }.joinToString("\n")
                }
            } catch (e: Exception) {
                if (!quiet) error = "Unexpected error: ${e.javaClass.simpleName}"
            } finally {
                if (setBusy) busy = false
                onDone()
            }
        }
    }
}
