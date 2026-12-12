package ai.tolkien.client.ui

import ai.tolkien.client.api.ReasoningLevels

import ai.tolkien.client.AppViewModel
import ai.tolkien.client.Screen
import ai.tolkien.client.Section
import ai.tolkien.client.api.Bot
import ai.tolkien.client.api.BotUpdate
import ai.tolkien.client.api.Bucket
import ai.tolkien.client.api.CustomCommand
import ai.tolkien.client.api.DeviceRule
import ai.tolkien.client.api.EngineLimits
import ai.tolkien.client.api.Routine
import ai.tolkien.client.api.Schedule
import ai.tolkien.client.crew.Times
import ai.tolkien.client.crew.Transcript
import ai.tolkien.client.settings.AlertKind
import ai.tolkien.client.settings.Brains
import ai.tolkien.client.settings.Load
import ai.tolkien.client.settings.Routines
import ai.tolkien.client.settings.SlashCommands
import ai.tolkien.client.settings.Source
import ai.tolkien.client.voice.AndroidVoiceSettingsHelper
import ai.tolkien.client.voice.VoiceEngineOption
import ai.tolkien.client.voice.VoiceOption
import android.Manifest
import android.os.Build
import androidx.compose.material3.Slider
import android.speech.tts.TextToSpeech
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.PaddingValues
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
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.Checkbox
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.AssistChip
import androidx.compose.material3.FilterChip
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.RadioButton
import androidx.compose.material3.Surface
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import java.util.Locale

fun sectionIcon(s: Section): ImageVector = when (s) {
    Section.Identity -> Ico.Person
    Section.Soul -> Ico.Spark
    Section.Skills -> Ico.Book
    Section.Memory -> Ico.Memory
    Section.Library -> Ico.Shelf
    Section.Routines -> Ico.Clock
    Section.Commands -> Ico.Slash
    Section.Access -> Ico.Doors
    Section.Model -> Ico.Chip
    Section.Permissions -> Ico.Shield
    Section.Voice -> Ico.Bell
    Section.History -> Ico.History
    Section.Usage -> Ico.Bars
}

/** The bot whose settings are open: the service's settings reply, else its card from the team list. */
internal fun shownBot(vm: AppViewModel): Bot? = vm.settings.settings.valueOrNull?.bot ?: vm.crew.bot(vm.settings.botId)

private fun plural(n: Int, one: String, many: String = one + "s") = "$n ${if (n == 1) one else many}"

/** Settings, routed: the list of sections, or one section's page. A read-only viewer may sit over either. */
@Composable
fun SettingsScreen(vm: AppViewModel) {
    val listState = androidx.compose.runtime.saveable.rememberSaveable(vm.settings.botId, saver = androidx.compose.foundation.lazy.LazyListState.Saver) {
        androidx.compose.foundation.lazy.LazyListState()
    }
    when (vm.section) {
        null -> SettingsHome(vm, listState)
        Section.Identity -> IdentitySection(vm)
        Section.Soul -> SoulSection(vm)
        Section.Skills -> SkillsSection(vm)
        Section.Memory -> MemorySection(vm)
        Section.Library -> SectionPage { LibraryBody(vm) }
        Section.Routines -> SectionPage { RoutinesBody(vm, vm.settings.botId) }
        Section.Commands -> SectionPage { CommandsBody(vm) }
        Section.Access -> AccessSection(vm)
        Section.Model -> ModelSection(vm)
        Section.Permissions -> PermissionsSection(vm)
        Section.Voice -> VoiceSection(vm)
        Section.History -> HistorySection(vm)
        Section.Usage -> UsageSection(vm)
    }
    ViewerSheet(vm)
}

/** The read-only text the owner opened (a skill, a log, a file, a past conversation). */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun ViewerSheet(vm: AppViewModel) {
    val v = vm.settings.viewer ?: return
    val cs = MaterialTheme.colorScheme
    ModalBottomSheet(onDismissRequest = vm::closeViewer, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true),
        containerColor = cs.surfaceContainerLow) {
        Column(Modifier.fillMaxWidth().navigationBarsPadding().padding(horizontal = 16.dp).padding(bottom = 16.dp),
            verticalArrangement = Arrangement.spacedBy(8.dp)) {
            Text(v.title, fontFamily = Mono, style = MaterialTheme.typography.titleMedium)
            if (v.meta.isNotBlank()) Faint(v.meta)
            HorizontalDivider(color = cs.outlineVariant)
            Column(Modifier.fillMaxWidth().heightIn(max = 540.dp).verticalScroll(rememberScrollState())) {
                Loaded(v.body, v.title, { vm.closeViewer() }) { text ->
                    if (text.isBlank()) Faint("Empty.")
                    else SelectionContainer { Text(text, fontFamily = Mono, style = MaterialTheme.typography.bodySmall) }
                }
            }
        }
    }
}

// ---------------------------------------------------------------- the list of sections

private val groups = listOf(
    "Who it is" to listOf(Section.Identity, Section.Soul),
    "What it knows" to listOf(Section.Skills, Section.Memory, Section.Library),
    "What it does" to listOf(Section.Routines, Section.Commands),
    "How it runs" to listOf(Section.Model, Section.Permissions, Section.Access, Section.Voice),
    "Its record" to listOf(Section.History, Section.Usage),
)

@Composable
private fun SettingsHome(vm: AppViewModel, listState: androidx.compose.foundation.lazy.LazyListState) {
    val cs = MaterialTheme.colorScheme
    val bot = shownBot(vm)
    val s = vm.settings.settings
    LazyColumn(Modifier.fillMaxSize(), state = listState, contentPadding = ScreenPadding, verticalArrangement = Arrangement.spacedBy(6.dp)) {
        item {
            Surface(color = cs.surfaceContainer, shape = RoundedCornerShape(24.dp), border = BorderStroke(1.dp, cs.outlineVariant),
                modifier = Modifier.fillMaxWidth()) {
                Row(Modifier.padding(16.dp), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(14.dp)) {
                    if (bot != null) BotAvatar(s.valueOrNull?.look ?: bot.avatar, 68.dp, status = bot.status, botId = bot.id, isChief = bot.isChief)
                    Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(3.dp)) {
                        Text(bot?.name ?: vm.settings.botId, style = MaterialTheme.typography.titleLarge, maxLines = 1, overflow = TextOverflow.Ellipsis)
                        val blurb = s.valueOrNull?.blurb ?: bot?.role ?: ""
                        Text(if (bot?.isChief == true) "the chief · talks with you, hands out the work" else blurb.ifBlank { "No blurb yet — add one under Identity." },
                            color = cs.onSurfaceVariant, style = MaterialTheme.typography.bodySmall, maxLines = 2, overflow = TextOverflow.Ellipsis)
                        if (bot != null) Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                            Pill(Transcript.statusWord(bot.status), if (bot.status == "waiting-review") Tone.Warn else Tone.Neutral)
                            Pill(bot.brainEffective.ifBlank { "default brain" }, Tone.Neutral)
                        }
                    }
                }
            }
        }
        val settings = s.valueOrNull
        if (s is Load.Failed) item { Honest("Settings", "The service did not send this bot's settings: ${s.message}", Ico.Close) }
        else if (settings != null && !settings.modern) item {
            Honest("Most settings", "Your TolkienAI service is older than this app: GET /api/v1/bots/${settings.bot.id} has no settings sections yet. " +
                "The name, blurb, letter, soul, brain and tools still work through the crew's own calls; the rest says what it needs on its page. " +
                "Restarting the service on the bot-settings version fills them in.", Ico.Lock)
        }
        groups.forEach { (title, sections) ->
            item(key = title) { SectionLabel(title, Modifier.padding(top = 10.dp)) }
            sections.forEach { sec -> item(key = sec.name) { SectionRow(sec, summary(vm, sec)) { vm.openSection(sec) } } }
        }
        item { Spacer(Modifier.height(12.dp)) }
    }
}

