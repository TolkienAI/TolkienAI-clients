package ai.tolkien.client.ui

import ai.tolkien.client.api.Approval
import ai.tolkien.client.crew.Transcript
import ai.tolkien.client.relay.PhoneApprovalPreview
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.combinedClickable
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.compose.ui.draw.clip
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.platform.LocalClipboardManager
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.text.AnnotatedString
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.State
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableLongStateOf
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.font.FontStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import kotlinx.coroutines.delay

/**
 * An approval request. There is no live "Approvals" tab: a request is shown inline in the chat where
 * it was asked (this card, in full), stays pinned above that chat's composer while it waits
 * ([compact]), and can be answered from the "To review" sheet. Once decided, the inline card stays
 * and says how it ended; the list of past decisions is Approvals History.
 *
 * Security Requirement 3: Before any SMS or Call approval, the owner sees the FULL SMS text and
 * recipient, or the FULL phone number to call, with zero truncation.
 */
@OptIn(ExperimentalFoundationApi::class)
@Composable
fun ApprovalCard(
    a: Approval, busy: Boolean, decide: (String, Boolean) -> Unit, modifier: Modifier = Modifier,
    compact: Boolean = false, who: String = "",
    onFeedback: (String) -> Unit = {},
) {
    val cs = MaterialTheme.colorScheme
    val haptics = LocalHapticFeedback.current
    val clipboard = LocalClipboardManager.current
    var showMenu by remember { mutableStateOf(false) }
    val now by produceNow()
    val leftS = if (a.pending && a.expiresEpoch > 0) (a.expiresEpoch - now / 1000.0).coerceAtLeast(0.0) else null
    val phonePreview = remember(a.id, a.kind, a.action) { PhoneApprovalPreview.parse(a) }
    if (showMenu) {
        LongPressSheet(
            title = a.kind.ifBlank { "Approval" }.replace('_', ' '),
            subtitle = a.action,
            actions = listOf(
                SheetAction("Copy action", "Copy the exact command or request") {
                    clipboard.setText(AnnotatedString(a.action))
                    onFeedback("Copied approval action")
                },
                SheetAction("Copy approval ID", a.id) {
                    clipboard.setText(AnnotatedString(a.id))
                    onFeedback("Copied approval ID")
                },
            ),
            onDismiss = { showMenu = false },
        )
    }
    Surface(
        modifier = modifier.fillMaxWidth().clip(MaterialTheme.shapes.large).combinedClickable(
            onClick = {},
            onLongClick = {
                haptics.performHapticFeedback(HapticFeedbackType.LongPress)
                showMenu = true
            },
            onLongClickLabel = "Approval actions",
        ),
        color = cs.surfaceContainer, shape = MaterialTheme.shapes.large,
        border = BorderStroke(1.dp, if (a.pending) cs.primary else cs.outlineVariant),
    ) {
        Column(Modifier.padding(if (compact) 12.dp else 16.dp), verticalArrangement = Arrangement.spacedBy(if (compact) 6.dp else 10.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                Pill(if (a.pending) "needs your yes" else "approval", if (a.pending) Tone.Accent else Tone.Neutral)
                Pill(a.kind.ifBlank { "action" }.replace('_', ' '), Tone.Neutral)
                Spacer(Modifier.weight(1f))
                if (leftS != null) Pill(clock(leftS), if (leftS < 60) Tone.Bad else Tone.Warn, dot = true)
            }
            if (who.isNotBlank()) Text(who, color = cs.onSurfaceVariant, style = MaterialTheme.typography.labelSmall)
            // Security Requirement 3: FULL SMS text + recipient, or FULL phone number to call, never truncated.
            if (phonePreview != null) {
                Surface(
                    color = cs.surfaceContainerLowest,
                    shape = MaterialTheme.shapes.medium,
                    border = BorderStroke(1.dp, cs.primary.copy(alpha = 0.6f)),
                    modifier = Modifier.fillMaxWidth(),
                ) {
                    Column(Modifier.padding(if (compact) 10.dp else 12.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
                        Text(phonePreview.headerNote, color = cs.tertiary, style = MaterialTheme.typography.labelSmall)
                        Text(
                            if (phonePreview.isSms) "RECIPIENT (FULL NUMBER)" else "NUMBER TO CALL (FULL)",
                            color = cs.onSurfaceVariant,
                            style = MaterialTheme.typography.labelSmall,
                        )
                        Text(phonePreview.recipient, fontFamily = Mono, style = MaterialTheme.typography.bodyMedium, fontWeight = FontWeight.SemiBold)
                        if (phonePreview.isSms) {
                            Text("FULL SMS MESSAGE", color = cs.onSurfaceVariant, style = MaterialTheme.typography.labelSmall)
                            Text(phonePreview.fullBody, style = MaterialTheme.typography.bodyMedium)
                        }
                    }
                }
            } else {
                // The exact action, in full: this is what the yes applies to.
                Surface(color = cs.surfaceContainerLowest, shape = MaterialTheme.shapes.medium,
                    border = BorderStroke(1.dp, cs.outlineVariant), modifier = Modifier.fillMaxWidth()) {
                    Text(a.action, Modifier.padding(if (compact) 10.dp else 12.dp), fontFamily = Mono, style = MaterialTheme.typography.bodyMedium)
                }
            }
            if (compact) {
                if (a.whyAsked.isNotBlank()) Text("Why you are asked: ${a.whyAsked}", color = cs.onSurfaceVariant,
                    style = MaterialTheme.typography.bodySmall, maxLines = 2, overflow = TextOverflow.Ellipsis)
            } else {
                if (a.whyAsked.isNotBlank()) Labeled("Why you are being asked", a.whyAsked)
                if (a.effects.isNotBlank()) Labeled("What it would do", a.effects)
                if (a.agentReason.isNotBlank()) Labeled("The brain says (unverified)", a.agentReason, italic = true)
                if (a.isBuildMerge && a.pending) Text("A yes hands the merge to its own service; the app will tell you if it cannot start.",
                    color = cs.tertiary, style = MaterialTheme.typography.bodySmall)
                if (leftS != null) LinearProgressIndicator(progress = { (leftS / 600.0).toFloat().coerceIn(0f, 1f) },
                    modifier = Modifier.fillMaxWidth().height(3.dp), trackColor = cs.outlineVariant)
            }
            if (a.pending) {
                Row(horizontalArrangement = Arrangement.spacedBy(10.dp), modifier = Modifier.fillMaxWidth()) {
                    OutlinedButton({ decide(a.id, false) }, Modifier.weight(1f).height(if (compact) 42.dp else 48.dp), enabled = !busy,
                        border = BorderStroke(1.dp, cs.error), colors = ButtonDefaults.outlinedButtonColors(contentColor = cs.error)) {
                        Text("Deny")
                    }
                    Button({ decide(a.id, true) }, Modifier.weight(1f).height(if (compact) 42.dp else 48.dp), enabled = !busy) { Text("Approve once") }
                }
                if (!compact) Text("One yes is for this exact action, once. No answer in time means no.  ·  ${a.id}",
                    color = cs.onSurfaceVariant, style = MaterialTheme.typography.labelSmall)
            } else {
                Text(Transcript.outcome(a), style = MaterialTheme.typography.labelLarge,
                    color = if (a.wasApproved) cs.primary else if (a.status == "denied") cs.error else cs.tertiary)
            }
        }
    }
}

@Composable
internal fun Labeled(label: String, text: String, italic: Boolean = false) {
    Column {
        Text(label, color = MaterialTheme.colorScheme.onSurfaceVariant, style = MaterialTheme.typography.labelSmall)
        Text(text, style = MaterialTheme.typography.bodyMedium, fontStyle = if (italic) FontStyle.Italic else null)
    }
}

/** Wall clock in ms, ticking once a second, for the expiry countdowns. */
@Composable
internal fun produceNow(): State<Long> {
    val state = remember { mutableLongStateOf(System.currentTimeMillis()) }
    LaunchedEffect(Unit) { while (true) { delay(1_000); state.longValue = System.currentTimeMillis() } }
    return state
}

internal fun clock(seconds: Double): String {
    val s = seconds.toInt()
    return "%d:%02d left".format(s / 60, s % 60)
}
