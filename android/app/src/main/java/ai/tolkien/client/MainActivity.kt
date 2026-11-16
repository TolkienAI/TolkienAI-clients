package ai.tolkien.client

import ai.tolkien.client.crew.Mentions
import ai.tolkien.client.crew.Transcript
import ai.tolkien.client.ui.ApprovalsHistoryScreen
import ai.tolkien.client.ui.BotAvatar
import ai.tolkien.client.ui.BotPage
import ai.tolkien.client.ui.BottomBar
import ai.tolkien.client.ui.BrandMark
import ai.tolkien.client.ui.ChatPane
import ai.tolkien.client.ui.ChiefStrip
import ai.tolkien.client.ui.CommandsScreen
import ai.tolkien.client.ui.LibraryScreen
import ai.tolkien.client.ui.RoutinesScreen
import ai.tolkien.client.ui.SettingsScreen
import ai.tolkien.client.ui.ThreadStrip
import ai.tolkien.client.settings.SlashCommands
import androidx.compose.material3.SnackbarHost
import androidx.compose.material3.SnackbarHostState
import ai.tolkien.client.ui.EmptyState
import ai.tolkien.client.ui.Ico
import ai.tolkien.client.ui.Illustration
import ai.tolkien.client.ui.NewSheetHost
import ai.tolkien.client.ui.PairingScreen
import ai.tolkien.client.ui.Pill
import ai.tolkien.client.ui.ReviewSheet
import ai.tolkien.client.ui.Sidebar
import ai.tolkien.client.ui.Speaker
import ai.tolkien.client.ui.StatusScreen
import ai.tolkien.client.ui.TeamMapScreen
import ai.tolkien.client.ui.TeamScreen
import ai.tolkien.client.ui.TolkienTheme
import ai.tolkien.client.ui.Tone
import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.BackHandler
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.viewModels
import androidx.compose.foundation.background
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
import androidx.compose.foundation.layout.size
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.DrawerValue
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalDrawerSheet
import androidx.compose.material3.ModalNavigationDrawer
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.TopAppBar
import androidx.compose.material3.TopAppBarDefaults
import androidx.compose.material3.rememberDrawerState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch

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
                vm.error?.let { message ->
                    AlertDialog(
                        onDismissRequest = vm::clearError,
                        confirmButton = { TextButton(onClick = vm::clearError) { Text("OK") } },
                        text = { Text(message) },
                    )
                }
                if (!vm.paired) PairingScreen(vm) else androidx.compose.runtime.CompositionLocalProvider(
                    ai.tolkien.client.ui.LocalAvatarImages provides ai.tolkien.client.ui.AvatarImages(vm.avatarImages, vm::requestAvatar),
                ) { AppShell(vm) }
              }
            }
        }
    }
}

/**
 * The shell once paired. Home is the team list. The sidebar (search, inbox by group, tools, the owner)
 * is a drawer; the bot detail panel slides in from the right; "To review" and "+ New" sit in the
 * bottom bar. There is no Approvals tab: requests are answered in their chat or from "To review".
 */
