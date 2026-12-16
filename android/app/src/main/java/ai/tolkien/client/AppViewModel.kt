package ai.tolkien.client

import ai.tolkien.client.api.ApiClient
import ai.tolkien.client.api.library
import ai.tolkien.client.api.libraryFile
import ai.tolkien.client.api.saveVaultKey
import ai.tolkien.client.api.Bot
import ai.tolkien.client.api.ApiException
import ai.tolkien.client.api.Approval
import ai.tolkien.client.api.Avatar
import ai.tolkien.client.api.BotFields
import ai.tolkien.client.api.BotSettings
import ai.tolkien.client.api.BotUpdate
import ai.tolkien.client.api.ChatAttachment
import ai.tolkien.client.api.ChatHit
import ai.tolkien.client.api.searchChats
import ai.tolkien.client.ui.ChatMatches
import ai.tolkien.client.ui.RoomMatch
import ai.tolkien.client.api.HistoryEntry
import ai.tolkien.client.api.MemoryFile
import ai.tolkien.client.api.ReasoningLevels
import ai.tolkien.client.api.Routine
import ai.tolkien.client.api.setSessionReasoning
import ai.tolkien.client.api.ServiceStatus
import ai.tolkien.client.api.TemplateCard
import ai.tolkien.client.api.TemplateFile
import ai.tolkien.client.api.VisionModelResolver
import ai.tolkien.client.api.VisionState
import ai.tolkien.client.api.avatarBytes
import ai.tolkien.client.api.botSettings
import ai.tolkien.client.api.isUndoConflict
import ai.tolkien.client.api.pollAlerts
import ai.tolkien.client.auth.TokenStore
import ai.tolkien.client.crew.ChatItem
import ai.tolkien.client.crew.CrewController
import ai.tolkien.client.crew.setBotPaused
import ai.tolkien.client.crew.stopAll
import ai.tolkien.client.crew.CrewState
import ai.tolkien.client.crew.NeedsConfirmation
import ai.tolkien.client.relay.AndroidCallDispatcher
import ai.tolkien.client.relay.AndroidPhoneHelpers
import ai.tolkien.client.relay.AndroidRelayLog
import ai.tolkien.client.relay.AndroidSmsDispatcher
import ai.tolkien.client.relay.CallsRelayPolicyState
import ai.tolkien.client.relay.ConnectorAuthResult
import ai.tolkien.client.relay.ConnectorAuthStart
import ai.tolkien.client.relay.ConnectorInfo
import ai.tolkien.client.relay.ConnectorSecret
import ai.tolkien.client.relay.ConnectorSignInGuard
import ai.tolkien.client.relay.KeystoreConnectorSecretStore
import ai.tolkien.client.relay.completeConnectorSignIn
import ai.tolkien.client.relay.disconnectConnector
import ai.tolkien.client.relay.pollConnectorSignIn
import ai.tolkien.client.relay.startConnectorSignIn
import ai.tolkien.client.relay.ConnectorsCatalog
import ai.tolkien.client.relay.DistributionChannel
import ai.tolkien.client.relay.KeystoreRelayCredentialStore
import ai.tolkien.client.relay.PhoneRelayEngine
import ai.tolkien.client.relay.PhoneRelayPolicy
import ai.tolkien.client.relay.RelayApiClient
import ai.tolkien.client.relay.RelayHttpException
import ai.tolkien.client.relay.RelayLocalCallRecord
import ai.tolkien.client.relay.RelayLocalStatus
import ai.tolkien.client.relay.RelayPairingCode
import ai.tolkien.client.relay.RelayPollOutcome
import ai.tolkien.client.relay.SmsRelayPolicyState
import ai.tolkien.client.relay.connectorsStatus
import ai.tolkien.client.relay.isUnsupportedConnectors
import ai.tolkien.client.relay.registerRelayPairingCode
import ai.tolkien.client.relay.revokeRelayCredential
import ai.tolkien.client.settings.AlertEvent
import ai.tolkien.client.settings.AlertKind
import ai.tolkien.client.settings.AlertWatcher
import ai.tolkien.client.settings.ConsultResult
import ai.tolkien.client.settings.DevicePrefs
import ai.tolkien.client.settings.Load
import ai.tolkien.client.settings.Notifier
import ai.tolkien.client.settings.SettingsController
import ai.tolkien.client.settings.SettingsState
import ai.tolkien.client.settings.SettingsUndo
import ai.tolkien.client.settings.SlashCommands
import ai.tolkien.client.voice.AndroidVoiceSpeaker
import ai.tolkien.client.voice.VoiceAutoSpeakTracker
import ai.tolkien.client.templates.TemplatesController
import ai.tolkien.client.templates.TemplatesState
import ai.tolkien.client.rooms.RoomHistoryStore
import ai.tolkien.client.rooms.RoomsController
import ai.tolkien.client.rooms.RoomsState
import ai.tolkien.client.api.Room
import android.app.Application
import android.graphics.BitmapFactory
import android.os.Build
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateMapOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.viewModelScope
import kotlinx.coroutines.delay
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import kotlinx.serialization.json.JsonObject

/** One page of a bot's settings. */
enum class Section(val title: String) {
    Identity("Identity"), Soul("Soul"), Skills("Skills"), Memory("Memory"), Library("Library"), Routines("Routines"),
    Commands("Commands"), Access("Access"), Model("Model"), Permissions("Permissions"), Voice("Voice & alerts"),
    History("History"), Usage("Usage"),
}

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

/** One view-model for the whole app: pairing state, the team, connectors, phone relay, and a bot's settings. */
class AppViewModel(app: Application) : AndroidViewModel(app) {
    private val store = TokenStore(app)
    val prefs = DevicePrefs(app)
    private val roomHistory = RoomHistoryStore(app)
    private val relayStore = KeystoreRelayCredentialStore(app)
    private val connectorSecretStore = KeystoreConnectorSecretStore(app)
    private val notifier = Notifier(app)
    private val autoSpeakTracker = VoiceAutoSpeakTracker()
    var isSpeaking by mutableStateOf(false); private set
    var speakingLabel by mutableStateOf(""); private set
    var voiceError by mutableStateOf<String?>(null); private set
    private val voiceSpeaker = AndroidVoiceSpeaker(
        context = app,
        initialSpeechRate = prefs.speechRate,
        initialEnginePackage = prefs.ttsEngine.ifBlank { null },
    ) { speaking, label, err ->
        viewModelScope.launch {
            isSpeaking = speaking
            speakingLabel = label
            voiceError = err
            if (!err.isNullOrBlank()) flash = err
        }
    }
    private val watcher = AlertWatcher()
    private var client: ApiClient? = store.baseUrl?.let { runCatching { newClient(it) }.getOrNull() }
    private var relayApi: RelayApiClient? = null
    private var relayEngine: PhoneRelayEngine? = null
    private var connectorsJson: JsonObject? = null
    private var connectorsEndpointAvailable: Boolean = true

    var paired by mutableStateOf(store.isPaired && client != null); private set
    var busy by mutableStateOf(false); private set
    var error by mutableStateOf<String?>(null); private set

    /** The team: bots, threads, approvals, the chief's chat. Mirrored from [controller] on every change. */
    var crew by mutableStateOf(CrewState()); private set
    /** Where the owner is: the selected tab and each tab's own back stack. */
    var nav by mutableStateOf(NavState()); private set
    val screen: Screen get() = nav.screen
    val tab: Tab get() = nav.tab
    var reviewOpen by mutableStateOf(false); private set
    var newSheet by mutableStateOf<NewSheet?>(null); private set
    /** The chief's words about the last task handed over ("Handing this to Wren…"), shown once. */
    var notice by mutableStateOf<String?>(null); private set
    var stoppingAll by mutableStateOf(false); private set
    private var localPausedBots by mutableStateOf<Set<String>>(emptySet())
    /** A short "Saved." / "Deleted." line after an action in the settings. */
    var flash by mutableStateOf<String?>(null); private set
    /** A save or an assignment is on its way. */
    var working by mutableStateOf(false); private set
    var confirm by mutableStateOf<PendingConfirm?>(null); private set
    var status by mutableStateOf<ServiceStatus?>(null); private set
    var statusError by mutableStateOf<String?>(null); private set
    /** "Ask for advice": the bot being consulted, whether the call is in flight, and the answer once it lands. */
    var consultTarget by mutableStateOf<Bot?>(null); private set
    var consultBusy by mutableStateOf(false); private set
    var consultResult by mutableStateOf<ConsultResult?>(null); private set
    var reachable by mutableStateOf<Boolean?>(null); private set

    /** A bot's settings, and the owner's commands, library and routines. */
    var settings by mutableStateOf(SettingsState()); private set
    /** The PATCH that would undo the most recent [saveBot] (for the bot it was saved on), if any. */
    data class BotSettingsUndo(val botId: String, val update: BotUpdate?, val priorAvatarPick: String?, val restoreAvatarPick: Boolean)

