package ai.tolkien.client

import ai.tolkien.client.crew.Mentions
import ai.tolkien.client.crew.Transcript
import ai.tolkien.client.settings.SlashCommands
import ai.tolkien.client.ui.AlertsScreen
import ai.tolkien.client.ui.AppSettingsScreen
import ai.tolkien.client.ui.ApprovalsHistoryScreen
import ai.tolkien.client.ui.BotAvatar
import ai.tolkien.client.ui.BotPage
import ai.tolkien.client.ui.BotsScreen
import ai.tolkien.client.ui.BottomNav
import ai.tolkien.client.ui.BrandMark
import ai.tolkien.client.ui.ChatInboxScreen
import ai.tolkien.client.ui.ChatPane
import ai.tolkien.client.ui.ChiefStrip
import ai.tolkien.client.ui.CommandsScreen
import ai.tolkien.client.ui.ConnectorsScreen
import ai.tolkien.client.ui.EmptyState
import ai.tolkien.client.ui.Ico
import ai.tolkien.client.ui.Illustration
import ai.tolkien.client.ui.LibraryScreen
import ai.tolkien.client.ui.NewSheetHost
import ai.tolkien.client.ui.OnboardingMotionOverlay
import ai.tolkien.client.ui.PairingScreen
import ai.tolkien.client.ui.SplashMotionOverlay
import ai.tolkien.client.ui.Pill
import ai.tolkien.client.ui.ReviewSheet
import ai.tolkien.client.ui.RoutinesScreen
import ai.tolkien.client.ui.SettingsScreen
import ai.tolkien.client.ui.Speaker
import ai.tolkien.client.ui.StatusScreen
import ai.tolkien.client.ui.TeamMapScreen
import ai.tolkien.client.ui.TeamsScreen
import ai.tolkien.client.ui.ThreadStrip
import ai.tolkien.client.ui.TolkienTheme
import ai.tolkien.client.ui.Tone
import ai.tolkien.client.ui.ViewerSheet
import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.BackHandler
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.viewModels
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.isImeVisible
import androidx.compose.foundation.layout.padding
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Scaffold
import androidx.compose.material3.SnackbarHost
import androidx.compose.material3.SnackbarHostState
import androidx.compose.material3.SnackbarResult
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.TopAppBar
import androidx.compose.material3.TopAppBarDefaults
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import kotlinx.coroutines.delay

class MainActivity : ComponentActivity() {
    private val vm: AppViewModel by viewModels()

    override fun onStart() { super.onStart(); vm.foreground = true; if (vm.paired) vm.refreshTeam(quiet = true) }
    override fun onStop() { vm.foreground = false; super.onStop() }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        setContent {
            TolkienTheme {
              Surface(Modifier.fillMaxSize(), color = MaterialTheme.colorScheme.background) {
                var splashDone by rememberSaveable { mutableStateOf(false) }
                Box(Modifier.fillMaxSize()) {
                    vm.error?.let { message ->
                        AlertDialog(
                            onDismissRequest = vm::clearError,
                            confirmButton = { TextButton(onClick = vm::clearError) { Text("OK") } },
                            text = { Text(message) },
                        )
                    }
                    if (!vm.paired) PairingScreen(vm) else androidx.compose.runtime.CompositionLocalProvider(
                        ai.tolkien.client.ui.LocalAvatarImages provides ai.tolkien.client.ui.AvatarImages(vm.avatarImages, vm::requestAvatar),
                        ai.tolkien.client.ui.LocalAvatarPick provides vm.avatarPicks::get,
                    ) { AppShell(vm) }

                    // Onboarding video never auto-plays (only the splash does on launch); it shows only
                    // when the user asks for the manual replay (Settings / pairing screen).
                    if (splashDone && vm.replayingOnboarding) {
                        OnboardingMotionOverlay(onDone = vm::completeOnboarding)
                    }

                    // Launch splash video plays on cold start while the app renders ready underneath.
                    if (!splashDone) {
                        SplashMotionOverlay(onDismiss = { splashDone = true })
                    }
                }
              }
            }
        }
    }
}

/**
 * The shell once paired: a top bar for where you are, the screen, and four tabs along the bottom
 * (Bots, Chat, Teams, Settings), each with its own back stack. There is no drawer. "To review" is
 * counted on the Teams tab and sits above the composer in a chat; "+ New" lives on Bots (a bot) and Teams (a task).
 */