@Composable
private fun SectionRow(s: Section, summary: String, onClick: () -> Unit) {
    val cs = MaterialTheme.colorScheme
    Surface(color = cs.surfaceContainer, shape = MaterialTheme.shapes.large, border = BorderStroke(1.dp, cs.outlineVariant),
        modifier = Modifier.fillMaxWidth().clip(MaterialTheme.shapes.large).clickable(onClick = onClick)
            .semantics { contentDescription = "${s.title} settings" }) {
        Row(Modifier.padding(horizontal = 14.dp, vertical = 12.dp), verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(14.dp)) {
            Surface(color = cs.primaryContainer, shape = RoundedCornerShape(12.dp), modifier = Modifier.size(40.dp)) {
                Box(contentAlignment = Alignment.Center) { Icon(sectionIcon(s), null, tint = cs.primary, modifier = Modifier.size(22.dp)) }
            }
            Column(Modifier.weight(1f)) {
                Text(s.title, style = MaterialTheme.typography.titleMedium)
                if (summary.isNotBlank()) Text(summary, color = cs.onSurfaceVariant, style = MaterialTheme.typography.bodySmall,
                    maxLines = 1, overflow = TextOverflow.Ellipsis)
            }
            Icon(Ico.ChevronRight, null, tint = cs.onSurfaceVariant, modifier = Modifier.size(20.dp))
        }
    }
}

private fun <T> brief(load: Load<T>, ready: (T) -> String): String = when (load) {
    is Load.Ready -> ready(load.value)
    is Load.Missing -> "not on your service yet"
    is Load.Failed -> "could not read"
    else -> "…"
}

/** The one-line summary under each section on the list. Only real, read values. */
private fun summary(vm: AppViewModel, sec: Section): String {
    val st = vm.settings
    val s = st.settings.valueOrNull
    val bot = shownBot(vm) ?: return "…"
    return when (sec) {
        Section.Identity -> listOfNotNull(bot.name, bot.group.takeIf { it.isNotBlank() }?.let { "group $it" },
            (s?.look ?: bot.avatar).let { if (it.hasImage) "picture" else BuiltInAvatar.resolve(vm.avatarPicks[bot.id], bot.isChief).label }).joinToString(" · ")
        Section.Soul -> s?.let { x ->
            if (bot.isChief && x.soul == null) "set in the service" else {
                val words = x.soulText.trim().split(Regex("\\s+")).count { it.isNotBlank() }
                if (words == 0) "empty — standing instructions, in your words" else plural(words, "word")
            }
        } ?: "…"
        Section.Skills -> brief(st.skills) { l -> if (l.skills.isEmpty()) "none yet" else "${plural(l.skills.size, "skill")} · ${l.skills.count { it.enabled }} on" }
        Section.Memory -> brief(st.memory) { m ->
            listOfNotNull("MEMORY.md " + (if ((m.text ?: "").isBlank()) "empty" else "%,d chars".format(m.text!!.length)),
                st.topics.valueOrNull?.let { plural(it.size, "topic") }, st.logs.valueOrNull?.let { plural(it.logs.size, "daily log") }).joinToString(" · ")
        }
        Section.Library -> brief(st.library) { l -> if (l.files.isEmpty()) "the workspace is empty" else plural(l.files.size, "file") + if (l.truncated) "+" else "" }
        Section.Routines -> brief(st.routines) { r ->
            val mine = r.routines.filter { it.bot == st.botId }
            if (mine.isEmpty()) "none for this bot" else "${plural(mine.size, "routine")} · ${mine.count { it.enabled }} on"
        }
        Section.Commands -> brief(st.commands) { l -> if (l.isEmpty()) "none yet · they work in every chat" else l.joinToString(" ") { "/" + it.name } }
        Section.Model -> {
            val brainPart = (s?.model?.effective ?: bot.brainEffective).ifBlank { "—" } +
                if ((s?.brain ?: bot.brain) == null) " (the chief's default)" else ""
            val rInfo = ReasoningLevels.info(vm.botReasoningDefault(bot.id))
            val fast = if (vm.botFastModeDefault(bot.id)) " · Fast" else ""
            "$brainPart · Reasoning: ${rInfo.shortLabel}$fast"
        }
        Section.Permissions -> if (s == null) "…" else if (bot.isChief) "every tool" else if (s.tools.isEmpty()) "chat-only — no tools"
            else "${plural(s.tools.size, "tool")} on" + (s.permissions?.askFirst?.takeIf { it.isNotEmpty() }?.let { " · ${it.size} ask first" } ?: "")
        Section.Access -> when {
            s == null -> "…"
            s.access == null -> "not on your service yet"
            else -> s.access.let { a ->
                val doors = a.doors.filterValues { it }.keys
                (if (doors.isEmpty()) "no doors" else doors.joinToString(", ") { doorName(it) }) + " · " +
                    (a.devices?.let { plural(it.size, "device") } ?: "every paired device")
            }
        }
        Section.Voice -> {
            val v = s?.voice
            val alerts = AlertKind.entries.count { vm.alertOn(st.botId, it) }
            listOf(if (v?.readAloud ?: vm.prefs.readAloud(st.botId)) "read aloud on" else "read aloud off",
                if (alerts == 0) "alerts off" else plural(alerts, "alert") + " on").joinToString(" · ") + if (v == null) " · this phone" else ""
        }
        Section.History -> brief(st.history) { l -> if (l.isEmpty()) "nothing yet" else plural(l.size, "entry", "entries") }
        Section.Usage -> brief(st.usage) { u -> "${compact(u.sinceReset.totalTokens)} tokens since reset · ${compact(u.allTime.totalTokens)} all time" }
    }
}

// ---------------------------------------------------------------- Soul

@Composable
private fun SoulSection(vm: AppViewModel) {
    val load = vm.settings.settings
    val settings = load.valueOrNull ?: return SectionPage { Loaded(load, "Soul", { vm.reloadSection() }) {} }
    val bot = settings.bot
    if (bot.isChief && settings.soul == null) {
        SectionPage {
            Honest("The chief's soul", "Your service keeps the chief's character in its own config and does not offer it here yet " +
                "(GET /api/v1/bots/chief has no \"soul\"). It can be edited here once the service is on the bot-settings version.", Ico.Spark)
        }
        return
    }
    val max = settings.soul?.maxChars?.takeIf { it > 0 } ?: 2000
    var text by rememberSaveable(bot.id, settings.soulText) { mutableStateOf(settings.soulText) }
    val changed = text.trim() != settings.soulText.trim()
    SectionPage(action = { SaveBar(vm, changed && text.length <= max, "Save soul") { vm.saveBot(BotUpdate(soul = text.trim()), "Soul saved.") } }) {
        Faint("${bot.name}'s standing instructions: who it is, how it sounds, what it always or never does — " +
            "${settings.soul?.where?.ifBlank { null } ?: "added to its prompt on every task"}. Your own words, as long as you need.")
        OutlinedTextField(text, { text = it }, Modifier.fillMaxWidth().heightIn(min = 320.dp),
            placeholder = { Text(if (bot.isChief) "e.g. You are my private agent. Plain words, no flattery." else "e.g. You draft blog posts. Short sentences. Ask before inventing facts.") },
            textStyle = MaterialTheme.typography.bodyLarge, isError = text.length > max)
        val words = text.trim().split(Regex("\\s+")).count { it.isNotBlank() }
        Faint("%,d of %,d characters · %,d words".format(text.length, max, words) + if (text.length > max) " — too long to save" else "")
    }
}

// ---------------------------------------------------------------- Skills

