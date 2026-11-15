package ai.tolkien.client.ui

import ai.tolkien.client.api.Approval
import ai.tolkien.client.crew.ChatItem
import ai.tolkien.client.crew.MentionHint
import ai.tolkien.client.crew.Times
import ai.tolkien.client.crew.Transcript
import androidx.compose.animation.core.RepeatMode
import androidx.compose.animation.core.animateFloat
import androidx.compose.animation.core.infiniteRepeatable
import androidx.compose.animation.core.rememberInfiniteTransition
import androidx.compose.animation.core.tween
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AssistChip
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.IconButtonDefaults
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.scale
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.TextRange
import androidx.compose.ui.text.input.KeyboardCapitalization
import androidx.compose.ui.text.input.TextFieldValue
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp

/** Who is on the other side of a chat pane: drawn beside each of its bubbles. */
data class Speaker(val name: String, val color: String, val glyph: String, val isChief: Boolean, val avatar: ai.tolkien.client.api.Avatar? = null)

/**
 * The chat pane, the same for the chief and for a bot's thread: bubbles with timestamps, approvals
 * inline where they were asked, the pending ones pinned above the composer, and the composer itself
 * (attachment and voice buttons, and the @ hint).
 */
@Composable
fun ChatPane(
    items: List<ChatItem>, pinned: List<Approval>, speaker: Speaker, thinking: Boolean, busy: Boolean, canSend: Boolean,
    placeholder: String, hint: String, onSend: (String) -> Unit, decide: (String, Boolean) -> Unit,
    mentionHints: (String) -> List<MentionHint> = { emptyList() },
    commandHints: (String) -> List<ai.tolkien.client.api.CustomCommand> = { emptyList() },
    /** A strip above the composer: the brain, private mode, the token counter. */
    strip: @Composable () -> Unit = {},
    empty: @Composable () -> Unit = {},
) {
    // A TextFieldValue, not a String: tapping an @ hint replaces the text and puts the cursor at its end,
    // which also tells the keyboard to drop whatever word it was still composing.
    var draft by rememberSaveable(stateSaver = TextFieldValue.Saver) { mutableStateOf(TextFieldValue("")) }
    val listState = rememberLazyListState()
    val count = items.size + if (thinking) 1 else 0
    LaunchedEffect(count, pinned.size) { if (count > 0) listState.animateScrollToItem(count - 1) }
    Column(Modifier.fillMaxSize()) {
        Box(Modifier.weight(1f).fillMaxWidth()) {
            if (count == 0) {
                Box(Modifier.fillMaxSize().verticalScroll(rememberScrollState()), contentAlignment = Alignment.Center) { empty() }
            } else {
                LazyColumn(Modifier.fillMaxSize(), state = listState, contentPadding = ScreenPadding,
                    verticalArrangement = Arrangement.spacedBy(10.dp)) {
                    items(items, key = { it.key }) { item ->
                        when (item) {
                            is ChatItem.Message -> Bubble(item, speaker)
                            is ChatItem.Working -> Thinking(speaker, Transcript.statusWord(item.status), item.note)
                            is ChatItem.Ask -> ApprovalCard(item.approval, busy, decide, Modifier.padding(horizontal = 4.dp))
                            is ChatItem.Note -> Text(item.text, Modifier.fillMaxWidth().padding(horizontal = 24.dp, vertical = 2.dp),
                                color = MaterialTheme.colorScheme.onSurfaceVariant, style = MaterialTheme.typography.bodySmall,
                                textAlign = TextAlign.Center)
                        }
                    }
                    if (thinking) item(key = "thinking") {
                        Thinking(speaker, if (pinned.isNotEmpty()) "waiting for your yes" else "thinking", "")
                    }
                }
            }
        }
        // Still waiting on the owner: always in reach, right above the composer.
        if (pinned.isNotEmpty()) {
            Column(Modifier.fillMaxWidth().heightIn(max = 260.dp).verticalScroll(rememberScrollState())
                .padding(horizontal = 12.dp, vertical = 4.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
                pinned.forEach { ApprovalCard(it, busy, decide, compact = true) }
            }
        }
        val commands = commandHints(draft.text)
        if (commands.isNotEmpty()) {
            Row(Modifier.fillMaxWidth().horizontalScroll(rememberScrollState()).padding(horizontal = 12.dp),
                horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                commands.forEach { c ->
                    AssistChip(onClick = { draft = TextFieldValue("/" + c.name + " ", TextRange(c.name.length + 2)) },
                        label = { Text("/${c.name}  ·  ${c.description}", maxLines = 1) })
                }
            }
        }
        strip()
        val hints = mentionHints(draft.text)
        if (hints.isNotEmpty()) {
            Row(Modifier.fillMaxWidth().horizontalScroll(rememberScrollState()).padding(horizontal = 12.dp),
                horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                hints.forEach { h ->
                    AssistChip(onClick = { draft = TextFieldValue(h.tag + " ", TextRange(h.tag.length + 1)) },
                        label = { Text("${h.tag}  ·  ${h.label}", maxLines = 1) })
                }
            }
        }
        Composer(draft, { draft = it }, canSend, placeholder, hint) { onSend(draft.text); draft = TextFieldValue("") }
    }
}

@Composable
private fun SpeakerMark(speaker: Speaker, modifier: Modifier = Modifier, spinning: Boolean = false) {
    val own = speaker.avatar?.takeIf { it.isMascot || it.hasImage }
    if (own != null) BotAvatar(own, 28.dp, modifier)
    else if (speaker.isChief) BrandMark(28.dp, modifier, spinning = spinning)
    else if (speaker.avatar != null) BotAvatar(speaker.avatar, 28.dp, modifier)
    else BotAvatar(speaker.color, speaker.glyph, 28.dp, modifier)
}

@Composable
private fun Bubble(m: ChatItem.Message, speaker: Speaker) {
    val cs = MaterialTheme.colorScheme
    val mine = m.fromOwner
    val time = if (m.epoch > 0) Times.short(m.epoch) else ""
    Row(Modifier.fillMaxWidth(), horizontalArrangement = if (mine) Arrangement.End else Arrangement.Start,
        verticalAlignment = Alignment.Top) {
        if (!mine) SpeakerMark(speaker, Modifier.padding(top = 4.dp, end = 8.dp))
        Column(horizontalAlignment = if (mine) Alignment.End else Alignment.Start, modifier = Modifier.widthIn(max = 320.dp)) {
            if (!mine && m.isReport) Pill(m.speaker.substringAfter("· ").ifBlank { "report" }, Tone.Accent, Modifier.padding(bottom = 4.dp))
            Surface(
                color = if (mine) cs.primaryContainer else if (m.isError) cs.errorContainer else cs.surfaceContainer,
                shape = RoundedCornerShape(topStart = 18.dp, topEnd = 18.dp,
                    bottomStart = if (mine) 18.dp else 4.dp, bottomEnd = if (mine) 4.dp else 18.dp),
                border = if (mine) null else BorderStroke(1.dp, if (m.isError) cs.error.copy(alpha = 0.5f) else cs.outlineVariant),
            ) {
                Column(Modifier.padding(horizontal = 14.dp, vertical = 10.dp)) {
                    SelectionContainer { Text(m.text, style = MaterialTheme.typography.bodyLarge) }
                    if (m.footer.isNotBlank()) {
                        Spacer(Modifier.size(6.dp))
                        Text(m.footer, color = cs.onSurfaceVariant, style = MaterialTheme.typography.labelSmall)
                    }
                }
            }
            if (time.isNotEmpty()) Text(time, Modifier.padding(top = 3.dp, start = 4.dp, end = 4.dp), color = cs.onSurfaceVariant,
                style = MaterialTheme.typography.labelSmall)
        }
    }
}

/** The three dots, with what the bot is doing right now beside them. */
@Composable
private fun Thinking(speaker: Speaker, status: String, note: String) {
    val cs = MaterialTheme.colorScheme
    val t = rememberInfiniteTransition(label = "dots")
    Row(verticalAlignment = Alignment.CenterVertically) {
        SpeakerMark(speaker, Modifier.padding(end = 8.dp), spinning = true)
        Surface(color = cs.surfaceContainer, shape = RoundedCornerShape(18.dp), border = BorderStroke(1.dp, cs.outlineVariant)) {
            Row(Modifier.padding(horizontal = 16.dp, vertical = 12.dp), horizontalArrangement = Arrangement.spacedBy(6.dp),
                verticalAlignment = Alignment.CenterVertically) {
                for (i in 0..2) {
                    val a = t.animateFloat(0.4f, 1f, infiniteRepeatable(tween(600, delayMillis = i * 160), RepeatMode.Reverse), label = "d$i").value
                    Box(Modifier.size(8.dp).scale(a).clip(CircleShape).background(cs.primary.copy(alpha = a), CircleShape))
                }
                Spacer(Modifier.size(4.dp))
                Column(Modifier.widthIn(max = 230.dp)) {
                    Text(status, color = if (status.startsWith("waiting")) cs.tertiary else cs.onSurfaceVariant,
                        style = MaterialTheme.typography.labelMedium)
                    if (note.isNotBlank()) Text(note, color = cs.onSurfaceVariant, style = MaterialTheme.typography.labelSmall, maxLines = 3)
                }
            }
        }
    }
}

@Composable
private fun Composer(text: TextFieldValue, onText: (TextFieldValue) -> Unit, canSend: Boolean, placeholder: String, hint: String, onSend: () -> Unit) {
    val cs = MaterialTheme.colorScheme
    // Attachments and voice are not something the service takes yet: the buttons say so when tapped.
    var notYet by rememberSaveable { mutableStateOf("") }
    Surface(color = cs.surfaceContainerLow, tonalElevation = 0.dp) {
        Column(Modifier.fillMaxWidth().padding(start = 6.dp, end = 12.dp, top = 8.dp, bottom = 8.dp)) {
            Row(verticalAlignment = Alignment.Bottom, horizontalArrangement = Arrangement.spacedBy(2.dp)) {
                IconButton({ notYet = "Attachments are not built yet — the service takes text only for now." },
                    Modifier.size(44.dp).semantics { contentDescription = "Attach a file (not available yet)" }) {
                    Icon(Ico.Attach, null, tint = cs.onSurfaceVariant)
                }
                OutlinedTextField(
                    value = text, onValueChange = { onText(it); notYet = "" }, modifier = Modifier.weight(1f),
                    placeholder = { Text(placeholder, maxLines = 1) }, maxLines = 5, shape = RoundedCornerShape(24.dp),
                    keyboardOptions = KeyboardOptions(capitalization = KeyboardCapitalization.Sentences, imeAction = ImeAction.Default),
                )
                IconButton({ notYet = "Voice is not built yet — it arrives with the voice door." },
                    Modifier.size(44.dp).semantics { contentDescription = "Voice (not available yet)" }) {
                    Icon(Ico.Mic, null, tint = cs.onSurfaceVariant)
                }
                IconButton(
                    onClick = onSend, enabled = text.text.isNotBlank() && canSend, modifier = Modifier.size(48.dp),
                    colors = IconButtonDefaults.filledIconButtonColors(
                        containerColor = cs.primary, contentColor = cs.onPrimary,
                        disabledContainerColor = cs.surfaceContainerHighest, disabledContentColor = cs.onSurfaceVariant),
                ) { Icon(Ico.Send, "Send") }
            }
            Text(notYet.ifBlank { hint }, Modifier.padding(start = 10.dp, top = 5.dp), color = if (notYet.isBlank()) cs.onSurfaceVariant else cs.tertiary,
                style = MaterialTheme.typography.labelSmall, maxLines = 2)
        }
    }
}
