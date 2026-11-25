package ai.tolkien.client.ui

import ai.tolkien.client.crew.ChatItem
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp

/** Pure helpers for Android long-press chat actions (Reply, React, Pin, Fork). */
object ChatActionFormatter {
    val defaultEmojis: List<String> = listOf("\uD83D\uDC4D", "\u2764\uFE0F", "\uD83C\uDF89", "\uD83D\uDC40", "\uD83E\uDD14", "\u2705")

    fun snippet(text: String, maxChars: Int = 110): String {
        val clean = text.replace('\r', ' ').replace('\n', ' ').trim()
        return if (clean.length <= maxChars) clean else clean.take(maxChars - 1) + "\u2026"
    }

    fun decorateOutgoing(typed: String, replyWho: String?, replySnippet: String?, forkContext: String?): String {
        val trimmed = typed.trim()
        if (trimmed.isEmpty() || trimmed.startsWith("/")) return trimmed
        val parts = mutableListOf<String>()
        if (!forkContext.isNullOrBlank()) parts.add(forkContext.trim())
        if (!replySnippet.isNullOrBlank()) {
            val who = replyWho.orEmpty().ifBlank { "message" }
            parts.add("> $who: ${snippet(replySnippet, 140)}")
        }
        parts.add(trimmed)
        return parts.joinToString("\n\n")
    }

    fun buildForkContext(items: List<ChatItem>, targetKey: String, speakerName: String): String {
        val msgs = items.filterIsInstance<ChatItem.Message>()
        val idx = msgs.indexOfFirst { it.key == targetKey }
        if (idx < 0) return ""
        val slice = msgs.take(idx + 1).takeLast(6).map { m ->
            val who = if (m.fromOwner) "You" else speakerName
            "$who: ${snippet(m.text, 220)}"
        }
        return "Forked from earlier conversation:\n" + slice.joinToString("\n")
    }

    fun toggleReaction(current: Map<String, List<String>>, messageKey: String, emoji: String): Map<String, List<String>> {
        val next = current.toMutableMap()
        val list = next[messageKey]?.toMutableList() ?: mutableListOf()
        if (!list.remove(emoji)) list.add(emoji)
        if (list.isEmpty()) next.remove(messageKey) else next[messageKey] = list
        return next
    }

    fun togglePin(current: Set<String>, messageKey: String): Set<String> =
        if (messageKey in current) current - messageKey else current + messageKey
}

data class SheetAction(
    val label: String,
    val detail: String = "",
    val destructive: Boolean = false,
    val onClick: () -> Unit,
)