@Composable
private fun SkillsSection(vm: AppViewModel) {
    val cs = MaterialTheme.colorScheme
    var repo by rememberSaveable { mutableStateOf("") }
    var deleting by remember { mutableStateOf<String?>(null) }
    deleting?.let { name ->
        ConfirmDialog("Delete $name?", "The skill is removed from this bot. Importing it again brings it back.", "Delete",
            onYes = { vm.deleteSkill(name) }, onNo = { deleting = null })
    }
    val load = vm.settings.skills
    SectionPage {
        Faint("Skills are know-how files (SKILL.md) a bot reads when a conversation needs them. Switch one off to keep it without using it.")
        if (load !is Load.Missing) SettingCard("Import from GitHub", subtitle = "owner/repo, owner/repo/path, or a github.com address") {
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                OutlinedTextField(repo, { repo = it.trim() }, Modifier.weight(1f), singleLine = true, placeholder = { Text("owner/repo") },
                    leadingIcon = { Icon(Ico.GitHub, null, modifier = Modifier.size(18.dp)) },
                    keyboardOptions = KeyboardOptions(autoCorrectEnabled = false, keyboardType = KeyboardType.Uri))
                Button({ vm.importSkills(repo); repo = "" }, enabled = repo.contains('/') && !vm.working) { Text(if (vm.working) "…" else "Import") }
            }
            Faint("The service reads the SKILL.md files of that public repository and nothing else — no script in it is ever run. Read a skill before you rely on it.")
        }
        Loaded(load, "Skills", { vm.reloadSection() }) { list ->
            if (list.how.isNotBlank()) Faint(list.how)
            if (list.skills.isEmpty()) Faint("This bot has no skills yet. Import one above.")
            list.skills.forEach { sk ->
                Surface(color = cs.surfaceContainer, shape = MaterialTheme.shapes.large, border = BorderStroke(1.dp, cs.outlineVariant),
                    modifier = Modifier.fillMaxWidth()) {
                    Row(Modifier.padding(start = 14.dp, top = 10.dp, bottom = 10.dp, end = 4.dp), verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                        Column(Modifier.weight(1f).clip(MaterialTheme.shapes.small).clickable { vm.viewSkill(sk.name) }
                            .semantics { contentDescription = "Read ${sk.name}" }, verticalArrangement = Arrangement.spacedBy(3.dp)) {
                            Text(sk.name, fontFamily = Mono, style = MaterialTheme.typography.titleSmall)
                            if (sk.description.isNotBlank()) Text(sk.description, style = MaterialTheme.typography.bodySmall, maxLines = 3, overflow = TextOverflow.Ellipsis)
                            if (sk.source.isNotBlank()) Faint("From: ${sk.source}", Modifier.padding(top = 2.dp))
                        }
                        Switch(sk.enabled, { on -> vm.setSkill(sk.name, on) }, enabled = !vm.working,
                            modifier = Modifier.semantics { contentDescription = "${sk.name} on or off" })
                        IconButton({ deleting = sk.name }, Modifier.semantics { contentDescription = "Delete ${sk.name}" }) {
                            Icon(Ico.Trash, null, tint = cs.onSurfaceVariant)
                        }
                    }
                }
            }
        }
    }
}

// ---------------------------------------------------------------- Library

/** The workspace files the bots can read. Tap one to read it. */
@Composable
fun LibraryBody(vm: AppViewModel) {
    val cs = MaterialTheme.colorScheme
    var query by rememberSaveable { mutableStateOf("") }
    Faint("The service's workspace folder: the files the chief and every bot with the file tools can open.")
    Loaded(vm.settings.library, "Library", { vm.reloadLibrary() }) { lib ->
        if (lib.how.isNotBlank()) Faint(lib.how)
        if (lib.files.isEmpty()) { Faint("The workspace is empty. Files a bot writes, or that you put in the workspace folder on your service host, show up here."); return@Loaded }
        OutlinedTextField(query, { query = it }, Modifier.fillMaxWidth(), singleLine = true, placeholder = { Text("Find a file") },
            leadingIcon = { Icon(Ico.Search, null, modifier = Modifier.size(18.dp)) })
        val shown = lib.files.filter { query.isBlank() || it.path.contains(query.trim(), ignoreCase = true) }
        Faint(plural(lib.files.size, "file") + (if (lib.truncated) " (the service lists at most 500)" else "") +
            if (shown.size != lib.files.size) " · ${shown.size} match" else "")
        shown.take(300).forEach { f ->
            Row(Modifier.fillMaxWidth().clip(MaterialTheme.shapes.medium).clickable { vm.viewFile(f.path) }.padding(vertical = 8.dp, horizontal = 4.dp)
                .semantics { contentDescription = "open ${f.path}" }, verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                Icon(Ico.Doc, null, tint = cs.onSurfaceVariant, modifier = Modifier.size(20.dp))
                Column(Modifier.weight(1f)) {
                    Text(f.path, fontFamily = Mono, style = MaterialTheme.typography.bodyMedium, maxLines = 2, overflow = TextOverflow.Ellipsis)
                    val meta = sizeAge(f.size, f.modifiedAt)
                    if (meta.isNotBlank()) Faint(meta)
                }
            }
        }
        if (shown.size > 300) Faint("Showing the first 300. Narrow it down with Find.")
    }
}

// ---------------------------------------------------------------- Routines

