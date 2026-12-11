package ai.tolkien.client.ui

import ai.tolkien.client.AppViewModel
import ai.tolkien.client.api.Room
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.FilterChip
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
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

/** Rooms: a named group chat the chief always leads. List, create, open one to edit, delete, or send it a message. */
@Composable
fun RoomsScreen(vm: AppViewModel) {
    val selected = vm.rooms.selected
    if (selected == null) RoomsList(vm) else RoomDetail(vm, selected)
}

@Composable
private fun RoomsList(vm: AppViewModel) {
    var creating by rememberSaveable { mutableStateOf(false) }
    SectionPage(action = {
        Button({ creating = true }, Modifier.fillMaxWidth()) { Text("New room") }
    }) {
        Faint("A room is a named group chat with members you pick. Mention one by name, say /task to hand off work, or leave it on auto and the chief picks who answers.")
        Loaded(vm.rooms.list, "Rooms", vm::reloadRooms) { all ->
            if (all.isEmpty()) Faint("No rooms yet. Make one and add bots to it.")
            all.forEach { room -> RoomRow(room) { vm.selectRoom(room) } }
        }
    }
    if (creating) CreateRoomDialog(vm) { creating = false }
}

@Composable
private fun RoomRow(room: Room, onTap: () -> Unit) {
    val cs = MaterialTheme.colorScheme
    Surface(color = cs.surfaceContainer, shape = MaterialTheme.shapes.large, border = BorderStroke(1.dp, cs.outlineVariant),
        modifier = Modifier.fillMaxWidth()
            .clickable { onTap() }
            .semantics { contentDescription = "Open room ${room.name}" }) {
        Row(Modifier.padding(14.dp).fillMaxWidth(), verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(12.dp)) {
            Icon(Ico.Chat, null, tint = cs.primary, modifier = Modifier.size(28.dp))
            Column(Modifier.weight(1f)) {
                Text(room.name, style = MaterialTheme.typography.titleMedium, maxLines = 1, overflow = TextOverflow.Ellipsis)
                Faint("${room.members.size} member${if (room.members.size == 1) "" else "s"} · ${if (room.isAuto) "auto pick" else "manual"}")
            }
            Icon(Ico.Back, null, modifier = Modifier.size(16.dp))
        }
    }
}

/** The member picker shared by create and edit: every bot but the chief, who is always the lead. */
@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun MemberPicker(vm: AppViewModel, picked: Set<String>, onToggle: (String) -> Unit) {
    val bots = vm.crew.bots.filter { !it.isChief }
    if (bots.isEmpty()) { Faint("You have no bots yet besides the chief."); return }
    FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        bots.forEach { b -> FilterChip(b.id in picked, { onToggle(b.id) }, label = { Text(b.name) }) }
    }
}

@Composable
private fun CreateRoomDialog(vm: AppViewModel, onDone: () -> Unit) {
    var name by rememberSaveable { mutableStateOf("") }
    var members by remember { mutableStateOf(setOf<String>()) }
    var auto by rememberSaveable { mutableStateOf(false) }
    AlertDialog(
        onDismissRequest = onDone,
        title = { Text("New room") },
        text = {
            Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
                OutlinedTextField(name, { name = it }, Modifier.fillMaxWidth(), singleLine = true, label = { Text("Name") })
                Caps("Members")
                MemberPicker(vm, members) { id -> members = if (id in members) members - id else members + id }
                Caps("Who answers")
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    FilterChip(!auto, { auto = false }, label = { Text("Manual — @mention or /task") })
                    FilterChip(auto, { auto = true }, label = { Text("Auto pick") })
                }
            }
        },
        confirmButton = {
            TextButton({ vm.createRoom(name.trim(), members.toList(), if (auto) "auto" else "manual"); onDone() },
                enabled = name.isNotBlank() && !vm.working) { Text(if (vm.working) "Creating…" else "Create") }
        },
        dismissButton = { TextButton(onDone) { Text("Cancel") } },
    )
}

