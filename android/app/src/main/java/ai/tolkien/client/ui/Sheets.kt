package ai.tolkien.client.ui

import ai.tolkien.client.AppViewModel
import ai.tolkien.client.NewSheet
import ai.tolkien.client.api.BotFields
import ai.tolkien.client.crew.AvatarPalette
import ai.tolkien.client.crew.Departments
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.FilterChip
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp

/**
 * "To review": every pending approval across the team, each answerable right here. It is a sheet over
 * whatever is on screen, not a tab — the requests themselves live in the chats where they were asked.
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun ReviewSheet(vm: AppViewModel) {
    val cs = MaterialTheme.colorScheme
    val items = vm.crew.review
    ModalBottomSheet(onDismissRequest = { vm.showReview(false) }, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true),
        containerColor = cs.surfaceContainerLow) {
        Column(Modifier.fillMaxWidth().navigationBarsPadding().verticalScroll(rememberScrollState()).padding(horizontal = 16.dp)
            .padding(bottom = 18.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                Text("To review", style = MaterialTheme.typography.headlineMedium, modifier = Modifier.weight(1f))
                Pill("${items.size} waiting", if (items.isEmpty()) Tone.Neutral else Tone.Warn, dot = items.isNotEmpty())
            }
            if (items.isEmpty()) {
                Text("Nothing is waiting for you.", style = MaterialTheme.typography.titleMedium)
                Text("When the chief or a bot wants to do something that needs your yes, it shows up here and in the chat where it was asked. " +
                    "No answer in ten minutes means no. Past decisions are in Approvals History.", color = cs.onSurfaceVariant,
                    style = MaterialTheme.typography.bodyMedium)
                Spacer(Modifier.height(12.dp))
            }
            ReviewItems(vm)
        }
    }
}

/** Each pending approval across the team, with who asked and the buttons: in the To review sheet and on the Teams tab. */
@Composable
fun ReviewItems(vm: AppViewModel) {
    val cs = MaterialTheme.colorScheme
    Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
        vm.crew.review.forEach { item ->
            Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
                Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                    val avatar = item.botAvatar ?: vm.crew.bot(item.botId)?.avatar
                    if (avatar != null && avatar.color.isNotBlank()) BotAvatar(avatar, 34.dp) else BotAvatar(AvatarPalette[0], "T", 34.dp)
                    Column(Modifier.weight(1f)) {
                        Text(item.botName.ifBlank { if (item.botIsChief) "TolkienAI" else item.botId.ifBlank { "the chief" } } + " asks",
                            style = MaterialTheme.typography.titleSmall)
                        if (item.taskTitle.isNotBlank()) Text("for: ${item.taskTitle}", color = cs.onSurfaceVariant,
                            style = MaterialTheme.typography.labelSmall, maxLines = 1)
                    }
                    if (item.taskId.isNotBlank() && item.approval.session.startsWith("crew-")) TextButton({
                        vm.showReview(false); vm.openThread(item.approval.session, item.botId)
                    }) { Text("Open chat") }
                }
                ApprovalCard(item.approval, vm.busy, vm::decide, onFeedback = { vm.showMessage(it) })
            }
        }
    }
}