/** Routines: tasks the service hands a bot on a schedule. [botId] narrows the list to one bot ("" = all). */
@Composable
fun RoutinesBody(vm: AppViewModel, botId: String) {
    val cs = MaterialTheme.colorScheme
    var deleting by remember { mutableStateOf<Routine?>(null) }
    deleting?.let { r -> ConfirmDialog("Delete this routine?", "\"${r.title.ifBlank { r.text.take(60) }}\" will not run again.", "Delete",
        onYes = { vm.deleteRoutine(r) }, onNo = { deleting = null }) }
    val names = vm.crew.bots.associate { it.id to it.name }
    Faint("Tasks the service hands ${if (botId.isBlank()) "a bot" else names[botId] ?: "this bot"} on a schedule. Each runs as an ordinary task — the same approvals, the same token counter — and its report comes back to your chat with the chief.")
    Loaded(vm.settings.routines, "Routines", { vm.reloadSection() ?: vm.go(Screen.Routines) }) { list ->
        when (list.running) {
            false -> Honest("Running routines", list.how.ifBlank { "Your service keeps routines but its routine engine is not running, so none will run until it is." }, Ico.Clock)
            else -> if (list.how.isNotBlank()) Faint(list.how)
        }
        val shown = if (botId.isBlank()) list.routines else list.routines.filter { it.bot == botId }
        if (shown.isEmpty()) Faint(if (botId.isBlank()) "No routines yet." else "No routines for this bot yet.")
        shown.forEach { r ->
            Surface(color = cs.surfaceContainer, shape = MaterialTheme.shapes.large, border = BorderStroke(1.dp, cs.outlineVariant),
                modifier = Modifier.fillMaxWidth()) {
                Row(Modifier.padding(start = 14.dp, top = 10.dp, bottom = 10.dp, end = 4.dp), verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                    Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(3.dp)) {
                        Text(r.title.ifBlank { r.text.take(60) }, style = MaterialTheme.typography.titleSmall, maxLines = 1, overflow = TextOverflow.Ellipsis)
                        Text(r.whenText.ifBlank { Routines.describe(r.schedule) }, color = cs.primary, style = MaterialTheme.typography.labelMedium)
                        if (r.title.isNotBlank() && r.title.trim() != r.text.trim()) Text(r.text, style = MaterialTheme.typography.bodySmall, maxLines = 2, overflow = TextOverflow.Ellipsis)
                        val meta = listOfNotNull(if (botId.isBlank()) "for ${names[r.bot] ?: r.bot}" else null,
                            r.nextRunAt.takeIf { it.isNotBlank() && r.enabled }?.let { "next ${Times.short(it)}" },
                            Routines.disabledStatus(r),
                            r.lastRunAt.takeIf { it.isNotBlank() }?.let { "last ran ${Times.short(it)}" },
                            r.runs.takeIf { it > 0 }?.let { plural(it, "run") })
                        if (meta.isNotEmpty()) Faint(meta.joinToString(" · "))
                        if (r.lastError.isNotBlank()) Text("Last time: ${r.lastError}", color = cs.error, style = MaterialTheme.typography.bodySmall)
                    }
                    TextButton({ vm.runRoutineNow(r) }, enabled = !vm.working,
                        contentPadding = PaddingValues(horizontal = 8.dp, vertical = 2.dp),
                        modifier = Modifier.semantics { contentDescription = "Run routine ${r.title.ifBlank { r.id }} now" }) {
                        Text("Run now", maxLines = 1)
                    }
                    Switch(r.enabled, { on -> vm.setRoutine(r, on) }, enabled = !vm.working,
                        modifier = Modifier.semantics { contentDescription = "routine on or off" })
                    IconButton({ deleting = r }, Modifier.semantics { contentDescription = "Delete routine" }) { Icon(Ico.Trash, null, tint = cs.onSurfaceVariant) }
                }
            }
        }
        NewRoutine(vm, botId)
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun NewRoutine(vm: AppViewModel, fixedBot: String) {
    var title by rememberSaveable { mutableStateOf("") }
    var text by rememberSaveable { mutableStateOf("") }
    var kind by rememberSaveable { mutableStateOf("daily") }
    var at by rememberSaveable { mutableStateOf("08:30") }
    var days by rememberSaveable { mutableStateOf(listOf("mon")) }
    var hours by rememberSaveable { mutableStateOf("3") }
    var cron by rememberSaveable { mutableStateOf("0 9 * * 1-5") }
    var onceAt by rememberSaveable { mutableStateOf("") }
    var limitBrain by rememberSaveable { mutableStateOf("") }
    var condition by rememberSaveable { mutableStateOf("") }
    var minutes by rememberSaveable { mutableStateOf("30") }
    var bot by rememberSaveable { mutableStateOf(fixedBot) }
    val schedule = Schedule(
        kind,
        at = if (kind == "once") onceAt.trim() else at.trim(),
        days = if (kind == "weekly") days else emptyList(),
        hours = hours.toIntOrNull() ?: 0,
        cron = if (kind == "cron") cron.trim() else "",
        brain = if (kind == "limit_reset") limitBrain.trim().ifBlank { null } else null,
        condition = if (kind == "until") condition.trim() else "",
        minutes = if (kind == "until") (minutes.toIntOrNull() ?: 30) else 30,
    )
    val draft = Routine("", bot, title.trim(), text.trim(), schedule, "", true)
    val problem = Routines.problem(draft)
    SettingCard("New routine") {
        if (fixedBot.isBlank()) {
            Caps("Which bot")
            FlowRow(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                vm.crew.bots.forEach { b -> FilterChip(bot == b.id, { bot = b.id }, label = { Text(b.name) }) }
            }
        }
        OutlinedTextField(text, { text = it }, Modifier.fillMaxWidth().heightIn(min = 100.dp), label = { Text("What to do") },
            placeholder = { Text("e.g. Summarise what changed in the workspace today") })
        OutlinedTextField(title, { if (it.length <= 60) title = it }, Modifier.fillMaxWidth(), singleLine = true, label = { Text("Title (optional)") })
        Caps("When")
        FlowRow(horizontalArrangement = Arrangement.spacedBy(6.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
            listOf(
                "daily" to "Daily", "weekly" to "Weekly", "hourly" to "Hourly", "cron" to "Cron",
                "once" to "Once", "limit_reset" to "When limit resets", "until" to "Until",
            ).forEach { (id, label) ->
                FilterChip(kind == id, { kind = id }, label = { Text(label) },
                    modifier = Modifier.semantics { contentDescription = when (id) {
                        "once" -> "Once, at a fixed date and time"
                        "limit_reset" -> "Once, when a usage limit resets"
                        "until" -> "Checking repeatedly until a condition is true"
                        else -> label
                    } })
            }
        }
        when (kind) {
            "cron" -> {
                OutlinedTextField(
                    cron,
                    { cron = it.take(64) },
                    Modifier.fillMaxWidth(),
                    singleLine = true,
                    label = { Text("5-field cron (min hour day month weekday)") },
                    placeholder = { Text("0 9 * * 1-5") },
                )
                FlowRow(horizontalArrangement = Arrangement.spacedBy(6.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
                    ai.tolkien.client.settings.CronSchedule.PRESETS.forEach { preset ->
                        AssistChip(
                            onClick = { cron = preset.expression },
                            label = { Text(preset.label) },
                        )
                    }
                }
            }
            "hourly" -> OutlinedTextField(hours, { hours = it.filter(Char::isDigit).take(2) }, Modifier.width(160.dp), singleLine = true,
                label = { Text("Every … hours") }, keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Number))
            "once" -> OutlinedTextField(onceAt, { onceAt = it.take(16) }, Modifier.fillMaxWidth(), singleLine = true,
                label = { Text("Date and time (this device's local time)") }, placeholder = { Text("2026-01-01 08:00") })
            "limit_reset" -> OutlinedTextField(limitBrain, { limitBrain = it.take(40) }, Modifier.fillMaxWidth(), singleLine = true,
                label = { Text("Provider to wait on (optional)") }, placeholder = { Text("e.g. anthropic — leave blank for this engine's own limit") })
            "until" -> {
                OutlinedTextField(condition, { condition = it }, Modifier.fillMaxWidth().heightIn(min = 72.dp),
                    label = { Text("Condition to check for") }, placeholder = { Text("What should the bot check for?") })
                OutlinedTextField(minutes, { minutes = it.filter(Char::isDigit).take(4) }, Modifier.width(160.dp), singleLine = true,
                    label = { Text("Check every … minutes (5-1440)") }, keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Number))
            }
            else -> OutlinedTextField(at, { at = it.take(5) }, Modifier.width(160.dp), singleLine = true, label = { Text("At (24-hour)") },
                placeholder = { Text("08:30") }, keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Number))
        }
        if (kind == "weekly") FlowRow(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
            Schedule.DAYS.forEach { d ->
                FilterChip(d in days, { days = if (d in days) days - d else Schedule.DAYS.filter { it in days + d } },
                    label = { Text(d.replaceFirstChar { it.titlecase(Locale.ROOT) }) })
            }
        }
        Faint(problem ?: "Runs ${Routines.describe(schedule)} (service host clock) for ${vm.crew.bot(bot)?.name ?: bot}.")
        Button({ vm.createRoutine(draft) { title = ""; text = "" } }, Modifier.fillMaxWidth(), enabled = problem == null && !vm.working) { Text("Save routine") }
    }
}

// ---------------------------------------------------------------- Commands

/** Custom /commands: they work in every chat. Tap one to change it. */
@Composable
fun CommandsBody(vm: AppViewModel) {
    val cs = MaterialTheme.colorScheme
    var deleting by remember { mutableStateOf<String?>(null) }
    var editing by remember { mutableStateOf<CustomCommand?>(null) }
    deleting?.let { n -> ConfirmDialog("Delete /$n?", "Typing /$n will no longer do anything special.", "Delete",
        onYes = { vm.deleteCommand(n) }, onNo = { deleting = null }) }
    Faint("A short command for something you ask often. Type /name in any chat — with the chief or a bot — and anything after the name fills in {input}.")
    Loaded(vm.settings.commands, "Custom commands", { vm.reloadSection() ?: vm.go(Screen.Commands) }) { list ->
        if (list.isEmpty()) Faint("No commands yet. Write your first one below.")
        list.forEach { c ->
            Surface(color = cs.surfaceContainer, shape = MaterialTheme.shapes.large, border = BorderStroke(1.dp, cs.outlineVariant),
                modifier = Modifier.fillMaxWidth().clip(MaterialTheme.shapes.large).clickable { editing = c }) {
                Row(Modifier.padding(start = 14.dp, top = 10.dp, bottom = 10.dp, end = 4.dp), verticalAlignment = Alignment.CenterVertically) {
                    Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(3.dp)) {
                        Text("/" + c.name, fontFamily = Mono, color = cs.primary, style = MaterialTheme.typography.titleSmall)
                        if (c.description.isNotBlank()) Text(c.description, style = MaterialTheme.typography.bodySmall)
                        Faint(c.prompt.take(160) + if (c.prompt.length > 160) "…" else "")
                    }
                    IconButton({ deleting = c.name }, Modifier.semantics { contentDescription = "Delete /${c.name}" }) { Icon(Ico.Trash, null, tint = cs.onSurfaceVariant) }
                }
            }
        }
        androidx.compose.runtime.key(editing) { CommandForm(vm, list, editing) { editing = null } }
    }
}

@Composable
private fun CommandForm(vm: AppViewModel, existing: List<CustomCommand>, start: CustomCommand?, done: () -> Unit) {
    var name by rememberSaveable { mutableStateOf(start?.name ?: "") }
    var description by rememberSaveable { mutableStateOf(start?.description ?: "") }
    var prompt by rememberSaveable { mutableStateOf(start?.prompt ?: "") }
    val problem = SlashCommands.problem(name, description, prompt)
    val replaces = SlashCommands.replaces(name, existing)
    SettingCard(if (start != null) "Change /${start.name}" else "Write a command") {
        OutlinedTextField(name, { name = it.trim().removePrefix("/").lowercase(Locale.ROOT).take(32) }, Modifier.fillMaxWidth(), singleLine = true,
            label = { Text("Name") }, prefix = { Text("/") }, placeholder = { Text("tldr") },
            keyboardOptions = KeyboardOptions(autoCorrectEnabled = false))
        OutlinedTextField(description, { if (it.length <= 100) description = it.replace('\n', ' ') }, Modifier.fillMaxWidth(), singleLine = true,
            label = { Text("What it does, in one line") })
        OutlinedTextField(prompt, { prompt = it }, Modifier.fillMaxWidth().heightIn(min = 120.dp), label = { Text("What the bot should do") },
            placeholder = { Text("e.g. Sum this up in three short bullet points: {input}") })
        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            TextButton({ prompt += "{input}" }) { Text("Insert {input}") }
            Spacer(Modifier.weight(1f))
            if (start != null) TextButton(done) { Text("Cancel") }
            Button({ vm.saveCommand(name, description, prompt) { name = ""; description = ""; prompt = ""; done() } },
                enabled = problem == null && !vm.working) { Text(if (replaces) "Replace /$name" else "Save command") }
        }
        if (problem != null && (name.isNotEmpty() || description.isNotEmpty() || prompt.isNotEmpty())) Faint(problem)
        else if (replaces && start == null) Faint("/$name exists; saving replaces it.")
    }
}

