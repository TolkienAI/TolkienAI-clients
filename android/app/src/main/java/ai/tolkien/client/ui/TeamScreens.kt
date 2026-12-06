package ai.tolkien.client.ui

import ai.tolkien.client.AppViewModel
import ai.tolkien.client.NewSheet
import ai.tolkien.client.Screen
import ai.tolkien.client.api.Bot
import ai.tolkien.client.crew.Departments
import ai.tolkien.client.crew.Team
import ai.tolkien.client.crew.TeamCard
import ai.tolkien.client.crew.Transcript
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.clickable
import androidx.compose.foundation.combinedClickable
import androidx.compose.runtime.remember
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
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Surface
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp

/** A quiet card: a title and a sentence. Used where a list is empty or a feature is honestly not there. */
@Composable
internal fun Notice(title: String, body: String) {
    val cs = MaterialTheme.colorScheme
    Surface(color = cs.surfaceContainerLow, shape = MaterialTheme.shapes.large, border = BorderStroke(1.dp, cs.outlineVariant),
        modifier = Modifier.fillMaxWidth()) {
        Column(Modifier.padding(18.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
            Text(title, style = MaterialTheme.typography.titleMedium)
            Text(body, color = cs.onSurfaceVariant, style = MaterialTheme.typography.bodyMedium)
        }
    }
}

// ---------------------------------------------------------------- a bot's page: its threads

/** Tap a bot: its threads and tasks. Tap a thread: the chat. The box at the bottom starts a new thread. */
@OptIn(ExperimentalFoundationApi::class)
@Composable
fun BotPage(vm: AppViewModel) {
    val detail = vm.crew.openBot ?: return
    val cs = MaterialTheme.colorScheme
    val bot = detail.bot
    val haptics = LocalHapticFeedback.current
    val clipboard = LocalClipboardManager.current
    var menuThread by remember { mutableStateOf<ai.tolkien.client.api.BotThread?>(null) }
    menuThread?.let { t ->
        LongPressSheet(
            title = t.title,
            subtitle = "${bot.name} · ${Team.threadLine(t)}",
            actions = listOf(
                SheetAction("Open thread") { vm.openThread(t.id) },
                SheetAction("Copy thread title", t.title) { clipboard.setText(AnnotatedString(t.title)) },
                SheetAction("Copy thread ID", t.id) { clipboard.setText(AnnotatedString(t.id)) },
                SheetAction("New thread with ${bot.name}") { vm.newThread() },
                SheetAction("${bot.name} settings") { vm.openSettings(bot.id) },
            ),
            onDismiss = { menuThread = null },
        )
    }
    Column(Modifier.fillMaxSize()) {
        LazyColumn(Modifier.weight(1f), contentPadding = ScreenPadding, verticalArrangement = Arrangement.spacedBy(10.dp)) {
            if (!bot.isChief && bot.firstRun && !vm.isFirstRunCardDismissed(bot.id)) item {
                FirstRunSetupCard(vm, bot)
            }
            item {
                AbilitiesSection(vm, bot)
            }
            item {
                val paused = vm.isBotPaused(bot.id)
                Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        Text("Threads", style = MaterialTheme.typography.titleLarge, modifier = Modifier.weight(1f))
                        Pill("${bot.tasks.open} open · ${bot.tasks.done} done" + if (bot.tasks.failed > 0) " · ${bot.tasks.failed} failed" else "", Tone.Neutral)
                        TextButton(
                            onClick = { vm.togglePauseBot(bot) },
                            enabled = !vm.working,
                            modifier = Modifier.semantics { contentDescription = if (paused) "Resume ${bot.name}" else "Pause ${bot.name}" },
                        ) {
                            Text(if (paused) "Resume" else "Pause", color = if (paused) cs.primary else cs.tertiary)
                        }
                    }
                    if (paused) {
                        Notice("${bot.name} is paused", "Tap Resume when you want ${bot.name} to accept new work again.")
                    }
                }
            }
            if (detail.threads.isEmpty()) item {
                Notice("No threads yet.", "Give ${bot.name} its first task in the box below. Each task starts a thread; you can keep talking in it afterwards.")
            }
            items(detail.threads, key = { it.id }) { t ->
                Surface(color = cs.surfaceContainer, shape = MaterialTheme.shapes.large,
                    border = BorderStroke(1.dp, if (t.status == "waiting-review") cs.tertiary else cs.outlineVariant),
                    modifier = Modifier.fillMaxWidth().clip(MaterialTheme.shapes.large).combinedClickable(
                        onClick = { vm.openThread(t.id) },
                        onLongClick = { haptics.performHapticFeedback(HapticFeedbackType.LongPress); menuThread = t },
                        onLongClickLabel = "Thread actions",
                    ).semantics { contentDescription = "thread ${t.title}" }) {
                    Row(Modifier.padding(14.dp), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                        Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(3.dp)) {
                            Text(t.title, style = MaterialTheme.typography.titleSmall, maxLines = 2, overflow = TextOverflow.Ellipsis)
                            Text(Team.threadLine(t), color = if (t.status == "waiting-review") cs.tertiary else cs.onSurfaceVariant,
                                style = MaterialTheme.typography.labelSmall)
                            if (t.preview.isNotBlank()) Text(t.preview, color = cs.onSurfaceVariant, style = MaterialTheme.typography.bodySmall,
                                maxLines = 2, overflow = TextOverflow.Ellipsis)
                        }
                        Icon(Ico.ChevronRight, null, tint = cs.onSurfaceVariant, modifier = Modifier.size(20.dp))
                    }
                }
            }
        }
        Surface(color = cs.surfaceContainerLow) {
            Row(Modifier.fillMaxWidth().padding(horizontal = 14.dp, vertical = 10.dp), verticalAlignment = Alignment.CenterVertically) {
                Button({ vm.newThread() }, Modifier.fillMaxWidth().height(48.dp), shape = RoundedCornerShape(50),
                    colors = ButtonDefaults.filledTonalButtonColors()) {
                    Icon(Ico.Plus, null, modifier = Modifier.size(18.dp)); Spacer(Modifier.width(8.dp)); Text("New thread with ${bot.name}")
                }
            }
        }
    }
}

