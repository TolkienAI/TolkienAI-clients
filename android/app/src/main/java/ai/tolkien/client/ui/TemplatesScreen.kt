package ai.tolkien.client.ui

import ai.tolkien.client.AppViewModel
import ai.tolkien.client.api.TemplateCard
import ai.tolkien.client.api.TemplateFile
import ai.tolkien.client.templates.Templates
import android.content.ContentResolver
import android.net.Uri
import android.provider.DocumentsContract
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.FilterChip
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.PrimaryTabRow
import androidx.compose.material3.Surface
import androidx.compose.material3.Tab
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
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp

private enum class TemplateTab(val title: String) { Explore("Explore"), Import("Import"), Share("Share") }

/** Templates: ready-made bots and team templates. Explore, Import (a folder or GitHub), Share. */
@OptIn(androidx.compose.material3.ExperimentalMaterial3Api::class)
@Composable
fun TemplatesScreen(vm: AppViewModel) {
    var tab by rememberSaveable { mutableStateOf(TemplateTab.Explore) }
    Column(Modifier.fillMaxWidth()) {
        PrimaryTabRow(tab.ordinal, containerColor = MaterialTheme.colorScheme.background) {
            TemplateTab.values().forEach { t -> Tab(tab == t, { tab = t }, text = { Text(t.title) }) }
        }
        when (tab) {
            TemplateTab.Explore -> ExploreTab(vm)
            TemplateTab.Import -> ImportTab(vm)
            TemplateTab.Share -> ShareTab(vm)
        }
    }
    vm.templates.confirming?.valueOrNull?.let { ConfirmTemplate(vm, it) }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun ExploreTab(vm: AppViewModel) {
    var query by rememberSaveable { mutableStateOf("") }
    var category by rememberSaveable { mutableStateOf(Templates.ALL) }
    SectionPage {
        Faint("Start with a ready-made bot or a whole team, or bring your own. You review what it makes before anything is created.")
        OutlinedTextField(query, { query = it }, Modifier.fillMaxWidth(), singleLine = true, placeholder = { Text("Search templates") },
            leadingIcon = { Icon(Ico.Search, null, modifier = Modifier.size(18.dp)) }, shape = MaterialTheme.shapes.medium)
        Loaded(vm.templates.list, "Templates", { vm.reloadTemplates() }) { all ->
            val cats = Templates.categories(all)
            if (category !in cats) category = Templates.ALL
            FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                cats.forEach { c -> FilterChip(category == c, { category = c }, label = { Text(c) }) }
            }
            val bots = Templates.filter(all, team = false, category = category, query = query)
            val teams = Templates.filter(all, team = true, category = category, query = query)
            Caps("Ready-made bots")
            Faint("Add one and start chatting.")
            if (bots.isEmpty()) Faint(if (all.none { it.isBot }) "No ready-made bots on the service yet." else "No bot matches.")
            bots.forEach { TemplateCardView(it, "Add") { vm.reviewTemplate(it) } }
            Caps("Team templates")
            Faint("Load a whole crew at once: bots and playbooks together.")
            if (teams.isEmpty()) Faint(if (all.none { it.isTeam }) "No team templates on the service yet." else "No team matches.")
            teams.forEach { TemplateCardView(it, "Load") { vm.reviewTemplate(it) } }
        }
    }
}

@Composable
private fun TemplateCardView(c: TemplateCard, action: String, onTap: () -> Unit) {
    val cs = MaterialTheme.colorScheme
    Surface(color = cs.surfaceContainer, shape = MaterialTheme.shapes.large, border = BorderStroke(1.dp, cs.outlineVariant),
        modifier = Modifier.fillMaxWidth()) {
        Column(Modifier.padding(14.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                if (c.isBot) BotAvatar(c.color.ifBlank { "#6fb39f" }, c.glyph.ifBlank { c.name.take(1) }, 40.dp)
                else Icon(Ico.Team, null, tint = cs.primary, modifier = Modifier.size(40.dp).padding(6.dp))
                Column(Modifier.weight(1f)) {
                    Text(c.name, style = MaterialTheme.typography.titleMedium, maxLines = 1, overflow = TextOverflow.Ellipsis)
                    Faint(listOf(c.blurb, c.category).filter { it.isNotBlank() }.joinToString(" · "))
                }
                Button(onTap, Modifier.semantics { contentDescription = "$action ${c.name}" }) { Text(action) }
            }
            if (c.description.isNotBlank()) Text(c.description, style = MaterialTheme.typography.bodyMedium)
            if (c.isBot && c.tryText.isNotBlank()) Text("Try: “${c.tryText}”", color = cs.onSurfaceVariant,
                style = MaterialTheme.typography.bodySmall, fontStyle = androidx.compose.ui.text.font.FontStyle.Italic)
            if (c.isTeam) Faint(Templates.teamLine(c))
            c.notes.forEach { Faint(it) }
            if (c.source == "imported") Pill("imported", Tone.Neutral)
        }
    }
}