@OptIn(ExperimentalMaterial3Api::class, ExperimentalLayoutApi::class)
@Composable
private fun AppShell(vm: AppViewModel) {
    val cs = MaterialTheme.colorScheme
    var confirmUnpair by remember { mutableStateOf(false) }
    var confirmStopAll by remember { mutableStateOf(false) }
    val keyboard = WindowInsets.isImeVisible
    val screen = vm.screen
    val snack = remember { SnackbarHostState() }
    vm.flash?.let { said ->
        val undo = vm.undoSave
        LaunchedEffect(said) {
            val result = snack.showSnackbar(said, actionLabel = if (undo != null) "Undo" else null)
            if (result == SnackbarResult.ActionPerformed) vm.undoSaveBot()
            vm.clearFlash()
        }
    }

    // Back walks out one level at a time, then to the Chat tab; only there does it let the app close.
    BackHandler(enabled = vm.canGoBack) { vm.back() }

    if (confirmUnpair) AlertDialog(
        onDismissRequest = { confirmUnpair = false },
        title = { Text("Unpair this phone?") },
        text = { Text("Its token stops working at once. To use the app again you will need a new one-time code.") },
        confirmButton = { TextButton({ confirmUnpair = false; vm.unpair() }) { Text("Unpair", color = cs.error) } },
        dismissButton = { TextButton({ confirmUnpair = false }) { Text("Cancel") } },
    )
    if (confirmStopAll) AlertDialog(
        onDismissRequest = { confirmStopAll = false },
        title = { Text("STOP ALL active work?") },
        text = { Text("Stops all running background jobs, denies pending approvals so waiting bots stop waiting, and cancels queued crew tasks where supported.") },
        confirmButton = { TextButton({ confirmStopAll = false; vm.stopAll() }) { Text("STOP ALL", color = cs.error) } },
        dismissButton = { TextButton({ confirmStopAll = false }) { Text("Cancel") } },
    )
    vm.confirm?.let { c ->
        AlertDialog(
            onDismissRequest = { vm.answerConfirm(false) },
            icon = { Icon(Ico.Shield, null, tint = cs.tertiary) },
            title = { Text("This brain needs your confirmation") },
            text = { Text(c.warning) },
            confirmButton = { TextButton({ vm.answerConfirm(true) }) { Text("I understand, send") } },
            dismissButton = { TextButton({ vm.answerConfirm(false) }) { Text("Do not send") } },
        )
    }

    Scaffold(
        modifier = Modifier.imePadding(),
        containerColor = cs.background,
        topBar = { Header(vm, onStopAll = { confirmStopAll = true }) },
        // The tabs are always there; only the keyboard (typing in a composer) takes their place.
        bottomBar = { if (!keyboard) BottomNav(vm) },
        snackbarHost = { SnackbarHost(snack) },
    ) { inner ->
        Column(Modifier.fillMaxSize().padding(inner)) {
            vm.notice?.let { said ->
                LaunchedEffect(said) { delay(8_000); vm.clearNotice() }
                Surface(color = cs.primaryContainer, modifier = Modifier.fillMaxWidth().clickable { vm.clearNotice() }) {
                    Row(Modifier.padding(horizontal = 14.dp, vertical = 9.dp), verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                        BrandMark(22.dp)
                        Text(said, style = MaterialTheme.typography.bodySmall, modifier = Modifier.weight(1f))
                    }
                }
            }
            Box(Modifier.weight(1f)) {
                when (screen) {
                    Screen.Bots -> BotsScreen(vm)
                    Screen.Chat -> ChatInboxScreen(vm)
                    Screen.Search -> ai.tolkien.client.ui.ChatSearchScreen(vm)
                    Screen.Teams -> TeamsScreen(vm)
                    Screen.AppSettings -> AppSettingsScreen(vm) { confirmUnpair = true }
                    Screen.Connectors -> ConnectorsScreen(vm)
                    Screen.Alerts -> AlertsScreen(vm)
                    Screen.Chief -> ChiefChat(vm)
                    Screen.Bot -> BotPage(vm)
                    Screen.Thread -> ThreadChat(vm)
                    Screen.TeamMap -> TeamMapScreen(vm)
                    Screen.WorkBoard -> ai.tolkien.client.ui.WorkBoardScreen(vm)
                    Screen.History -> ApprovalsHistoryScreen(vm)
                    Screen.Status -> StatusScreen(vm)
                    Screen.Settings -> SettingsScreen(vm)
                    Screen.Commands -> CommandsScreen(vm)
                    Screen.Library -> LibraryScreen(vm)
                    Screen.Routines -> RoutinesScreen(vm)
                    Screen.Templates -> ai.tolkien.client.ui.TemplatesScreen(vm)
                    Screen.Rooms -> ai.tolkien.client.ui.RoomsScreen(vm)
                }
            }
        }
    }
    if (vm.reviewOpen) ReviewSheet(vm)
    vm.newSheet?.let { NewSheetHost(vm, it) }
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun Header(vm: AppViewModel, onStopAll: () -> Unit) {
    val cs = MaterialTheme.colorScheme
    val screen = vm.screen
    val bot = when (screen) {
        Screen.Chief -> vm.crew.chief
        Screen.Settings -> vm.settings.settings.valueOrNull?.bot ?: vm.crew.bot(vm.settings.botId)
        else -> vm.crew.openBot?.bot
    }
    // A bot's page, thread, or settings show that bot; a tab's root shows the app.
    val aboutBot = screen == Screen.Chief || screen == Screen.Bot || screen == Screen.Thread || screen == Screen.Settings
    val atRoot = vm.nav.atRoot && vm.section == null
    TopAppBar(
        navigationIcon = {
            if (!atRoot) IconButton({ vm.back() }, Modifier.semantics { contentDescription = "Back" }) { Icon(Ico.Back, null) }
        },
        title = {
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                val bots = vm.crew.bots.count { !it.isChief }
                val (title, sub) = when (screen) {
                    Screen.Bots -> "Bots" to if (bots == 0) "just the chief" else "$bots bot${if (bots == 1) "" else "s"} + the chief"
                    Screen.Search -> "Search" to ""
                    Screen.Chat -> "TolkienAI" to vm.baseUrl.removePrefix("https://").removePrefix("http://")
                    Screen.Teams -> "Teams" to when (val n = vm.crew.reviewCount) { 0 -> "nothing waiting for you"; else -> "$n waiting for your yes" }
                    Screen.AppSettings -> "Settings" to "this phone and the app"
                    Screen.Connectors -> "Connectors" to "services & phone relay"
                    Screen.Alerts -> "Voice & alerts" to "notifications and reading aloud"
                    Screen.Chief -> (vm.crew.chief?.name?.ifBlank { "TolkienAI" } ?: "TolkienAI") to run {
                        val brain = vm.chatBrain.takeIf { it.isNotBlank() }
                            ?: vm.crew.chief?.brainEffective?.takeIf { it.isNotBlank() }
                            ?: vm.status?.defaultBrain?.takeIf { it.isNotBlank() }
                        val state = when {
                            vm.pinned(chief = true).isNotEmpty() -> "waiting for your yes"
                            vm.sending -> "thinking…"
                            else -> "ready"
                        }
                        listOfNotNull("chief", brain?.let { "LLM (brain): $it" }, state).joinToString(" · ")
                    }
                    Screen.Bot -> (bot?.name ?: "") to listOf(bot?.role.orEmpty().ifBlank { "bot" }, Transcript.statusWord(bot?.status ?: "idle")).joinToString(" · ")
                    Screen.Thread -> (bot?.name ?: "") to run {
                        val titleText = vm.crew.openBot?.threads?.firstOrNull { it.id == vm.crew.openThreadId }?.title ?: "new thread"
                        val eff = bot?.brainEffective?.takeIf { it.isNotBlank() }
                        if (eff != null) "$titleText · LLM (brain): $eff" else titleText
                    }
                    Screen.TeamMap -> "Team map" to ""
                    Screen.WorkBoard -> "Work Board" to "tasks and review lanes"
                    Screen.History -> "Approvals History" to ""
                    Screen.Status -> "Status" to ""
                    Screen.Settings -> (bot?.name ?: "Settings") to (vm.section?.title ?: "settings")
                    Screen.Commands -> "Commands" to "type /name in any chat"
                    Screen.Library -> "Library" to "the service's workspace files"
                    Screen.Routines -> "Routines" to "tasks on a schedule"
                    Screen.Templates -> "Templates" to "ready-made bots and teams"
                    Screen.Rooms -> "Rooms" to "a named group chat the chief leads"
                }
                when {
                    screen == Screen.Chat || (screen == Screen.Chief && bot == null) -> BrandMark(30.dp)
                    aboutBot && bot != null -> BotAvatar(if (screen == Screen.Settings) vm.settings.settings.valueOrNull?.look ?: bot.avatar else bot.avatar,
                        32.dp, status = ai.tolkien.client.ui.avatarStatus(bot, screen == Screen.Chief && vm.sending),
                        botId = bot.id, isChief = bot.isChief, animate = screen == Screen.Thread || screen == Screen.Chief)
                }
                Column {
                    Text(title, style = MaterialTheme.typography.titleMedium, maxLines = 1, overflow = TextOverflow.Ellipsis)
                    if (sub.isNotBlank()) Text(sub, style = MaterialTheme.typography.labelSmall, color = cs.onSurfaceVariant, maxLines = 1,
                        overflow = TextOverflow.Ellipsis)
                }
            }
        },
        actions = {
            // In a chat the composer takes the screen, so "To review" is up here too (it is also on the Teams tab).
            val n = vm.crew.reviewCount
            if ((screen == Screen.Chief || screen == Screen.Thread) && n > 0) {
                Pill("To review · $n", Tone.Warn, Modifier.clickable { vm.showReview(true) }, dot = true)
            }
            if (screen == Screen.Chief || screen == Screen.Thread) {
                if (vm.isSpeaking) {
                    IconButton(
                        onClick = { vm.stopSpeaking() },
                        modifier = Modifier.semantics { contentDescription = "Stop reading aloud" },
                    ) {
                        Icon(Ico.Stop, null, tint = cs.primary)
                    }
                } else {
                    IconButton(
                        onClick = {
                            val botId = if (screen == Screen.Chief) "chief" else (bot?.id ?: "chief")
                            val speakerName = if (screen == Screen.Chief) "TolkienAI" else (bot?.name ?: "TolkienAI")
                            vm.speakLatestReply(botId, speakerName)
                        },
                        modifier = Modifier.semantics { contentDescription = "Read latest reply aloud" },
                    ) {
                        Icon(Ico.Speaker, null, tint = cs.onSurfaceVariant)
                    }
                }
            }
            TextButton(
                onClick = onStopAll,
                enabled = !vm.stoppingAll,
                modifier = Modifier.semantics { contentDescription = "STOP ALL" },
            ) {
                Text("STOP ALL", color = cs.error, style = MaterialTheme.typography.labelLarge)
            }
            if (aboutBot && bot != null && screen != Screen.Settings) IconButton({ vm.openSettings(bot.id) },
                Modifier.semantics { contentDescription = "${bot.name} settings" }) { Icon(Ico.Gear, null) }
        },
        colors = TopAppBarDefaults.topAppBarColors(containerColor = cs.background),
    )
}

