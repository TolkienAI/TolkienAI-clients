package ai.tolkien.client.ui

import ai.tolkien.client.AppViewModel
import ai.tolkien.client.api.Bot
import ai.tolkien.client.api.BotDetail
import ai.tolkien.client.api.BotFields
import ai.tolkien.client.api.Bucket
import ai.tolkien.client.crew.AvatarPalette
import ai.tolkien.client.crew.Departments
import ai.tolkien.client.crew.Team
import ai.tolkien.client.crew.Times
import ai.tolkien.client.crew.Transcript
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
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.Checkbox
import androidx.compose.material3.FilterChip
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.RadioButton
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.rotate
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp

/**
 * The right-hand panel for one bot. Collapsible sections: Overview, Identity, Soul, Skills, Model,
 * Access, History, Usage. Everything shown is read from the service; everything saved goes through
 * PATCH /api/v1/bots/{id}. (Memory, Library, Routines, Permissions and Voice & alerts are later slices.)
 */
@Composable
fun BotPanel(vm: AppViewModel, detail: BotDetail) {
    val cs = MaterialTheme.colorScheme
    val bot = detail.bot
    Surface(color = cs.surfaceContainerLow, modifier = Modifier.fillMaxHeight().fillMaxWidth(),
        shape = RoundedCornerShape(topStart = 24.dp, bottomStart = 24.dp), border = BorderStroke(1.dp, cs.outlineVariant)) {
        Column(Modifier.safeDrawingPadding()) {
            Row(Modifier.padding(start = 16.dp, end = 6.dp, top = 12.dp, bottom = 8.dp), verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                BotAvatar(bot.avatar.color, bot.avatar.glyph, 44.dp, status = bot.status)
                Column(Modifier.weight(1f)) {
                    Text(bot.name, style = MaterialTheme.typography.titleLarge, maxLines = 1, overflow = TextOverflow.Ellipsis)
                    Text(if (bot.isChief) "the chief" else bot.role.ifBlank { "no role yet" }, color = cs.onSurfaceVariant,
                        style = MaterialTheme.typography.bodySmall, maxLines = 1, overflow = TextOverflow.Ellipsis)
                }
                IconButton(vm::closePanel, Modifier.semantics { contentDescription = "Close panel" }) { Icon(Ico.Close, null) }
            }
            Column(Modifier.weight(1f).verticalScroll(rememberScrollState()).padding(horizontal = 12.dp, vertical = 4.dp),
                verticalArrangement = Arrangement.spacedBy(10.dp)) {
                // Keyed by the bot: opening another bot's panel starts its forms from that bot's values.
                androidx.compose.runtime.key(bot.id) {
                    Section("Overview", startOpen = true) { Overview(bot) }
                    Section("Identity") { Identity(vm, bot) }
                    Section("Soul") { Soul(vm, bot) }
                    Section("Skills") { Skills(bot) }
                    Section("Model") { Model(vm, bot) }
                    Section("Access") { Access(vm, bot) }
                    Section("History", badge = "${detail.threads.size}") { History(vm, detail) }
                    Section("Usage") { Usage(bot) }
                }
                Text("Memory, Library, Routines, Permissions and Voice & alerts are not built yet; they come with later slices.",
                    color = cs.onSurfaceVariant, style = MaterialTheme.typography.labelSmall, modifier = Modifier.padding(6.dp))
                Spacer(Modifier.height(8.dp))
            }
        }
    }
}

