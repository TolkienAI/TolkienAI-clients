package ai.tolkien.client.ui

import ai.tolkien.client.AppViewModel
import ai.tolkien.client.Section
import ai.tolkien.client.api.Bot
import ai.tolkien.client.api.ReasoningLevels
import ai.tolkien.client.crew.BrowserActionKind
import ai.tolkien.client.crew.BrowserActivity
import ai.tolkien.client.crew.BrowserActivityParser
import ai.tolkien.client.crew.CrewController
import ai.tolkien.client.settings.Brains
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.RadioButton
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.Surface
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp

/** A small tappable chip in the strip above the composer. */
@Composable
private fun StripChip(icon: ImageVector, text: String, tone: Tone = Tone.Neutral, description: String, onClick: (() -> Unit)?) {
    val cs = MaterialTheme.colorScheme
    val (bg, fg) = when (tone) {
        Tone.Warn -> cs.tertiaryContainer to cs.tertiary
        Tone.Accent -> cs.primaryContainer to cs.primary
        else -> cs.surfaceContainerHigh to cs.onSurfaceVariant
    }
    Surface(color = bg, shape = RoundedCornerShape(50), border = BorderStroke(1.dp, cs.outlineVariant),
        modifier = Modifier.clip(RoundedCornerShape(50)).let { if (onClick != null) it.clickable(onClick = onClick) else it }
            .semantics { contentDescription = description }) {
        Row(Modifier.padding(horizontal = 10.dp, vertical = 5.dp), verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(5.dp)) {
            Icon(icon, null, tint = fg, modifier = Modifier.size(14.dp))
            Text(text, color = fg, style = MaterialTheme.typography.labelMedium, maxLines = 1)
        }
    }
}