/** The confirm step: what will be made, and only then the button that makes it. */
@Composable
private fun ConfirmTemplate(vm: AppViewModel, c: TemplateCard) {
    AlertDialog(
        onDismissRequest = { vm.cancelTemplate() },
        title = { Text(if (c.isTeam) "Load ${c.name}?" else "Add ${c.name}?") },
        text = {
            Column(Modifier.verticalScroll(rememberScrollState()), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                if (c.isTeam) {
                    Text("This adds ${if (c.bots == 1) "1 bot" else "${c.bots} bots"} and " +
                        "${if (c.playbooks == 1) "1 playbook" else "${c.playbooks} playbooks"} to your team. Nothing you already have is changed.")
                    c.members.forEach { Text("• ${it.name}" + if (it.blurb.isNotBlank()) " — ${it.blurb}" else "", style = MaterialTheme.typography.bodyMedium) }
                    c.playbookList.forEach { Text("Playbook: ${it.title}", style = MaterialTheme.typography.bodySmall) }
                } else {
                    Text("This adds one bot to your team: ${c.name}${if (c.blurb.isNotBlank()) ", ${c.blurb.replaceFirstChar { it.lowercase() }}" else ""}. " +
                        "Nothing you already have is changed.")
                }
                if (c.connectors.isNotEmpty()) Faint("Works with ${c.connectors.joinToString(", ")}.")
                c.notes.forEach { Faint(it) }
                Faint("Its tools still ask you first, exactly as for any bot.")
            }
        },
        confirmButton = { TextButton({ vm.confirmTemplate(c) }, enabled = !vm.working) { Text(if (vm.working) "Adding…" else if (c.isTeam) "Load team" else "Add bot") } },
        dismissButton = { TextButton({ vm.cancelTemplate() }) { Text("Cancel") } },
    )
}

@Composable
private fun ImportTab(vm: AppViewModel) {
    val ctx = LocalContext.current
    var repo by rememberSaveable { mutableStateOf("") }
    val pick = rememberLauncherForActivityResult(ActivityResultContracts.OpenDocumentTree()) { uri ->
        if (uri == null) return@rememberLauncherForActivityResult
        val files = try { readFolder(ctx.contentResolver, uri) } catch (e: Exception) { null }
        when {
            files == null -> vm.showMessage("Could not read that folder.")
            files.isEmpty() -> vm.showMessage("That folder has no .json or .yaml template files.")
            else -> vm.importTemplates(null, files)
        }
    }
    SectionPage {
        SettingCard("From GitHub", subtitle = "A public repository of template files") {
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) {
                OutlinedTextField(repo, { repo = it.trim() }, Modifier.weight(1f), singleLine = true, placeholder = { Text("owner/repo") },
                    leadingIcon = { Icon(Ico.GitHub, null, modifier = Modifier.size(18.dp)) },
                    keyboardOptions = KeyboardOptions(autoCorrectEnabled = false, keyboardType = KeyboardType.Uri))
                Button({ vm.importTemplates(repo, null); repo = "" }, enabled = Templates.repoProblem(repo) == null && !vm.working) {
                    Text(if (vm.working) "…" else "Import")
                }
            }
            Faint("The service reads the template files of that repository and nothing else — nothing in it is ever run.")
        }
        SettingCard("From a folder", subtitle = "Template files (.json, .yaml) on this phone") {
            OutlinedButton({ pick.launch(null) }, enabled = !vm.working) {
                Icon(Ico.Folder, null, modifier = Modifier.size(18.dp)); Text("  Choose a folder")
            }
            Faint("Up to ${Templates.MAX_FILES} files, ${Templates.MAX_FILE_BYTES / 1024} KB each. Imported templates show up under Explore, marked “imported”, and are only loaded when you choose.")
        }
    }
}

