package ai.tolkien.client.ui

import ai.tolkien.client.AppViewModel
import ai.tolkien.client.BuildConfig
import ai.tolkien.client.NewSheet
import ai.tolkien.client.Screen
import ai.tolkien.client.Section
import ai.tolkien.client.Tab
import ai.tolkien.client.api.Bot
import ai.tolkien.client.crew.ContactRow
import ai.tolkien.client.crew.Contacts
import ai.tolkien.client.crew.RecentThread
import ai.tolkien.client.crew.Team
import ai.tolkien.client.crew.Times
import ai.tolkien.client.crew.Transcript
import ai.tolkien.client.relay.ConnectorState
import ai.tolkien.client.settings.AlertKind
import android.Manifest
import android.os.Build
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.clickable
import androidx.compose.foundation.combinedClickable
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.platform.LocalClipboardManager
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.text.AnnotatedString
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.material3.Badge
import androidx.compose.material3.BadgedBox
import androidx.compose.material3.Button
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.NavigationBar
import androidx.compose.material3.NavigationBarItem
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Slider
import androidx.compose.material3.Surface
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.ui.platform.LocalContext
import ai.tolkien.client.voice.AndroidVoiceSettingsHelper
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp

// ---------------------------------------------------------------- the bottom bar

private fun tabIcon(t: Tab): ImageVector = when (t) {
    Tab.Bots -> Ico.Bot
    Tab.Chat -> Ico.Chat
    Tab.Teams -> Ico.Team
    Tab.Settings -> Ico.Gear
}

/** The four tabs. "To review" is counted on Teams, where the approvals are. */
@Composable
fun BottomNav(vm: AppViewModel) {
    val cs = MaterialTheme.colorScheme
    NavigationBar(containerColor = cs.surfaceContainerLow) {
        Tab.entries.forEach { t ->
            val waiting = if (t == Tab.Teams) vm.crew.reviewCount else 0
            NavigationBarItem(
                selected = vm.tab == t, onClick = { vm.selectTab(t) },
                icon = {
                    BadgedBox(badge = { if (waiting > 0) Badge(containerColor = cs.tertiary, contentColor = cs.onTertiary) { Text("$waiting") } },
                        modifier = if (waiting > 0) Modifier.semantics { contentDescription = "$waiting waiting for review" } else Modifier) {
                        Icon(tabIcon(t), null)
                    }
                },
                label = { Text(t.label) },
            )
        }
    }
}

// ---------------------------------------------------------------- small shared pieces

/** A count in a tertiary circle: "this many things wait on you". */
@Composable
private fun CountBadge(n: Int, what: String = "waiting for your yes") {
    val cs = MaterialTheme.colorScheme
    Surface(color = cs.tertiary, shape = CircleShape, modifier = Modifier.semantics { contentDescription = "$n $what" }) {
        Text("$n", Modifier.padding(horizontal = 8.dp, vertical = 2.dp), style = MaterialTheme.typography.labelLarge, color = cs.onTertiary)
    }
}

@Composable
private fun StatusPill(status: String, needsYou: Boolean, paused: Boolean = false) {
    when {
        paused -> Pill("paused", Tone.Warn, dot = true)
        needsYou -> Pill("needs you", Tone.Warn, dot = true)
        status == "working" || status == "running" -> Pill("working", Tone.Ok, dot = true)
        status == "queued" -> Pill("queued", Tone.Neutral, dot = true)
    }
}

/** One tappable row of the app's settings: an icon, a title, a line under it, and a chevron. */
@Composable
private fun LinkRow(icon: ImageVector, title: String, line: String, onClick: () -> Unit) {
    val cs = MaterialTheme.colorScheme
    Surface(color = cs.surfaceContainer, shape = MaterialTheme.shapes.large, border = BorderStroke(1.dp, cs.outlineVariant),
        modifier = Modifier.fillMaxWidth().clip(MaterialTheme.shapes.large).clickable(onClick = onClick)) {
        Row(Modifier.padding(14.dp), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(14.dp)) {
            Surface(color = cs.primaryContainer, shape = RoundedCornerShape(12.dp), modifier = Modifier.size(40.dp)) {
                Box(contentAlignment = Alignment.Center) { Icon(icon, null, tint = cs.primary, modifier = Modifier.size(20.dp)) }
            }
            Column(Modifier.weight(1f)) {
                Text(title, style = MaterialTheme.typography.titleMedium)
                if (line.isNotBlank()) Text(line, color = cs.onSurfaceVariant, style = MaterialTheme.typography.bodySmall, maxLines = 2,
                    overflow = TextOverflow.Ellipsis)
            }
            Icon(Ico.ChevronRight, null, tint = cs.onSurfaceVariant, modifier = Modifier.size(20.dp))
        }
    }
}

// ---------------------------------------------------------------- tab 1: Bots — the bot list as contacts