@OptIn(ExperimentalMaterial3Api::class, ExperimentalLayoutApi::class)
@Composable
private fun AppShell(vm: AppViewModel) {
    val cs = MaterialTheme.colorScheme
    val drawer = rememberDrawerState(DrawerValue.Closed)
    val scope = rememberCoroutineScope()
    var confirmUnpair by remember { mutableStateOf(false) }
    val keyboard = WindowInsets.isImeVisible
    val screen = vm.screen
    val inChat = screen == Screen.Chief || screen == Screen.Thread
    val snack = remember { SnackbarHostState() }
    vm.flash?.let { said -> LaunchedEffect(said) { snack.showSnackbar(said); vm.clearFlash() } }

    BackHandler(enabled = drawer.isOpen || screen != Screen.Team) {
        if (drawer.isOpen) scope.launch { drawer.close() } else vm.back()
    }

    if (confirmUnpair) AlertDialog(
        onDismissRequest = { confirmUnpair = false },
        title = { Text("Unpair this phone?") },
        text = { Text("Its token stops working at once. To use the app again you will need a new one-time code.") },
        confirmButton = { TextButton({ confirmUnpair = false; vm.unpair() }) { Text("Unpair", color = cs.error) } },
        dismissButton = { TextButton({ confirmUnpair = false }) { Text("Cancel") } },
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

    ModalNavigationDrawer(
        drawerState = drawer, gesturesEnabled = screen == Screen.Team || !inChat,
        drawerContent = {
            ModalDrawerSheet(drawerContainerColor = cs.surfaceContainerLowest) {
                Sidebar(vm, close = { scope.launch { drawer.close() } }, onUnpair = { scope.launch { drawer.close() }; confirmUnpair = true })
            }
        },
    ) {
        Box(Modifier.fillMaxSize()) {
            Scaffold(
                modifier = Modifier.imePadding(),
                containerColor = cs.background,
                topBar = { Header(vm) { scope.launch { drawer.open() } } },
                bottomBar = { if (!keyboard && !inChat && screen != Screen.Settings) BottomBar(vm) },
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
                            Screen.Team -> TeamScreen(vm)
                            Screen.Chief -> ChiefChat(vm)
                            Screen.Bot -> BotPage(vm)
                            Screen.Thread -> ThreadChat(vm)
                            Screen.TeamMap -> TeamMapScreen(vm)
                            Screen.History -> ApprovalsHistoryScreen(vm)
                            Screen.Status -> StatusScreen(vm)
                            Screen.Settings -> SettingsScreen(vm)
                            Screen.Commands -> CommandsScreen(vm)
                            Screen.Library -> LibraryScreen(vm)
                            Screen.Routines -> RoutinesScreen(vm)
                            Screen.Templates -> ai.tolkien.client.ui.TemplatesScreen(vm)
                        }
                    }
                }
            }
        }
    }
    if (vm.reviewOpen) ReviewSheet(vm)
    vm.newSheet?.let { NewSheetHost(vm, it) }
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun Header(vm: AppViewModel, openDrawer: () -> Unit) {
    val cs = MaterialTheme.colorScheme
    val screen = vm.screen
    val bot = when (screen) {
        Screen.Chief -> vm.crew.chief
        Screen.Settings -> vm.settings.settings.valueOrNull?.bot ?: vm.crew.bot(vm.settings.botId)
        else -> vm.crew.openBot?.bot
    }
    val deep = screen == Screen.Chief || screen == Screen.Bot || screen == Screen.Thread || screen == Screen.Settings
    TopAppBar(
        navigationIcon = {
            if (deep) IconButton({ vm.back() }, Modifier.semantics { contentDescription = "Back" }) { Icon(Ico.Back, null) }
            else IconButton(openDrawer, Modifier.semantics { contentDescription = "Menu" }) { Icon(Ico.Menu, null) }
        },
        title = {
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                val (title, sub) = when (screen) {
                    Screen.Team -> "TolkienAI" to vm.baseUrl.removePrefix("https://").removePrefix("http://")
                    Screen.Chief -> "TolkienAI" to "chief · " + when {
                        vm.pinned(chief = true).isNotEmpty() -> "waiting for your yes"
                        vm.sending -> "thinking…"
                        else -> vm.status?.defaultBrain?.takeIf { it.isNotBlank() }?.let { "brain: $it" } ?: "your private agent"
                    }
                    Screen.Bot -> (bot?.name ?: "") to listOf(bot?.role.orEmpty().ifBlank { "bot" }, Transcript.statusWord(bot?.status ?: "idle")).joinToString(" · ")
                    Screen.Thread -> (bot?.name ?: "") to (vm.crew.openBot?.threads?.firstOrNull { it.id == vm.crew.openThreadId }?.title ?: "new thread")
                    Screen.TeamMap -> "Team map" to ""
                    Screen.History -> "Approvals History" to ""
                    Screen.Status -> "Status" to ""
                    Screen.Settings -> (bot?.name ?: "Settings") to (vm.section?.title ?: "settings")
                    Screen.Commands -> "Commands" to "type /name in any chat"
                    Screen.Library -> "Library" to "the service's workspace files"
                    Screen.Routines -> "Routines" to "tasks on a schedule"
                    Screen.Templates -> "Templates" to "ready-made bots and teams"
                }
                when {
                    screen == Screen.Team || screen == Screen.Chief -> BrandMark(30.dp)
                    deep && bot != null -> BotAvatar(if (screen == Screen.Settings) vm.settings.settings.valueOrNull?.look ?: bot.avatar else bot.avatar,
                        32.dp, status = bot.status)
                }
                Column {
                    Text(title, style = MaterialTheme.typography.titleMedium, maxLines = 1, overflow = TextOverflow.Ellipsis)
                    if (sub.isNotBlank()) Text(sub, style = MaterialTheme.typography.labelSmall, color = cs.onSurfaceVariant, maxLines = 1,
                        overflow = TextOverflow.Ellipsis)
                }
            }
        },
        actions = {
            // In a chat the bottom bar gives way to the composer, so "To review" moves up here.
            val n = vm.crew.reviewCount
            if ((screen == Screen.Chief || screen == Screen.Thread) && n > 0) {
                Pill("To review · $n", Tone.Warn, Modifier.clickable { vm.showReview(true) }, dot = true)
            }
            if (deep && bot != null && screen != Screen.Settings) IconButton({ vm.openSettings(bot.id) },
                Modifier.semantics { contentDescription = "${bot.name} settings" }) { Icon(Ico.Gear, null) }
        },
        colors = TopAppBarDefaults.topAppBarColors(containerColor = cs.background),
    )
}

