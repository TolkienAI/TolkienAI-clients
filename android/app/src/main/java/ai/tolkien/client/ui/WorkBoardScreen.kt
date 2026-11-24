package ai.tolkien.client.ui

import ai.tolkien.client.AppViewModel
import ai.tolkien.client.crew.WorkBoardBuilder
import ai.tolkien.client.crew.WorkBoardCard
import ai.tolkien.client.crew.WorkBoardLaneKind
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.FilterChip
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp

/**
 * Work Board: crew tasks and review queue organized into To do / Working / Review / Done lanes.
 * Small-screen friendly: lane tabs + bot filter chips so every lane reads cleanly on a phone.
 */
@Composable
fun WorkBoardScreen(vm: AppViewModel) {
    val cs = MaterialTheme.colorScheme
    var selectedLaneName by rememberSaveable { mutableStateOf(WorkBoardLaneKind.Working.name) }
    var filterBotId by rememberSaveable { mutableStateOf<String?>(null) }

    LaunchedEffect(Unit) { vm.refreshWorkBoard() }

    val snapshot = WorkBoardBuilder.build(
        bots = vm.crew.bots,
        tasksByBot = vm.crew.tasksByBot,
        reviewQueue = vm.crew.review,
        filterBotId = filterBotId,
    )
    val selectedKind = runCatching { WorkBoardLaneKind.valueOf(selectedLaneName) }.getOrDefault(WorkBoardLaneKind.Working)
    val activeLane = snapshot.lane(selectedKind)

    Column(Modifier.fillMaxSize().padding(horizontal = 16.dp, vertical = 12.dp)) {
        Row(
            Modifier.fillMaxWidth(),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.SpaceBetween,
        ) {
            Column(Modifier.weight(1f)) {
                Text("Work Board", style = MaterialTheme.typography.titleLarge)
                Text(
                    "${snapshot.lane(WorkBoardLaneKind.ToDo).count} to do \u00b7 " +
                        "${snapshot.lane(WorkBoardLaneKind.Working).count} working \u00b7 " +
                        "${snapshot.lane(WorkBoardLaneKind.Review).count} review \u00b7 " +
                        "${snapshot.lane(WorkBoardLaneKind.Done).count} done",
                    style = MaterialTheme.typography.bodySmall,
                    color = cs.onSurfaceVariant,
                )
            }
            TextButton(onClick = { vm.refreshWorkBoard() }) { Text("Refresh") }
        }

        Spacer(Modifier.height(8.dp))

        // Lane selector strip
        Row(
            Modifier.fillMaxWidth().horizontalScroll(rememberScrollState()),
            horizontalArrangement = Arrangement.spacedBy(8.dp),
        ) {
            snapshot.lanes.forEach { lane ->
                val selected = lane.kind == selectedKind
                FilterChip(
                    selected = selected,
                    onClick = { selectedLaneName = lane.kind.name },
                    label = { Text("${lane.title} (${lane.count})") },
                )
            }
        }

        // Bot filter strip
        val nonChiefBots = vm.crew.bots.filter { !it.isChief }
        if (nonChiefBots.isNotEmpty()) {
            Spacer(Modifier.height(6.dp))
            Row(
                Modifier.fillMaxWidth().horizontalScroll(rememberScrollState()),
                horizontalArrangement = Arrangement.spacedBy(6.dp),
            ) {
                FilterChip(
                    selected = filterBotId == null,
                    onClick = { filterBotId = null },
                    label = { Text("All bots") },
                )
                nonChiefBots.forEach { bot ->
                    FilterChip(
                        selected = filterBotId.equals(bot.id, ignoreCase = true),
                        onClick = { filterBotId = if (filterBotId.equals(bot.id, ignoreCase = true)) null else bot.id },
                        label = { Text(bot.name) },
                    )
                }
            }
        }

        Spacer(Modifier.height(10.dp))

        if (activeLane.cards.isEmpty()) {
            Notice(activeLane.title, activeLane.emptyHint)
        } else {
            LazyColumn(
                Modifier.fillMaxSize(),
                verticalArrangement = Arrangement.spacedBy(10.dp),
            ) {
                items(activeLane.cards, key = { it.id }) { card ->
                    WorkBoardCardItem(
                        card = card,
                        onOpen = {
                            if (card.botId.equals("chief", ignoreCase = true)) {
                                vm.openChief()
                            } else if (card.botId.isNotBlank()) {
                                vm.openBotAndThread(card.botId, card.threadId)
                            }
                        },
                        onApprove = { card.approvalId?.let { vm.decide(it, approve = true) } },
                        onDeny = { card.approvalId?.let { vm.decide(it, approve = false) } },
                    )
                }
            }
        }
    }
}

@Composable
private fun WorkBoardCardItem(
    card: WorkBoardCard,
    onOpen: () -> Unit,
    onApprove: () -> Unit,
    onDeny: () -> Unit,
) {
    val cs = MaterialTheme.colorScheme
    val borderColor = when {
        card.lane == WorkBoardLaneKind.Review -> cs.tertiary
        card.lane == WorkBoardLaneKind.Working -> cs.primary
        card.isFailed -> cs.error
        else -> cs.outlineVariant
    }
    Surface(
        color = cs.surfaceContainer,
        shape = MaterialTheme.shapes.large,
        border = BorderStroke(1.dp, borderColor),
        modifier = Modifier.fillMaxWidth(),
    ) {
        Column(Modifier.padding(14.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
            Row(
                Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically,
            ) {
                Text(
                    card.botName,
                    style = MaterialTheme.typography.labelMedium,
                    color = cs.onSurfaceVariant,
                    fontWeight = FontWeight.SemiBold,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis,
                )
                Pill(
                    card.statusLabel,
                    when {
                        card.lane == WorkBoardLaneKind.Review -> Tone.Warn
                        card.lane == WorkBoardLaneKind.Working -> Tone.Ok
                        card.isFailed -> Tone.Bad
                        else -> Tone.Neutral
                    },
                )
            }
            Text(card.title, style = MaterialTheme.typography.titleSmall, fontWeight = FontWeight.SemiBold)
            if (card.subtitle.isNotBlank()) {
                Text(card.subtitle, style = MaterialTheme.typography.bodySmall, color = cs.onSurfaceVariant)
            }
            if (card.timeLabel.isNotBlank()) {
                Text(card.timeLabel, style = MaterialTheme.typography.labelSmall, color = cs.onSurfaceVariant)
            }
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                if (card.isApproval) {
                    Button(onClick = onApprove) { Text("Approve") }
                    OutlinedButton(
                        onClick = onDeny,
                        colors = ButtonDefaults.outlinedButtonColors(contentColor = cs.error),
                    ) { Text("Deny") }
                }
                if (card.botId.isNotBlank()) {
                    TextButton(onClick = onOpen) { Text("Open") }
                }
            }
        }
    }
}
