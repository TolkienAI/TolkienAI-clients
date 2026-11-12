package ai.tolkien.client.ui

import ai.tolkien.client.AppViewModel
import ai.tolkien.client.api.Approval
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.material3.Button
import androidx.compose.material3.Card
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.unit.dp
import kotlinx.coroutines.delay

@Composable
fun ApprovalsScreen(vm: AppViewModel) {
    // Poll while visible (contract: every 5 s, no push in v1). First load reports errors.
    LaunchedEffect(Unit) {
        vm.refreshApprovals()
        while (true) { delay(5_000); vm.refreshApprovals(quiet = true) }
    }
    LazyColumn(Modifier.fillMaxSize().padding(12.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
        if (vm.approvals.isEmpty()) item { Text("Nothing is waiting for you.") }
        items(vm.approvals, key = { it.id }) { ApprovalCard(it, vm.busy) { yes -> vm.decide(it.id, yes) } }
    }
}

@Composable
private fun ApprovalCard(a: Approval, busy: Boolean, decide: (Boolean) -> Unit) {
    Card(Modifier.fillMaxWidth()) {
        Column(Modifier.padding(12.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
            Text("${a.kind} · ${a.id}", style = MaterialTheme.typography.labelMedium)
            // The exact action, in full, always visible before the buttons.
            Text(a.action, fontFamily = FontFamily.Monospace)
            if (a.whyAsked.isNotEmpty()) Text("Why you are asked: ${a.whyAsked}")
            if (a.agentReason.isNotEmpty()) Text("The brain says (unverified): ${a.agentReason}")
            if (a.effects.isNotEmpty()) Text("How it would run: ${a.effects}")
            Text("Expires ${a.expiresAt} — no answer means no.", style = MaterialTheme.typography.labelSmall)
            Row(horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                OutlinedButton(onClick = { decide(false) }, enabled = !busy) { Text("Deny") }
                Button(onClick = { decide(true) }, enabled = !busy) { Text("Approve once") }
            }
        }
    }
}