/** Every bot as a contact: look, name, one line on what it does, status, last activity, and a badge when it waits on you. */
@Composable
fun BotsScreen(vm: AppViewModel) {
    val crew = vm.crew
    var query by rememberSaveable { mutableStateOf("") }
    val rows = Contacts.rows(crew.bots, crew.review, query)
    val haptics = LocalHapticFeedback.current
    val clipboard = LocalClipboardManager.current
    var menuBot by remember { mutableStateOf<Bot?>(null) }
    menuBot?.let { b ->
        LongPressSheet(
            title = b.name,
            subtitle = b.role.ifBlank { if (b.isChief) "Chief of Staff" else "Bot" },
            actions = listOf(
                SheetAction("Open chat", if (b.isChief) "Go to the chief's inbox" else "View threads and tasks") {
                    if (b.isChief) vm.openChief() else vm.openBot(b.id)
                },
                SheetAction(
                    if (vm.isBotPaused(b.id)) "Resume ${b.name}" else "Pause ${b.name}",
                    if (vm.isBotPaused(b.id)) "Allow ${b.name} to accept new tasks" else "Hold new tasks until resumed",
                ) { vm.togglePauseBot(b) },
                SheetAction("Bot settings", "Name, soul, model, permissions") { vm.openSettings(b.id) },
                SheetAction("New task", "Assign work directly") { vm.showNew(NewSheet.NewTask(b.id)) },
                SheetAction("Copy bot name", b.name) { clipboard.setText(AnnotatedString(b.name)) },
                SheetAction("Copy bot ID", b.id) { clipboard.setText(AnnotatedString(b.id)) },
            ),
            onDismiss = { menuBot = null },
        )
    }
    LazyColumn(Modifier.fillMaxSize(), contentPadding = ScreenPadding, verticalArrangement = Arrangement.spacedBy(8.dp)) {
        item {
            Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
                OutlinedTextField(query, { query = it }, Modifier.fillMaxWidth(), singleLine = true, placeholder = { Text("Search bots") },
                    leadingIcon = { Icon(Ico.Search, null, modifier = Modifier.size(18.dp)) }, shape = RoundedCornerShape(14.dp))
                Row(horizontalArrangement = Arrangement.spacedBy(10.dp), verticalAlignment = Alignment.CenterVertically) {
                    Button({ vm.showNew(NewSheet.NewBot()) }, shape = RoundedCornerShape(50),
                        modifier = Modifier.semantics { contentDescription = "New bot" }) {
                        Icon(Ico.Plus, null, modifier = Modifier.size(16.dp)); Spacer(Modifier.width(6.dp)); Text("New")
                    }
                    OutlinedButton({ vm.go(Screen.Templates) }, shape = RoundedCornerShape(50)) {
                        Icon(Ico.Spark, null, modifier = Modifier.size(16.dp)); Spacer(Modifier.width(6.dp)); Text("Templates")
                    }
                    Spacer(Modifier.weight(1f))
                    val bots = crew.bots.count { !it.isChief }
                    Pill(if (bots == 0) "the chief" else "the chief + $bots bot${if (bots == 1) "" else "s"}", Tone.Neutral)
                }
            }
        }
        if (!crew.loaded && crew.bots.isEmpty()) item { Text("Reading the team…", color = MaterialTheme.colorScheme.onSurfaceVariant) }
        items(rows, key = { it.bot.id }) { row -> ContactCard(row, paused = vm.isBotPaused(row.bot.id), onClick = { vm.openBot(row.bot.id) }, onLongClick = { haptics.performHapticFeedback(HapticFeedbackType.LongPress); menuBot = row.bot }) }
        if (crew.loaded && rows.isEmpty() && query.isNotBlank()) item {
            Text("No bot matches that search.", color = MaterialTheme.colorScheme.onSurfaceVariant, style = MaterialTheme.typography.bodySmall)
        }
        if (crew.loaded && !crew.crewAvailable) item {
            Notice("This service is older than 0.5.0, so it has no crew yet.",
                "You can talk to the chief as before. Bots, tasks and the review bar need TolkienAI 0.5.0 or newer on your service host.")
        } else if (crew.loaded && query.isBlank() && crew.bots.none { !it.isChief }) item {
            Notice("No bots yet — the team is yours to build.",
                "TolkienAI ships with no built-in bots. Tap New to make your first one: give it a name, a job, and a personality in your own words.")
        }
        item { Spacer(Modifier.height(4.dp)) }
    }
}