// ---------------------------------------------------------------- Access

private fun doorName(door: String) = when (door) {
    "app" -> "the apps"
    "web" -> "the browser"
    "telegram" -> "Telegram"
    else -> door.replace('_', ' ')
}

@Composable
private fun AccessSection(vm: AppViewModel) {
    val cs = MaterialTheme.colorScheme
    val load = vm.settings.settings
    val settings = load.valueOrNull ?: return SectionPage { Loaded(load, "Access", { vm.reloadSection() }) {} }
    val bot = settings.bot
    val a = settings.access
    if (a == null) {
        SectionPage {
            Honest("Per-bot access", "Your service does not keep access settings for each bot yet: GET /api/v1/bots/${bot.id} has no \"access\". " +
                "Today ${bot.name} is reached only through the chief and the apps.", Ico.Doors)
            vm.status?.doors?.let { doors -> Faint("The service's doors: " + doors.entries.joinToString(", ") { "${doorName(it.key)} ${if (it.value) "on" else "off"}" } + ".") }
        }
        return
    }
    val editable = a.editable && !bot.isChief
    var doors by rememberSaveable(bot.id, a.doors.toString()) { mutableStateOf(a.doors.filterValues { it }.keys.toList()) }
    var only by rememberSaveable(bot.id, a.devices.toString()) { mutableStateOf(a.devices != null) }
    var picked by rememberSaveable(bot.id, a.devices.toString()) { mutableStateOf(a.devices ?: emptyList()) }
    val nextDoors = a.doors.keys.associateWith { it in doors }
    val nextDevices = if (only) picked else null
    val changed = nextDoors != a.doors || nextDevices?.toSet() != a.devices?.toSet()
    SectionPage(action = if (!editable) null else ({
        SaveBar(vm, changed && !(only && picked.isEmpty()), "Save access") {
            vm.saveBot(BotUpdate(doors = nextDoors.takeIf { it != a.doors }, devices = DeviceRule(nextDevices).takeIf { nextDevices?.toSet() != a.devices?.toSet() }), "Access saved.")
        }
    })) {
        if (bot.isChief) Faint("The chief is TolkienAI itself and answers on every door that is on in the service; this is read-only here.")
        SettingCard("Doors", subtitle = "Where ${bot.name} can be handed work. A door that is off in the service stays shut, whatever is set here.") {
            a.doors.keys.forEach { door ->
                val serviceOn = a.serviceDoors[door] ?: true
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Column(Modifier.weight(1f)) {
                        Text(doorName(door).replaceFirstChar { it.titlecase(Locale.ROOT) }, style = MaterialTheme.typography.bodyLarge)
                        Faint(when (door) { "app" -> "the phone and desktop apps"; "web" -> "the web face in a browser"; else -> door } +
                            if (!serviceOn) " · off in the service" else "")
                    }
                    Switch(door in doors, { on -> doors = if (on) doors + door else doors - door }, enabled = editable,
                        modifier = Modifier.semantics { contentDescription = "${doorName(door)} on or off" })
                }
            }
            Row(verticalAlignment = Alignment.CenterVertically) {
                Column(Modifier.weight(1f)) {
                    Text("Telegram", style = MaterialTheme.typography.bodyLarge, color = if (a.telegramAvailable) cs.onSurface else cs.onSurfaceVariant)
                    if (!a.telegramAvailable) Faint(a.telegramWhy.ifBlank { "Not offered for bots by the service." })
                }
                Switch(false, {}, enabled = false)
            }
        }
        SettingCard("Who may hand it work", subtitle = "Only your paired devices can talk to TolkienAI at all; this narrows it further. The terminal always can.") {
            listOf(false to "Every paired device", true to "Only the devices I pick").forEach { (value, label) ->
                Row(Modifier.fillMaxWidth().clip(RoundedCornerShape(10.dp)).clickable(enabled = editable) { only = value },
                    verticalAlignment = Alignment.CenterVertically) {
                    RadioButton(only == value, { only = value }, enabled = editable); Text(label, style = MaterialTheme.typography.bodyLarge)
                }
            }
            if (only) Loaded(vm.settings.devices, "The list of devices", { vm.loadDevices() }) { nodes ->
                if (nodes.isEmpty()) Faint("No paired devices are listed.")
                nodes.forEach { n ->
                    Row(Modifier.fillMaxWidth().clip(RoundedCornerShape(10.dp)).clickable(enabled = editable) { picked = if (n.id in picked) picked - n.id else picked + n.id },
                        verticalAlignment = Alignment.CenterVertically) {
                        Checkbox(n.id in picked, { c -> picked = if (c) picked + n.id else picked - n.id }, enabled = editable)
                        Column {
                            Text(n.name.ifBlank { n.id }, style = MaterialTheme.typography.bodyMedium)
                            Faint(listOf(n.platform, n.id, if (n.id == vm.nodeId) "this phone" else "").filter { it.isNotBlank() }.joinToString(" · "))
                        }
                    }
                }
                if (only && picked.isEmpty()) Faint("Pick at least one device, or choose every paired device.")
                if (only && vm.nodeId.isNotBlank() && vm.nodeId !in picked && editable) Text("This phone is not picked: after saving, it can no longer hand ${bot.name} work.",
                    color = cs.tertiary, style = MaterialTheme.typography.bodySmall)
            }
        }
    }
}

// ---------------------------------------------------------------- Model

