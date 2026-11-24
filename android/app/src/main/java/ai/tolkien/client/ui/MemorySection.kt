package ai.tolkien.client.ui

import ai.tolkien.client.AppViewModel
import ai.tolkien.client.api.MemoryChange
import ai.tolkien.client.api.MemoryFile
import ai.tolkien.client.settings.Load
import ai.tolkien.client.settings.Topics
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.material3.Button
import androidx.compose.material3.Checkbox
import androidx.compose.material3.HorizontalDivider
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
import androidx.compose.ui.draw.clip
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp

/**
 * Memory: MEMORY.md (what the bot always remembers), topic files (longer notes it opens when needed),
 * daily logs (what it did each day, kept out of conversations), and every change, with Undo.
 */
@Composable
fun MemorySection(vm: AppViewModel) {
    val st = vm.settings
    val topic = st.topic
    if (topic !is Load.Idle) return TopicEditor(vm, topic)
    var deleting by remember { mutableStateOf<String?>(null) }
    var undoing by remember { mutableStateOf<MemoryChange?>(null) }
    deleting?.let { n ->
        var neverRelearn by remember(n) { mutableStateOf(false) }
        ConfirmDialog("Delete $n?", "The bot will no longer find these notes. The deletion shows under Changes, where Undo brings the file back.",
            "Delete", onYes = { vm.deleteTopic(n, neverRelearn) }, onNo = { deleting = null },
            extra = { NeverRelearnCheck(neverRelearn) { neverRelearn = it } })
    }
    vm.undoConflict?.let { (id, said) ->
        ConfirmDialog("Undo anyway?", "${said.substringBefore(" Undo the later").trim()}\n\nUndoing it now also loses the changes made to that file after it. They stay listed under Changes, " +
            "so they can be put back by undoing this undo.", "Undo anyway", onYes = { vm.undoChange(id, force = true) }, onNo = { vm.clearUndoConflict() })
    }
    undoing?.let { c -> ConfirmDialog("Undo this change?", "${c.file.ifBlank { "The file" }} goes back exactly as it was before: ${c.summary.ifBlank { "this change" }}. The undo is itself a change, so it can be undone too.",
        "Undo", onYes = { vm.undoChange(c.id) }, onNo = { undoing = null }) }

    SectionPage {
        Loaded(st.memory, "Memory", { vm.reloadSection() }) { mem ->
            MemoryEditor(vm, mem)
            SettingCard("Topic files", subtitle = "Longer notes the bot opens when a conversation needs them. Tap one to edit it.") {
                Loaded(st.topics, "Topic files", { vm.reloadSection() }) { topics ->
                    if (topics.isEmpty()) Faint("No topic files yet.")
                    topics.forEach { t ->
                        FileRow(t, onOpen = { vm.openTopic(t.name) }, onDelete = { deleting = t.name })
                    }
                    NewTopic(vm, topics)
                }
            }
            NeverRelearnList(vm)
            SettingCard("Daily logs", subtitle = "What the bot did each day, one line a turn. Never loaded into a conversation.") {
                Loaded(st.logs, "Daily logs", { vm.reloadSection() }) { logs ->
                    if (logs.how.isNotBlank()) Faint(logs.how)
                    if (logs.logs.isEmpty()) Faint("No daily logs yet. The service starts one the first day the bot answers.")
                    logs.logs.sortedByDescending { it.name }.forEach { l -> FileRow(l, onOpen = { vm.viewLog(l) }) }
                }
            }
            SettingCard("Changes", subtitle = "Every change to these files, whoever made it. Undo puts a file back as it was before that change.") {
                Loaded(st.changes, "The change history", { vm.reloadSection() }) { changes ->
                    if (changes.isEmpty()) Faint("No changes yet.")
                    changes.take(50).forEach { c -> ChangeRow(c, vm.working) { undoing = c } }
                    if (changes.size > 50) Faint("Showing the latest 50 of ${changes.size}.")
                }
            }
        }
    }
}