// ---------------------------------------------------------------- basic abilities (off by default)

/** One ability's title, description, and its on/off switch. */
@Composable
private fun AbilityRow(ability: ai.tolkien.client.crew.BasicAbilityInfo, on: Boolean, enabled: Boolean, onToggle: (Boolean) -> Unit) {
    val cs = MaterialTheme.colorScheme
    Row(Modifier.fillMaxWidth().padding(vertical = 4.dp), verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(10.dp)) {
        Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(2.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                Text(ability.title, style = MaterialTheme.typography.bodyMedium, fontWeight = FontWeight.Medium)
                if (ability.needsApproval) Pill("asks first", Tone.Warn)
            }
            Text(ability.description, color = cs.onSurfaceVariant, style = MaterialTheme.typography.labelSmall)
        }
        Switch(checked = on, onCheckedChange = onToggle, enabled = enabled,
            modifier = Modifier.semantics { contentDescription = "${ability.title} ${if (on) "on" else "off"}" })
    }
}

/** Whether [ability] is on for [bot]: the service's own abilities map, falling back to its tools list. */
private fun abilityOn(bot: Bot, ability: ai.tolkien.client.crew.BasicAbilityInfo): Boolean =
    bot.abilities[ability.id] ?: bot.tools.contains(ability.id)