@Composable
private fun ModelSection(vm: AppViewModel) {
    val cs = MaterialTheme.colorScheme
    val load = vm.settings.settings
    val settings = load.valueOrNull ?: return SectionPage { Loaded(load, "Model", { vm.reloadSection() }) {} }
    val bot = settings.bot
    val m = settings.model
    val status = vm.status
    val rows: List<Triple<String, String, String>> = m?.choices?.map { c ->
        Triple(c.name, c.label.ifBlank { c.name }, if (c.available) listOf(c.name, c.model, c.kind.takeIf { it != "standard" } ?: "").filter { it.isNotBlank() }.joinToString(" · ")
            else "unavailable — ${c.missing.ifBlank { c.state }}")
    } ?: Brains.options(status?.brains ?: emptyList()).map { o -> Triple(o.name, o.title, if (o.available) o.detail else "${o.detail} — unavailable: ${o.why}") }
    val available = m?.choices?.filter { it.available }?.map { it.name }?.toSet()
        ?: Brains.options(status?.brains ?: emptyList()).filter { it.available }.map { it.name }.toSet()
    val brainEditable = (m?.editable ?: true) && !bot.isChief
    val startBrain = settings.brain ?: ""
    val startReasoning = vm.botReasoningDefault(bot.id)
    val startFast = vm.botFastModeDefault(bot.id)
    var choice by rememberSaveable(bot.id, startBrain) { mutableStateOf(startBrain) }
    var reasoning by rememberSaveable(bot.id, startReasoning) { mutableStateOf(startReasoning) }
    var fastMode by rememberSaveable(bot.id, startFast) { mutableStateOf(startFast) }
    val brainChanged = brainEditable && choice != startBrain
    val reasoningChanged = reasoning != startReasoning
    val fastChanged = fastMode != startFast
    val anyChanged = brainChanged || reasoningChanged || fastChanged
    SectionPage(action = {
        SaveBar(vm, anyChanged, "Save model & reasoning") {
            vm.saveModelSettings(
                botId = bot.id,
                brain = if (brainChanged) choice else null,
                reasoningLevel = reasoning,
                fastMode = fastMode,
            )
        }
    }) {
        SettingCard("Brain", subtitle = if (bot.isChief)
            "The chief runs on the service's default brain${status?.defaultBrain?.takeIf { it.isNotBlank() }?.let { " — $it today" } ?: ""}. To use another brain for one chat, pick it from the chip above the chief's composer."
        else "Which brain ${bot.name}'s tasks run on. A brain that is not available cannot be picked; it says what is missing.") {
            if (!bot.isChief) BrainChoice("The chief's default" + (status?.defaultBrain?.takeIf { it.isNotBlank() }?.let { " ($it)" } ?: ""),
                "follows whatever the service's default brain is", choice == "", brainEditable) { choice = "" }
            rows.forEach { (name, title, detail) ->
                BrainChoice(title, detail, if (bot.isChief) name == (m?.effective ?: status?.defaultBrain) else choice == name, brainEditable && name in available) { choice = name }
            }
            if (rows.isEmpty()) Faint("The list of brains has not been read yet — open Status once, or wait a moment.")
            val absent = listOf("chatgpt" to "ChatGPT", "gemini" to "Gemini", "radium" to "Radium").filter { (n, _) -> rows.none { it.first == n } }
            if (m == null && rows.isNotEmpty() && absent.isNotEmpty()) Faint("Not set up on your service: ${absent.joinToString(", ") { it.second }} — " +
                "the service does not list ${if (absent.size == 1) "it" else "them"}, so ${if (absent.size == 1) "it" else "they"} cannot be picked. " +
                "A brain needs its entry in the service's config and its API key in your service vault.")
            m?.note?.takeIf { it.isNotBlank() }?.let { Faint(it) }
            val kind = m?.choices?.firstOrNull { it.name == choice }?.kind ?: status?.brains?.firstOrNull { it.name == choice }?.kind
            if (kind == "abliterated") Text("An abliterated brain: every task for ${bot.name} will show its warning and wait for you to confirm. Short jobs only.",
                color = cs.tertiary, style = MaterialTheme.typography.bodySmall)
        }

        SettingCard("Reasoning level", subtitle = "How deeply ${bot.name} thinks by default before answering. You can also override this for any single chat from the Reasoning chip above the composer.") {
            ReasoningLevels.all.forEach { lvl ->
                val selected = reasoning == lvl.id
                Surface(
                    color = if (selected) cs.primaryContainer.copy(alpha = 0.45f) else cs.surfaceContainerLow,
                    shape = RoundedCornerShape(12.dp),
                    border = BorderStroke(1.dp, if (selected) cs.primary else cs.outlineVariant),
                    modifier = Modifier.fillMaxWidth().clip(RoundedCornerShape(12.dp)).clickable { reasoning = lvl.id }
                        .semantics { contentDescription = "Reasoning level ${lvl.title}" },
                ) {
                    Row(Modifier.padding(horizontal = 10.dp, vertical = 8.dp), verticalAlignment = Alignment.Top) {
                        RadioButton(selected, { reasoning = lvl.id })
                        Column(Modifier.weight(1f).padding(top = 2.dp), verticalArrangement = Arrangement.spacedBy(2.dp)) {
                            Text(lvl.title, style = MaterialTheme.typography.titleSmall, color = cs.onSurface)
                            Text(lvl.whatItIs, style = MaterialTheme.typography.bodySmall, color = cs.onSurface)
                            Text("Use for: ${lvl.whenToUse}", style = MaterialTheme.typography.labelSmall, color = cs.primary)
                            Text("Avoid for: ${lvl.whenNotToUse}", style = MaterialTheme.typography.labelSmall, color = cs.onSurfaceVariant)
                        }
                    }
                }
            }
        }

        SettingCard(ReasoningLevels.FAST_MODE_TITLE, subtitle = ReasoningLevels.FAST_MODE_DESCRIPTION) {
            Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                Column(Modifier.weight(1f)) {
                    Text("Use Fast mode by default for ${bot.name}", style = MaterialTheme.typography.bodyLarge)
                    Faint(if (m?.fastModeSupported == false) "This model does not currently offer priority Fast mode; the toggle will apply when supported."
                        else "Separate from reasoning depth — you can pair Fast mode with any reasoning level.")
                }
                Switch(fastMode, { fastMode = it },
                    modifier = Modifier.semantics { contentDescription = "Fast mode default on or off" })
            }
        }
    }
}

@Composable
fun BrainChoice(title: String, detail: String, selected: Boolean, enabled: Boolean, onClick: () -> Unit) {
    val cs = MaterialTheme.colorScheme
    Row(Modifier.fillMaxWidth().clip(RoundedCornerShape(10.dp)).clickable(enabled = enabled, onClick = onClick).padding(vertical = 3.dp),
        verticalAlignment = Alignment.CenterVertically) {
        RadioButton(selected, onClick, enabled = enabled)
        Column(Modifier.weight(1f)) {
            Text(title, style = MaterialTheme.typography.bodyLarge, color = if (enabled || selected) cs.onSurface else cs.onSurfaceVariant)
            if (detail.isNotBlank()) Text(detail, color = if (detail.startsWith("unavailable") || detail.contains("— unavailable")) cs.tertiary else cs.onSurfaceVariant,
                style = MaterialTheme.typography.labelSmall)
        }
    }
}

// ---------------------------------------------------------------- Permissions

@Composable
private fun PermissionsSection(vm: AppViewModel) {
    val cs = MaterialTheme.colorScheme
    val load = vm.settings.settings
    val settings = load.valueOrNull ?: return SectionPage { Loaded(load, "Permissions", { vm.reloadSection() }) {} }
    val bot = settings.bot
    val p = settings.permissions
    // What can be switched on: the service's described list, else the plain names /api/status reports.
    val tools = p?.available?.map { it.name } ?: (vm.status?.tools ?: settings.tools)
    val info = p?.available?.associateBy { it.name } ?: emptyMap()
    val editable = (p?.editable ?: true) && !bot.isChief
    val canAsk = p != null
    var on by rememberSaveable(bot.id, settings.tools.toString()) { mutableStateOf(settings.tools) }
    var ask by rememberSaveable(bot.id, p?.askFirst.toString()) { mutableStateOf(p?.askFirst ?: emptyList()) }
    val nextTools = tools.filter { it in on }
    val nextAsk = ask.filter { it in nextTools }
    val toolsChanged = nextTools.toSet() != settings.tools.toSet()
    val askChanged = canAsk && nextAsk.toSet() != (p?.askFirst ?: emptyList()).toSet()
    SectionPage(action = if (!editable) null else ({
        SaveBar(vm, toolsChanged || askChanged, "Save permissions") {
            vm.saveBot(BotUpdate(tools = nextTools.takeIf { toolsChanged || askChanged }, askFirst = nextAsk.takeIf { canAsk && (askChanged || toolsChanged) }), "Permissions saved.")
        }
    })) {
        Faint(when {
            bot.isChief -> "The chief has every tool; each bot's tools are cut from these. What runs without asking follows the service's command policy" +
                ((p?.commandPolicy ?: vm.status?.commandPolicy)?.takeIf { it.isNotBlank() }?.let { " (${it.lowercase()})" } ?: "") + "."
            nextTools.isEmpty() -> "Chat-only: ${bot.name} can answer but cannot touch files, commands or the web."
            else -> "A tool here never loosens its leash: the command allowlist, your approvals and the workspace jail still apply."
        })
        if (tools.isEmpty()) Faint("The list of tools has not been read yet — open Status once, or wait a moment.")
        tools.forEach { tool ->
            val isOn = bot.isChief || tool in on
            val t = info[tool]
            Surface(color = cs.surfaceContainer, shape = MaterialTheme.shapes.medium, border = BorderStroke(1.dp, cs.outlineVariant), modifier = Modifier.fillMaxWidth()) {
                Column(Modifier.padding(horizontal = 12.dp, vertical = 8.dp), verticalArrangement = Arrangement.spacedBy(2.dp)) {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Column(Modifier.weight(1f)) {
                            Text(tool, fontFamily = Mono, style = MaterialTheme.typography.bodyMedium)
                            if (t?.description?.isNotBlank() == true) Faint(t.description)
                        }
                        Switch(isOn, { c -> on = if (c) on + tool else on - tool; if (!c) ask = ask - tool }, enabled = editable,
                            modifier = Modifier.semantics { contentDescription = "$tool on or off" })
                    }
                    if (t?.policy?.isNotBlank() == true && isOn) Text(t.policy, color = cs.onSurfaceVariant, style = MaterialTheme.typography.labelSmall)
                    if (isOn && !bot.isChief) Row(Modifier.fillMaxWidth().clip(RoundedCornerShape(8.dp))
                        .clickable(enabled = canAsk && editable) { ask = if (tool in ask) ask - tool else ask + tool }, verticalAlignment = Alignment.CenterVertically) {
                        Checkbox(tool in ask, { c -> ask = if (c) ask + tool else ask - tool }, enabled = canAsk && editable)
                        Text("Ask me first, every time", style = MaterialTheme.typography.bodySmall, color = if (canAsk) cs.onSurface else cs.onSurfaceVariant)
                    }
                }
            }
        }
        if (!canAsk && !bot.isChief) Faint("\"Ask me first\" needs your service to keep per-bot permissions (GET /api/v1/bots/${bot.id} has no \"permissions\" yet). " +
            "Until then, what needs your tap is set by the service's command policy, the same for every bot.")
    }
}