@Composable
private fun ShareTab(vm: AppViewModel) {
    val ctx = LocalContext.current
    var pending by remember { mutableStateOf<Pair<String, String>?>(null) }   // (id, from)
    val save = rememberLauncherForActivityResult(ActivityResultContracts.CreateDocument("application/json")) { uri ->
        val (id, from) = pending ?: return@rememberLauncherForActivityResult
        pending = null
        if (uri == null) return@rememberLauncherForActivityResult
        vm.exportTemplate(id, from) { bytes ->
            ctx.contentResolver.openOutputStream(uri, "wt")?.use { it.write(bytes) }
        }
    }
    val bots = vm.crew.bots.filter { !it.isChief }
    SectionPage {
        Faint("Share a bot or your whole team as a template file. Anyone can import it — it carries the bot's settings and soul, never your memory, files or keys.")
        SettingCard("Your whole team", subtitle = "${bots.size} bot${if (bots.size == 1) "" else "s"} + the chief's playbooks") {
            Button({ pending = "team" to "team"; save.launch(Templates.fileName("my-team")) }, enabled = bots.isNotEmpty()) { Text("Export team") }
        }
        Caps("One bot")
        if (bots.isEmpty()) Faint("You have no bots of your own yet. Add one from Explore.")
        bots.forEach { b ->
            Surface(color = MaterialTheme.colorScheme.surfaceContainer, shape = MaterialTheme.shapes.large,
                border = BorderStroke(1.dp, MaterialTheme.colorScheme.outlineVariant), modifier = Modifier.fillMaxWidth()) {
                Row(Modifier.padding(12.dp), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                    BotAvatar(b.avatar, 36.dp)
                    Column(Modifier.weight(1f)) {
                        Text(b.name, style = MaterialTheme.typography.titleSmall)
                        if (b.role.isNotBlank()) Faint(b.role)
                    }
                    OutlinedButton({ pending = b.id to "bot"; save.launch(Templates.fileName(b.name)) },
                        Modifier.semantics { contentDescription = "Export ${b.name}" }) { Text("Export") }
                }
            }
        }
    }
}

/** The template files in a folder the owner picked: top level and one level down. */
private fun readFolder(cr: ContentResolver, tree: Uri): List<TemplateFile> {
    val out = mutableListOf<TemplateFile>()
    fun walk(docId: String, prefix: String, depth: Int) {
        val kids = DocumentsContract.buildChildDocumentsUriUsingTree(tree, docId)
        cr.query(kids, arrayOf(DocumentsContract.Document.COLUMN_DOCUMENT_ID, DocumentsContract.Document.COLUMN_DISPLAY_NAME,
            DocumentsContract.Document.COLUMN_MIME_TYPE), null, null, null)?.use { c ->
            val entries = buildList { while (c.moveToNext()) add(Triple(c.getString(0), c.getString(1), c.getString(2))) }
            for ((id, name, mime) in entries) {
                if (mime == DocumentsContract.Document.MIME_TYPE_DIR) { if (depth < 1 && !name.startsWith(".")) walk(id, "$prefix$name/", depth + 1); continue }
                if (Templates.importable(listOf(name)).isEmpty() || out.size >= Templates.MAX_FILES) continue
                val uri = DocumentsContract.buildDocumentUriUsingTree(tree, id)
                val bytes = cr.openInputStream(uri)?.use { it.readNBytes(Templates.MAX_FILE_BYTES + 1) } ?: continue
                if (bytes.size > Templates.MAX_FILE_BYTES) continue
                out += TemplateFile(prefix + name, String(bytes, Charsets.UTF_8))
            }
        }
    }
    walk(DocumentsContract.getTreeDocumentId(tree), "", 0)
    return out
}