/** A persistent, always-reachable list of ability switches for this bot (not only on first run). */
@Composable
private fun AbilitiesSection(vm: AppViewModel, bot: Bot) {
    val cs = MaterialTheme.colorScheme
    val serverIds = bot.abilities.keys.ifEmpty { vm.crew.chief?.abilities?.keys ?: emptySet() }
    val abilities = remember(serverIds) { ai.tolkien.client.crew.BasicAbilityCatalog.catalog(serverIds) }
    Surface(color = cs.surfaceContainerLow, shape = MaterialTheme.shapes.large, border = BorderStroke(1.dp, cs.outlineVariant),
        modifier = Modifier.fillMaxWidth()) {
        Column(Modifier.padding(14.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
            Text("Abilities", style = MaterialTheme.typography.titleSmall)
            Text("Off by default. Switch any of these on so ${bot.name} can use it.", color = cs.onSurfaceVariant,
                style = MaterialTheme.typography.labelSmall)
            Spacer(Modifier.height(4.dp))
            abilities.forEach { a ->
                AbilityRow(a, on = abilityOn(bot, a), enabled = !vm.working) { on -> vm.toggleBotAbility(bot, a.id, on) }
            }
        }
    }
}

/** Shown once per bot: a prompt to turn on abilities before its first real task. */
@Composable
private fun FirstRunSetupCard(vm: AppViewModel, bot: Bot) {
    val cs = MaterialTheme.colorScheme
    val serverIds = bot.abilities.keys.ifEmpty { vm.crew.chief?.abilities?.keys ?: emptySet() }
    val abilities = remember(serverIds) { ai.tolkien.client.crew.BasicAbilityCatalog.catalog(serverIds) }
    Surface(color = cs.tertiaryContainer, shape = MaterialTheme.shapes.large, border = BorderStroke(1.dp, cs.tertiary.copy(alpha = 0.6f)),
        modifier = Modifier.fillMaxWidth()) {
        Column(Modifier.padding(14.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Text("Set up ${bot.name} before its first run", style = MaterialTheme.typography.titleSmall, modifier = Modifier.weight(1f))
                TextButton(onClick = { vm.dismissFirstRunCard(bot.id) }) { Text("Dismiss") }
            }
            Text("All abilities start off. Turn on the ones ${bot.name} should use before you give it its first task.",
                color = cs.onSurfaceVariant, style = MaterialTheme.typography.labelSmall)
            abilities.forEach { a ->
                AbilityRow(a, on = abilityOn(bot, a), enabled = !vm.working) { on -> vm.toggleBotAbility(bot, a.id, on) }
            }
        }
    }
}

// ---------------------------------------------------------------- team map

/** Departments as cards holding their bots, the chief above them, and how work flows between them. */
@OptIn(ExperimentalLayoutApi::class, ExperimentalFoundationApi::class)
@Composable
fun TeamMapScreen(vm: AppViewModel) {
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
                SheetAction("Ask for advice") { vm.openConsult(b) },
                SheetAction("Bot settings") { vm.openSettings(b.id) },
                SheetAction("New task") { vm.showNew(NewSheet.NewTask(b.id)) },
                SheetAction("Copy bot name", b.name) { clipboard.setText(AnnotatedString(b.name)) },
            ),
            onDismiss = { menuBot = null },
        )
    }
    vm.consultTarget?.let { ConsultDialog(vm, it) }
    LazyColumn(Modifier.fillMaxSize(), contentPadding = ScreenPadding, horizontalAlignment = Alignment.CenterHorizontally) {
        item {
            Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                Column(Modifier.weight(1f)) {
                    Text("Team map", style = MaterialTheme.typography.headlineMedium)
                    Text("Your bots, their departments, and how the work flows.", color = cs.onSurfaceVariant, style = MaterialTheme.typography.bodySmall)
                }
                Button({ vm.showNew(NewSheet.NewBot()) }, shape = RoundedCornerShape(50),
                    modifier = Modifier.semantics { contentDescription = "Add a bot" }) {
                    Icon(Ico.Plus, null, modifier = Modifier.size(16.dp)); Spacer(Modifier.width(6.dp)); Text("Add")
                }
            }
            Spacer(Modifier.height(14.dp))
        }
        if (chief != null) item {
            Surface(color = cs.primaryContainer, shape = RoundedCornerShape(22.dp), border = BorderStroke(1.dp, cs.primary.copy(alpha = 0.6f)),
                modifier = Modifier.clip(RoundedCornerShape(22.dp)).combinedClickable(onClick = { vm.openChief() }, onLongClick = { haptics.performHapticFeedback(HapticFeedbackType.LongPress); menuBot = chief }, onLongClickLabel = "Chief actions")) {
                Row(Modifier.padding(horizontal = 18.dp, vertical = 12.dp), verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                    BotAvatar(chief.avatar, 44.dp, status = chief.status, botId = chief.id, isChief = chief.isChief)
                    Column(Modifier.weight(1f, fill = false)) {
                        Text(chief.name, style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.SemiBold)
                        Text("the chief · hands out the work", color = cs.onSurfaceVariant, style = MaterialTheme.typography.labelSmall,
                            maxLines = 1, overflow = TextOverflow.Ellipsis)
                    }
                    Pill(chief.brainEffective.ifBlank { "brain" }, Tone.Neutral)
                }
            }
        }
        if (departments.isEmpty()) item {
            Spacer(Modifier.height(16.dp))
            Notice("No departments yet.", "A department is just a group you name on a bot. Tap Add to make a bot and name its group — the card appears here.")
        }
        items(departments, key = { "map-${it.title}" }) { dept ->
            Flow(if (dept.group.isEmpty()) "hands work to" else "hands work to ${dept.title}")
            Surface(color = cs.surfaceContainerLow, shape = RoundedCornerShape(24.dp), border = BorderStroke(1.dp, cs.outlineVariant),
                modifier = Modifier.fillMaxWidth()) {
                Column(Modifier.padding(14.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Text(dept.title, style = MaterialTheme.typography.titleMedium, modifier = Modifier.weight(1f))
                        Text("${dept.bots.count { !it.isChief }} bot(s)", color = cs.onSurfaceVariant, style = MaterialTheme.typography.labelSmall)
                        if (dept.group.isNotEmpty()) TextButton({ vm.showNew(NewSheet.NewBot(dept.group)) },
                            modifier = Modifier.semantics { contentDescription = "Add a bot to ${dept.title}" }) { Text("+ Add") }
                    }
                    FlowRow(horizontalArrangement = Arrangement.spacedBy(10.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
                        dept.bots.filter { !it.isChief }.forEach { bot -> MapBot(bot, onClick = { vm.openBot(bot.id) }, onLongClick = { haptics.performHapticFeedback(HapticFeedbackType.LongPress); menuBot = bot }) }
                    }
                }
            }
        }
        item { Spacer(Modifier.height(8.dp)) }
    }
}