// ---------------------------------------------------------------- Voice & alerts

@Composable
internal fun rememberDeviceVoices(enginePackage: String? = null): List<VoiceOption>? {
    val context = LocalContext.current
    var voices by remember(enginePackage) { mutableStateOf<List<VoiceOption>?>(null) }
    DisposableEffect(enginePackage) {
        var tts: TextToSpeech? = null
        val listener = TextToSpeech.OnInitListener { ok ->
            voices = if (ok != TextToSpeech.SUCCESS) emptyList() else runCatching {
                tts?.voices.orEmpty().filter { "notInstalled" !in it.features }.sortedWith(compareBy({ it.locale.displayName }, { it.name })).map {
                    VoiceOption(
                        name = it.name,
                        label = listOf(it.locale.displayName, if (it.isNetworkConnectionRequired) "needs internet" else "on the phone").joinToString(" · "),
                        localeDisplayName = it.locale.displayName,
                        isNetworkRequired = it.isNetworkConnectionRequired,
                    )
                }
            }.getOrDefault(emptyList())
        }
        try {
            tts = if (enginePackage.isNullOrBlank()) TextToSpeech(context, listener) else TextToSpeech(context, listener, enginePackage)
        } catch (_: Throwable) {
            voices = emptyList()
        }
        onDispose { tts?.shutdown() }
    }
    return voices
}

@Composable
internal fun rememberDeviceEngines(): List<VoiceEngineOption> {
    val context = LocalContext.current
    return remember { AndroidVoiceSettingsHelper.getAvailableEngines(context) }
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun VoiceSection(vm: AppViewModel) {
    val context = LocalContext.current
    val cs = MaterialTheme.colorScheme
    val id = vm.settings.botId
    val settings = vm.settings.settings.valueOrNull
    val v = settings?.voice
    val name = shownBot(vm)?.name ?: "this bot"
    var picking by remember { mutableStateOf(false) }
    var pendingAlert by remember { mutableStateOf<AlertKind?>(null) }
    var allowed by remember { mutableStateOf(vm.notificationsAllowed()) }
    val permission = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { granted ->
        allowed = granted
        val k = pendingAlert ?: return@rememberLauncherForActivityResult
        pendingAlert = null
        if (granted) vm.setAlert(id, k, true)
    }
    val needsAsk = Build.VERSION.SDK_INT >= 33
    // Kept on the service when it keeps them (shared with the desktop app); else on this phone.
    var localRead by remember(id) { mutableStateOf(vm.prefs.readAloud(id)) }
    var localVoice by remember(id) { mutableStateOf(vm.prefs.voice(id)) }
    var speechRate by remember { mutableStateOf(vm.prefs.speechRate) }
    val readAloud = v?.readAloud ?: localRead
    val voice = v?.voice ?: localVoice
    fun setRead(on: Boolean) = if (v != null) vm.saveBot(BotUpdate(readAloud = on), if (on) "Read aloud on." else "Read aloud off.")
        else { localRead = on; vm.prefs.setReadAloud(id, on) }
    fun setVoice(n: String) = if (v != null) vm.saveBot(BotUpdate(voice = n), "Voice saved.") else { localVoice = n; vm.prefs.setVoice(id, n) }
    val voices = rememberDeviceVoices()
    if (picking) ModalBottomSheet(onDismissRequest = { picking = false }, containerColor = cs.surfaceContainerLow,
        sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true)) {
        LazyColumn(Modifier.fillMaxWidth().fillMaxHeight(0.8f).navigationBarsPadding(), contentPadding = ScreenPadding) {
            item { Text("Voice for $name", style = MaterialTheme.typography.titleLarge) }
            item { BrainChoice("The phone's default voice", "whatever is set in Android's text-to-speech settings", voice.isBlank(), true) { setVoice(""); picking = false } }
            items(voices.orEmpty(), key = { it.name }) { o -> BrainChoice(o.label, o.name, voice == o.name, true) { setVoice(o.name); picking = false } }
        }
    }
    SectionPage {
        Faint(if (v != null) "Kept on the service, shared with the desktop app." else "Your service does not keep voice and alert settings yet, so these live on this phone only.")
        SettingCard("Read aloud") {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Text("Read $name's replies aloud", style = MaterialTheme.typography.bodyLarge, modifier = Modifier.weight(1f))
                Switch(readAloud, { on -> setRead(on) }, enabled = !vm.working)
            }
            Row(Modifier.fillMaxWidth().clip(MaterialTheme.shapes.medium).clickable(enabled = !voices.isNullOrEmpty()) { picking = true }.padding(vertical = 6.dp),
                verticalAlignment = Alignment.CenterVertically) {
                Column(Modifier.weight(1f)) {
                    Text("Voice", style = MaterialTheme.typography.bodyLarge)
                    Faint(when {
                        voices == null -> "Asking the phone which voices it has…"
                        voice.isBlank() -> "The phone's default voice" + if (voices.isNotEmpty()) " · ${voices.size} installed" else ""
                        voices.any { it.name == voice } -> voices.first { it.name == voice }.label
                        else -> "\"$voice\" — saved, but not a voice on this phone (it may be the desktop's); the phone default would be used here"
                    })
                    if (voices?.isEmpty() == true) Faint("This phone reports no text-to-speech voices.")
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
                    onClick = { vm.testVoice(id, name, voiceOverride = voice, rateOverride = speechRate) },
                    enabled = !vm.working,
                ) { Text("Test voice") }
                if (vm.isSpeaking) {
                    OutlinedButton(onClick = { vm.stopSpeaking() }) { Text("Stop") }
                }
            }
            Faint(when {
                !vm.voiceError.isNullOrBlank() -> vm.voiceError!!
                vm.isSpeaking -> "Speaking now on this phone…"
                readAloud -> "New replies from $name will be read aloud on this phone. Long-press any message to read it on demand."
                else -> "Switch Read aloud on to hear new replies automatically, or long-press any message in chat and tap Read aloud."
            })
        }
        SettingCard("Alerts", subtitle = "A notification on this phone when $name…") {
            listOf(
                AlertKind.NeedsYes to "needs your yes on something",
                AlertKind.Finished to "finishes a task",
                AlertKind.Failed to "has a task fail",
                AlertKind.JobDone to "finishes a scheduled job",
                AlertKind.TurnDone to "finishes answering in chat",
                AlertKind.Message to "sends you a message",
            ).forEach { (k, label) ->
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Text(label, style = MaterialTheme.typography.bodyLarge, modifier = Modifier.weight(1f))
                    Switch(vm.alertOn(id, k), { on ->
                        if (on && needsAsk && !vm.notificationsAllowed()) { pendingAlert = k; permission.launch(Manifest.permission.POST_NOTIFICATIONS) }
                        else vm.setAlert(id, k, on)
                    }, enabled = !vm.working, modifier = Modifier.semantics { contentDescription = "Alert when $name $label" })
                }
            }
            if (needsAsk && !allowed && AlertKind.entries.any { vm.alertOn(id, it) }) {
                Text("Android has notifications off for TolkienAI, so these alerts cannot show on this phone.", color = cs.tertiary, style = MaterialTheme.typography.bodySmall)
                OutlinedButton({ permission.launch(Manifest.permission.POST_NOTIFICATIONS) }) { Text("Allow notifications") }
            }
            Faint("Alerts arrive while TolkienAI is open on this phone (it checks every 5 seconds). There is no push yet, so with the app closed nothing arrives.")
        }
        SettingCard("Conversation mode", subtitle = "Hands-free, on this phone — applies to TolkienAI's own chat, not just $name.") {
            var conversationOn by remember { mutableStateOf(vm.prefs.conversationModeEnabled) }
            var phrase by remember { mutableStateOf(vm.prefs.wakePhrase) }
            Row(verticalAlignment = Alignment.CenterVertically) {
                Text("Say the wake phrase to start talking", style = MaterialTheme.typography.bodyLarge, modifier = Modifier.weight(1f))
                Switch(conversationOn, { on -> conversationOn = on; vm.prefs.conversationModeEnabled = on }, enabled = !vm.working)
            }
            OutlinedTextField(
                value = phrase,
                onValueChange = { phrase = it; vm.prefs.wakePhrase = it.ifBlank { "Tolkien" } },
                label = { Text("Wake phrase") },
                singleLine = true,
                enabled = conversationOn,
                modifier = Modifier.fillMaxWidth(),
            )
            Faint(if (conversationOn) "Listening for \"$phrase\" in TolkienAI's own chat. Say it, then your message, and the reply plays back — no need to touch the screen." else "Off by default. When on, TolkienAI keeps the microphone listening for the wake phrase while its chat is open.")
        }
    }
}