@Composable
private fun ChiefChat(vm: AppViewModel) {
    val chief = vm.crew.chief
    LaunchedEffect(vm.chiefItems) {
        vm.checkAutoSpeak("chief", "chief", "TolkienAI", vm.chiefItems)
    }
    ChatPane(
        items = vm.chiefItems, pinned = vm.pinned(chief = true),
        speaker = Speaker("TolkienAI", chief?.avatar?.color ?: "#b45309", chief?.avatar?.glyph ?: "T", isChief = true, avatar = chief?.avatar, botId = chief?.id),
        thinking = vm.sending, busy = vm.busy, canSend = !vm.sending,
        placeholder = if (vm.privateMode) "Ask privately" else "Message TolkienAI",
        hint = if (vm.privateMode) "Private: plain Q&A. /commands still work; @tags do not." else "Tag with @ — one bot, a department, or @everyone. Type / for your commands.",
        onSend = { vm.sendChief(it) }, decide = vm::decide,
        onSendAttachments = { text, files -> vm.sendChief(text, attachments = files) },
        brains = vm.status?.brains.orEmpty(),
        activeBrain = vm.chatBrain,
        defaultBrain = vm.status?.defaultBrain.orEmpty(),
        onSwitchBrain = { vm.pickChatBrain(it) },
        onOpenModelSettings = { vm.openSettings("chief") },
        mentionHints = { if (vm.privateMode) emptyList() else Mentions.hints(it, vm.crew.bots) },
        commandHints = { SlashCommands.hints(it, vm.settings.commands.valueOrNull ?: emptyList()) },
        strip = { ChiefStrip(vm) },
        onFeedback = { vm.showMessage(it) },
        isSpeaking = vm.isSpeaking,
        speakingLabel = vm.speakingLabel,
        onReadAloud = { msg -> vm.speakMessage(msg.text, botId = "chief", speakerName = "TolkienAI") },
        onStopSpeaking = { vm.stopSpeaking() },
        fileRefCandidates = { q ->
            if (vm.privateMode) emptyList() else {
                vm.ensureWorkspaceFilesLoaded()
                ai.tolkien.client.crew.FileReferenceGuard.match(q, vm.workspaceLibraryFiles, emptyList())
            }
        },
        onSelectWorkspaceFile = { rel, existing -> vm.loadWorkspaceFileAttachment(rel, existing) },
        onSubmitCredential = { widget, secret -> vm.submitCredentialRequest(widget, secret) },
        onRecordVoiceNote = { path, seconds -> vm.addVoiceNote(path, seconds) },
        empty = {
            EmptyState(Illustration.Chat, "Ask TolkienAI anything",
                "The chief answers you itself, or hands the work to a bot when you tag one. Anything that needs your yes shows up right here.")
        },
        conversationModeEnabled = vm.prefs.conversationModeEnabled,
        wakePhrase = vm.prefs.wakePhrase,
    )
}