    var undoSave by mutableStateOf<BotSettingsUndo?>(null); private set
    /** The settings page open, when [screen] is [Screen.Settings]; null is the list of sections. */
    var section by mutableStateOf<Section?>(null); private set

    /** Private mode (this phone only): the chief answers as plain Q&A. */
    var privateMode by mutableStateOf(prefs.privateMode); private set
    /** The brain this phone asks for in the chief's chat; "" = the service's default. */
    var chatBrain by mutableStateOf(prefs.chatBrain); private set
    /** Whether the first-run onboarding video flow has been seen or skipped on this phone. */
    var onboardingSeen by mutableStateOf(prefs.onboardingSeen); private set
    /** True when the user explicitly tapped "Watch intro" / "Replay welcome video". */
    var replayingOnboarding by mutableStateOf(false); private set
    /** Bot ids whose one-time "set up this bot" first-run card has been dismissed on this phone. */
    var dismissedFirstRunBots by mutableStateOf(prefs.dismissedFirstRunBots); private set

    /** Phone relay & Connectors state (abilities start OFF by default). */
    var relayPaired by mutableStateOf(relayStore.isPaired); private set
    var smsRelayEnabled by mutableStateOf(prefs.smsRelayEnabled); private set
    var callsRelayEnabled by mutableStateOf(prefs.callsRelayEnabled); private set
    var callLogSyncEnabled by mutableStateOf(prefs.callLogSyncEnabled); private set
    var smsRelayPolicy by mutableStateOf(evaluateSmsPolicy()); private set
    var callsRelayPolicy by mutableStateOf(evaluateCallsPolicy()); private set
    var relayPairingCode by mutableStateOf<RelayPairingCode?>(null); private set
    var recentRelayCalls by mutableStateOf<List<RelayLocalCallRecord>>(emptyList()); private set
    var connectors by mutableStateOf<List<ConnectorInfo>>(emptyList()); private set
    var activeConnectorSignIn by mutableStateOf<Pair<String, ConnectorAuthStart>?>(null); private set
    var workspaceLibraryFiles by mutableStateOf<List<ai.tolkien.client.api.LibraryFile>>(emptyList()); private set
    private var workspaceLibraryLoaded = false

    /** The brains as the service lists them for the chief (model.choices): configured ones, and the ones not set up, with why. */
    var chiefChoices by mutableStateOf<List<ai.tolkien.client.api.BrainChoice>>(emptyList()); private set

    /** Whether the service has the bot-settings endpoints (read from the chief's settings); null = not known yet. */
    var settingsService by mutableStateOf<Boolean?>(null); private set

    /** Per-bot reasoning defaults & per-chat reasoning/Fast-mode overrides (UI-observed). */
    val botReasoningDefaults = mutableStateMapOf<String, String>()
    val botFastModeDefaults = mutableStateMapOf<String, Boolean>()
    val chatReasoningOverrides = mutableStateMapOf<String, String>()
    val chatFastModeOverrides = mutableStateMapOf<String, Boolean>()

    /** Uploaded avatar pictures fetched so far, by [Avatar.imageKey]. */
    val avatarPicks = mutableStateMapOf<String, String>().apply { putAll(prefs.avatarPicks()) }
    val avatarImages = mutableStateMapOf<String, ImageBitmap>()
    private val fetching = mutableSetOf<String>()
    /** Each bot's alert switches as the service keeps them (voice.alerts); absent = this phone's own switches. */
    private val alertFlags = mutableMapOf<String, Map<String, Boolean>>()

    val baseUrl: String get() = store.baseUrl ?: ""
    val nodeId: String get() = store.nodeId ?: ""
    val sending: Boolean get() = crew.sending

    /** Set by the activity: polling only runs while the app is on screen. */
    var foreground = false

    private val sessionId: String get() = "android-" + (store.nodeId ?: "unpaired")
    private var controller: CrewController? = null
    private var settingsCtl: SettingsController? = null
    private var templatesCtl: TemplatesController? = null
    /** The Templates page: the list, and the template being confirmed. */
    var templates by mutableStateOf(TemplatesState()); private set
    private var roomsCtl: RoomsController? = null
    /** The Rooms page: the list, the room open in the editor/chat pane, and the last send result. */
    var rooms by mutableStateOf(RoomsState()); private set
    private var pollJob: kotlinx.coroutines.Job? = null

    init {
        rebuildConnectors()
        if (paired) startSession()
    }

    // Each of these reads [crew] first, so a screen that draws them is redrawn when the team changes.
    val chiefItems: List<ChatItem> get() = crew.let { controller?.chiefItems ?: emptyList() }
    val threadItems: List<ChatItem> get() = crew.let {
        controller?.threadItems(settings.library.valueOrNull?.files?.map { f -> f.path } ?: emptyList()) ?: emptyList()
    }
    fun pinned(chief: Boolean): List<Approval> = crew.let { controller?.pinned(chief) ?: emptyList() }

    /** Tokens of this phone's conversation with the chief: the last reply's count, else the service's own. */
    val chiefTokens: Long? get() = crew.chatTokens ?: status?.sessions?.get(sessionId)?.totalTokens

    private fun newClient(url: String) = ApiClient(url, allowLoopback = BuildConfig.ALLOW_LOOPBACK)

    fun clearError() { error = null }
    fun clearStatusError() { statusError = null }
    fun clearFlash() { flash = null }
    fun showFlash(message: String) { flash = message }

    fun completeOnboarding() {
        prefs.onboardingSeen = true
        onboardingSeen = true
        replayingOnboarding = false
    }

