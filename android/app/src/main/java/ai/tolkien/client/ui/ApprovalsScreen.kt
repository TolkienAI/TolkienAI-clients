package ai.tolkien.client.ui

import ai.tolkien.client.AppViewModel
import ai.tolkien.client.api.Approval
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableLongStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp
import kotlinx.coroutines.delay

@Composable
fun ApprovalsScreen(vm: AppViewModel) {
    LaunchedEffect(Unit) { vm.refreshApprovals(quiet = true) }
    val pending = vm.approvals.filter { it.pending }
    if (pending.isEmpty()) {
        EmptyState(Illustration.Approvals, "Nothing waiting for you",
            "When a tool wants to do something that needs your yes, the exact action shows up here. " +
                "No answer in ten minutes means no.", Modifier.fillMaxSize())
        return
    }
    LazyColumn(Modifier.fillMaxSize(), contentPadding = ScreenPadding, verticalArrangement = Arrangement.spacedBy(12.dp)) {
        item { SectionLabel("${pending.size} waiting · one yes is for one exact action, once") }
        items(pending, key = { it.id }) { ApprovalCard(it, vm.busy, vm::decide) }
    }
}

@Composable
private fun ApprovalCard(a: Approval, busy: Boolean, decide: (String, Boolean) -> Unit) {
    val cs = MaterialTheme.colorScheme
    val now by produceNow()
    val leftS = if (a.expiresEpoch > 0) (a.expiresEpoch - now / 1000.0).coerceAtLeast(0.0) else null
    Panel(Modifier.fillMaxWidth()) {
        Column(Modifier.padding(16.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                Pill(a.kind.ifBlank { "action" }.replace('_', ' '), Tone.Accent)
                if (a.door.isNotBlank()) Pill(a.door, Tone.Neutral)
                Spacer(Modifier.weight(1f))
                if (leftS != null) Pill(clock(leftS), if (leftS < 60) Tone.Bad else Tone.Warn, dot = true)
            }
            Text("Wants to", color = cs.onSurfaceVariant, style = MaterialTheme.typography.labelSmall)
            // The exact action, in full: this is what the yes applies to.
            Surface(color = cs.surfaceContainerLowest, shape = MaterialTheme.shapes.medium,
                border = BorderStroke(1.dp, cs.outlineVariant), modifier = Modifier.fillMaxWidth()) {
                Text(a.action, Modifier.padding(12.dp), fontFamily = Mono, style = MaterialTheme.typography.bodyMedium)
            }
            if (a.whyAsked.isNotBlank()) Labeled("Why you are being asked", a.whyAsked)
            if (a.effects.isNotBlank()) Labeled("What it would do", a.effects)
            if (a.agentReason.isNotBlank()) Labeled("The brain says (unverified)", a.agentReason, italic = true)
            if (a.isBuildMerge) Text("A yes hands the merge to its own service; the app will tell you if it cannot start.",
                color = cs.tertiary, style = MaterialTheme.typography.bodySmall)
            if (leftS != null) LinearProgressIndicator(progress = { (leftS / 600.0).toFloat().coerceIn(0f, 1f) },
                modifier = Modifier.fillMaxWidth().height(3.dp), trackColor = cs.outlineVariant)
            Row(horizontalArrangement = Arrangement.spacedBy(10.dp), modifier = Modifier.fillMaxWidth()) {
                OutlinedButton({ decide(a.id, false) }, Modifier.weight(1f).height(48.dp), enabled = !busy,
                    border = BorderStroke(1.dp, cs.error), colors = ButtonDefaults.outlinedButtonColors(contentColor = cs.error)) {
                    Text("Deny")
                }
                Button({ decide(a.id, true) }, Modifier.weight(1f).height(48.dp), enabled = !busy) { Text("Approve once") }
            }
            Text(a.id, color = cs.onSurfaceVariant, style = MaterialTheme.typography.labelSmall, fontFamily = Mono)
        }
    }
}

@Composable
private fun Labeled(label: String, text: String, italic: Boolean = false) {
    Column {
        Text(label, color = MaterialTheme.colorScheme.onSurfaceVariant, style = MaterialTheme.typography.labelSmall)
        Text(text, style = MaterialTheme.typography.bodyMedium,
            fontStyle = if (italic) androidx.compose.ui.text.font.FontStyle.Italic else null)
    }
}

/** Wall clock in ms, ticking once a second, for the expiry countdowns. */
@Composable
private fun produceNow(): androidx.compose.runtime.State<Long> {
    val state = remember { androidx.compose.runtime.mutableLongStateOf(System.currentTimeMillis()) }
    LaunchedEffect(Unit) { while (true) { delay(1_000); state.longValue = System.currentTimeMillis() } }
    return androidx.compose.runtime.derivedStateOf { state.longValue }
}

internal fun clock(seconds: Double): String {
    val s = seconds.toInt()
    return "%d:%02d left".format(s / 60, s % 60)
}