/** Topics marked "don't relearn" on this device, with a way to undo the mark. */
@Composable
private fun NeverRelearnList(vm: AppViewModel) {
    var version by remember { mutableStateOf(0) }
    val marked = remember(vm.settings.botId, version) { vm.prefs.neverRelearnTopics(vm.settings.botId) }
    if (marked.isEmpty()) return
    SettingCard("Won't relearn (this device)", subtitle = "Marked at delete time, as a reminder for you — the service doesn't block relearning yet.") {
        marked.sorted().forEach { name ->
            Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                Text(name, fontFamily = Mono, style = MaterialTheme.typography.bodyMedium, modifier = Modifier.weight(1f))
                TextButton({ vm.prefs.setNeverRelearn(vm.settings.botId, name, false); version++ }) { Text("Allow relearning") }
            }
        }
    }
}

/** The delete dialog's opt-in: device-only, since the service has no relearn-prevention flag yet. */
@Composable
private fun NeverRelearnCheck(checked: Boolean, onChange: (Boolean) -> Unit) {
    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(4.dp),
        modifier = Modifier.clickable { onChange(!checked) }) {
        Checkbox(checked, onChange)
        Column {
            Text("Also don't relearn this topic", style = MaterialTheme.typography.bodySmall)
            Faint("Device-only reminder — the service doesn't block relearning yet.")
        }
    }
}

@Composable
private fun MemoryEditor(vm: AppViewModel, mem: MemoryFile) {
    val saved = mem.text ?: ""
    var text by rememberSaveable(vm.settings.botId, saved) { mutableStateOf(saved) }
    val max = mem.maxChars.takeIf { it > 0 } ?: Int.MAX_VALUE
    SettingCard(mem.name.ifBlank { "MEMORY.md" }, subtitle = mem.where.ifBlank { "Added to every conversation this bot has." } + " Short, true, current.") {
        OutlinedTextField(text, { text = it }, Modifier.fillMaxWidth().heightIn(min = 200.dp), textStyle = MaterialTheme.typography.bodySmall.copy(fontFamily = Mono),
            placeholder = { Text("Empty. Facts the bot should always have in mind go here.") })
        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
            Button({ vm.saveMemory(text) }, enabled = text != saved && text.length <= max && !vm.working) { Text(if (vm.working) "Saving…" else "Save") }
            if (text != saved) TextButton({ text = saved }) { Text("Discard") }
            Faint(if (max == Int.MAX_VALUE) "%,d characters".format(text.length) else "%,d of %,d characters".format(text.length, max))
        }
    }
}

@Composable
private fun FileRow(f: MemoryFile, onOpen: () -> Unit, onDelete: (() -> Unit)? = null) {
    val cs = MaterialTheme.colorScheme
    Row(Modifier.fillMaxWidth().clip(MaterialTheme.shapes.medium).clickable(onClick = onOpen).padding(start = 4.dp, top = 4.dp, bottom = 4.dp)
        .semantics { contentDescription = "open ${f.name}" }, verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
        Icon(Ico.Doc, null, tint = cs.onSurfaceVariant, modifier = Modifier.size(20.dp))
        Column(Modifier.weight(1f)) {
            Text(f.name, fontFamily = Mono, style = MaterialTheme.typography.bodyMedium, maxLines = 1, overflow = TextOverflow.Ellipsis)
            val meta = sizeAge(f.size, f.modifiedAt)
            if (meta.isNotBlank()) Faint(meta)
        }
        if (onDelete != null) IconButton(onDelete, Modifier.semantics { contentDescription = "Delete ${f.name}" }) {
            Icon(Ico.Trash, null, tint = cs.onSurfaceVariant)
        }
    }
}

@Composable
private fun NewTopic(vm: AppViewModel, existing: List<MemoryFile>) {
    var name by rememberSaveable { mutableStateOf("") }
    val normal = Topics.slug(name)
    val problem = if (name.isBlank()) null else Topics.problem(name, existing)
    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        OutlinedTextField(name, { if (it.length <= 60) name = it }, Modifier.weight(1f), singleLine = true,
            placeholder = { Text("New topic, e.g. clients") })
        OutlinedButton({ vm.createTopic(name); name = "" }, enabled = name.isNotBlank() && problem == null && !vm.working) { Text("Add") }
    }
    if (problem != null) Faint(problem) else if (name.isNotBlank()) Faint("Saved as $normal")
}