/** "+ New": a bot or a task — the owner's choice at the tap. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun NewSheetHost(vm: AppViewModel, sheet: NewSheet) {
    val cs = MaterialTheme.colorScheme
    ModalBottomSheet(onDismissRequest = { vm.showNew(null) }, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true),
        containerColor = cs.surfaceContainerLow) {
        Column(Modifier.fillMaxWidth().navigationBarsPadding().imePadding().verticalScroll(rememberScrollState())
            .padding(horizontal = 16.dp).padding(bottom = 18.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
            when (sheet) {
                is NewSheet.Choice -> {
                    Text("New", style = MaterialTheme.typography.headlineMedium)
                    Choice(Ico.Bot, "New bot", "A named specialist with its own role, avatar and personality.") { vm.showNew(NewSheet.NewBot()) }
                    Choice(Ico.Task, "New task", "Hand a piece of work to one bot, or let the chief pick who fits.") { vm.showNew(NewSheet.NewTask()) }
                }
                is NewSheet.NewBot -> NewBotForm(vm, sheet.group)
                is NewSheet.NewTask -> NewTaskForm(vm, sheet.botId)
            }
        }
    }
}

@Composable
private fun Choice(icon: ImageVector, title: String, body: String, onClick: () -> Unit) {
    val cs = MaterialTheme.colorScheme
    Surface(color = cs.surfaceContainer, shape = MaterialTheme.shapes.large, border = BorderStroke(1.dp, cs.outlineVariant),
        modifier = Modifier.fillMaxWidth().clip(MaterialTheme.shapes.large).clickable(onClick = onClick)) {
        Row(Modifier.padding(16.dp), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(14.dp)) {
            Surface(color = cs.primaryContainer, shape = RoundedCornerShape(14.dp), modifier = Modifier.size(46.dp)) {
                Box(contentAlignment = Alignment.Center) { Icon(icon, null, tint = cs.primary) }
            }
            Column(Modifier.weight(1f)) {
                Text(title, style = MaterialTheme.typography.titleMedium)
                Text(body, color = cs.onSurfaceVariant, style = MaterialTheme.typography.bodySmall)
            }
            Icon(Ico.ChevronRight, null, tint = cs.onSurfaceVariant)
        }
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun NewBotForm(vm: AppViewModel, startGroup: String) {
    val cs = MaterialTheme.colorScheme
    var name by rememberSaveable { mutableStateOf("") }
    var role by rememberSaveable { mutableStateOf("") }
    var glyph by rememberSaveable { mutableStateOf("") }
    var color by rememberSaveable { mutableStateOf("") }
    var group by rememberSaveable { mutableStateOf(startGroup) }
    var soul by rememberSaveable { mutableStateOf("") }
    Text("New bot", style = MaterialTheme.typography.headlineMedium)
    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(14.dp)) {
        BotAvatar(color.ifBlank { AvatarPalette[1] }, glyph.ifBlank { name.trim().take(1).uppercase().ifBlank { "?" } }, 60.dp)
        OutlinedTextField(name, { if (it.length <= 32) name = it }, Modifier.weight(1f), singleLine = true, label = { Text("Name") })
    }
    OutlinedTextField(role, { if (it.length <= 120) role = it }, Modifier.fillMaxWidth(), label = { Text("Role — its one-line job") },
        placeholder = { Text("e.g. checks my drafts for typos") }, maxLines = 3)
    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(12.dp)) {
        OutlinedTextField(glyph, { if (it.length <= 4) glyph = it }, Modifier.width(110.dp), singleLine = true, label = { Text("Glyph") })
        FlowRow(horizontalArrangement = Arrangement.spacedBy(7.dp), verticalArrangement = Arrangement.spacedBy(7.dp)) {
            AvatarPalette.drop(1).forEach { hex ->
                Box(Modifier.size(28.dp).clip(CircleShape).background(botColor(hex))
                    .border(2.dp, if (hex == color) cs.onSurface else Color.Transparent, CircleShape).clickable { color = if (color == hex) "" else hex }
                    .semantics { contentDescription = "colour $hex" })
            }
        }
    }
    GroupPicker(group, Departments.groupNames(vm.crew.bots)) { group = it }
    OutlinedTextField(soul, { if (it.length <= 2000) soul = it }, Modifier.fillMaxWidth().height(120.dp), label = { Text("Soul — personality, in your words (optional)") })
    Text("It starts chat-only on the chief's default brain. Its tools (Access) and brain (Model) are in its panel once it exists.",
        color = cs.onSurfaceVariant, style = MaterialTheme.typography.bodySmall)
    Button({
        vm.createBot(BotFields(name = name.trim(), role = role.trim().ifEmpty { null }, avatarGlyph = glyph.trim().ifEmpty { null },
            avatarColor = color.ifEmpty { null }, group = group.trim().ifEmpty { null }, personality = soul.trim().ifEmpty { null }))
    }, Modifier.fillMaxWidth().height(50.dp), enabled = name.isNotBlank() && !vm.working) { Text(if (vm.working) "Creating…" else "Create bot") }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun NewTaskForm(vm: AppViewModel, startBot: String?) {
    val cs = MaterialTheme.colorScheme
    var botId by rememberSaveable { mutableStateOf(startBot) }
    var text by rememberSaveable { mutableStateOf("") }
    val bots = vm.crew.bots
    Text("New task", style = MaterialTheme.typography.headlineMedium)
    Text("Who should do it?", color = cs.onSurfaceVariant, style = MaterialTheme.typography.labelMedium)
    FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        FilterChip(selected = botId == null, onClick = { botId = null }, label = { Text("Let the chief pick") })
        bots.forEach { b -> FilterChip(selected = botId == b.id, onClick = { botId = b.id }, label = { Text(b.name) }) }
    }
    Text(when (val picked = bots.firstOrNull { it.id == botId }) {
        null -> "The chief matches the task's words against each bot's role and says which one it picked. If none fits, it keeps the task."
        else -> if (picked.isChief) "The chief does this one itself." else "${picked.name} · ${picked.role.ifBlank { "no role yet" }} · works one task at a time."
    }, color = cs.onSurfaceVariant, style = MaterialTheme.typography.bodySmall)
    OutlinedTextField(text, { text = it }, Modifier.fillMaxWidth().height(140.dp), label = { Text("The task") },
        placeholder = { Text("What should be done?") })
    Button({ vm.newTask(botId, text.trim()) }, Modifier.fillMaxWidth().height(50.dp), enabled = text.isNotBlank() && !vm.working) {
        Text(if (vm.working) "Assigning…" else "Assign task")
    }
}