/** The arrow between the chief and a department: who hands work to whom. */
@Composable
private fun Flow(label: String) {
    val cs = MaterialTheme.colorScheme
    Row(Modifier.padding(vertical = 4.dp), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        Canvas(Modifier.size(width = 18.dp, height = 34.dp)) {
            val x = size.width / 2
            drawLine(cs.primary, Offset(x, 0f), Offset(x, size.height - 3f), strokeWidth = 3f, cap = StrokeCap.Round)
            val head = Path().apply {
                moveTo(x - size.width * 0.38f, size.height * 0.68f); lineTo(x, size.height); lineTo(x + size.width * 0.38f, size.height * 0.68f)
            }
            drawPath(head, cs.primary, style = androidx.compose.ui.graphics.drawscope.Stroke(3f, cap = StrokeCap.Round))
        }
        Text(label, color = cs.onSurfaceVariant, style = MaterialTheme.typography.labelSmall)
    }
}

/** A bot on the map: avatar, name, role tag, model badge. */
@OptIn(ExperimentalFoundationApi::class)
@Composable
private fun MapBot(bot: Bot, onClick: () -> Unit, onLongClick: () -> Unit = {}) {
    val cs = MaterialTheme.colorScheme
    Surface(color = cs.surfaceContainer, shape = RoundedCornerShape(18.dp),
        border = BorderStroke(1.dp, if (bot.status == "waiting-review") cs.tertiary else cs.outlineVariant),
        modifier = Modifier.width(158.dp).clip(RoundedCornerShape(18.dp)).combinedClickable(
            onClick = onClick,
            onLongClick = onLongClick,
            onLongClickLabel = "Bot actions",
        )) {
        Column(Modifier.padding(12.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                BotAvatar(bot.avatar, 36.dp, status = bot.status, botId = bot.id, isChief = bot.isChief)
                Text(bot.name, style = MaterialTheme.typography.titleSmall, maxLines = 1, overflow = TextOverflow.Ellipsis)
            }
            Text(bot.role.ifBlank { "no role yet" }, color = cs.onSurfaceVariant, style = MaterialTheme.typography.bodySmall, maxLines = 2,
                overflow = TextOverflow.Ellipsis)
            Pill(bot.brainEffective.ifBlank { "default brain" } + if (bot.brainKind == "abliterated") " · abliterated" else "",
                if (bot.brainKind == "abliterated") Tone.Warn else Tone.Neutral)
        }
    }
}