/** Reusable Material 3 bottom sheet shown on long-press across Android cards, threads, and approvals. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun LongPressSheet(
    title: String,
    subtitle: String = "",
    actions: List<SheetAction>,
    onDismiss: () -> Unit,
) {
    val cs = MaterialTheme.colorScheme
    ModalBottomSheet(onDismissRequest = onDismiss, containerColor = cs.surfaceContainer) {
        Column(Modifier.fillMaxWidth().padding(horizontal = 20.dp, vertical = 6.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
            Text(title, style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.SemiBold, maxLines = 1, overflow = TextOverflow.Ellipsis)
            if (subtitle.isNotBlank()) {
                Text(subtitle, color = cs.onSurfaceVariant, style = MaterialTheme.typography.bodySmall, maxLines = 2, overflow = TextOverflow.Ellipsis)
            }
            Spacer(Modifier.height(6.dp))
            HorizontalDivider(color = cs.outlineVariant)
            Spacer(Modifier.height(4.dp))
            actions.forEach { a ->
                Surface(
                    color = cs.surfaceContainer,
                    shape = RoundedCornerShape(14.dp),
                    modifier = Modifier.fillMaxWidth().clip(RoundedCornerShape(14.dp)).clickable {
                        onDismiss()
                        a.onClick()
                    },
                ) {
                    Column(Modifier.padding(horizontal = 12.dp, vertical = 12.dp)) {
                        Text(a.label, style = MaterialTheme.typography.bodyLarge, color = if (a.destructive) cs.error else cs.onSurface)
                        if (a.detail.isNotBlank()) {
                            Text(a.detail, style = MaterialTheme.typography.labelSmall, color = cs.onSurfaceVariant)
                        }
                    }
                }
            }
            Spacer(Modifier.height(16.dp))
        }
    }
}

/** Chat message long-press sheet: emoji reaction row + Reply, Pin/Unpin, Copy, Copy ID, Fork. */
@OptIn(ExperimentalMaterial3Api::class, ExperimentalLayoutApi::class)
@Composable
fun MessageLongPressSheet(
    who: String,
    message: ChatItem.Message,
    isPinned: Boolean,
    onReact: (String) -> Unit,
    onReply: () -> Unit,
    onTogglePin: () -> Unit,
    onCopyText: () -> Unit,
    onCopyId: () -> Unit,
    onFork: () -> Unit,
    isSpeaking: Boolean = false,
    onReadAloud: (() -> Unit)? = null,
    onStopSpeaking: (() -> Unit)? = null,
    onDismiss: () -> Unit,
) {
    val cs = MaterialTheme.colorScheme
    ModalBottomSheet(onDismissRequest = onDismiss, containerColor = cs.surfaceContainer) {
        Column(Modifier.fillMaxWidth().padding(horizontal = 20.dp, vertical = 6.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
            Text(who, style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.SemiBold)
            Text(ChatActionFormatter.snippet(message.text, 120), color = cs.onSurfaceVariant, style = MaterialTheme.typography.bodySmall, maxLines = 2, overflow = TextOverflow.Ellipsis)
            Spacer(Modifier.height(4.dp))
            FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                ChatActionFormatter.defaultEmojis.forEach { emoji ->
                    Surface(
                        color = cs.surfaceContainerHigh,
                        shape = RoundedCornerShape(50),
                        border = BorderStroke(1.dp, cs.outlineVariant),
                        modifier = Modifier.clip(RoundedCornerShape(50)).clickable {
                            onDismiss()
                            onReact(emoji)
                        },
                    ) {
                        Text(emoji, Modifier.padding(horizontal = 14.dp, vertical = 8.dp), style = MaterialTheme.typography.titleMedium)
                    }
                }
            }
            Spacer(Modifier.height(4.dp))
            HorizontalDivider(color = cs.outlineVariant)
            val actions = buildList {
                if (isSpeaking && onStopSpeaking != null) {
                    add(SheetAction("Stop reading aloud", "Stop speech playback", onClick = onStopSpeaking))
                } else if (onReadAloud != null && message.text.isNotBlank()) {
                    add(SheetAction("Read aloud", "Speak this message with Android text-to-speech", onClick = onReadAloud))
                }
                add(SheetAction("Reply", "Quote this message in your next reply", onClick = onReply))
                add(SheetAction(if (isPinned) "Unpin message" else "Pin message", "Keep important messages at the top of this chat", onClick = onTogglePin))
                add(SheetAction("Copy text", onClick = onCopyText))
                add(SheetAction("Copy message ID", message.key, onClick = onCopyId))
                add(SheetAction("Fork conversation", "Carry context up to this message into a fresh start", onClick = onFork))
            }
            actions.forEach { a ->
                Surface(
                    color = cs.surfaceContainer,
                    shape = RoundedCornerShape(14.dp),
                    modifier = Modifier.fillMaxWidth().clip(RoundedCornerShape(14.dp)).clickable {
                        onDismiss()
                        a.onClick()
                    },
                ) {
                    Column(Modifier.padding(horizontal = 12.dp, vertical = 11.dp)) {
                        Text(a.label, style = MaterialTheme.typography.bodyLarge, color = cs.onSurface)
                        if (a.detail.isNotBlank()) {
                            Text(a.detail, style = MaterialTheme.typography.labelSmall, color = cs.onSurfaceVariant, maxLines = 1, overflow = TextOverflow.Ellipsis)
                        }
                    }
                }
            }
            Spacer(Modifier.height(16.dp))
        }
    }
}