@Composable
private fun ChangeRow(c: MemoryChange, busy: Boolean, onUndo: () -> Unit) {
    val cs = MaterialTheme.colorScheme
    var open by remember { mutableStateOf(false) }
    Surface(color = cs.surfaceContainerLow, shape = MaterialTheme.shapes.medium, border = BorderStroke(1.dp, cs.outlineVariant), modifier = Modifier.fillMaxWidth()) {
        Column(Modifier.padding(12.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
            Row(verticalAlignment = Alignment.Top) {
                Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(2.dp)) {
                    Text(c.summary.ifBlank { "${c.action.ifBlank { "changed" }.replaceFirstChar { it.uppercase() }} ${c.file}" }, style = MaterialTheme.typography.bodyMedium)
                    Faint(listOfNotNull(c.by.takeIf { it.isNotBlank() }, c.file.takeIf { it.isNotBlank() }, ago(c.at).takeIf { it.isNotBlank() })
                        .joinToString(" · "))
                }
                if (c.undone) Pill("undone", Tone.Neutral)
                else TextButton(onUndo, enabled = !busy) { Icon(Ico.Undo, null, modifier = Modifier.size(16.dp)); Text(" Undo") }
            }
            if (c.added > 0 || c.removed > 0 || c.diff.isNotBlank()) {
                Text("+${c.added} −${c.removed}" + if (c.diff.isNotBlank()) (if (open) " · hide the change" else " · show the change") else "",
                    color = cs.primary, style = MaterialTheme.typography.labelMedium,
                    modifier = Modifier.clip(MaterialTheme.shapes.small).clickable(enabled = c.diff.isNotBlank()) { open = !open }.padding(vertical = 4.dp))
            }
            if (open) {
                HorizontalDivider(color = cs.outlineVariant)
                SelectionContainer { Text(c.diff, fontFamily = Mono, style = MaterialTheme.typography.bodySmall) }
            }
        }
    }
}

/** One topic file, open for editing. Back (or the arrow) returns to the memory page. */
@Composable
private fun TopicEditor(vm: AppViewModel, load: Load<MemoryFile>) {
    val cs = MaterialTheme.colorScheme
    var deleting by remember { mutableStateOf(false) }
    var neverRelearn by remember { mutableStateOf(false) }
    val file = load.valueOrNull
    if (file == null) return SectionPage { Loaded(load, "This topic file", { vm.closeTopic() }) {} }
    val saved = file.text ?: ""
    val max = file.maxChars.takeIf { it > 0 } ?: Int.MAX_VALUE
    var text by rememberSaveable(file.name, saved) { mutableStateOf(saved) }
    if (deleting) ConfirmDialog("Delete ${file.name}?", "The bot will no longer find these notes.", "Delete",
        onYes = { vm.deleteTopic(file.name, neverRelearn) }, onNo = { deleting = false },
        extra = { NeverRelearnCheck(neverRelearn) { neverRelearn = it } })
    SectionPage(action = {
        Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
            OutlinedButton({ deleting = true }, enabled = !vm.working) { Icon(Ico.Trash, null, tint = cs.error, modifier = Modifier.size(18.dp)) }
            Button({ vm.saveTopic(file.name, text) }, Modifier.weight(1f), enabled = text != saved && text.length <= max && !vm.working) {
                Text(when { vm.working -> "Saving…"; text != saved -> "Save ${file.name}"; else -> "Nothing to save" })
            }
        }
    }) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            IconButton({ vm.closeTopic() }, Modifier.semantics { contentDescription = "Back to memory" }) { Icon(Ico.Back, null) }
            Column {
                Text(file.name, fontFamily = Mono, style = MaterialTheme.typography.titleMedium)
                Faint("A topic file · " + if (max == Int.MAX_VALUE) "%,d characters".format(text.length) else "%,d of %,d characters".format(text.length, max))
            }
        }
        OutlinedTextField(text, { text = it }, Modifier.fillMaxWidth().heightIn(min = 360.dp),
            textStyle = MaterialTheme.typography.bodySmall.copy(fontFamily = Mono))
    }
}