// ---------------------------------------------------------------- approvals history

/** Past decisions only. Anything still waiting lives in its chat and under "To review", never here. */
@Composable
fun ApprovalsHistoryScreen(vm: AppViewModel) {
    val cs = MaterialTheme.colorScheme
    val past = vm.crew.history
    val names = vm.crew.bots.associate { it.id to it.name }
    if (past.isEmpty()) {
        EmptyState(Illustration.Approvals, "No past decisions yet",
            "When you approve or deny something, it is kept here. Requests still waiting for you are in their chat and under To review.",
            Modifier.fillMaxSize())
        return
    }
    LazyColumn(Modifier.fillMaxSize(), contentPadding = ScreenPadding, verticalArrangement = Arrangement.spacedBy(12.dp)) {
        item {
            Text("Approvals History", style = MaterialTheme.typography.headlineMedium)
            Text("Past decisions only — ${past.size} so far.", color = cs.onSurfaceVariant, style = MaterialTheme.typography.bodySmall)
        }
        items(past, key = { it.id }) { a ->
            ApprovalCard(a, busy = true, decide = { _, _ -> }, onFeedback = { vm.showMessage(it) },
                who = listOf(names[a.botId.ifBlank { "chief" }]?.let { "asked by $it" } ?: "", a.door.takeIf { it.isNotBlank() }?.let { "through $it" } ?: "")
                    .filter { it.isNotBlank() }.joinToString(" · "))
        }
    }
}

// ---------------------------------------------------------------- consult: ask a bot for advice

/**
 * "Ask for advice": a question in, an answer back — no task, no polling. The answer is shown here
 * only, never dropped into the bot's chat, since this is explicitly not a chat/task flow.
 */
@Composable
private fun ConsultDialog(vm: AppViewModel, bot: Bot) {
    val cs = MaterialTheme.colorScheme
    var question by rememberSaveable { mutableStateOf("") }
    val busy = vm.consultBusy
    val result = vm.consultResult
    AlertDialog(
        onDismissRequest = { if (!busy) vm.closeConsult() },
        title = { Text("Ask ${bot.name} for advice") },
        text = {
            Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
                when {
                    result != null && result.unsupportedEndpoint ->
                        Text("Advice isn't available from the service yet.", color = cs.onSurfaceVariant)
                    result != null && result.botNotFound ->
                        Text("${bot.name} isn't available to ask.", color = cs.onSurfaceVariant)
                    result != null && result.answered ->
                        Text(result.answer.ifBlank { "${bot.name} didn't say anything back." })
                    else -> {
                        Text("This just asks — it starts no task and won't come back as a message.", color = cs.onSurfaceVariant,
                            style = MaterialTheme.typography.bodySmall)
                        OutlinedTextField(question, { question = it }, Modifier.fillMaxWidth(), enabled = !busy,
                            label = { Text("Your question") }, minLines = 2, maxLines = 5)
                        if (busy) Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                            CircularProgressIndicator(Modifier.size(18.dp), strokeWidth = 2.dp)
                            Text("Asking ${bot.name}…", color = cs.onSurfaceVariant, style = MaterialTheme.typography.bodySmall)
                        }
                    }
                }
            }
        },
        confirmButton = {
            if (result == null) {
                TextButton(onClick = { vm.askForAdvice(question) }, enabled = !busy && question.isNotBlank()) { Text("Ask") }
            } else {
                TextButton(onClick = { vm.closeConsult() }) { Text("Done") }
            }
        },
        dismissButton = { if (result == null) TextButton(onClick = { vm.closeConsult() }, enabled = !busy) { Text("Cancel") } },
    )
}