@Composable
private fun Section(title: String, startOpen: Boolean = false, badge: String = "", content: @Composable () -> Unit) {
    val cs = MaterialTheme.colorScheme
    var open by rememberSaveable(title) { mutableStateOf(startOpen) }
    Surface(color = cs.surfaceContainer, shape = MaterialTheme.shapes.large, border = BorderStroke(1.dp, cs.outlineVariant),
        modifier = Modifier.fillMaxWidth()) {
        Column {
            Row(Modifier.fillMaxWidth().clickable { open = !open }.padding(horizontal = 14.dp, vertical = 13.dp)
                .semantics { contentDescription = "$title section" }, verticalAlignment = Alignment.CenterVertically) {
                Text(title, style = MaterialTheme.typography.titleMedium, modifier = Modifier.weight(1f))
                if (badge.isNotBlank()) { Pill(badge, Tone.Neutral); Spacer(Modifier.width(8.dp)) }
                Icon(Ico.ChevronDown, null, tint = cs.onSurfaceVariant, modifier = Modifier.size(20.dp).rotate(if (open) 180f else 0f))
            }
            if (open) Column(Modifier.padding(start = 14.dp, end = 14.dp, bottom = 14.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) { content() }
        }
    }
}

@Composable
private fun Fact(label: String, value: String) {
    Row(Modifier.fillMaxWidth()) {
        Text(label, Modifier.width(104.dp), color = MaterialTheme.colorScheme.onSurfaceVariant, style = MaterialTheme.typography.bodySmall)
        Text(value, style = MaterialTheme.typography.bodyMedium, modifier = Modifier.weight(1f))
    }
}

@Composable
private fun Faint(text: String) =
    Text(text, color = MaterialTheme.colorScheme.onSurfaceVariant, style = MaterialTheme.typography.bodySmall)

@Composable
private fun SaveRow(vm: AppViewModel, enabled: Boolean, saved: Boolean, onSave: () -> Unit) {
    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
        Button(onSave, enabled = enabled && !vm.working) { Text(if (vm.working) "Saving…" else "Save") }
        if (saved && !enabled) Text("Saved.", color = MaterialTheme.colorScheme.primary, style = MaterialTheme.typography.labelMedium)
    }
}

@Composable
private fun Overview(bot: Bot) {
    Fact("Status", Transcript.statusWord(bot.status))
    Fact("Role", if (bot.isChief) "talks with you, hands out the work, reports back" else bot.role.ifBlank { "—" })
    Fact("Group", bot.group.ifBlank { if (bot.isChief) Departments.HEADQUARTERS else "none yet" })
    Fact("Brain", bot.brainEffective.ifBlank { "—" } + if (bot.brain == null) " (the chief's default)" else "")
    Fact("Tools", if (bot.tools.isEmpty()) "chat-only" else "${bot.tools.size} allowed")
    Fact("Tasks", "${bot.tasks.open} open · ${bot.tasks.done} done · ${bot.tasks.failed} failed")
    Fact("Threads", "${bot.threadCount}")
    bot.lastActivity?.let { Fact("Last activity", "${Times.short(it.at)} — ${it.preview}") }
    if (bot.createdAt.isNotBlank()) Fact("Made", Times.short(bot.createdAt))
}

/** Name, avatar (colour + glyph) and role; the group is here too, since naming one creates it. */
@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun Identity(vm: AppViewModel, bot: Bot) {
    val cs = MaterialTheme.colorScheme
    var name by rememberSaveable { mutableStateOf(bot.name) }
    var role by rememberSaveable { mutableStateOf(bot.role) }
    var glyph by rememberSaveable { mutableStateOf(bot.avatar.glyph) }
    var color by rememberSaveable { mutableStateOf(bot.avatar.color) }
    var group by rememberSaveable { mutableStateOf(bot.group) }
    var saved by remember { mutableStateOf(false) }
    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(14.dp)) {
        BotAvatar(color, glyph, 60.dp)
        OutlinedTextField(glyph, { if (it.length <= 4) glyph = it }, Modifier.width(110.dp), singleLine = true, label = { Text("Glyph") })
    }
    FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
        AvatarPalette.forEach { hex ->
            Box(Modifier.size(30.dp).clip(CircleShape).background(botColor(hex))
                .border(2.dp, if (hex.equals(color, ignoreCase = true)) cs.onSurface else androidx.compose.ui.graphics.Color.Transparent, CircleShape)
                .clickable { color = hex }.semantics { contentDescription = "colour $hex" })
        }
    }
    if (bot.isChief) {
        Faint("The chief's name and role are TolkienAI itself and cannot be changed here. Its avatar and group can.")
    } else {
        OutlinedTextField(name, { if (it.length <= 32) name = it }, Modifier.fillMaxWidth(), singleLine = true, label = { Text("Name") })
        OutlinedTextField(role, { if (it.length <= 120) role = it }, Modifier.fillMaxWidth(), label = { Text("Role — its one-line job") }, maxLines = 3)
    }
    GroupPicker(group, Departments.groupNames(vm.crew.bots)) { group = it }
    val changes = BotFields(
        name = name.trim().takeIf { !bot.isChief && it != bot.name && it.isNotEmpty() },
        role = role.trim().takeIf { !bot.isChief && it != bot.role },
        avatarGlyph = glyph.trim().takeIf { it != bot.avatar.glyph && it.isNotEmpty() },
        avatarColor = color.takeIf { !it.equals(bot.avatar.color, ignoreCase = true) },
        group = group.trim().takeIf { it != bot.group },
    )
    SaveRow(vm, !changes.isEmpty, saved) { vm.editBot(bot.id, changes) { saved = true } }
}