/** Above the chief's composer: which brain answers, private mode, and the token counter. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun ReasoningPickerSheet(
    botName: String,
    botDefaultLevel: String,
    botDefaultFast: Boolean,
    chatOverrideLevel: String?,
    chatOverrideFast: Boolean?,
    onSelectLevel: (String?) -> Unit,
    onToggleFast: (Boolean) -> Unit,
    onDismiss: () -> Unit,
) {
    val cs = MaterialTheme.colorScheme
    val defaultInfo = ReasoningLevels.info(botDefaultLevel)
    val effectiveFast = chatOverrideFast ?: botDefaultFast
    ModalBottomSheet(onDismissRequest = onDismiss, containerColor = cs.surfaceContainerLow,
        sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true)) {
        Column(
            Modifier.fillMaxWidth().navigationBarsPadding().verticalScroll(rememberScrollState())
                .padding(horizontal = 16.dp).padding(bottom = 20.dp),
            verticalArrangement = Arrangement.spacedBy(8.dp),
        ) {
            Text("Reasoning for this chat", style = MaterialTheme.typography.titleLarge)
            Faint("Applies only to this chat. Leave on $botName's default, or override it here without changing the bot's saved default.")

            Surface(
                color = if (chatOverrideLevel == null) cs.primaryContainer.copy(alpha = 0.45f) else cs.surfaceContainer,
                shape = RoundedCornerShape(12.dp),
                border = BorderStroke(1.dp, if (chatOverrideLevel == null) cs.primary else cs.outlineVariant),
                modifier = Modifier.fillMaxWidth().clip(RoundedCornerShape(12.dp)).clickable { onSelectLevel(null); onDismiss() }
                    .semantics { contentDescription = "Use bot default reasoning" },
            ) {
                Row(Modifier.padding(horizontal = 10.dp, vertical = 8.dp), verticalAlignment = Alignment.CenterVertically) {
                    RadioButton(chatOverrideLevel == null, { onSelectLevel(null); onDismiss() })
                    Column(Modifier.weight(1f)) {
                        Text("Use $botName's default (${defaultInfo.shortLabel})", style = MaterialTheme.typography.titleSmall)
                        Faint("Follows whatever is set in $botName's Model settings.")
                    }
                }
            }

            ReasoningLevels.all.forEach { lvl ->
                val selected = chatOverrideLevel == lvl.id
                Surface(
                    color = if (selected) cs.primaryContainer.copy(alpha = 0.45f) else cs.surfaceContainer,
                    shape = RoundedCornerShape(12.dp),
                    border = BorderStroke(1.dp, if (selected) cs.primary else cs.outlineVariant),
                    modifier = Modifier.fillMaxWidth().clip(RoundedCornerShape(12.dp)).clickable { onSelectLevel(lvl.id); onDismiss() }
                        .semantics { contentDescription = "Override reasoning to ${lvl.title}" },
                ) {
                    Row(Modifier.padding(horizontal = 10.dp, vertical = 8.dp), verticalAlignment = Alignment.Top) {
                        RadioButton(selected, { onSelectLevel(lvl.id); onDismiss() })
                        Column(Modifier.weight(1f).padding(top = 2.dp), verticalArrangement = Arrangement.spacedBy(2.dp)) {
                            Text(lvl.title, style = MaterialTheme.typography.titleSmall, color = cs.onSurface)
                            Text(lvl.whatItIs, style = MaterialTheme.typography.bodySmall, color = cs.onSurface)
                            Text("Use for: ${lvl.whenToUse}", style = MaterialTheme.typography.labelSmall, color = cs.primary)
                            Text("Avoid for: ${lvl.whenNotToUse}", style = MaterialTheme.typography.labelSmall, color = cs.onSurfaceVariant)
                        }
                    }
                }
            }

            HorizontalDivider(color = cs.outlineVariant)
            Surface(color = cs.surfaceContainer, shape = RoundedCornerShape(12.dp), border = BorderStroke(1.dp, cs.outlineVariant),
                modifier = Modifier.fillMaxWidth()) {
                Row(Modifier.padding(horizontal = 12.dp, vertical = 10.dp), verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                    Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(2.dp)) {
                        Text(ReasoningLevels.FAST_MODE_TITLE, style = MaterialTheme.typography.titleSmall)
                        Faint(ReasoningLevels.FAST_MODE_DESCRIPTION)
                    }
                    Switch(effectiveFast, { onToggleFast(it) },
                        modifier = Modifier.semantics { contentDescription = "Fast mode for this chat" })
                }
            }
        }
    }
}

/** What the chief's `browser` tool has done this session — read from its own tool log, no new service read. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun BrowserAgentSheet(activity: List<BrowserActivity>, onDismiss: () -> Unit) {
    val cs = MaterialTheme.colorScheme
    val currentUrl = BrowserActivityParser.currentPageUrl(activity)
    ModalBottomSheet(onDismissRequest = onDismiss, containerColor = cs.surfaceContainerLow,
        sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true)) {
        Column(
            Modifier.fillMaxWidth().navigationBarsPadding().verticalScroll(rememberScrollState())
                .padding(horizontal = 16.dp).padding(bottom = 20.dp),
            verticalArrangement = Arrangement.spacedBy(8.dp),
        ) {
            Text("Browser agent", style = MaterialTheme.typography.titleLarge)
            Faint("What the chief's browser tool has done this chat, read from its own tool log.")

            if (currentUrl != null) Surface(
                color = cs.primaryContainer.copy(alpha = 0.45f), shape = RoundedCornerShape(12.dp),
                border = BorderStroke(1.dp, cs.primary), modifier = Modifier.fillMaxWidth(),
            ) {
                Row(Modifier.padding(horizontal = 12.dp, vertical = 10.dp), verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                    Icon(Ico.Globe, null, tint = cs.primary, modifier = Modifier.size(18.dp))
                    Column(Modifier.weight(1f)) {
                        Text("Currently on", style = MaterialTheme.typography.labelSmall, color = cs.onSurfaceVariant)
                        Text(currentUrl, style = MaterialTheme.typography.titleSmall, color = cs.onSurface, maxLines = 2)
                    }
                }
            }

            if (activity.isEmpty()) Faint("No browser activity yet this chat. It shows up here once the chief opens a page.")
            else activity.asReversed().forEach { a ->
                Surface(color = cs.surfaceContainer, shape = RoundedCornerShape(12.dp), border = BorderStroke(1.dp, cs.outlineVariant),
                    modifier = Modifier.fillMaxWidth()) {
                    Row(Modifier.padding(horizontal = 12.dp, vertical = 10.dp), verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                        Icon(browserActionIcon(a.kind), null,
                            tint = if (a.status == "ok") cs.onSurfaceVariant else cs.tertiary, modifier = Modifier.size(16.dp))
                        Text(a.summary, style = MaterialTheme.typography.bodyMedium, color = cs.onSurface, modifier = Modifier.weight(1f))
                    }
                }
            }

            HorizontalDivider(color = cs.outlineVariant)
            Faint("Read from the chief's tool log: the address and action only. No page title, thumbnail, or mid-step status — " +
                "those aren't in that log, so this view can't show them.")
        }
    }
}

private fun browserActionIcon(kind: BrowserActionKind): ImageVector = when (kind) {
    BrowserActionKind.Open -> Ico.Globe
    BrowserActionKind.Click -> Ico.ChevronRight
    BrowserActionKind.Fill -> Ico.Doc
    BrowserActionKind.Submit -> Ico.Check
    BrowserActionKind.Back -> Ico.Back
    BrowserActionKind.Read -> Ico.Search
    BrowserActionKind.Other -> Ico.Globe
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun ChiefStrip(vm: AppViewModel) {
    val cs = MaterialTheme.colorScheme
    var picking by remember { mutableStateOf(false) }
    var pickingReasoning by remember { mutableStateOf(false) }
    var showingBrowser by remember { mutableStateOf(false) }
    val chiefChatKey = vm.chiefChatKey()
    val chiefSessionId = if (vm.privateMode) "android-${vm.nodeId}-private" else "android-${vm.nodeId}"
    val chiefDefaultLevel = vm.botReasoningDefault("chief")
    val chiefDefaultFast = vm.botFastModeDefault("chief")
    val chiefOverrideLevel = vm.chatReasoningOverride(chiefChatKey)
    val chiefOverrideFast = vm.chatFastModeOverride(chiefChatKey)
    val chiefEffectiveFast = chiefOverrideFast ?: chiefDefaultFast
    if (pickingReasoning) ReasoningPickerSheet(
        botName = "TolkienAI",
        botDefaultLevel = chiefDefaultLevel,
        botDefaultFast = chiefDefaultFast,
        chatOverrideLevel = chiefOverrideLevel,
        chatOverrideFast = chiefOverrideFast,
        onSelectLevel = { vm.setChatReasoning(chiefChatKey, chiefSessionId, it) },
        onToggleFast = { vm.setChatFastMode(chiefChatKey, chiefSessionId, it) },
        onDismiss = { pickingReasoning = false },
    )
    if (showingBrowser) BrowserAgentSheet(vm.crew.browserActivity) { showingBrowser = false }
    val status = vm.status
    val default = status?.defaultBrain.orEmpty()
    val picked = vm.chatBrain
    val pickedStatus = status?.brains?.firstOrNull { it.name == picked }
    if (picking) ModalBottomSheet(onDismissRequest = { picking = false }, containerColor = cs.surfaceContainerLow,
        sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true)) {
        Column(Modifier.fillMaxWidth().navigationBarsPadding().verticalScroll(rememberScrollState()).padding(horizontal = 16.dp).padding(bottom = 16.dp),
            verticalArrangement = Arrangement.spacedBy(6.dp)) {
            Text("Brain for this chat", style = MaterialTheme.typography.titleLarge)
            Faint("Which brain the chief uses for your messages from this phone. Hand-offs to bots use each bot's own brain (its Model setting).")
            BrainChoice("The service's default" + (default.takeIf { it.isNotBlank() }?.let { " ($it)" } ?: ""), "what the chief uses unless you pick",
                picked.isBlank(), true) { vm.pickChatBrain(""); picking = false }
            val served = vm.chiefChoices
            if (served.isNotEmpty()) served.forEach { c ->
                // the service's own list: what is set up, and what is not, with what is missing
                BrainChoice(c.label.ifBlank { c.name }, if (c.available) listOf(c.name, c.model).filter { it.isNotBlank() }.joinToString(" · ")
                    else "unavailable — ${c.missing.ifBlank { c.state }}", picked == c.name, c.available) { vm.pickChatBrain(c.name); picking = false }
            } else Brains.options(status?.brains ?: emptyList()).forEach { o ->
                BrainChoice(o.title, if (o.available) o.detail else "${o.detail} — unavailable: ${o.why}", picked == o.name, o.available) {
                    vm.pickChatBrain(o.name); picking = false
                }
            }
            if (status == null) Faint("The service's brains have not been read yet. Open Status, or wait a moment.")
        }
    }
    Row(Modifier.fillMaxWidth().horizontalScroll(rememberScrollState()).padding(horizontal = 12.dp, vertical = 4.dp),
        horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) {
        val brainText = if (picked.isBlank()) "brain: ${default.ifBlank { "default" }}" else "brain: $picked"
        StripChip(Ico.Chip, brainText + if (pickedStatus != null && !pickedStatus.ready) " · not ready" else "",
            if (pickedStatus != null && !pickedStatus.ready) Tone.Warn else Tone.Neutral, "Pick the brain for this chat") { picking = true }
        StripChip(
            Ico.Spark,
            ReasoningLevels.formatChip(chiefOverrideLevel, chiefDefaultLevel, chiefEffectiveFast),
            if (chiefOverrideLevel != null || chiefEffectiveFast) Tone.Accent else Tone.Neutral,
            "Pick reasoning level and Fast mode for this chat",
        ) { pickingReasoning = true }
        Surface(color = if (vm.privateMode) cs.tertiaryContainer else cs.surfaceContainerHigh, shape = RoundedCornerShape(50),
            border = BorderStroke(1.dp, if (vm.privateMode) cs.tertiary else cs.outlineVariant)) {
            Row(Modifier.padding(start = 10.dp, end = 4.dp), verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(4.dp)) {
                Icon(Ico.Lock, null, tint = if (vm.privateMode) cs.tertiary else cs.onSurfaceVariant, modifier = Modifier.size(14.dp))
                Text("private", color = if (vm.privateMode) cs.tertiary else cs.onSurfaceVariant, style = MaterialTheme.typography.labelMedium)
                Switch(vm.privateMode, vm::setPrivate, Modifier.size(width = 44.dp, height = 28.dp).padding(start = 2.dp)
                    .semantics { contentDescription = "Private mode on or off" }, enabled = vm.settingsService != false || vm.privateMode)
            }
        }
        val chat = vm.chiefTokens
        val since = status?.sinceReset?.totalTokens
        StripChip(Ico.Bars, listOfNotNull(chat?.let { "${compact(it)} tokens this chat" }, since?.let { "${compact(it)} since reset" })
            .joinToString(" · ").ifBlank { "tokens: reading…" }, Tone.Neutral, "Token counter", onClick = null)
        if ("browser" in (status?.tools ?: emptyList())) StripChip(Ico.Globe,
            vm.crew.browserActivity.let { if (it.isEmpty()) "browser agent" else "browser: ${it.size} ${if (it.size == 1) "step" else "steps"}" },
            Tone.Neutral, "Open the browser agent view") { showingBrowser = true }
    }
    if (vm.settingsService == false) Text("Private mode needs the service's bot-settings version; this service would ignore it, so it is off here.",
        Modifier.padding(horizontal = 16.dp), color = cs.onSurfaceVariant, style = MaterialTheme.typography.labelSmall)
    else if (vm.privateMode) Text("Private mode: plain Q&A — no tools, no memory, no hand-offs. Answers stay on this phone and are gone when the app closes.",
        Modifier.padding(horizontal = 16.dp), color = cs.tertiary, style = MaterialTheme.typography.labelSmall)
}

/** Above a bot's composer: its brain (tap to change it) and its token counter. */
@Composable
fun ThreadStrip(vm: AppViewModel, bot: Bot) {
    var pickingReasoning by remember { mutableStateOf(false) }
    val chatKey = vm.threadChatKey(bot.id)
    val threadSession = vm.crew.openThreadId?.takeIf { it.isNotBlank() && it != CrewController.NEW_THREAD }
    val botDefaultLevel = vm.botReasoningDefault(bot.id)
    val botDefaultFast = vm.botFastModeDefault(bot.id)
    val overrideLevel = vm.chatReasoningOverride(chatKey)
    val overrideFast = vm.chatFastModeOverride(chatKey)
    val effectiveFast = overrideFast ?: botDefaultFast
    if (pickingReasoning) ReasoningPickerSheet(
        botName = bot.name,
        botDefaultLevel = botDefaultLevel,
        botDefaultFast = botDefaultFast,
        chatOverrideLevel = overrideLevel,
        chatOverrideFast = overrideFast,
        onSelectLevel = { vm.setChatReasoning(chatKey, threadSession, it) },
        onToggleFast = { vm.setChatFastMode(chatKey, threadSession, it) },
        onDismiss = { pickingReasoning = false },
    )
    Row(Modifier.fillMaxWidth().horizontalScroll(rememberScrollState()).padding(horizontal = 12.dp, vertical = 4.dp),
        horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) {
        StripChip(Ico.Chip, "brain: ${bot.brainEffective.ifBlank { "default" }}" + if (bot.brain == null) " (chief's default)" else "",
            if (bot.brainKind == "abliterated") Tone.Warn else Tone.Neutral, "Change ${bot.name}'s brain") {
            vm.openSettings(bot.id); vm.openSection(Section.Model)
        }
        StripChip(
            Ico.Spark,
            ReasoningLevels.formatChip(overrideLevel, botDefaultLevel, effectiveFast),
            if (overrideLevel != null || effectiveFast) Tone.Accent else Tone.Neutral,
            "Pick reasoning level and Fast mode for this chat with ${bot.name}",
        ) { pickingReasoning = true }
        StripChip(Ico.Bars, "${compact(bot.usageSinceReset.totalTokens)} tokens since reset · ${compact(bot.usageAllTime.totalTokens)} all time",
            Tone.Neutral, "${bot.name}'s token counter") { vm.openSettings(bot.id); vm.openSection(Section.Usage) }
    }
}