    fun replayOnboarding() {
        replayingOnboarding = true
    }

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
        runCatching { if (token != null && relayStore.isPaired) client?.revokeRelayCredential(token) }
        forgetPairing()
    }

    private fun forgetPairing() {
        pollJob?.cancel()
        store.clear()
        relayStore.clear()
        connectorSecretStore.clearAll()
        activeConnectorSignIn = null
        prefs.clear()
        client = null
        relayApi = null
        relayEngine?.resetSessionState()
        relayEngine = null
        controller = null
        settingsCtl = null
        templatesCtl = null
        templates = TemplatesState()
        roomsCtl = null
        rooms = RoomsState()
        avatarPicks.clear(); avatarImages.clear(); fetching.clear(); alertFlags.clear(); chiefChoices = emptyList(); settingsService = null
        botReasoningDefaults.clear(); botFastModeDefaults.clear(); chatReasoningOverrides.clear(); chatFastModeOverrides.clear()
        crew = CrewState(); nav = NavState(); reviewOpen = false; newSheet = null; notice = null; flash = null
        settings = SettingsState(); section = null
        privateMode = false; chatBrain = ""; dismissedFirstRunBots = emptySet()
        relayPaired = false; smsRelayEnabled = false; callsRelayEnabled = false; callLogSyncEnabled = false
        relayPairingCode = null; recentRelayCalls = emptyList(); connectorsJson = null; connectorsEndpointAvailable = true
        rebuildConnectors()
        status = null; statusError = null; confirm = null; working = false; reachable = null
        paired = false
    }

    private fun startSession() {
        val c = client ?: return
        controller = CrewController(c, ::token, sessionId) { crew = it }
        settingsCtl = SettingsController(c, ::token) { settings = it }
        templatesCtl = TemplatesController(c, ::token) { templates = it }
        roomsCtl = RoomsController(c, roomHistory, ::token) { rooms = it }
        val url = store.baseUrl
        relayApi = url?.let { runCatching { RelayApiClient(it, allowLoopback = BuildConfig.ALLOW_LOOPBACK) }.getOrNull() }
        relayEngine = relayApi?.let { gw ->
            PhoneRelayEngine(
                credentials = relayStore,
                gateway = gw,
                smsSender = AndroidSmsDispatcher(getApplication()),
                callPlacer = AndroidCallDispatcher(getApplication()),
                log = AndroidRelayLog,
            )
        }
        syncRelayEngineFlags()
        rebuildConnectors()
        nav = NavState()
        run(quiet = true) { ctl().loadChiefHistory() }
        run(quiet = true) { ctl().refreshTeam(); learnBots(); checkAlerts(); ctl().refreshRecent() }
        run(quiet = true) { sctl().loadCommands() }
        refreshStatus(quiet = true)
        refreshConnectors(quiet = true)
        pollJob?.cancel()
        pollJob = viewModelScope.launch {
            var tick = 1
            while (isActive) {
                delay(5_000) // the contract's poll interval
                if (foreground && paired) {
                    run(quiet = true) { ctl().refreshTeam(); learnBots(); checkAlerts(); if (tab == Tab.Chat) ctl().refreshRecent() }
                    if (screen == Screen.Bot || screen == Screen.Thread) run(quiet = true) { ctl().refreshOpenBot() }
                    if (tick % 3 == 0) {
                        refreshStatus(quiet = true)
                        if (relayPaired && (smsRelayEnabled || callsRelayEnabled)) {
                            pollPhoneRelayInternal(quiet = true)
                        }
                    }
                    tick++
                }
            }
        }
    }

    // ---- Connectors & Android phone relay ----

    private fun distributionChannel(): DistributionChannel =
        if (BuildConfig.IS_PLAY_DISTRIBUTION) DistributionChannel.PlayStore else DistributionChannel.Sideload

    private fun evaluateSmsPolicy(): SmsRelayPolicyState {
        val ctx = getApplication<Application>()
        return PhoneRelayPolicy.evaluateSms(
            channel = distributionChannel(),
            smsPermissionsGranted = AndroidPhoneHelpers.hasAllSmsPermissions(ctx),
            holdsDefaultSmsRole = AndroidPhoneHelpers.holdsDefaultSmsRole(ctx),
        )
    }

    private fun evaluateCallsPolicy(): CallsRelayPolicyState {
        val ctx = getApplication<Application>()
        return PhoneRelayPolicy.evaluateCalls(
            callPhonePermissionGranted = AndroidPhoneHelpers.hasCallPhonePermission(ctx),
            readCallLogPermissionGranted = AndroidPhoneHelpers.hasReadCallLogPermission(ctx),
        )
    }

    private fun syncRelayEngineFlags() {
        relayEngine?.let { eng ->
            eng.smsRelayEnabled = smsRelayEnabled
            eng.callsRelayEnabled = callsRelayEnabled
            eng.callLogSyncEnabled = callLogSyncEnabled
        }
    }

    private fun rebuildConnectors() {
        val smsPol = evaluateSmsPolicy()
        val callsPol = evaluateCallsPolicy()
        smsRelayPolicy = smsPol
        callsRelayPolicy = callsPol
        relayPaired = relayStore.isPaired
        connectors = ConnectorsCatalog.merge(
            serverJson = connectorsJson,
            relay = RelayLocalStatus(
                isPaired = relayPaired,
                smsEnabled = smsRelayEnabled,
                callsEnabled = callsRelayEnabled,
                callLogSyncEnabled = callLogSyncEnabled,
                smsPolicy = smsPol,
                callsPolicy = callsPol,
            ),
            serviceHasConnectorsEndpoint = connectorsEndpointAvailable,
        )
    }

    fun refreshPhoneRelayPermissions() {
        rebuildConnectors()
    }

    fun refreshConnectors(quiet: Boolean = false) = run(
        quiet = quiet,
        onError = { e ->
            if (e.isUnsupportedConnectors()) {
                connectorsEndpointAvailable = false
                rebuildConnectors()
                true
            } else {
                false
            }
        },
    ) {
        val c = client ?: return@run
        val json = c.connectorsStatus(token())
        connectorsJson = json
        connectorsEndpointAvailable = true
        rebuildConnectors()
    }

    fun generateRelayPairingCode() {
        val code = RelayPairingCode.generate()
        relayPairingCode = code
        val deviceName = "${Build.MANUFACTURER} ${Build.MODEL}".trim()
        run(quiet = true) {
            runCatching { client?.registerRelayPairingCode(token(), code.code, deviceName) }
        }
        flash = "6-digit relay pairing code generated (valid for 5 minutes)."
    }

    fun completeRelayPairingWithCode(code: String) {
        val clean = code.trim()
        if (!RelayPairingCode.isValidFormat(clean)) {
            error = "Enter a 6-digit relay pairing code."
            return
        }
        val url = store.baseUrl
        val gw = relayApi ?: url?.let { runCatching { RelayApiClient(it, allowLoopback = BuildConfig.ALLOW_LOOPBACK) }.getOrNull() }
        if (url.isNullOrBlank() || gw == null) {
            error = "Pair this phone with your TolkienAI service first."
            return
        }
        val deviceName = "${Build.MANUFACTURER} ${Build.MODEL}".trim()
        if (working) return
        working = true
        run(
            onDone = { working = false },
            onError = { false },
        ) {
            // Best-effort owner-authenticated registration before claiming the 256-bit relay credential.
            runCatching { client?.registerRelayPairingCode(token(), clean, deviceName) }
            val (deviceId, relayToken) = try {
                gw.claimRelayPairing(clean, deviceName)
            } catch (e: RelayHttpException) {
                throw ApiException(
                    e.httpCode,
                    e.errorCode,
                    if (e.httpCode == 404) {
                        "Your service does not expose the phone relay pairing endpoint yet. Update the service to pair SMS & Calls relay."
                    } else {
                        e.message ?: "Relay pairing failed."
                    },
                )
            }
            relayStore.save(url, deviceId.ifBlank { nodeId }, relayToken)
            relayPairingCode = null
            relayApi = gw
            relayEngine = PhoneRelayEngine(
                credentials = relayStore,
                gateway = gw,
                smsSender = AndroidSmsDispatcher(getApplication()),
                callPlacer = AndroidCallDispatcher(getApplication()),
                log = AndroidRelayLog,
            )
            syncRelayEngineFlags()
            rebuildConnectors()
            flash = "Phone relay paired. Credential sealed in Android Keystore."
        }
    }

    fun revokePhoneRelay() {
        if (working) return
        working = true
        run(onDone = { working = false }) {
            runCatching { client?.revokeRelayCredential(token()) }
            relayStore.clear()
            relayEngine?.resetSessionState()
            prefs.smsRelayEnabled = false
            prefs.callsRelayEnabled = false
            prefs.callLogSyncEnabled = false
            smsRelayEnabled = false
            callsRelayEnabled = false
            callLogSyncEnabled = false
            relayPairingCode = null
            recentRelayCalls = emptyList()
            syncRelayEngineFlags()
            rebuildConnectors()
            flash = "Phone relay credential revoked and cleared."
        }
    }

    fun toggleSmsRelay(on: Boolean) {
        if (on && distributionChannel() == DistributionChannel.PlayStore) {
            rebuildConnectors()
            flash = "Google Play blocks direct SMS relay. Use the direct sideloaded APK or Compose in your SMS app."
            return
        }
        if (on && !AndroidPhoneHelpers.hasAllSmsPermissions(getApplication())) {
            rebuildConnectors()
            flash = "Allow Android SMS permissions first to enable SMS relay."
            return
        }
        prefs.smsRelayEnabled = on
        smsRelayEnabled = on
        syncRelayEngineFlags()
        rebuildConnectors()
        flash = if (on) "SMS relay is ON (all sends stay approval-gated)." else "SMS relay is OFF."
    }

    fun toggleCallsRelay(on: Boolean) {
        if (on && !AndroidPhoneHelpers.hasCallPhonePermission(getApplication())) {
            rebuildConnectors()
            flash = "Allow CALL_PHONE first to enable Phone calls relay."
            return
        }
        prefs.callsRelayEnabled = on
        callsRelayEnabled = on
        syncRelayEngineFlags()
        rebuildConnectors()
        flash = if (on) "Phone calls relay is ON (ACTION_CALL · you talk)." else "Phone calls relay is OFF."
    }

    fun toggleCallLogSync(on: Boolean) {
        if (on && !AndroidPhoneHelpers.hasReadCallLogPermission(getApplication())) {
            rebuildConnectors()
            flash = "Allow READ_CALL_LOG first to share device call history."
            return
        }
        prefs.callLogSyncEnabled = on
        callLogSyncEnabled = on
        syncRelayEngineFlags()
        rebuildConnectors()
        flash = if (on) "Device call history sync is ON." else "Device call history sync is OFF."
    }

    fun onSmsPermissionsResult(granted: Boolean) {
        if (granted) {
            prefs.smsRelayEnabled = true
            smsRelayEnabled = true
            syncRelayEngineFlags()
            flash = "SMS permissions granted. SMS relay is ON."
        } else {
            prefs.smsRelayEnabled = false
            smsRelayEnabled = false
            syncRelayEngineFlags()
            flash = "SMS permission denied. You can still use Compose in your SMS app or Gmail/Slack."
        }
        rebuildConnectors()
    }

    fun onCallPermissionResult(granted: Boolean) {
        if (granted) {
            prefs.callsRelayEnabled = true
            callsRelayEnabled = true
            syncRelayEngineFlags()
            flash = "CALL_PHONE granted. Phone calls relay is ON."
        } else {
            prefs.callsRelayEnabled = false
            callsRelayEnabled = false
            syncRelayEngineFlags()
            flash = "CALL_PHONE denied. You can still use Open system dialer instead (ACTION_DIAL)."
        }
        rebuildConnectors()
    }

    fun onCallLogPermissionResult(granted: Boolean) {
        if (granted) {
            prefs.callLogSyncEnabled = true
            callLogSyncEnabled = true
            syncRelayEngineFlags()
            flash = "READ_CALL_LOG granted. Device call history sync is ON."
        } else {
            prefs.callLogSyncEnabled = false
            callLogSyncEnabled = false
            syncRelayEngineFlags()
            flash = "READ_CALL_LOG denied. Only relay-placed calls will be logged."
        }
        rebuildConnectors()
    }

    // ---- In-app sign-in to connect an app (Checklist ?1) ----

    fun startConnectorSignIn(connectorId: String, connectorName: String, onOpenUrl: (String) -> Unit) {
        val c = client; if (c == null) { error = "Pair this phone with your TolkienAI service first."; return }
        if (working) return
        working = true
        run(onDone = { working = false }, onError = { e ->
            if (e.isMissingEndpoint) {
                activeConnectorSignIn = null
                flash = "Your service does not expose in-app sign-in for $connectorName yet. Update the service or follow the setup steps below ? never paste keys in chat."
                true
            } else false
        }) {
            val start = c.startConnectorSignIn(token(), connectorId)
            activeConnectorSignIn = connectorName to start
            val url = start.launchUrl
            if (url.isNotBlank()) {
                if (ConnectorSignInGuard.isSafeAuthUrl(url, allowLoopback = BuildConfig.ALLOW_LOOPBACK)) {
                    onOpenUrl(url)
                    flash = "Opened $connectorName sign-in in your browser. Return here and tap Check connection."
                } else {
                    error = "Refused to open an unsafe sign-in URL (only HTTPS or tailnet addresses are allowed)."
                }
            } else if (start.isDeviceCode) {
                flash = "Enter code ${start.userCode} at ${start.verificationUri}, then tap Check connection."
            }
        }
    }

    fun pollConnectorSignIn() {
        val (name, active) = activeConnectorSignIn ?: return
        val c = client ?: return
        if (working) return
        working = true
        run(onDone = { working = false }) {
            val res = c.pollConnectorSignIn(token(), active.connectorId, active.state)
            handleConnectorAuthResult(name, res)
        }
    }

    fun completeConnectorSignIn(code: String) {
        val (name, active) = activeConnectorSignIn ?: return
        val clean = code.trim()
        if (clean.isEmpty()) { error = "Enter the one-time callback code first."; return }
        val c = client ?: return
        if (working) return
        working = true
        run(onDone = { working = false }) {
            val res = c.completeConnectorSignIn(token(), active.connectorId, active.state, clean)
            handleConnectorAuthResult(name, res)
        }
    }

    private suspend fun handleConnectorAuthResult(name: String, res: ConnectorAuthResult) {
        if (res.isConnected) {
            res.clientToken?.takeIf { it.isNotBlank() }?.let { tok ->
                connectorSecretStore.save(ConnectorSecret(res.connectorId, res.account, tok))
            }
            activeConnectorSignIn = null
            val acct = res.account.takeIf { it.isNotBlank() }?.let { " ($it)" } ?: ""
            flash = "$name connected$acct. Tools remain OFF per bot until enabled under Permissions, and writes remain approval-gated."
            runCatching {
                val json = client?.connectorsStatus(token())
                if (json != null) { connectorsJson = json; connectorsEndpointAvailable = true; rebuildConnectors() }
            }
        } else if (res.isPending) {
            flash = res.message.ifBlank { "Still waiting for $name sign-in to finish in your browser." }
        } else {
            activeConnectorSignIn = null
            error = res.message.ifBlank { "$name sign-in was not completed (${res.status})." }
        }
    }

    fun cancelConnectorSignIn() {
        activeConnectorSignIn = null
        flash = "Sign-in cancelled."
    }

    fun disconnectConnector(connectorId: String, connectorName: String) {
        val c = client ?: return
        if (working) return
        working = true
        run(onDone = { working = false }) {
            c.disconnectConnector(token(), connectorId)
            connectorSecretStore.clear(connectorId)
            flash = "$connectorName disconnected and Keystore credentials cleared."
            runCatching {
                val json = c.connectorsStatus(token())
                if (json != null) { connectorsJson = json; connectorsEndpointAvailable = true; rebuildConnectors() }
            }
        }
    }

    fun pollPhoneRelayNow() {
        viewModelScope.launch { pollPhoneRelayInternal(quiet = false) }
    }

    private suspend fun pollPhoneRelayInternal(quiet: Boolean) {
        val eng = relayEngine ?: return
        rebuildConnectors()
        syncRelayEngineFlags()
        val smsOut = eng.pollSmsOnce(smsRelayPolicy)
        val callOut = eng.pollCallsOnce(callsRelayPolicy)
        if (callLogSyncEnabled && relayStore.isPaired && AndroidPhoneHelpers.hasReadCallLogPermission(getApplication())) {
            val entries = AndroidPhoneHelpers.readRecentDeviceCallLog(getApplication())
            if (entries.isNotEmpty()) eng.syncCallLog(entries)
        }
        recentRelayCalls = eng.recentCallLog
        if (smsOut is RelayPollOutcome.RevokedUnpaired || callOut is RelayPollOutcome.RevokedUnpaired) {
            relayPaired = false
            rebuildConnectors()
            if (!quiet) error = "Phone relay credential was revoked by the service. Pair again when ready."
            return
        }
        if (!quiet) {
            val executed = ((smsOut as? RelayPollOutcome.Processed)?.executed ?: 0) +
                ((callOut as? RelayPollOutcome.Processed)?.executed ?: 0)
            flash = if (executed > 0) "Processed $executed approved relay job(s)." else "No approved phone relay jobs waiting."
        }
    }

    private var serverAlertsSince = ""
    private var serverAlertsSupported = true

    /** The alerts the owner switched on (Voice & alerts), for what changed since the last poll. */
    private suspend fun checkAlerts() {
        for (e in watcher.next(crew.bots, crew.review)) if (alertOn(e.botId, e.kind)) notifier.post(e)
        pollServerAlerts()
    }

    /**
     * job_done, turn_done and a plain message cannot be seen by polling the team/review lists (there's
     * no local signal for them), so they arrive only from the service's own event stream. Stops quietly
     * once the service proves it doesn't have the endpoint yet, rather than retrying every tick forever;
     * any other failure (most often "unreachable" off-tailnet) is skipped this tick and tried again on
     * the next one, the same 5-second cadence as the rest of this poll — no separate retry timer needed.
     */
    private suspend fun pollServerAlerts() {
        if (!serverAlertsSupported) return
        val c = client ?: return
        try {
            val poll = c.pollAlerts(token(), serverAlertsSince)
            serverAlertsSince = poll.nextSince
            for (a in poll.alerts) {
                val kind = AlertKind.entries.firstOrNull { it.key == a.event } ?: continue
                if (!alertOn(a.bot, kind)) continue
                notifier.post(AlertEvent(a.bot, kind, a.title, a.body, "srv-${a.id}"))
            }
        } catch (e: ApiException) {
            if (e.isMissingEndpoint) serverAlertsSupported = false
        }
    }

    /** The service's switch for this bot when it keeps one; else this phone's (off until switched on). */
    fun alertOn(botId: String, kind: AlertKind): Boolean = alertFlags[botId]?.get(kind.key) ?: prefs.alert(botId, kind)

    /**
     * Each bot's look and alert switches live in GET /bots/{id}, not in the list: read them once for every
     * bot the app has not seen yet (a handful of calls at start, one per new bot after).
     */
    private suspend fun learnBots() {
        val c = client ?: return
        for (id in ctl().unknownLooks()) {
            val s = runCatching { c.botSettings(token(), id) }.getOrNull() ?: continue
            learn(s)
        }
    }

    private fun learn(s: BotSettings) {
        if (s.bot.isChief) { settingsService = s.modern; s.model?.let { chiefChoices = it.choices } }
        controller?.setLook(s.bot.id, s.look.takeIf { it.style.isNotBlank() } ?: s.look.copy(style = "glyph"))
        s.voice?.let { alertFlags[s.bot.id] = it.alerts }
        ReasoningLevels.normalize(s.model?.reasoningLevel ?: s.bot.reasoningLevel)?.let {
            botReasoningDefaults[s.bot.id] = it
            prefs.setBotReasoning(s.bot.id, it)
        }
        (s.model?.fastMode ?: s.bot.fastMode)?.let {
            botFastModeDefaults[s.bot.id] = it
            prefs.setBotFastMode(s.bot.id, it)
        }
    }

    /** Fetch an uploaded picture once (with the token) and keep it for every place the bot is drawn. */
    fun requestAvatar(a: Avatar) {
        if (!a.hasImage || a.imageKey in avatarImages || !fetching.add(a.imageKey)) return
        val c = client ?: return
        viewModelScope.launch {
            try {
                val bytes = c.avatarBytes(token(), a.imageUrl)
                BitmapFactory.decodeByteArray(bytes, 0, bytes.size)?.let { avatarImages[a.imageKey] = it.asImageBitmap() }
            } catch (e: Exception) {
                // Leave the letter tile showing; it is tried again the next time the app opens.
            }
        }
    }

    private fun ctl(): CrewController = controller ?: throw ApiException(0, "not_paired", "This phone is not paired.")
    private fun tctl(): TemplatesController = templatesCtl ?: throw ApiException(0, "not_paired", "This phone is not paired.")
    private fun rctl(): RoomsController = roomsCtl ?: throw ApiException(0, "not_paired", "This phone is not paired.")
    private fun sctl(): SettingsController = settingsCtl ?: throw ApiException(0, "not_paired", "This phone is not paired.")

    // ---- the team ----

    fun refreshTeam(quiet: Boolean = false) = run(quiet = quiet) { ctl().refreshTeam() }

    fun refreshApprovals(quiet: Boolean = false) = run(quiet = quiet) { ctl().refreshTeam(forceApprovals = true) }

    // ---- getting around ----

    /** A tab tapped in the bar. Tapping the tab you are on returns to its root; another tab comes back as you left it. */
    fun selectTab(t: Tab) {
        nav = nav.select(t)
        resume(nav.current)
        onShown(nav.current.screen)
    }

    /** Open a screen: a tab's root switches to that tab; anything else is pushed on the current tab. */
    fun go(to: Screen) {
        val root = Tab.entries.firstOrNull { it.root == to }
        if (root != null) return selectTab(root)
        nav = nav.push(Dest(to))
        onShown(to)
    }

    /** What a screen needs read when it opens (quietly: the screen says if a read failed). */
    private fun onShown(to: Screen) {
        when (to) {
            Screen.Chat -> run(quiet = true) { ctl().refreshRecent() }
            Screen.History -> refreshApprovals(quiet = true)
            Screen.Commands -> run(quiet = true) { sctl().loadCommands() }
            Screen.Library -> run(quiet = true) { sctl().loadLibrary() }
            Screen.Routines -> run(quiet = true) { sctl().loadRoutines() }
            Screen.Templates -> run(quiet = true) { tctl().refresh() }
            Screen.Rooms -> run(quiet = true) { rctl().refresh() }
            Screen.Connectors -> refreshConnectors(quiet = true)
            else -> Unit
        }
    }

    /**
     * After the place on screen changed (a tab switch, Back): make the open bot, thread or settings match it,
     * since each tab's stack can hold a different bot than the one the controllers last opened.
     */
    private fun resume(d: Dest) {
        val bot = d.botId ?: return
        when (d.screen) {
            Screen.Bot, Screen.Thread -> run {
                if (crew.openBot?.bot?.id != bot) ctl().openBot(bot)
                if (d.screen == Screen.Bot) {
                    if (crew.openThreadId != null) ctl().closeThread()
                } else d.threadId?.let { t ->
                    if (crew.openThreadId != t) { if (t == CrewController.NEW_THREAD) ctl().startThread() else ctl().openThread(t) }
                }
            }
            Screen.Settings -> if (settings.botId != bot) { section = null; loadSettings(bot) }
            else -> Unit
        }
    }

    /** Tap the chief: its chat, on the Chat tab, from wherever you are. */
    fun openChief() { nav = nav.show(Tab.Chat, Dest(Screen.Chief)) }

    /** Tap a bot: its threads and tasks, on the current tab. (The chief opens its chat instead.) */
    fun ensureWorkspaceFilesLoaded() {
        if (workspaceLibraryLoaded || client == null) return
        workspaceLibraryLoaded = true
        viewModelScope.launch {
            runCatching { client?.library(token())?.files.orEmpty() }
                .onSuccess { files ->
                    workspaceLibraryFiles = files.filter { ai.tolkien.client.crew.FileReferenceGuard.isSafeWorkspaceRelativePath(it.path) }
                }
        }
    }

    suspend fun loadWorkspaceFileAttachment(
        relativePath: String,
        existing: List<ai.tolkien.client.api.ChatAttachment>,
    ): Pair<ai.tolkien.client.api.ChatAttachment?, String?> {
        if (!ai.tolkien.client.crew.FileReferenceGuard.isSafeWorkspaceRelativePath(relativePath)) {
            return null to "That workspace file path is not valid."
        }
        val c = client ?: return null to "Not paired yet."
        return try {
            val libText = c.libraryFile(token(), relativePath)
            val content = libText.text ?: return null to (libText.note.ifBlank { "That workspace file is not readable text." })
            ai.tolkien.client.crew.FileReferenceGuard.buildWorkspaceAttachment(relativePath, content, existing)
        } catch (e: ApiException) {
            null to "Could not read workspace file $relativePath: ${e.message}"
        }
    }

    /**
     * Saves a requested secret directly to the service vault (PUT /api/v1/settings/keys)
     * or falls back to Android Keystore (AES-256-GCM). Secret is NEVER written to chat,
     * logs, notifications, or preferences.
     */
    suspend fun submitCredentialRequest(
        widget: ai.tolkien.client.crew.ChatWidget,
        secret: String,
    ): Result<Pair<String, String>> {
        val keyName = ai.tolkien.client.crew.ChatWidgetParser.sanitizeSecretKeyName(widget.secretKeyName)
        if (keyName.isEmpty() || secret.isBlank()) {
            return Result.failure(IllegalArgumentException("Missing credential key or value."))
        }
        var storedInVault = false
        val c = client
        val tok = store.token()
        if (c != null && !tok.isNullOrBlank()) {
            storedInVault = try {
                val useProvider = widget.providerId.isNotBlank() &&
                    widget.providerId.equals(keyName, ignoreCase = true)
                c.saveVaultKey(
                    token = tok,
                    providerId = if (useProvider) widget.providerId else "",
                    key = secret,
                    secretName = if (useProvider) null else keyName,
                )
                true
            } catch (_: Throwable) {
                false
            }
        }
        if (!storedInVault) {
            try {
                val account = widget.botName.ifBlank { keyName }
                connectorSecretStore.save(
                    ConnectorSecret("vault_$keyName", account, secret),
                )
            } catch (_: Throwable) {
                return Result.failure(IllegalStateException("Secure storage failed."))
            }
        }
        val reply = ai.tolkien.client.crew.ChatWidgetParser.formatCredentialSavedReply(widget, storedInVault)
        val summary = if (storedInVault) {
            "Saved $keyName securely in your vault (never shown in chat)."
        } else {
            "Saved $keyName securely in Android Keystore (never shown in chat)."
        }
        return Result.success(reply to summary)
    }

    fun refreshWorkBoard() = run {
        ctl().refreshTeam(forceApprovals = true)
        ctl().refreshAllTasks()
    }

    suspend fun searchChatsAndRooms(term: String): ChatMatches {
        val api = checkNotNull(client)
        val auth = token()
        val chats = api.searchChats(auth, term)
        val visibleRooms = try {
            api.rooms(auth)
        } catch (e: ApiException) {
            if (e.httpCode != 403 && !e.isMissingEndpoint) throw e
            return ChatMatches(chats, emptyList(), roomsUnavailable = true)
        }
        val rooms = visibleRooms.flatMap { room ->
            val entries = roomHistory.forRoom(room.id).asReversed()
            val snippets = entries.mapNotNull { entry ->
                listOfNotNull(entry.sentText, entry.said).firstOrNull { it.contains(term, ignoreCase = true) }
            }
            when {
                snippets.isNotEmpty() -> snippets.map { RoomMatch(room, it) }
                room.name.contains(term, ignoreCase = true) -> listOf(RoomMatch(room, ""))
                else -> emptyList()
            }
        }
        return ChatMatches(chats, rooms)
    }

    fun openSearchChat(hit: ChatHit) {
        if (hit.session == controller?.chiefSession) return openChief()
        val thread = crew.recentThreads.firstOrNull { it.thread.id == hit.session }
        if (thread != null) openThread(thread.thread.id, thread.botId)
        else run { sctl().viewSession(hit.session, hit.title) }
    }

    fun openBotAndThread(botId: String, threadId: String?) {
        if (crew.bot(botId)?.isChief == true) return openChief()
        if (threadId.isNullOrBlank()) return openBot(botId)
        openThread(threadId, botId)
    }

    fun openBot(id: String) {
        if (crew.bot(id)?.isChief == true) return openChief()
        run { ctl().openBot(id); nav = nav.push(Dest(Screen.Bot, id)) }
    }

    /** Tap a thread: the chat with that bot. [botId] is given when the tap comes from outside the bot's page. */
    fun openThread(threadId: String, botId: String? = null) = run {
        if (botId != null && crew.openBot?.bot?.id != botId) ctl().openBot(botId)
        ctl().openThread(threadId)
        section = null
        nav = nav.push(Dest(Screen.Thread, crew.openBot?.bot?.id, threadId))
    }

    fun newThread() {
        controller?.startThread()
        nav = nav.push(Dest(Screen.Thread, crew.openBot?.bot?.id, CrewController.NEW_THREAD))
    }

    /** The thread on top got its real id (the first task was sent): keep the stack pointing at it. */
    private fun adoptOpenThread() {
        if (screen == Screen.Thread) nav = nav.replaceTop(Dest(Screen.Thread, crew.openBot?.bot?.id, crew.openThreadId))
    }

    /** Whether Back would do anything here; false only on the home tab's root (where it leaves the app). */
    val canGoBack: Boolean get() = nav.canGoBack || section != null

    /**
     * Back: out of a settings page, else one level up this tab's stack, else to the home tab. False when
     * already at the home tab's root (the activity then leaves).
     */
    fun back(): Boolean {
        when {
            screen == Screen.Settings && section == Section.Memory && settings.topic !is Load.Idle -> settingsCtl?.closeTopic()
            screen == Screen.Settings && section != null -> section = null
            else -> {
                val next = nav.back() ?: return false
                nav = next
                resume(next.current)
            }
        }
        return true
    }

    // ---- a bot's settings ----

    /** The settings of one bot: a page of sections, each with a one-line summary of where it stands. */
    fun openSettings(botId: String, initialSection: Section? = null) {
        section = initialSection
        val dest = Dest(Screen.Settings, botId)
        nav = if (screen == Screen.Settings) nav.replaceTop(dest) else nav.push(dest)
        if (settings.botId != botId) undoSave = null
        loadSettings(botId)
        if (initialSection != null) openSection(initialSection)
    }

    private fun loadSettings(botId: String) {
        run {
            sctl().open(botId)
            settings.settings.valueOrNull?.let(::learn)
            // The summaries on the list: read each part once; a missing endpoint just says so.
            sctl().loadSkills(); sctl().loadMemory(); sctl().loadUsage(crew.bot(botId)); sctl().loadHistory()
            sctl().loadCommands(); sctl().loadLibrary(); sctl().loadRoutines()
        }
    }

    fun openSection(s: Section) {
        section = s
        val id = settings.botId
        run(quiet = true) {
            when (s) {
                Section.Identity, Section.Soul, Section.Model, Section.Permissions, Section.Voice -> sctl().reloadSettings()
                Section.Access -> { sctl().reloadSettings(); sctl().loadDevices() }
                Section.Skills -> sctl().loadSkills()
                Section.Memory -> sctl().loadMemory()
                Section.Library -> sctl().loadLibrary()
                Section.Routines -> sctl().loadRoutines()
                Section.Commands -> sctl().loadCommands()
                Section.History -> sctl().loadHistory()
                Section.Usage -> sctl().loadUsage(crew.bot(id))
            }
        }
    }

    /** Run a settings action: one at a time, with a short "done" line, and the service's words if refused. */
    private fun act(done: String, block: suspend () -> Unit) {
        if (working) return
        working = true
        undoSave = null
        run(onDone = { working = false }) { block(); flash = done }
    }

    fun saveBot(update: BotUpdate, done: String = "Saved.", avatarPick: String? = null) {
        if (update.isEmpty && avatarPick == null) return
        val botId = settings.botId
        val prior = settings.settings.valueOrNull?.takeIf { it.bot.id == botId }
        val priorPick = avatarPicks[botId]
        act(done) {
            if (!update.isEmpty) {
                learn(sctl().save(update))
                runCatching { ctl().refreshTeam() }
            }
            if (avatarPick != null) storeAvatarPick(botId, avatarPick)
            val inverse = prior?.let { SettingsUndo.inverseOf(update, it) }?.takeUnless { it.isEmpty }
            if (inverse != null || avatarPick != null) {
                undoSave = BotSettingsUndo(botId, inverse, priorPick, avatarPick != null)
            }
        }
    }

    private fun storeAvatarPick(botId: String, pick: String?) {
        prefs.setAvatarPick(botId, pick)
        if (pick == null) avatarPicks.remove(botId) else avatarPicks[botId] = pick
    }

    /** One tap: puts back whatever the last [saveBot] changed. */
    fun undoSaveBot() {
        val undo = undoSave ?: return
        if (settings.botId != undo.botId) return
        act("Undone.") {
            undo.update?.let { learn(sctl().save(it)); runCatching { ctl().refreshTeam() } }
            if (undo.restoreAvatarPick) storeAvatarPick(undo.botId, undo.priorAvatarPick)
        }
    }

    /** A picture from this phone, already cropped and shrunk: it goes to the service, which shows it everywhere. */
    fun uploadPicture(bytes: ByteArray, preview: ImageBitmap?, maxBytes: Long) = act("Picture saved.") {
        val saved = sctl().uploadPicture(bytes, maxBytes)
        if (preview != null && saved.look.hasImage) avatarImages[saved.look.imageKey] = preview
        learn(saved)
    }

    fun removePicture() = act("Picture removed.") { learn(sctl().removePicture()) }

    fun setSkill(name: String, on: Boolean) = act(if (on) "$name is on." else "$name is off.") { sctl().setSkill(name, on) }
    fun deleteSkill(name: String) = act("$name deleted.") { sctl().deleteSkill(name) }
    fun importSkills(repo: String) = act("Imported.") {
        val r = sctl().importSkills(repo)
        flash = listOfNotNull(r.imported.takeIf { it.isNotEmpty() }?.let { "Imported: ${it.joinToString(", ")}" },
            r.updated.takeIf { it.isNotEmpty() }?.let { "Updated: ${it.joinToString(", ")}" }).joinToString(". ").ifBlank { "Nothing new in that repository." }
    }
    fun viewSkill(name: String) = run { sctl().viewSkill(name) }

    fun saveMemory(text: String) = act("MEMORY.md saved.") { sctl().saveMemory(text) }
    fun openTopic(name: String) = run { sctl().openTopic(name) }
    fun closeTopic() { settingsCtl?.closeTopic() }
    fun saveTopic(name: String, text: String) = act("$name saved.") { sctl().saveTopic(name, text) }
    fun createTopic(name: String) = act("Topic made.") { sctl().createTopic(name) }
    fun deleteTopic(name: String, neverRelearn: Boolean = false) = act("$name deleted.") {
        if (neverRelearn) prefs.setNeverRelearn(settings.botId, name, true)
        sctl().deleteTopic(name)
    }
    /** An undo the service refused because the file changed again since: (change id, the service's words). */
    var undoConflict by mutableStateOf<Pair<String, String>?>(null); private set
    fun clearUndoConflict() { undoConflict = null }

    fun undoChange(id: String, force: Boolean = false) {
        if (working) return
        working = true
        undoConflict = null
        run(onDone = { working = false }, onError = { e ->
            if (e.isUndoConflict && !force) { undoConflict = id to (e.message ?: ""); true } else false
        }) {
            sctl().undo(id, force)
            flash = "Undone — the file is back as it was before that change."
        }
    }
    fun viewLog(log: MemoryFile) { settingsCtl?.viewLog(log) }
    fun viewFile(path: String) = run { sctl().viewFile(path) }
    fun viewConversation(entry: HistoryEntry) = run { sctl().viewConversation(entry) }
    fun closeViewer() { settingsCtl?.closeViewer() }

    fun saveCommand(name: String, description: String, prompt: String, done: () -> Unit = {}) =
        act("/${name.trim().removePrefix("/")} saved — type it in any chat.") { sctl().saveCommand(name, description, prompt); done() }
    fun deleteCommand(name: String) = act("/$name deleted.") { sctl().deleteCommand(name) }

    /** A new routine; its reports come back to this phone's chat with the chief. */
    fun createRoutine(r: Routine, done: () -> Unit = {}) = act("Routine saved.") {
        sctl().createRoutine(r.copy(sessionId = r.sessionId.ifBlank { sessionId })); done()
    }
    fun setRoutine(r: Routine, on: Boolean) = act(if (on) "${r.title.ifBlank { "Routine" }} is on." else "${r.title.ifBlank { "Routine" }} is off.") {
        sctl().setRoutine(r.id, on)
    }
    fun deleteRoutine(r: Routine) = act("Routine deleted.") { sctl().deleteRoutine(r.id) }

    // ---- pause / resume bot & STOP ALL ----

    fun isBotPaused(botId: String): Boolean =
        botId in localPausedBots || (crew.bot(botId)?.isPaused == true)

    fun togglePauseBot(bot: Bot) {
        if (working) return
        val nextPaused = !isBotPaused(bot.id)
        working = true
        run(onDone = { working = false }) {
            val c = requireNotNull(client) { "Not paired." }
            val tok = requireNotNull(store.token()) { "Not paired." }
            val res = c.setBotPaused(tok, bot.id, nextPaused)
            localPausedBots = if (nextPaused) localPausedBots + bot.id else localPausedBots - bot.id
            if (res.supportedByService) {
                runCatching { ctl().refreshTeam() }
                if (crew.bot(bot.id)?.isPaused == nextPaused) {
                    localPausedBots = localPausedBots - bot.id
                }
            }
            notice = res.message
        }
    }

    // ---- basic abilities (one-click tool toggles; all OFF by default) ----

    /** Switches [abilityId] on or off for [bot] by editing its tools list, the same PATCH other bot edits use. */
    fun toggleBotAbility(bot: Bot, abilityId: String, enable: Boolean) {
        if (working) return
        val next = (if (enable) bot.tools + abilityId else bot.tools - abilityId).distinct()
        val word = abilityId.replace('_', ' ')
        act(if (enable) "Switched $word on for ${bot.name}." else "Switched $word off for ${bot.name}.") {
            ctl().editBot(bot.id, BotFields(tools = next))
        }
    }

    fun isFirstRunCardDismissed(botId: String): Boolean = botId in dismissedFirstRunBots

    /** The owner dismissed the one-time "set up this bot" card for this bot; it will not show again. */
    fun dismissFirstRunCard(botId: String) {
        if (botId in dismissedFirstRunBots) return
        val next = dismissedFirstRunBots + botId
        prefs.dismissedFirstRunBots = next
        dismissedFirstRunBots = next
    }

    fun stopAll() {
        if (stoppingAll) return
        stoppingAll = true
        run(onDone = { stoppingAll = false }) {
            val c = requireNotNull(client) { "Not paired." }
            val tok = requireNotNull(store.token()) { "Not paired." }
            val outcome = c.stopAll(tok, sessionId, crew.review.map { it.approval }, crew.bots)
            runCatching { ctl().refreshTeam() }
            runCatching { ctl().refreshApprovals() }
            notice = outcome.summary
        }
    }
    fun runRoutineNow(r: Routine) {
        if (working) return
        working = true
        run(onDone = { working = false }) {
            val res = sctl().runRoutineNow(r, sessionId)
            notice = res.message
        }
    }
    fun openConsult(bot: Bot) { consultTarget = bot; consultResult = null }
    fun closeConsult() { consultTarget = null; consultResult = null; consultBusy = false }
    fun askForAdvice(question: String) {
        val bot = consultTarget ?: return
        if (consultBusy || question.isBlank()) return
        consultBusy = true
        run(onDone = { consultBusy = false }) {
            consultResult = sctl().consult(bot.id, question)
        }
    }
    fun reloadLibrary() = run { sctl().loadLibrary() }
    fun loadDevices() = run(quiet = true) { sctl().loadDevices() }
    fun reloadSection() = section?.let { openSection(it) }

    // ---- templates ----

    fun reloadTemplates() = run(quiet = true) { tctl().refresh() }

    /** Add / Load, step one: show what it will make. Nothing is created until [confirmTemplate]. */
    fun reviewTemplate(card: TemplateCard) = run(quiet = true) { tctl().review(card) }
    fun cancelTemplate() { templatesCtl?.cancelReview() }

    /** Add / Load, step two. The new bot(s) are on the team list before the owner lands back on it. */
    fun confirmTemplate(card: TemplateCard) {
        if (working) return
        working = true
        run(onDone = { working = false }) {
            val done = tctl().confirm(card.id)
            runCatching { ctl().refreshTeam() }
            val names = done.botNames.ifEmpty { listOf(card.name) }
            notice = if (card.isTeam) "${card.name} is on your team: ${names.joinToString(", ")}."
                else "${names.first()} is on your team — say hello."
            nav = nav.show(Tab.Bots)   // the new bot(s) are in the contact list
        }
    }

    fun importTemplates(repo: String?, files: List<TemplateFile>?) = act("Imported.") {
        val got = tctl().import(repo, files)
        flash = if (got.isEmpty()) "Nothing new there."
            else "Imported: ${got.joinToString(", ") { it.name.ifBlank { it.id } }}. Find it under Explore."
    }

    /** Share: the template file's bytes, handed to [save]. [from] is "bot" or "team" for what was built here. */
    fun exportTemplate(id: String, from: String, save: (ByteArray) -> Unit) = run {
        save(tctl().export(id, from))
        flash = "Template file ready."
    }

    fun showMessage(text: String) { flash = text }

    // ---- rooms ----

    fun reloadRooms() = run(quiet = true) { rctl().refresh() }
    fun selectRoom(room: Room?) { roomsCtl?.select(room) }

    fun createRoom(name: String, members: List<String>, mode: String = "manual") = act("Room created.") {
        rctl().create(name, members, mode)
    }

    fun editRoom(id: String, name: String? = null, members: List<String>? = null, mode: String? = null) = act("Saved.") {
        rctl().edit(id, name, members, mode)
    }

    fun deleteRoom(id: String) = act("Deleted.") { rctl().delete(id) }

    fun sendRoomMessage(id: String, text: String) = run(quiet = true) { rctl().send(id, text) }

    // ---- this phone's own settings ----

    fun setPrivate(on: Boolean) { prefs.privateMode = on; privateMode = on }
    fun pickChatBrain(name: String) { prefs.chatBrain = name; chatBrain = name }

    // ---- reasoning levels & Fast mode ----

    fun botReasoningDefault(botId: String): String =
        botReasoningDefaults[botId]
            ?: ReasoningLevels.normalize(crew.bot(botId)?.reasoningLevel)
            ?: ReasoningLevels.normalize(prefs.botReasoning(botId))
            ?: ReasoningLevels.DEFAULT_ID

    fun botFastModeDefault(botId: String): Boolean =
        botFastModeDefaults[botId]
            ?: crew.bot(botId)?.fastMode
            ?: prefs.botFastMode(botId)
            ?: false

    fun chatReasoningOverride(chatKey: String): String? =
        chatReasoningOverrides[chatKey] ?: ReasoningLevels.normalize(prefs.chatReasoningOverride(chatKey))

    fun chatFastModeOverride(chatKey: String): Boolean? =
        chatFastModeOverrides[chatKey] ?: prefs.chatFastModeOverride(chatKey)

    fun effectiveReasoning(botId: String, chatKey: String): Pair<String, Boolean> =
        ReasoningLevels.effective(chatReasoningOverride(chatKey), botReasoningDefault(botId))

    fun effectiveFastMode(botId: String, chatKey: String): Boolean =
        chatFastModeOverride(chatKey) ?: botFastModeDefault(botId)

    fun chiefChatKey(): String = if (privateMode) "chief-private" else "chief"

    fun threadChatKey(botId: String): String =
        crew.openThreadId?.takeIf { it.isNotBlank() && it != CrewController.NEW_THREAD }?.let { "thread:$it" } ?: "bot:$botId"

    fun setChatReasoning(chatKey: String, sessionIdForService: String?, level: String?) {
        val norm = ReasoningLevels.normalize(level)
        if (norm == null) chatReasoningOverrides.remove(chatKey) else chatReasoningOverrides[chatKey] = norm
        prefs.setChatReasoningOverride(chatKey, norm)
        val fast = chatFastModeOverride(chatKey)
        if (!sessionIdForService.isNullOrBlank()) {
            run(quiet = true) { runCatching { client?.setSessionReasoning(token(), sessionIdForService, norm, fast) } }
        }
        flash = if (norm == null) "Using bot default reasoning for this chat."
            else "Reasoning set to ${ReasoningLevels.info(norm).shortLabel} for this chat."
    }

    fun setChatFastMode(chatKey: String, sessionIdForService: String?, on: Boolean?) {
        if (on == null) chatFastModeOverrides.remove(chatKey) else chatFastModeOverrides[chatKey] = on
        prefs.setChatFastModeOverride(chatKey, on)
        val level = chatReasoningOverride(chatKey)
        if (!sessionIdForService.isNullOrBlank()) {
            run(quiet = true) { runCatching { client?.setSessionReasoning(token(), sessionIdForService, level, on) } }
        }
        flash = when (on) {
            true -> "Fast mode ON for this chat."
            false -> "Fast mode OFF for this chat."
            null -> "Using bot default Fast mode for this chat."
        }
    }

    fun saveModelSettings(botId: String, brain: String?, reasoningLevel: String, fastMode: Boolean) {
        val norm = ReasoningLevels.normalizeOrDefault(reasoningLevel)
        botReasoningDefaults[botId] = norm
        botFastModeDefaults[botId] = fastMode
        prefs.setBotReasoning(botId, norm)
        prefs.setBotFastMode(botId, fastMode)
        if (working) return
        working = true
        run(onDone = { working = false }, onError = { e ->
            if (e.isMissingEndpoint && brain == null) {
                flash = "Reasoning (${ReasoningLevels.info(norm).shortLabel}) saved on this phone."
                true
            } else false
        }) {
            learn(sctl().save(BotUpdate(brain = brain, reasoningLevel = norm, fastMode = fastMode)))
            runCatching { ctl().refreshTeam() }
            flash = "Model and reasoning saved."
        }
    }
    /** An alert switch: kept on the service when it keeps them (shared with the desktop), else on this phone. */
    fun setAlert(botId: String, kind: AlertKind, on: Boolean) {
        val keeps = settings.settings.valueOrNull?.takeIf { it.bot.id == botId }?.voice
        if (keeps != null) saveBot(BotUpdate(alerts = mapOf(kind.key to on)), if (on) "Alert on." else "Alert off.")
        else { prefs.setAlert(botId, kind, on); flash = if (on) "Alert on (this phone)." else "Alert off (this phone)." }
    }
    fun notificationsAllowed(): Boolean = notifier.allowed()

    fun showReview(open: Boolean) { reviewOpen = open; if (open) refreshTeam(quiet = true) }
    fun showNew(sheet: NewSheet?) { newSheet = sheet }
    fun clearNotice() { notice = null }

    // ---- sending ----

    private fun expand(text: String) = SlashCommands.expand(text, settings.commands.valueOrNull ?: emptyList()).text

    /**
     * A message in the chief's chat. A /command is expanded first; a leading @tag hands it to a bot, a
     * department or @everyone. In private mode it is plain Q&A with no hand-offs.
     */
    fun sendChief(text: String, confirmWarning: Boolean = false, attachments: List<ChatAttachment> = emptyList()) {
        val wire = if (text.isBlank()) "" else expand(text)
        val vision = VisionModelResolver.resolve(
            attachments = attachments,
            selectedBrain = chatBrain,
            defaultBrain = status?.defaultBrain.orEmpty(),
            brains = status?.brains.orEmpty(),
        )
        val brain = vision.effectiveBrain ?: chatBrain.ifBlank { null }
        if (vision.state == VisionState.AUTO_SWITCHED) {
            flash = "Switched to ${vision.effectiveLabel} for image attachment."
        }
        if (privateMode && settingsService == false) {
            // An older service would ignore the flag and answer with its full prompt, memory and tools: do not send.
            controller?.notSent("private mode needs the service's bot-settings version, which this one is not on yet. Switch private mode off to send it normally.")
            return
        }
        val chatKey = chiefChatKey()
        val (effectiveLevel, _) = effectiveReasoning("chief", chatKey)
        val effectiveFast = effectiveFastMode("chief", chatKey)
        if (privateMode) {
            run(onNeedsConfirmation = { warning ->
                PendingConfirm(warning, retry = { sendChief(text, confirmWarning = true, attachments = attachments) }, cancelled = { controller?.notSent(warning) })
            }) { ctl().sendPrivate(wire, brain, confirmWarning, attachments = attachments, reasoningLevel = effectiveLevel, fastMode = effectiveFast) }
            return
        }
        run(onNeedsConfirmation = { warning ->
            PendingConfirm(warning, retry = { sendChief(text, confirmWarning = true, attachments = attachments) }, cancelled = { controller?.notSent(warning) })
        }) { ctl().sendToChief(wire, confirmWarning, brain, attachments = attachments, reasoningLevel = effectiveLevel, fastMode = effectiveFast) }
    }

    /** Attaches a just-recorded voice note to the chief chat. Local only — see [ai.tolkien.client.crew.ChatItem.VoiceNote]. */
    fun addVoiceNote(filePath: String, durationSeconds: Int) {
        controller?.addVoiceNote(filePath, durationSeconds)
    }

    /** A message in a bot's chat: a task for that bot, continuing the open thread or starting one. */
    fun sendBot(text: String, confirmWarning: Boolean = false, attachments: List<ChatAttachment> = emptyList()) {
        if ((text.isBlank() && attachments.isEmpty()) || working) return
        working = true
        val wire = if (text.isBlank()) "" else expand(text)
        val botBrain = crew.openBot?.bot?.brain.orEmpty()
        val vision = VisionModelResolver.resolve(
            attachments = attachments,
            selectedBrain = botBrain,
            defaultBrain = status?.defaultBrain.orEmpty(),
            brains = status?.brains.orEmpty(),
        )
        val brainOverride = if (vision.state == VisionState.AUTO_SWITCHED) vision.effectiveBrain else null
        if (vision.state == VisionState.AUTO_SWITCHED) {
            flash = "Using ${vision.effectiveLabel} for image attachment."
        }
        val botId = crew.openBot?.bot?.id ?: "chief"
        val chatKey = threadChatKey(botId)
        val (effectiveLevel, _) = effectiveReasoning(botId, chatKey)
        val effectiveFast = effectiveFastMode(botId, chatKey)
        run(onDone = { working = false }, onNeedsConfirmation = { warning ->
            PendingConfirm(warning, retry = { sendBot(text, confirmWarning = true, attachments = attachments) })
        }) {
            val sent = ctl().sendToBot(wire, confirmWarning, attachments = attachments, brain = brainOverride,
                reasoningLevel = effectiveLevel, fastMode = effectiveFast)
            if (sent != null) { notice = sent.chief; adoptOpenThread() }
        }
    }

    /** "+ New → task": for one bot, or (null) for whichever bot the chief picks. Opens the task's thread. */
    fun newTask(botId: String?, text: String, confirmWarning: Boolean = false) {
        if (text.isBlank() || working) return
        working = true
        run(onDone = { working = false }, onNeedsConfirmation = { warning ->
            PendingConfirm(warning, retry = { newTask(botId, text, confirmWarning = true) })
        }) {
            val sent = ctl().newTask(botId, expand(text), confirmWarning)
            newSheet = null; notice = sent.chief
            nav = nav.push(Dest(Screen.Thread, crew.openBot?.bot?.id, crew.openThreadId))
        }
    }

    /** "+ New → bot". Opens the new bot's page. */
    fun createBot(fields: BotFields) {
        if (working) return
        working = true
        run(onDone = { working = false }) {
            val bot = ctl().createBot(fields)
            newSheet = null
            ctl().openBot(bot.id); nav = nav.push(Dest(Screen.Bot, bot.id))
        }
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
        val s = (client ?: throw ApiException(0, "not_paired", "This phone is not paired.")).status(token())
        status = s; statusError = null; reachable = true
        controller?.setBrains(s)
    }

    private fun token(): String = store.token()
        ?: throw ApiException(0, "not_paired", "The saved pairing is unreadable. Pair again.")

    /**
     * Runs [block] on the view-model scope. [onError] may claim an ApiException (return true) before the
     * default handling. A 401 on an ordinary call means the owner unpaired this phone (or the token died):
     * forget it locally and go back to the pairing screen. During pairing a 401 just means a bad code.
     * [onNeedsConfirmation] turns the abliterated-brain warning into a dialog; without it the warning is an error.
     * An IllegalArgumentException is a form the app refused before sending; its message says why.
     */
    // ---- voice replies / read-aloud ----

    fun setGlobalReadAloud(on: Boolean) {
        prefs.globalReadAloud = on
    }

    fun setSpeechRate(rate: Float) {
        val clamped = rate.coerceIn(0.5f, 2.0f)
        prefs.speechRate = clamped
        voiceSpeaker.speechRate = clamped
    }

    fun setDefaultVoice(voiceName: String) {
        prefs.defaultVoice = voiceName
    }

    fun setTtsEngine(pkg: String) {
        prefs.ttsEngine = pkg
        voiceSpeaker.setEngine(pkg.ifBlank { null })
    }

    fun readAloudEnabled(botId: String): Boolean {
        if (prefs.globalReadAloud) return true
        val loaded = settings.settings.valueOrNull
        if (loaded != null && loaded.bot.id == botId && loaded.voice != null) return loaded.voice.readAloud
        return prefs.readAloud(botId)
    }

    fun preferredVoice(botId: String): String {
        val loaded = settings.settings.valueOrNull
        if (loaded != null && loaded.bot.id == botId && loaded.voice != null && loaded.voice.voice.isNotBlank()) {
            return loaded.voice.voice
        }
        val botVoice = prefs.voice(botId)
        if (botVoice.isNotBlank()) return botVoice
        return prefs.defaultVoice
    }

    fun speakLatestReply(botId: String = "chief", speakerName: String = "TolkienAI") {
        val items = if (botId == "chief") chiefItems else threadItems
        val latest = items.filterIsInstance<ChatItem.Message>().lastOrNull { !it.fromOwner && !it.isError && it.text.isNotBlank() }
        if (latest != null) {
            speakMessage(latest.text, botId = botId, speakerName = speakerName)
        } else {
            flash = "No reply to read aloud yet."
        }
    }

    fun speakMessage(text: String, botId: String = "chief", speakerName: String = "TolkienAI") {
        voiceError = null
        voiceSpeaker.speechRate = prefs.speechRate
        voiceSpeaker.speak(text, preferredVoice(botId), speakerName)
    }

    fun testVoice(botId: String, speakerName: String, voiceOverride: String? = null, rateOverride: Float? = null) {
        voiceError = null
        voiceSpeaker.speechRate = (rateOverride ?: prefs.speechRate).coerceIn(0.5f, 2.0f)
        val voice = voiceOverride ?: preferredVoice(botId)
        val sample = "Hi, this is $speakerName. Replies will sound like this when read aloud is on."
        voiceSpeaker.speak(sample, voice, speakerName)
    }

    fun stopSpeaking() {
        voiceSpeaker.stop()
    }

    fun checkAutoSpeak(conversationKey: String, botId: String, speakerName: String, items: List<ChatItem>) {
        val next = autoSpeakTracker.nextToSpeak(conversationKey, items, readAloudEnabled(botId))
        if (next != null) {
            speakMessage(next.text, botId = botId, speakerName = speakerName)
        }
    }

    override fun onCleared() {
        voiceSpeaker.shutdown()
        super.onCleared()
    }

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
            } catch (e: IllegalArgumentException) {
                if (!quiet) error = e.message ?: "That cannot be saved."
            } catch (e: Exception) {
                if (!quiet) error = "Unexpected error: ${e.javaClass.simpleName}"
            } finally {
                if (setBusy) busy = false
                onDone()
            }
        }
    }
}