@Composable
private fun ThreadChat(vm: AppViewModel) {
    val bot = vm.crew.openBot?.bot ?: return
    LaunchedEffect(bot.id, vm.crew.openThreadId, vm.threadItems) {
        val convKey = "bot:${bot.id}:${vm.crew.openThreadId ?: "open"}"
        vm.checkAutoSpeak(convKey, bot.id, bot.name, vm.threadItems)
    }
    // So a finished task's own file mentions can resolve to an "Open" deliverable without the
    // owner having visited Settings > Library first.
    LaunchedEffect(bot.id, vm.crew.openThreadId) { vm.reloadLibrary() }
    ChatPane(
        items = vm.threadItems, pinned = vm.pinned(chief = false),
        speaker = Speaker(bot.name, bot.avatar.color, bot.avatar.glyph, isChief = false, avatar = bot.avatar, botId = bot.id),
        thinking = false, busy = vm.busy, canSend = !vm.working,
        placeholder = "Message ${bot.name}", hint = "This goes to ${bot.name} as a task. Type / for your commands; @tags work in the chief's chat.",
        onSend = { vm.sendBot(it) }, decide = vm::decide,
        onSendAttachments = { text, files -> vm.sendBot(text, attachments = files) },
        brains = vm.status?.brains.orEmpty(),
        activeBrain = bot.brain.orEmpty(),
        defaultBrain = vm.status?.defaultBrain.orEmpty(),
        onSwitchBrain = { vm.pickChatBrain(it) },
        onOpenModelSettings = { vm.openSettings(bot.id) },
        commandHints = { SlashCommands.hints(it, vm.settings.commands.valueOrNull ?: emptyList()) },
        strip = { ThreadStrip(vm, bot) },
        onFeedback = { vm.showMessage(it) },
        isSpeaking = vm.isSpeaking,
        speakingLabel = vm.speakingLabel,
        onReadAloud = { msg -> vm.speakMessage(msg.text, botId = bot.id, speakerName = bot.name) },
        onStopSpeaking = { vm.stopSpeaking() },
        fileRefCandidates = { q ->
            if (vm.privateMode) emptyList() else {
                vm.ensureWorkspaceFilesLoaded()
                ai.tolkien.client.crew.FileReferenceGuard.match(q, vm.workspaceLibraryFiles, emptyList())
            }
        },
        onSelectWorkspaceFile = { rel, existing -> vm.loadWorkspaceFileAttachment(rel, existing) },
        onSubmitCredential = { widget, secret -> vm.submitCredentialRequest(widget, secret) },
        empty = {
            Column(horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(10.dp),
                modifier = Modifier.padding(32.dp)) {
                BotAvatar(bot.avatar, 84.dp, botId = bot.id, isChief = bot.isChief)
                Text("A new thread with ${bot.name}", style = MaterialTheme.typography.titleLarge)
                Text("Say what you need done. ${bot.name} works one task at a time and the chief reports back when it is finished.",
                    color = MaterialTheme.colorScheme.onSurfaceVariant, style = MaterialTheme.typography.bodyMedium,
                    textAlign = androidx.compose.ui.text.style.TextAlign.Center)
            }
        },
        onOpenDeliverable = { path -> vm.viewFile(path) },
    )
    ViewerSheet(vm)
}