/** Pick one of the groups in use, or name a new one: a group exists as soon as a bot carries its name. */
@OptIn(ExperimentalLayoutApi::class)
@Composable
fun GroupPicker(group: String, existing: List<String>, onChange: (String) -> Unit) {
    OutlinedTextField(group, { if (it.length <= 40) onChange(it) }, Modifier.fillMaxWidth(), singleLine = true,
        label = { Text("Group — pick one below or name a new one") })
    if (existing.isNotEmpty()) FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        existing.forEach { g -> FilterChip(selected = g.equals(group.trim(), ignoreCase = true), onClick = { onChange(g) }, label = { Text(g) }) }
        FilterChip(selected = group.isBlank(), onClick = { onChange("") }, label = { Text("no group") })
    }
}

/** The bot's persona, in the owner's own words: added to its prompt on every task. */
@Composable
private fun Soul(vm: AppViewModel, bot: Bot) {
    if (bot.isChief) {
        Faint("The chief's own character is TolkienAI's, set in the service. Per-bot souls are for the bots you make.")
        return
    }
    var text by rememberSaveable { mutableStateOf(bot.personality) }
    var saved by remember { mutableStateOf(false) }
    OutlinedTextField(text, { if (it.length <= 2000) text = it }, Modifier.fillMaxWidth().height(170.dp),
        label = { Text("Persona and instructions") }, placeholder = { Text("How should ${bot.name} sound and work? Your own words.") })
    Faint("${text.length} / 2,000 · added to ${bot.name}'s prompt on every task.")
    SaveRow(vm, text.trim() != bot.personality.trim(), saved) { vm.editBot(bot.id, BotFields(personality = text.trim())) { saved = true } }
}

/** Skills are specced (install / list / run, per-bot sets) but the service does not serve them yet. */
@Composable
private fun Skills(bot: Bot) {
    Pill("not in the service yet", Tone.Warn)
    Text("No skills installed.", style = MaterialTheme.typography.bodyMedium)
    Faint("Skills are reusable capability packs a bot can load. TolkienAI 0.5.0 has no skills endpoints, so there is nothing " +
        "to install, list or run from here yet — this section fills in when the skills slice lands on the service. " +
        "Until then ${bot.name} works from its Soul and the tools under Access.")
}

/** Which brain the bot prefers. "The chief's default" follows whatever the default brain is that day. */
@Composable
private fun Model(vm: AppViewModel, bot: Bot) {
    val cs = MaterialTheme.colorScheme
    val status = vm.status
    if (bot.isChief) {
        Fact("Brain", bot.brainEffective.ifBlank { status?.defaultBrain ?: "—" })
        Faint("The chief runs on the default brain. Change it in the service's settings; every bot set to \"the chief's default\" follows.")
        return
    }
    var choice by rememberSaveable { mutableStateOf(bot.brain ?: "") }
    var saved by remember { mutableStateOf(false) }
    val brains = status?.brains ?: emptyList()
    Column {
        BrainChoice("The chief's default" + (status?.defaultBrain?.takeIf { it.isNotBlank() }?.let { " ($it)" } ?: ""), "", choice == "") { choice = "" }
        brains.forEach { b ->
            BrainChoice(b.name, listOf(b.label, b.model, b.kind.takeIf { it != "standard" } ?: "", b.state.takeIf { it != "ready" } ?: "")
                .filter { it.isNotBlank() }.joinToString(" · "), choice == b.name) { choice = b.name }
        }
    }
    if (brains.isEmpty()) Faint("The list of brains has not been read yet (Status).")
    val picked = brains.firstOrNull { it.name == choice }
    if (picked?.kind == "abliterated") Text("An abliterated brain: every task for ${bot.name} will show the warning and ask you to confirm first. Short jobs only.",
        color = cs.tertiary, style = MaterialTheme.typography.bodySmall)
    SaveRow(vm, choice != (bot.brain ?: ""), saved) { vm.editBot(bot.id, BotFields(brain = choice)) { saved = true } }
}