@OptIn(ExperimentalFoundationApi::class)
@Composable
private fun ContactCard(row: ContactRow, paused: Boolean = false, onClick: () -> Unit, onLongClick: () -> Unit = {}) {
    val cs = MaterialTheme.colorScheme
    val bot = row.bot
    Surface(
        color = cs.surfaceContainer, shape = RoundedCornerShape(22.dp),
        border = BorderStroke(1.dp, if (row.pending > 0) cs.tertiary else cs.outlineVariant),
        modifier = Modifier.fillMaxWidth().clip(RoundedCornerShape(22.dp)).combinedClickable(
            onClick = onClick,
            onLongClick = onLongClick,
            onLongClickLabel = "Bot actions",
        ).semantics { contentDescription = "bot ${bot.name}" },
    ) {
        Row(Modifier.padding(12.dp), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(13.dp)) {
            BotAvatar(bot.avatar, 52.dp, status = bot.status, botId = bot.id, isChief = bot.isChief)
            Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(2.dp)) {
                Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    Text(bot.name, style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.SemiBold, maxLines = 1,
                        overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f, fill = false))
                    if (bot.isChief) Pill("chief", Tone.Accent)
                }
                Text(row.blurb, color = cs.onSurfaceVariant, style = MaterialTheme.typography.bodySmall, maxLines = 1, overflow = TextOverflow.Ellipsis)
                Text(row.lastLine, color = cs.onSurfaceVariant.copy(alpha = 0.8f), style = MaterialTheme.typography.labelSmall, maxLines = 1,
                    overflow = TextOverflow.Ellipsis)
            }
            Column(horizontalAlignment = Alignment.End, verticalArrangement = Arrangement.spacedBy(5.dp)) {
                if (row.lastWhen.isNotBlank()) Text(row.lastWhen, color = cs.onSurfaceVariant, style = MaterialTheme.typography.labelSmall)
                Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                    StatusPill(bot.status, needsYou = bot.status == "waiting-review", paused = paused)
                    if (row.pending > 0) CountBadge(row.pending)
                }
            }
        }
    }
}

// ---------------------------------------------------------------- tab 2: Chat — the chief's conversation, then recent threads

/**
 * The home conversation is the chief's; tap it for the chat (composer, brain picker, private switch, token counter).
 * Below it, every bot's threads across the team, the most recently active first.
 */
@Composable
fun ChatInboxScreen(vm: AppViewModel) {
    val cs = MaterialTheme.colorScheme
    val chief = vm.crew.chief
    val recent = vm.crew.recentThreads
    val haptics = LocalHapticFeedback.current
    val clipboard = LocalClipboardManager.current
    var menuThread by remember { mutableStateOf<RecentThread?>(null) }
    var chiefMenu by remember { mutableStateOf(false) }
    if (chiefMenu) {
        LongPressSheet(
            title = chief?.name?.ifBlank { "TolkienAI" } ?: "TolkienAI",
            subtitle = "Chief of Staff",
            actions = listOf(
                SheetAction("Open chief's chat") { vm.openChief() },
                SheetAction("Chief settings", "Model, soul, permissions") { vm.openSettings("chief") },
                SheetAction("New task", "Let the chief route work") { vm.showNew(NewSheet.NewTask()) },
            ),
            onDismiss = { chiefMenu = false },
        )
    }
    menuThread?.let { r ->
        LongPressSheet(
            title = r.thread.title,
            subtitle = r.botName,
            actions = listOf(
                SheetAction("Open thread") { vm.openThread(r.thread.id, r.botId) },
                SheetAction("Bot settings", "Configure ${r.botName}") { vm.openSettings(r.botId) },
                SheetAction("Copy thread title", r.thread.title) { clipboard.setText(AnnotatedString(r.thread.title)) },
                SheetAction("Copy thread ID", r.thread.id) { clipboard.setText(AnnotatedString(r.thread.id)) },
            ),
            onDismiss = { menuThread = null },
        )
    }
    LazyColumn(Modifier.fillMaxSize(), contentPadding = ScreenPadding, verticalArrangement = Arrangement.spacedBy(8.dp)) {
        item { OutlinedButton({ vm.go(Screen.Search) }, Modifier.fillMaxWidth()) { Text("Search chats and rooms") } }
        item { ChiefConversation(vm, chief, onLongClick = { haptics.performHapticFeedback(HapticFeedbackType.LongPress); chiefMenu = true }) }
        item { SectionLabel("Recent threads", Modifier.padding(top = 10.dp)) }
        if (recent.isEmpty()) item {
            Notice(if (vm.crew.loaded && vm.crew.bots.none { !it.isChief }) "No threads yet." else "No bot has a thread yet.",
                "Open a bot under Bots to give it a task — each task starts a thread you can keep talking in. Or tag one with @ in the chief's chat.")
        }
        items(recent, key = { "${it.botId}/${it.thread.id}" }) { r ->
            ThreadCard(r, onClick = { vm.openThread(r.thread.id, r.botId) }, onLongClick = { haptics.performHapticFeedback(HapticFeedbackType.LongPress); menuThread = r })
        }
        item { Spacer(Modifier.height(4.dp)) }
    }
}

