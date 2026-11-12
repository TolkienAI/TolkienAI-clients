package ai.tolkien.client.ui

import ai.tolkien.client.AppViewModel
import ai.tolkien.client.api.Bucket
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp

@Composable
fun StatusScreen(vm: AppViewModel) {
    LaunchedEffect(Unit) { vm.refreshStatus() }
    Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(16.dp),
        verticalArrangement = Arrangement.spacedBy(8.dp)) {
        Text("Connected to ${vm.baseUrl}", style = MaterialTheme.typography.labelMedium)
        val s = vm.status
        if (s == null) {
            Text(if (vm.busy) "Loading…" else "No status yet.")
        } else {
            Text("Service", style = MaterialTheme.typography.titleMedium)
            Text("Version ${s.version} · up since ${s.startedAt}")
            Text("Command policy ${s.commandPolicy} · ${s.approvalsPending} approval(s) waiting · ${s.pairedNodes} paired device(s)")
            Text("Brains", style = MaterialTheme.typography.titleMedium)
            s.brains.forEach { b ->
                Text("${b.name}${if (b.name == s.defaultBrain) " (default)" else ""}: ${b.state} — ${b.label} ${b.model}")
                if (b.detail.isNotEmpty()) Text(b.detail, style = MaterialTheme.typography.bodySmall)
                if (b.ownerAction.isNotEmpty()) Text("What to do: ${b.ownerAction}", style = MaterialTheme.typography.bodySmall)
            }
            Text("Token counter", style = MaterialTheme.typography.titleMedium)
            Text("Since reset: ${line(s.sinceReset)}")
            Text("All time: ${line(s.allTime)}")
            Text("Doors", style = MaterialTheme.typography.titleMedium)
            Text(s.doors.entries.joinToString { "${it.key}: ${if (it.value) "on" else "off"}" })
        }
        Button(onClick = vm::refreshStatus, enabled = !vm.busy) { Text("Refresh") }
        OutlinedButton(onClick = vm::unpair, enabled = !vm.busy) { Text("Unpair this phone") }
    }
}

private fun line(b: Bucket): String =
    "${b.turns} turns · ${b.inputTokens} in / ${b.outputTokens} out / ${b.totalTokens} total tokens · " +
        "est. $" + "%.4f".format(b.estCostUsd) +
        if (b.turnsUsageUnknown > 0) " · ${b.turnsUsageUnknown} turn(s) with unknown usage" else ""
