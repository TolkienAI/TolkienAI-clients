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
import kotlinx.coroutines.launch

data class ChatLine(val fromOwner: Boolean, val text: String, val footer: String = "")

/** One view-model for the whole app: pairing state plus the three screens' data. */
class AppViewModel(app: Application) : AndroidViewModel(app) {
    private val store = TokenStore(app)
    private var client: ApiClient? = store.baseUrl?.let { runCatching { ApiClient(it) }.getOrNull() }

    var paired by mutableStateOf(store.isPaired && client != null); private set
    var busy by mutableStateOf(false); private set
    var error by mutableStateOf<String?>(null); private set

    val chat = mutableStateListOf<ChatLine>()
    var sending by mutableStateOf(false); private set
    var approvals by mutableStateOf<List<Approval>>(emptyList()); private set
    var status by mutableStateOf<ServiceStatus?>(null); private set
    val baseUrl: String get() = store.baseUrl ?: ""

    private val sessionId: String get() = "android-" + (store.nodeId ?: "unpaired")

    fun clearError() { error = null }

    fun pair(url: String, code: String) = run(setBusy = true) {
        val c = try { ApiClient(url) } catch (e: IllegalArgumentException) {
            throw ApiException(0, "bad_address", e.message ?: "Bad address.")
        }
        val result = c.pair(code, "${Build.MANUFACTURER} ${Build.MODEL}")
        store.save(url.trim().trimEnd('/'), result.nodeId, result.token)
        client = c
        paired = true
    }

    fun unpair() = run(setBusy = true) {
        val token = store.token()
        // Best effort: forget locally even if the server cannot be told.
        runCatching { if (token != null) client?.unpair(token) }
        store.clear()
        client = null
        chat.clear(); approvals = emptyList(); status = null
        paired = false
    }

    fun send(text: String) {
        if (text.isBlank() || sending) return
        chat.add(ChatLine(true, text.trim()))
        sending = true
        run(onDone = { sending = false }) {
            val reply = api().chat(token(), sessionId, text.trim(), null)
            val tools = reply.toolsUsed.joinToString("\n") { "[tool] ${it.status} ${it.action}" }
            val footer = listOf(reply.note, tools,
                "${reply.brain} · turn ${reply.turn.totalTokens} tok · session ${reply.session.totalTokens} tok")
                .filter { it.isNotBlank() }.joinToString("\n")
            chat.add(ChatLine(false, reply.text, footer))
        }
    }

    fun refreshApprovals(quiet: Boolean = false) = run(quiet = quiet) { approvals = api().approvals(token()) }

    fun decide(id: String, approve: Boolean) = run(setBusy = true) {
        try { api().decide(token(), id, approve) } finally { approvals = api().approvals(token()) }
    }

    fun refreshStatus() = run(setBusy = true) { status = api().status(store.token()) }

    private fun api(): ApiClient = client ?: throw ApiException(0, "not_paired", "This phone is not paired.")
    private fun token(): String = store.token()
        ?: throw ApiException(0, "not_paired", "The saved pairing is unreadable. Pair again.")

    private fun run(setBusy: Boolean = false, quiet: Boolean = false, onDone: () -> Unit = {},
                    block: suspend () -> Unit) {
        viewModelScope.launch {
            if (setBusy) busy = true
            try {
                block()
            } catch (e: ApiException) {
                if (!quiet) error = listOf(e.message ?: "Failed.", e.ownerAction).filter { it.isNotBlank() }.joinToString("\n")
            } catch (e: Exception) {
                if (!quiet) error = "Unexpected error: ${e.javaClass.simpleName}"
            } finally {
                if (setBusy) busy = false
                onDone()
            }
        }
    }
}