@OptIn(ExperimentalFoundationApi::class)
@Composable
private fun ChiefConversation(vm: AppViewModel, chief: Bot?, onLongClick: () -> Unit = {}) {
    val cs = MaterialTheme.colorScheme
    val waiting = vm.pinned(chief = true).size
    val last = vm.crew.chiefHistory.lastOrNull()
    val line = when {
        waiting > 0 -> "Waiting for your yes"
        vm.sending -> "Thinking…"
        last != null -> (if (last.fromOwner) "You: " else "") + last.text.replace('\n', ' ')
        else -> "Ask anything. Tag a bot with @ to hand it work."
    }
    Surface(
        color = cs.primaryContainer, shape = RoundedCornerShape(24.dp),
        border = BorderStroke(1.dp, if (waiting > 0) cs.tertiary else cs.primary.copy(alpha = 0.5f)),
        modifier = Modifier.fillMaxWidth().clip(RoundedCornerShape(24.dp)).combinedClickable(onClick = { vm.openChief() }, onLongClick = onLongClick, onLongClickLabel = "Chief actions").semantics { contentDescription = "chat with TolkienAI" },
    ) {
        Row(Modifier.padding(16.dp), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(14.dp)) {
            if (chief != null) BotAvatar(chief.avatar, 58.dp, status = chief.status, botId = chief.id, isChief = chief.isChief) else BrandMark(58.dp)
            Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(3.dp)) {
                Text("TolkienAI", style = MaterialTheme.typography.titleLarge)
                Text(line, color = if (waiting > 0) cs.tertiary else cs.onSurfaceVariant, style = MaterialTheme.typography.bodyMedium,
                    maxLines = 2, overflow = TextOverflow.Ellipsis)
                Pill(chief?.brainEffective?.takeIf { it.isNotBlank() }?.let { "brain: $it" } ?: "your private agent", Tone.Neutral)
            }
            if (waiting > 0) CountBadge(waiting)
            else Icon(Ico.ChevronRight, null, tint = cs.onSurfaceVariant)
        }
    }
}

@OptIn(ExperimentalFoundationApi::class)
@Composable
private fun ThreadCard(r: RecentThread, onClick: () -> Unit, onLongClick: () -> Unit = {}) {
    val cs = MaterialTheme.colorScheme
    val t = r.thread
    val waiting = t.status == "waiting-review"
    Surface(
        color = cs.surfaceContainer, shape = RoundedCornerShape(20.dp), border = BorderStroke(1.dp, if (waiting) cs.tertiary else cs.outlineVariant),
        modifier = Modifier.fillMaxWidth().clip(RoundedCornerShape(20.dp)).combinedClickable(
            onClick = onClick,
            onLongClick = onLongClick,
            onLongClickLabel = "Thread actions",
        ).semantics { contentDescription = "thread ${t.title}" },
    ) {
        Row(Modifier.padding(12.dp), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(12.dp)) {
            BotAvatar(r.avatar, 44.dp, botId = r.botId, isChief = r.botId == "chief")
            Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(2.dp)) {
                Text(t.title, style = MaterialTheme.typography.titleSmall, maxLines = 1, overflow = TextOverflow.Ellipsis)
                Text("${r.botName} · ${Team.threadLine(t)}", color = if (waiting) cs.tertiary else cs.onSurfaceVariant,
                    style = MaterialTheme.typography.labelSmall, maxLines = 1, overflow = TextOverflow.Ellipsis)
                if (t.preview.isNotBlank()) Text(t.preview, color = cs.onSurfaceVariant, style = MaterialTheme.typography.bodySmall, maxLines = 2,
                    overflow = TextOverflow.Ellipsis)
            }
            if (waiting) Pill("needs you", Tone.Warn, dot = true)
        }
    }
}

// ---------------------------------------------------------------- tab 3: Teams — the Chief of Staff, what waits on you, the departments