// ---------------------------------------------------------------- History

@Composable
private fun HistorySection(vm: AppViewModel) {
    val cs = MaterialTheme.colorScheme
    val id = vm.settings.botId
    val bot = shownBot(vm)
    SectionPage {
        Faint(if (bot?.isChief == true) "The chief's conversations through every door, and its own tasks. Tap one to read it."
            else "${bot?.name ?: "This bot"}'s tasks, newest first. Tap one to open its thread.")
        Loaded(vm.settings.history, "History", { vm.reloadSection() }) { list ->
            if (vm.settings.historySource == Source.Threads)
                Faint("Your service has no GET /api/v1/bots/$id/history yet, so these are the bot's threads from its crew record.")
            if (list.isEmpty()) Faint("Nothing yet.")
            list.forEach { h ->
                val canOpen = if (h.isTask) h.session.startsWith("crew-") else h.session.isNotBlank()
                Row(Modifier.fillMaxWidth().clip(MaterialTheme.shapes.medium).clickable(enabled = canOpen) {
                    if (h.isTask) vm.openThread(h.session, id) else vm.viewConversation(h)
                }.padding(vertical = 8.dp, horizontal = 4.dp), verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                    Icon(if (h.isTask) Ico.Task else Ico.Chat, null, tint = cs.onSurfaceVariant, modifier = Modifier.size(20.dp))
                    Column(Modifier.weight(1f)) {
                        Text(h.title.ifBlank { "(untitled)" }, style = MaterialTheme.typography.bodyMedium, fontWeight = FontWeight.Medium,
                            maxLines = 1, overflow = TextOverflow.Ellipsis)
                        Text(listOfNotNull(if (h.isTask) "task" else "conversation", h.door.takeIf { it.isNotBlank() }?.let { "via $it" },
                            h.status.takeIf { it.isNotBlank() }?.let(Transcript::statusWord),
                            if (h.count > 0) plural(h.count, if (h.isTask) "task" else "message") else null,
                            Times.short(h.at).takeIf { h.at.isNotBlank() }).joinToString(" · "),
                            color = if (h.status == "waiting-review") cs.tertiary else cs.onSurfaceVariant, style = MaterialTheme.typography.labelSmall)
                        if (h.preview.isNotBlank() && h.isTask) Faint(h.preview.take(140))
                    }
                    if (canOpen) Icon(Ico.ChevronRight, null, tint = cs.onSurfaceVariant, modifier = Modifier.size(18.dp))
                }
            }
        }
    }
}

// ---------------------------------------------------------------- Usage

@Composable
private fun UsageSection(vm: AppViewModel) {
    val cs = MaterialTheme.colorScheme
    val bot = shownBot(vm)
    SectionPage {
        Loaded(vm.settings.usage, "Usage", { vm.reloadSection() }) { u ->
            if (vm.settings.usageSource == Source.BotCard)
                Faint("Your service has no GET /api/v1/bots/${vm.settings.botId}/usage yet, so these are the bot's own buckets from its crew card — the same token counter, without the breakdowns.")
            UsageBlock("Since reset" + (u.sinceResetAt.takeIf { it.isNotBlank() }?.let { " (${Times.short(it)})" } ?: ""), u.sinceReset)
            UsageBlock("All time", u.allTime)
            if (u.byBrain.isNotEmpty()) SettingCard("Tokens by brain", subtitle = "since reset") { Bars(u.byBrain) }
            if (u.byBrain.isNotEmpty()) SettingCard("Engine usage & limits", subtitle = "since reset") {
                EngineLimits.rows(u.byBrain).forEach { r ->
                    Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
                        Text(r.brain, style = MaterialTheme.typography.bodyMedium)
                        Text("%,d tokens".format(r.tokens), style = MaterialTheme.typography.labelMedium, color = cs.onSurfaceVariant)
                    }
                }
                Faint(EngineLimits.CAVEAT)
            }
            if (u.recent.isNotEmpty()) SettingCard("Latest turns", subtitle = "newest first") {
                u.recent.take(20).forEach { t ->
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Column(Modifier.weight(1f)) {
                            Text(listOf(t.brain, Times.short(t.at)).filter { it.isNotBlank() }.joinToString(" · "), style = MaterialTheme.typography.bodySmall)
                            Faint(t.session)
                        }
                        Text(if (t.known) "%,d tokens".format(t.totalTokens) else "usage unknown", style = MaterialTheme.typography.labelMedium,
                            color = if (t.known) cs.onSurface else cs.onSurfaceVariant)
                    }
                }
            }
            Faint(if (bot?.isChief == true) "The chief's bucket is everything no bot spent." else "Cost is only meaningful on metered brains; subscription and free-tier brains read \$0.")
        }
    }
}

@Composable
fun UsageBlock(title: String, b: Bucket) {
    Caps(title)
    Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        StatTile("turns", "%,d".format(b.turns), Modifier.weight(1f))
        StatTile("tokens", compact(b.totalTokens), Modifier.weight(1f))
        StatTile("est. cost", "$%.2f".format(b.estCostUsd), Modifier.weight(1f))
    }
    Faint("%,d in · %,d out".format(b.inputTokens, b.outputTokens) +
        if (b.turnsUsageUnknown > 0) " · ${b.turnsUsageUnknown} turn(s) with unknown usage" else "")
}

/** One series of totals: label, a thin sage bar from the baseline, the number in text ink (so it reads as a table too). */
@Composable
private fun Bars(rows: List<Pair<String, Bucket>>) {
    val cs = MaterialTheme.colorScheme
    val max = rows.maxOfOrNull { it.second.totalTokens }?.takeIf { it > 0 } ?: 1L
    rows.forEach { (label, b) ->
        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp),
            modifier = Modifier.semantics(mergeDescendants = true) { contentDescription = "$label: ${b.totalTokens} tokens" }) {
            Text(label, Modifier.width(96.dp), style = MaterialTheme.typography.labelMedium, color = cs.onSurfaceVariant, maxLines = 1,
                overflow = TextOverflow.Ellipsis)
            Box(Modifier.weight(1f).height(10.dp)) {
                val f = (b.totalTokens.toFloat() / max).coerceIn(0f, 1f)
                if (f > 0f) Box(Modifier.fillMaxWidth(f.coerceAtLeast(0.02f)).fillMaxHeight()
                    .background(cs.primary, RoundedCornerShape(topEnd = 4.dp, bottomEnd = 4.dp)))
            }
            Text(compact(b.totalTokens), Modifier.width(56.dp), style = MaterialTheme.typography.labelMedium, color = cs.onSurface, textAlign = TextAlign.End)
        }
    }
}

// ---------------------------------------------------------------- the owner's tools, from the sidebar

@Composable
fun CommandsScreen(vm: AppViewModel) { SectionPage { CommandsBody(vm) }; ViewerSheet(vm) }

@Composable
fun LibraryScreen(vm: AppViewModel) { SectionPage { LibraryBody(vm) }; ViewerSheet(vm) }

@Composable
fun RoutinesScreen(vm: AppViewModel) { SectionPage { RoutinesBody(vm, "") }; ViewerSheet(vm) }
