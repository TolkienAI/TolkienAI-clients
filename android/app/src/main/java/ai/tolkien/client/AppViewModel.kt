package ai.tolkien.client

import ai.tolkien.client.api.ApiClient
import ai.tolkien.client.api.ApiException
import ai.tolkien.client.api.Approval
import ai.tolkien.client.api.ServiceStatus
import ai.tolkien.client.auth.TokenStore
import android.app.Application
import android.os.Build
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateListOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.viewModelScope
import kotlinx.coroutines.delay
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch

data class ChatLine(val fromOwner: Boolean, val text: String, val footer: String = "", val isNotice: Boolean = false)

/** A brain the owner must confirm before anything is sent (abliterated-brain handshake). */
data class PendingConfirm(val text: String, val warning: String)

/** One view-model for the whole app: pairing state plus the three screens' data. */
class AppViewModel(app: Application) : AndroidViewModel(app) {
    private val store = TokenStore(app)
    private var client: ApiClient? = store.baseUrl?.let { runCatching { newClient(it) }.getOrNull() }

    var paired by mutableStateOf(store.isPaired && client != null); private set
    var busy by mutableStateOf(false); private set
    var error by mutableStateOf<String?>(null); private set

    val chat = mutableStateListOf<ChatLine>()
    var sending by mutableStateOf(false); private set
    var confirm by mutableStateOf<PendingConfirm?>(null); private set
    var approvals by mutableStateOf<List<Approval>>(emptyList()); private set
    var approvalsLoaded by mutableStateOf(false); private set
    var status by mutableStateOf<ServiceStatus?>(null); private set
    var statusError by mutableStateOf<String?>(null); private set
    var reachable by mutableStateOf<Boolean?>(null); private set
    val baseUrl: String get() = store.baseUrl ?: ""
    val nodeId: String get() = store.nodeId ?: ""

    /** Set by the activity: polling only runs while the app is on screen. */
    var foreground = false

    private val sessionId: String get() = "android-" + (store.nodeId ?: "unpaired")
    private var pollJob: kotlinx.coroutines.Job? = null

    init { if (paired) startSession() }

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
        chat.clear(); approvals = emptyList(); approvalsLoaded = false; status = null; statusError = null
        confirm = null; sending = false; reachable = null
        paired = false
    }

    private fun startSession() {
        loadHistory()
        pollJob?.cancel()
        pollJob = viewModelScope.launch {
            var tick = 0
            while (isActive) {
                if (foreground && paired) {
                    refreshApprovals(quiet = true)
                    if (tick % 3 == 0) refreshStatus(quiet = true)
                    tick++
                }
                delay(5_000) // the contract's poll interval
            }
        }
    }

    private fun loadHistory() = run(quiet = true) {
        // History is optional in spirit: a server without it answers 404 and the chat just starts empty.
        val old = try { api().history(token(), sessionId, 100) } catch (e: ApiException) {
            if (e.httpCode == 404) emptyList() else throw e
        }
        if (chat.isEmpty()) old.forEach { chat.add(ChatLine(it.fromOwner, it.text, if (it.fromOwner) "" else it.brain)) }
    }

    fun send(text: String, confirmWarning: Boolean = false) {
        val msg = text.trim()
        if (msg.isBlank() || sending) return
        if (!confirmWarning) chat.add(ChatLine(true, msg))
        confirm = null
        sending = true
        run(onDone = { sending = false }, onError = { e ->
            if (e.needsConfirmation) {
                confirm = PendingConfirm(msg, e.warning.ifBlank { e.message ?: "This brain needs your confirmation." })
                true
            } else false
        }) {
            val reply = api().chat(token(), sessionId, msg, null, confirmWarning)
            val tools = reply.toolsUsed.joinToString("\n") { "${it.tool.ifBlank { "tool" }} · ${it.status} · ${it.action}" }
            val usage = "${reply.brain} · ${reply.turn.totalTokens} tok this turn · ${reply.session.totalTokens} in session"
            val footer = listOf(reply.note, tools, reply.reminder, usage).filter { it.isNotBlank() }.joinToString("\n")
            chat.add(ChatLine(false, reply.text.ifBlank { "(no text)" }, footer))
            refreshApprovals(quiet = true)
        }
    }

    fun cancelConfirm() { confirm = null }

    fun refreshApprovals(quiet: Boolean = false) = run(quiet = quiet) {
        approvals = api().approvals(token()); approvalsLoaded = true
    }

    fun decide(id: String, approve: Boolean) = run(setBusy = true) {
        try {
            val d = api().decide(token(), id, approve)
            if (d.mergeNote.isNotBlank()) error = d.mergeNote
        } finally {
            runCatching { approvals = api().approvals(token()) }
        }
    }

    fun refreshStatus(quiet: Boolean = false) = run(setBusy = !quiet, quiet = quiet, onError = { e ->
        if (e.isUnauthorized) false else { statusError = e.message; reachable = e.code != "unreachable"; true }
    }) {
        status = api().status(token()); statusError = null; reachable = true
    }

    private fun api(): ApiClient = client ?: throw ApiException(0, "not_paired", "This phone is not paired.")
    private fun token(): String = store.token()
        ?: throw ApiException(0, "not_paired", "The saved pairing is unreadable. Pair again.")

    /**
     * Runs [block] on the view-model scope. [onError] may claim an ApiException (return true) before the
     * default handling. A 401 on an ordinary call means the owner unpaired this phone (or the token died):
     * forget it locally and go back to the pairing screen. During pairing a 401 just means a bad code.
     */
    private fun run(
        setBusy: Boolean = false, quiet: Boolean = false, isPairing: Boolean = false,
        onDone: () -> Unit = {}, onError: (ApiException) -> Boolean = { false },
        block: suspend () -> Unit,
    ) {
        viewModelScope.launch {
            if (setBusy) busy = true
            try {
                block()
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