@OptIn(ExperimentalLayoutApi::class)
@Composable
fun TeamsScreen(vm: AppViewModel) {
    val cs = MaterialTheme.colorScheme
    val crew = vm.crew
    val chief = crew.chief
    val departments = crew.departments.filter { d -> d.bots.any { !it.isChief } || d.group.isNotEmpty() }
    val haptics = LocalHapticFeedback.current
    val clipboard = LocalClipboardManager.current
    var menuBot by remember { mutableStateOf<Bot?>(null) }
    menuBot?.let { b ->
        LongPressSheet(
            title = b.name,
            subtitle = b.role.ifBlank { if (b.isChief) "Chief of Staff" else "Bot" },
            actions = listOf(
                SheetAction("Open chat") { if (b.isChief) vm.openChief() else vm.openBot(b.id) },
                SheetAction("Bot settings") { vm.openSettings(b.id) },
                SheetAction("New task") { vm.showNew(NewSheet.NewTask(b.id)) },
                SheetAction("Copy bot name", b.name) { clipboard.setText(AnnotatedString(b.name)) },
            ),
            onDismiss = { menuBot = null },
        )
    }
    LazyColumn(Modifier.fillMaxSize(), contentPadding = ScreenPadding, verticalArrangement = Arrangement.spacedBy(10.dp)) {
        if (chief != null) item {
            Surface(color = cs.primaryContainer, shape = RoundedCornerShape(24.dp), border = BorderStroke(1.dp, cs.primary.copy(alpha = 0.5f)),
                modifier = Modifier.fillMaxWidth().clip(RoundedCornerShape(24.dp)).clickable { vm.openChief() }
                    .semantics { contentDescription = "Chief of Staff, ${chief.name}" }) {
                Row(Modifier.padding(14.dp), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(14.dp)) {
                    BotAvatar(chief.avatar, 54.dp, status = chief.status, botId = chief.id, isChief = chief.isChief)
                    Column(Modifier.weight(1f)) {
                        Text("Chief of Staff", color = cs.primary, style = MaterialTheme.typography.labelMedium)
                        Text(chief.name, style = MaterialTheme.typography.titleLarge)
                        Text("Hands out the work and reports back.", color = cs.onSurfaceVariant, style = MaterialTheme.typography.bodySmall)
                    }
                    Icon(Ico.ChevronRight, null, tint = cs.onSurfaceVariant)
                }
            }
        }
        // To review: the approvals that wait on the owner, answerable right here.
        item {
            val n = crew.review.size
            Row(Modifier.padding(top = 6.dp), verticalAlignment = Alignment.CenterVertically) {
                SectionLabel("To review", Modifier.weight(1f))
                Pill("$n waiting", if (n == 0) Tone.Neutral else Tone.Warn, dot = n > 0)
            }
        }
        if (crew.review.isEmpty()) item {
            Surface(color = cs.surfaceContainerLow, shape = MaterialTheme.shapes.large, border = BorderStroke(1.dp, cs.outlineVariant),
                modifier = Modifier.fillMaxWidth().semantics { contentDescription = "To review, 0 waiting" }) {
                Row(Modifier.padding(16.dp), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                    Icon(Ico.Shield, null, tint = cs.onSurfaceVariant)
                    Column {
                        Text("Nothing is waiting for you.", style = MaterialTheme.typography.titleSmall)
                        Text("When the chief or a bot needs your yes, it lands here. No answer in ten minutes means no.", color = cs.onSurfaceVariant,
                            style = MaterialTheme.typography.bodySmall)
                    }
                }
            }
        } else item { ReviewItems(vm) }
        item {
            FlowRow(horizontalArrangement = Arrangement.spacedBy(10.dp), verticalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.padding(top = 4.dp)) {
                Button({ vm.showNew(NewSheet.NewTask()) }, shape = RoundedCornerShape(50), modifier = Modifier.semantics { contentDescription = "New task" }) {
                    Icon(Ico.Plus, null, modifier = Modifier.size(16.dp)); Spacer(Modifier.width(6.dp)); Text("New task")
                }
                OutlinedButton({ vm.go(Screen.WorkBoard) }, shape = RoundedCornerShape(50)) {
                    Icon(Ico.Check, null, modifier = Modifier.size(16.dp)); Spacer(Modifier.width(6.dp)); Text("Work Board")
                }
                OutlinedButton({ vm.go(Screen.TeamMap) }, shape = RoundedCornerShape(50)) {
                    Icon(Ico.Team, null, modifier = Modifier.size(16.dp)); Spacer(Modifier.width(6.dp)); Text("Team map")
                }
                OutlinedButton({ vm.go(Screen.Rooms) }, shape = RoundedCornerShape(50)) {
                    Icon(Ico.Chat, null, modifier = Modifier.size(16.dp)); Spacer(Modifier.width(6.dp)); Text("Rooms")
                }
                OutlinedButton({ vm.go(Screen.History) }, shape = RoundedCornerShape(50)) {
                    Icon(Ico.History, null, modifier = Modifier.size(16.dp)); Spacer(Modifier.width(6.dp)); Text("Approvals History")
                }
            }
        }
        item { SectionLabel("Departments", Modifier.padding(top = 6.dp)) }
        if (departments.isEmpty()) item {
            Notice("No departments yet.", "A department is just a group you name on a bot. Make a bot under Bots and name its group — the card appears here.")
        }
        items(departments, key = { "dept-${it.title}" }) { dept ->
            Surface(color = cs.surfaceContainerLow, shape = RoundedCornerShape(24.dp), border = BorderStroke(1.dp, cs.outlineVariant), modifier = Modifier.fillMaxWidth()) {
                Column(Modifier.padding(14.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Text(dept.title, style = MaterialTheme.typography.titleMedium, modifier = Modifier.weight(1f))
                        Text("${dept.bots.count { !it.isChief }} bot(s)", color = cs.onSurfaceVariant, style = MaterialTheme.typography.labelSmall)
                        if (dept.group.isNotEmpty()) androidx.compose.material3.TextButton({ vm.showNew(NewSheet.NewBot(dept.group)) },
                            modifier = Modifier.semantics { contentDescription = "Add a bot to ${dept.title}" }) { Text("+ Add") }
                    }
                    FlowRow(horizontalArrangement = Arrangement.spacedBy(10.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
                        dept.bots.filter { !it.isChief }.forEach { bot -> DeptMember(bot, onClick = { vm.openBot(bot.id) }, onLongClick = { haptics.performHapticFeedback(HapticFeedbackType.LongPress); menuBot = bot }) }
                    }
                }
            }
        }
        item { Spacer(Modifier.height(4.dp)) }
    }
}

@OptIn(ExperimentalFoundationApi::class)
@Composable
private fun DeptMember(bot: Bot, onClick: () -> Unit, onLongClick: () -> Unit = {}) {
    val cs = MaterialTheme.colorScheme
    Surface(color = cs.surfaceContainer, shape = RoundedCornerShape(18.dp),
        border = BorderStroke(1.dp, if (bot.status == "waiting-review") cs.tertiary else cs.outlineVariant),
        modifier = Modifier.width(158.dp).clip(RoundedCornerShape(18.dp)).combinedClickable(
            onClick = onClick,
            onLongClick = onLongClick,
            onLongClickLabel = "Bot actions",
        ).semantics { contentDescription = "bot ${bot.name}" }) {
        Row(Modifier.padding(10.dp), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(9.dp)) {
            BotAvatar(bot.avatar, 40.dp, status = bot.status, botId = bot.id, isChief = bot.isChief)
            Column {
                Text(bot.name, style = MaterialTheme.typography.titleSmall, maxLines = 1, overflow = TextOverflow.Ellipsis)
                Text(bot.role.ifBlank { "no role yet" }, color = cs.onSurfaceVariant, style = MaterialTheme.typography.labelSmall, maxLines = 1,
                    overflow = TextOverflow.Ellipsis)
            }
        }
    }
}

// ---------------------------------------------------------------- tab 4: Settings — the app's own, not a bot's

/** The credit line, as the pairing screen shows it. (Kept in step with PairingScreen.kt by hand: that file is not touched here.) */
private const val CREDIT_LINE = "Dreamed by Tolkien · Coded by Muse"

@Composable
fun AppSettingsScreen(vm: AppViewModel, onUnpair: () -> Unit) {
    val cs = MaterialTheme.colorScheme
    var allowed by remember { mutableStateOf(vm.notificationsAllowed()) }
    val permission = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { allowed = it }
    val needsAsk = Build.VERSION.SDK_INT >= 33
    val host = vm.baseUrl.removePrefix("https://").removePrefix("http://")
    val connectedCount = vm.connectors.count { it.state == ConnectorState.Connected }
    val relayNote = if (vm.relayPaired) "phone relay paired" else "phone relay unpaired"
    SectionPage {
        // the owner
        Surface(color = cs.surfaceContainer, shape = RoundedCornerShape(24.dp), border = BorderStroke(1.dp, cs.outlineVariant), modifier = Modifier.fillMaxWidth()) {
            Row(Modifier.padding(16.dp), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(14.dp)) {
                Surface(color = cs.surfaceContainerHighest, shape = CircleShape, modifier = Modifier.size(46.dp)) {
                    Box(contentAlignment = Alignment.Center) { Text("ME", color = cs.primary, style = MaterialTheme.typography.titleSmall) }
                }
                Column(Modifier.weight(1f)) {
                    Text("Owner", style = MaterialTheme.typography.titleMedium)
                    Text("owner · this phone is ${vm.nodeId.ifBlank { "paired" }}", color = cs.onSurfaceVariant, style = MaterialTheme.typography.labelSmall,
                        maxLines = 1, overflow = TextOverflow.Ellipsis)
                }
            }
        }
        Caps("Server")
        LinkRow(Ico.Status, "Status", "$host · " + when (vm.reachable) {
            true -> "online"; false -> "can't reach it"; null -> "checking…"
        } + (vm.status?.version?.takeIf { it.isNotBlank() }?.let { " · service $it" } ?: "")) { vm.go(Screen.Status) }
        Caps("Connectors")
        LinkRow(
            Ico.Plug,
            "Connectors",
            "$connectedCount of ${vm.connectors.size.coerceAtLeast(6)} connected · $relayNote · Gmail, Calendar, Drive, Slack, SMS & Calls",
        ) { vm.go(Screen.Connectors) }
        Caps("Notifications")
        SettingCard("Notifications", subtitle = if (!needsAsk || allowed) "Allowed on this phone." else "Android has them off for TolkienAI.") {
            if (needsAsk && !allowed) OutlinedButton({ permission.launch(Manifest.permission.POST_NOTIFICATIONS) }) { Text("Allow notifications") }
            Faint("They arrive while TolkienAI is open (it checks every 5 seconds). There is no push yet, so with the app closed nothing arrives.")
        }
        LinkRow(Ico.Bell, "Voice & alerts", "Which bots alert you, and reading aloud") { vm.go(Screen.Alerts) }
        Caps("Across all bots")
        LinkRow(Ico.Slash, "Commands", "Your /commands, in any chat") { vm.go(Screen.Commands) }
        LinkRow(Ico.Shelf, "Library", "The service's workspace files") { vm.go(Screen.Library) }
        LinkRow(Ico.Clock, "Routines", "Tasks on a schedule, for every bot") { vm.go(Screen.Routines) }
        Caps("This phone")
        OutlinedButton(onUnpair, Modifier.fillMaxWidth().height(50.dp), border = BorderStroke(1.dp, cs.error),
            shape = RoundedCornerShape(50)) {
            Icon(Ico.Unlink, null, tint = cs.error, modifier = Modifier.size(18.dp)); Spacer(Modifier.width(8.dp))
            Text("Unpair this phone", color = cs.error)
        }
        Faint("Its token stops working at once. To use the app again you will need a new one-time code.")
        Caps("About")
        Surface(color = cs.surfaceContainer, shape = MaterialTheme.shapes.large, border = BorderStroke(1.dp, cs.outlineVariant), modifier = Modifier.fillMaxWidth()) {
            Row(Modifier.padding(16.dp), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(14.dp)) {
                BrandMark(44.dp)
                Column {
                    Text("TolkienAI", style = MaterialTheme.typography.titleMedium)
                    Text("Version ${BuildConfig.VERSION_NAME} (build ${BuildConfig.VERSION_CODE})", color = cs.onSurfaceVariant, style = MaterialTheme.typography.bodySmall)
                    Text(CREDIT_LINE, color = cs.onSurfaceVariant, style = MaterialTheme.typography.bodySmall)
                }
            }
        }
        OutlinedButton(
            onClick = { vm.replayOnboarding() },
            shape = RoundedCornerShape(50),
            modifier = Modifier.fillMaxWidth().height(48.dp).semantics { contentDescription = "Watch welcome video" },
        ) {
            Text("Watch welcome video")
        }
    }
}

/** App-level Voice & alerts: notifications, per-bot alerts, and out-of-the-box text-to-speech read-aloud. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun AlertsScreen(vm: AppViewModel) {
    val context = LocalContext.current
    val cs = MaterialTheme.colorScheme
    var allowed by remember { mutableStateOf(vm.notificationsAllowed()) }
    val permission = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { allowed = it }
    val needsAsk = Build.VERSION.SDK_INT >= 33
    val anyOn = vm.crew.bots.any { b -> AlertKind.entries.any { vm.alertOn(b.id, it) } }

    var pickingVoice by remember { mutableStateOf(false) }
    var globalRead by remember { mutableStateOf(vm.prefs.globalReadAloud) }
    var defaultVoice by remember { mutableStateOf(vm.prefs.defaultVoice) }
    var speechRate by remember { mutableStateOf(vm.prefs.speechRate) }
    var ttsEngine by remember { mutableStateOf(vm.prefs.ttsEngine) }
    val voices = rememberDeviceVoices(ttsEngine.ifBlank { null })
    val engines = rememberDeviceEngines()

    if (pickingVoice) {
        ModalBottomSheet(
            onDismissRequest = { pickingVoice = false },
            containerColor = cs.surfaceContainerLow,
            sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true),
        ) {
            LazyColumn(Modifier.fillMaxWidth().fillMaxHeight(0.85f).navigationBarsPadding(), contentPadding = ScreenPadding) {
                item { Text("Default read-aloud voice", style = MaterialTheme.typography.titleLarge) }
                item { Spacer(Modifier.height(8.dp)) }
                if (engines.size > 1) {
                    item { Text("SPEECH SYNTHESIS ENGINE", style = MaterialTheme.typography.labelMedium, color = cs.primary) }
                    item {
                        BrainChoice(
                            title = "System default engine",
                            detail = "Android's preferred speech synthesis engine",
                            selected = ttsEngine.isBlank(),
                            enabled = true,
                        ) {
                            ttsEngine = ""
                            vm.setTtsEngine("")
                        }
                    }
                    items(engines, key = { it.packageName }) { eng ->
                        BrainChoice(
                            title = eng.label,
                            detail = eng.packageName + if (eng.isDefault) " · system default" else "",
                            selected = ttsEngine == eng.packageName,
                            enabled = true,
                        ) {
                            ttsEngine = eng.packageName
                            vm.setTtsEngine(eng.packageName)
                        }
                    }
                    item { Spacer(Modifier.height(12.dp)) }
                }
                item { Text("VOICE", style = MaterialTheme.typography.labelMedium, color = cs.primary) }
                item {
                    BrainChoice(
                        title = "Built-in Android Speech (System default)",
                        detail = "Whatever voice is configured in Android text-to-speech settings",
                        selected = defaultVoice.isBlank(),
                        enabled = true,
                    ) {
                        defaultVoice = ""
                        vm.setDefaultVoice("")
                        pickingVoice = false
                    }
                }
                if (voices?.isEmpty() == true) {
                    item {
                        Column(Modifier.padding(vertical = 12.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                            Text("No voice packs found for this engine.", color = cs.onSurfaceVariant, style = MaterialTheme.typography.bodyMedium)
                            OutlinedButton(onClick = { AndroidVoiceSettingsHelper.openSettings(context) }) {
                                Text("Open Android voice settings")
                            }
                        }
                    }
                } else {
                    items(voices.orEmpty(), key = { it.name }) { opt ->
                        BrainChoice(
                            title = opt.label,
                            detail = opt.name,
                            selected = defaultVoice == opt.name,
                            enabled = true,
                        ) {
                            defaultVoice = opt.name
                            vm.setDefaultVoice(opt.name)
                            pickingVoice = false
                        }
                    }
                }
            }
        }
    }

    SectionPage {
        SettingCard("Notifications", subtitle = if (!needsAsk || allowed) "Allowed on this phone." else "Android has them off for TolkienAI.") {
            if (needsAsk && !allowed) {
                if (anyOn) Text("Some alerts below are on, but they cannot show until you allow notifications.", color = cs.tertiary, style = MaterialTheme.typography.bodySmall)
                OutlinedButton({ permission.launch(Manifest.permission.POST_NOTIFICATIONS) }) { Text("Allow notifications") }
            }
            Faint("Alerts arrive while TolkienAI is open on this phone (it checks every 5 seconds). There is no push yet, so with the app closed nothing arrives.")
        }
        SettingCard("Alerts by bot", subtitle = "Tap a bot to switch its alerts: needs your yes · finishes a task · has a task fail.") {
            if (vm.crew.bots.isEmpty()) Faint("No bots yet.")
            vm.crew.bots.forEach { b ->
                val on = AlertKind.entries.filter { vm.alertOn(b.id, it) }
                Row(Modifier.fillMaxWidth().clip(MaterialTheme.shapes.medium).clickable { vm.openSettings(b.id); vm.openSection(Section.Voice) }
                    .padding(vertical = 4.dp).semantics { contentDescription = "${b.name} alerts" },
                    verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                    BotAvatar(b.avatar, 36.dp, botId = b.id, isChief = b.isChief)
                    Column(Modifier.weight(1f)) {
                        Text(b.name, style = MaterialTheme.typography.bodyLarge, maxLines = 1, overflow = TextOverflow.Ellipsis)
                        Faint(if (on.isEmpty()) "no alerts" else on.joinToString(" · ") { when (it) {
                            AlertKind.NeedsYes -> "needs your yes"; AlertKind.Finished -> "finished"; AlertKind.Failed -> "failed"
                            AlertKind.JobDone -> "job done"; AlertKind.TurnDone -> "turn done"; AlertKind.Message -> "message" } })
                    }
                    Icon(Ico.ChevronRight, null, tint = cs.onSurfaceVariant, modifier = Modifier.size(20.dp))
                }
            }
        }
        SettingCard("Read replies aloud", subtitle = "Use Android's built-in text-to-speech engine to speak replies.") {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Text("Read replies aloud", style = MaterialTheme.typography.bodyLarge, modifier = Modifier.weight(1f))
                Switch(
                    checked = globalRead,
                    onCheckedChange = { on ->
                        globalRead = on
                        vm.setGlobalReadAloud(on)
                    },
                    enabled = !vm.working,
                )
            }

            Row(
                Modifier.fillMaxWidth().clip(MaterialTheme.shapes.medium)
                    .clickable(enabled = voices != null) { pickingVoice = true }
                    .padding(vertical = 6.dp),
                verticalAlignment = Alignment.CenterVertically,
            ) {
                Column(Modifier.weight(1f)) {
                    Text("Voice & speech engine", style = MaterialTheme.typography.bodyLarge)
                    Faint(when {
                        voices == null -> "Asking the phone which voices it has…"
                        defaultVoice.isBlank() -> "Built-in Android Speech (System default)" + if (voices.isNotEmpty()) " · ${voices.size} installed" else ""
                        voices.any { it.name == defaultVoice } -> voices.first { it.name == defaultVoice }.label
                        else -> "\"$defaultVoice\" — saved voice (phone default will be used if unavailable)"
                    })
                    if (voices?.isEmpty() == true) {
                        Faint("This phone reports no installed voice packs.")
                    }
                }
                Icon(Ico.ChevronRight, null, tint = cs.onSurfaceVariant)
            }

            if (voices?.isEmpty() == true) {
                OutlinedButton(
                    onClick = { AndroidVoiceSettingsHelper.openSettings(context) },
                    modifier = Modifier.padding(vertical = 4.dp),
                ) {
                    Text("Open Android voice settings")
                }
            }

            Column(Modifier.padding(vertical = 4.dp)) {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Text("Speech rate", style = MaterialTheme.typography.bodyLarge, modifier = Modifier.weight(1f))
                    Text("${"%.2f".format(speechRate)}x", style = MaterialTheme.typography.labelSmall, color = cs.onSurfaceVariant)
                }
                Slider(
                    value = speechRate,
                    onValueChange = {
                        speechRate = it
                        vm.setSpeechRate(it)
                    },
                    valueRange = 0.5f..2.0f,
                    steps = 5,
                    enabled = !vm.working,
                )
            }

            Row(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) {
                OutlinedButton(
                    onClick = { vm.testVoice("chief", "TolkienAI", voiceOverride = defaultVoice, rateOverride = speechRate) },
                    enabled = !vm.working,
                ) {
                    Text("Test voice")
                }
                if (vm.isSpeaking) {
                    OutlinedButton(onClick = { vm.stopSpeaking() }) {
                        Text("Stop")
                    }
                }
            }

            Faint(when {
                !vm.voiceError.isNullOrBlank() -> vm.voiceError!!
                vm.isSpeaking -> "Speaking now on this phone…"
                globalRead -> "New replies from the chief and bots will be read aloud on this phone. Long-press or tap the speaker icon on any message to read it on demand."
                else -> "Switch Read replies aloud on to hear new replies automatically, or tap the speaker icon on any message in chat."
            })
        }
    }
}