@Composable
private fun ChiefChat(vm: AppViewModel) {
    val chief = vm.crew.chief
    ChatPane(
        items = vm.chiefItems, pinned = vm.pinned(chief = true),
        speaker = Speaker("TolkienAI", chief?.avatar?.color ?: "#6fb39f", chief?.avatar?.glyph ?: "T", isChief = true, avatar = chief?.avatar),
        thinking = vm.sending, busy = vm.busy, canSend = !vm.sending,
        placeholder = if (vm.privateMode) "Ask privately" else "Message TolkienAI",
        hint = if (vm.privateMode) "Private: plain Q&A. /commands still work; @tags do not." else "Tag with @ — one bot, a department, or @everyone. Type / for your commands.",
        onSend = { vm.sendChief(it) }, decide = vm::decide,
        mentionHints = { if (vm.privateMode) emptyList() else Mentions.hints(it, vm.crew.bots) },
        commandHints = { SlashCommands.hints(it, vm.settings.commands.valueOrNull ?: emptyList()) },
        strip = { ChiefStrip(vm) },
        empty = {
            EmptyState(Illustration.Chat, "Ask TolkienAI anything",
                "The chief answers you itself, or hands the work to a bot when you tag one. Anything that needs your yes shows up right here.")
        },
    )
}

@Composable
private fun ThreadChat(vm: AppViewModel) {
    val bot = vm.crew.openBot?.bot ?: return
    ChatPane(
        items = vm.threadItems, pinned = vm.pinned(chief = false),
        speaker = Speaker(bot.name, bot.avatar.color, bot.avatar.glyph, isChief = false, avatar = bot.avatar),
        thinking = false, busy = vm.busy, canSend = !vm.working,
        placeholder = "Message ${bot.name}", hint = "This goes to ${bot.name} as a task. Type / for your commands; @tags work in the chief's chat.",
        onSend = { vm.sendBot(it) }, decide = vm::decide,
        commandHints = { SlashCommands.hints(it, vm.settings.commands.valueOrNull ?: emptyList()) },
        strip = { ThreadStrip(vm, bot) },
        empty = {
            Column(horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(10.dp),
                modifier = Modifier.padding(32.dp)) {
                BotAvatar(bot.avatar, 84.dp)
                Text("A new thread with ${bot.name}", style = MaterialTheme.typography.titleLarge)
                Text("Say what you need done. ${bot.name} works one task at a time and the chief reports back when it is finished.",
                    color = MaterialTheme.colorScheme.onSurfaceVariant, style = MaterialTheme.typography.bodyMedium,
                    textAlign = androidx.compose.ui.text.style.TextAlign.Center)
            }
        },
    )
}
