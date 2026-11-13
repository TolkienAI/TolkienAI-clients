package ai.tolkien.client.ui

import ai.tolkien.client.AppViewModel
import ai.tolkien.client.api.BrainStatus
import ai.tolkien.client.api.Bucket
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp

@OptIn(ExperimentalLayoutApi::class)
@Composable
fun StatusScreen(vm: AppViewModel) {
    LaunchedEffect(Unit) { vm.refreshStatus(quiet = vm.status != null) }
    val s = vm.status
    val cs = MaterialTheme.colorScheme
    if (s == null) {
        Box(Modifier.fillMaxSize(), contentAlignment = Alignment.Center) {
            if (vm.statusError != null) {
                EmptyState(Illustration.Status, "Can't reach TolkienAI", vm.statusError ?: "") {
                    Spacer(Modifier.size(12.dp))
                    OutlinedButton({ vm.refreshStatus() }) { Text("Try again") }
                }
            } else CircularProgressIndicator()
        }
        return
    }
    LazyColumn(Modifier.fillMaxSize(), contentPadding = ScreenPadding, verticalArrangement = Arrangement.spacedBy(12.dp)) {
        item {
            Panel(Modifier.fillMaxWidth()) {
                Box {
                    Constellation(Modifier.matchParentSize())
                    Row(Modifier.padding(16.dp), verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(14.dp)) {
                        BrandMark(56.dp, spinning = true)
                        Column(Modifier.weight(1f)) {
                            Text("TolkienAI ${s.version}", style = MaterialTheme.typography.titleLarge)
                            Text("since ${s.startedAt.take(16).replace('T', ' ')}", color = cs.onSurfaceVariant,
                                style = MaterialTheme.typography.bodySmall)
                        }
                        Pill(if (vm.statusError == null) "online" else "stale", if (vm.statusError == null) Tone.Ok else Tone.Warn, dot = true)
                    }
                }
            }
        }
        item { SectionLabel("Brains · default ${s.defaultBrain}") }
        items(s.brains.size) { BrainRow(s.brains[it], s.brains[it].name == s.defaultBrain) }
        item { SectionLabel("Guard rails") }
        item {
            Panel(Modifier.fillMaxWidth()) {
                Column(Modifier.padding(14.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
                    FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                        Pill("commands ${s.commandPolicy.lowercase()}", Tone.Accent)
                        Pill("${s.approvalsPending} waiting for approval", if (s.approvalsPending > 0) Tone.Warn else Tone.Neutral)
                        Pill("${s.pairedNodes} paired device${if (s.pairedNodes == 1) "" else "s"}", Tone.Neutral)
                    }
                    Text("Doors", color = cs.onSurfaceVariant, style = MaterialTheme.typography.labelSmall)
                    FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                        s.doors.forEach { (name, on) -> Pill(name.replace('_', ' '), if (on) Tone.Ok else Tone.Neutral, dot = true) }
                    }
                }
            }
        }
        item { SectionLabel("Token counter · since reset") }
        item { UsageRow(s.sinceReset) }
        item { SectionLabel("Token counter · all time") }
        item { UsageRow(s.allTime) }
        item {
            OutlinedButton({ vm.refreshStatus() }, Modifier.fillMaxWidth(), enabled = !vm.busy) {
                Text(if (vm.busy) "Refreshing…" else "Refresh")
            }
        }
    }
}

@Composable
private fun UsageRow(b: Bucket) {
    Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(10.dp)) {
        StatTile("turns", "%,d".format(b.turns), Modifier.weight(1f))
        StatTile("tokens", compact(b.totalTokens), Modifier.weight(1f))
        StatTile("est. cost", "$%.2f".format(b.estCostUsd), Modifier.weight(1f))
    }
}

internal fun compact(n: Long): String = when {
    n >= 1_000_000 -> "%.1fM".format(n / 1_000_000.0)
    n >= 10_000 -> "%.1fk".format(n / 1_000.0)
    else -> "%,d".format(n)
}

@Composable
private fun BrainRow(b: BrainStatus, isDefault: Boolean) {
    val cs = MaterialTheme.colorScheme
    Panel(Modifier.fillMaxWidth()) {
        Column(Modifier.padding(14.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Column(Modifier.weight(1f)) {
                    Text(b.label.ifBlank { b.name }, style = MaterialTheme.typography.titleMedium)
                    Text(listOf(b.kind, b.model).filter { it.isNotBlank() }.joinToString(" · "),
                        color = cs.onSurfaceVariant, style = MaterialTheme.typography.bodySmall)
                }
                // Anything other than "ready" is shown verbatim, with the server's own words.
                Pill(b.state.ifBlank { "unknown" }, if (b.ready) Tone.Ok else Tone.Warn, dot = true)
            }
            if (b.detail.isNotBlank()) Text(b.detail, style = MaterialTheme.typography.bodySmall, color = cs.onSurfaceVariant)
            if (b.ownerAction.isNotBlank()) Text(b.ownerAction, style = MaterialTheme.typography.bodySmall, color = cs.tertiary)
        }
    }
}