@Composable
private fun BrainChoice(title: String, detail: String, selected: Boolean, onClick: () -> Unit) {
    Row(Modifier.fillMaxWidth().clip(RoundedCornerShape(10.dp)).clickable(onClick = onClick).padding(vertical = 2.dp),
        verticalAlignment = Alignment.CenterVertically) {
        RadioButton(selected, onClick)
        Column {
            Text(title, style = MaterialTheme.typography.bodyLarge)
            if (detail.isNotBlank()) Text(detail, color = MaterialTheme.colorScheme.onSurfaceVariant, style = MaterialTheme.typography.labelSmall)
        }
    }
}

/** Which of the chief's tools this bot may use. None ticked is chat-only, the default. */
@Composable
private fun Access(vm: AppViewModel, bot: Bot) {
    val all = (vm.status?.tools ?: emptyList()).ifEmpty { bot.tools }
    if (bot.isChief) {
        Faint("The chief has every tool; each bot's tools are cut from these.")
        all.forEach { Text(it, fontFamily = Mono, style = MaterialTheme.typography.bodySmall) }
        return
    }
    var picked by rememberSaveable { mutableStateOf(bot.tools) }
    var saved by remember { mutableStateOf(false) }
    if (all.isEmpty()) Faint("The list of tools has not been read yet (Status).")
    all.forEach { tool ->
        Row(Modifier.fillMaxWidth().clip(RoundedCornerShape(10.dp)).clickable { picked = if (tool in picked) picked - tool else picked + tool },
            verticalAlignment = Alignment.CenterVertically) {
            Checkbox(tool in picked, { on -> picked = if (on) picked + tool else picked - tool })
            Text(tool, fontFamily = Mono, style = MaterialTheme.typography.bodyMedium)
        }
    }
    Faint(if (picked.isEmpty()) "Chat-only: ${bot.name} can answer but cannot touch files, commands or the web."
        else "A tool here never loosens its leash: the allowlist, your approvals and the file jail still apply.")
    SaveRow(vm, picked.toSet() != bot.tools.toSet(), saved) { vm.editBot(bot.id, BotFields(tools = all.filter { it in picked })) { saved = true } }
}

/** The bot's chats and tasks. Tap a thread to open it. */
@Composable
private fun History(vm: AppViewModel, detail: BotDetail) {
    val cs = MaterialTheme.colorScheme
    if (detail.threads.isEmpty()) { Faint("No chats or tasks yet."); return }
    detail.threads.take(30).forEach { t ->
        Column(Modifier.fillMaxWidth().clip(RoundedCornerShape(10.dp)).clickable { vm.openThread(t.id, detail.bot.id) }.padding(vertical = 5.dp)) {
            Text(t.title, style = MaterialTheme.typography.bodyMedium, fontWeight = FontWeight.Medium, maxLines = 1, overflow = TextOverflow.Ellipsis)
            Text(Team.threadLine(t), color = if (t.status == "waiting-review") cs.tertiary else cs.onSurfaceVariant, style = MaterialTheme.typography.labelSmall)
        }
    }
    val done = detail.tasks.count { it.status == "done" }
    Faint("${detail.tasks.size} task(s) in the last 100: $done done, ${detail.tasks.count { it.status == "failed" }} failed, ${detail.tasks.count { it.open }} open.")
}

/** The bot's own bucket in the token counter. */
@Composable
private fun Usage(bot: Bot) {
    UsageBlock("Since reset", bot.usageSinceReset)
    UsageBlock("All time", bot.usageAllTime)
    Faint(if (bot.isChief) "The chief's bucket is everything no bot spent." else "Cost is only meaningful on metered brains; subscription and free-tier brains read \$0.")
}

@Composable
private fun UsageBlock(title: String, b: Bucket) {
    Text(title.uppercase(), color = MaterialTheme.colorScheme.onSurfaceVariant, style = MaterialTheme.typography.labelSmall)
    Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        StatTile("turns", "%,d".format(b.turns), Modifier.weight(1f))
        StatTile("tokens", compact(b.totalTokens), Modifier.weight(1f))
        StatTile("est. cost", "$%.2f".format(b.estCostUsd), Modifier.weight(1f))
    }
    Faint("%,d in · %,d out".format(b.inputTokens, b.outputTokens) +
        if (b.turnsUsageUnknown > 0) " · ${b.turnsUsageUnknown} turn(s) with unknown usage" else "")
}