@Composable
private fun RoomDetail(vm: AppViewModel, room: Room) {
    var editing by rememberSaveable { mutableStateOf(false) }
    var deleting by rememberSaveable { mutableStateOf(false) }
    var draft by rememberSaveable { mutableStateOf("") }
    SectionPage(action = {
        Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth()) {
            OutlinedTextField(draft, { draft = it }, Modifier.weight(1f), singleLine = true,
                placeholder = { Text("@name, /task, or just ask") }, enabled = !vm.rooms.sending)
            Button({ vm.sendRoomMessage(room.id, draft.trim()); draft = "" },
                enabled = draft.isNotBlank() && !vm.rooms.sending) { Text(if (vm.rooms.sending) "…" else "Send") }
        }
    }) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            IconButton({ vm.selectRoom(null) }, Modifier.semantics { contentDescription = "Back to rooms" }) { Icon(Ico.Back, null) }
            Column(Modifier.weight(1f)) {
                Text(room.name, style = MaterialTheme.typography.titleLarge)
                Faint("Led by the chief · ${if (room.isAuto) "auto pick" else "manual"}")
            }
            TextButton({ editing = true }) { Text("Edit") }
        }
        Caps("Members")
        if (room.members.isEmpty()) Faint("No members yet — edit the room to add some.")
        FlowRowMembers(vm, room.members)
        vm.rooms.lastResult?.let { ResultCard(it, vm.rooms.lastSentText ?: "") }
        RoomHistoryList(vm.rooms.history)
        OutlinedButton({ deleting = true }, Modifier.fillMaxWidth()) { Text("Delete room") }
    }
    if (editing) EditRoomDialog(vm, room) { editing = false }
    if (deleting) ConfirmDialog(
        title = "Delete ${room.name}?", body = "This only deletes the room. The bots in it are not changed.",
        yes = "Delete", onYes = { vm.deleteRoom(room.id) }, onNo = { deleting = false },
    )
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun FlowRowMembers(vm: AppViewModel, memberIds: List<String>) {
    FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        memberIds.forEach { id -> Pill(vm.crew.bots.firstOrNull { it.id == id }?.name ?: id) }
    }
}

@Composable
private fun EditRoomDialog(vm: AppViewModel, room: Room, onDone: () -> Unit) {
    var name by rememberSaveable { mutableStateOf(room.name) }
    var members by remember { mutableStateOf(room.members.toSet()) }
    var auto by rememberSaveable { mutableStateOf(room.isAuto) }
    AlertDialog(
        onDismissRequest = onDone,
        title = { Text("Edit ${room.name}") },
        text = {
            Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
                OutlinedTextField(name, { name = it }, Modifier.fillMaxWidth(), singleLine = true, label = { Text("Name") })
                Caps("Members")
                MemberPicker(vm, members) { id -> members = if (id in members) members - id else members + id }
                Caps("Who answers")
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    FilterChip(!auto, { auto = false }, label = { Text("Manual — @mention or /task") })
                    FilterChip(auto, { auto = true }, label = { Text("Auto pick") })
                }
            }
        },
        confirmButton = {
            TextButton({
                vm.editRoom(room.id, name.trim().takeIf { it != room.name },
                    members.toList().takeIf { it.toSet() != room.members.toSet() }, (if (auto) "auto" else "manual").takeIf { it != room.mode })
                onDone()
            }, enabled = name.isNotBlank() && !vm.working) { Text(if (vm.working) "Saving…" else "Save") }
        },
        dismissButton = { TextButton(onDone) { Text("Cancel") } },
    )
}

/**
 * Who answered, and why: a named bot, /task routing, an auto pick, or the lead as a fallback. The
 * server never echoes the message, so [sentText] (what the owner actually typed) is shown instead.
 */
@Composable
private fun ResultCard(r: ai.tolkien.client.api.RoomMessageResult, sentText: String) {
    val cs = MaterialTheme.colorScheme
    Surface(color = cs.surfaceContainerLow, shape = MaterialTheme.shapes.medium, border = BorderStroke(1.dp, cs.outlineVariant),
        modifier = Modifier.fillMaxWidth()) {
        Column(Modifier.padding(14.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                Text(r.name, style = MaterialTheme.typography.titleSmall)
                Pill(when (r.how) {
                    "mention" -> "named"
                    "task" -> "/task"
                    "auto" -> "auto pick"
                    else -> "lead"
                }, if (r.how == "auto") Tone.Accent else Tone.Neutral)
            }
            if (sentText.isNotBlank()) Text(sentText, style = MaterialTheme.typography.bodyMedium)
            if (r.why.isNotBlank()) Faint(r.why)
            r.said?.let { Faint(it) }
            r.task?.let { Faint("Handed off as a task: ${it.title.ifBlank { it.id }}") }
        }
    }
}

/**
 * The service's room store only keeps metadata, not the messages sent through a room, so a
 * force-stop/relaunch would otherwise lose them. This phone keeps its own copy — shown here so
 * the gap is visible rather than silent.
 */
@Composable
private fun RoomHistoryList(history: List<ai.tolkien.client.rooms.RoomHistoryEntry>) {
    if (history.isEmpty()) return
    Caps("Recent messages kept on this phone")
    Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
        history.asReversed().forEach { entry -> RoomHistoryRow(entry) }
    }
}

@Composable
private fun RoomHistoryRow(entry: ai.tolkien.client.rooms.RoomHistoryEntry) {
    val cs = MaterialTheme.colorScheme
    Surface(color = cs.surfaceContainerLow, shape = MaterialTheme.shapes.medium, border = BorderStroke(1.dp, cs.outlineVariant),
        modifier = Modifier.fillMaxWidth()) {
        Column(Modifier.padding(14.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
            Text(entry.who, style = MaterialTheme.typography.titleSmall)
            if (entry.sentText.isNotBlank()) Text(entry.sentText, style = MaterialTheme.typography.bodyMedium)
            if (entry.why.isNotBlank()) Faint(entry.why)
            entry.said?.let { Faint(it) }
            entry.taskNote?.let { Faint(it) }
        }
    }
}
