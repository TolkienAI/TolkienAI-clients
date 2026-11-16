package ai.tolkien.client.ui

import ai.tolkien.client.AppViewModel
import ai.tolkien.client.NewSheet
import ai.tolkien.client.Screen
import ai.tolkien.client.api.Bot
import ai.tolkien.client.crew.Departments
import ai.tolkien.client.crew.Team
import ai.tolkien.client.crew.TeamCard
import ai.tolkien.client.crew.Transcript
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp

// ---------------------------------------------------------------- home: the team list

/** Home once paired: every bot as a card, the chief first. */
@Composable
fun TeamScreen(vm: AppViewModel) {
    val crew = vm.crew
    val cards = crew.teamCards
    LazyColumn(Modifier.fillMaxSize(), contentPadding = ScreenPadding, verticalArrangement = Arrangement.spacedBy(10.dp)) {
        item {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Text("Your team", style = MaterialTheme.typography.headlineMedium, modifier = Modifier.weight(1f))
                val bots = cards.count { !it.isChief }
                Pill(if (bots == 0) "the chief" else "the chief + $bots bot${if (bots == 1) "" else "s"}", Tone.Neutral)
            }
        }
        if (!crew.loaded && cards.isEmpty()) item { Text("Reading the team…", color = MaterialTheme.colorScheme.onSurfaceVariant) }
        items(cards, key = { it.id }) { card -> TeamCardRow(card) { vm.openBot(card.id) } }
        if (crew.loaded && !crew.crewAvailable) item {
            Notice("This service is older than 0.5.0, so it has no crew yet.",
                "You can talk to the chief as before. Bots, tasks and the review bar need TolkienAI 0.5.0 or newer on the server.")
        } else if (crew.loaded && cards.none { !it.isChief }) item {
            Notice("No bots yet — the team is yours to build.",
                "TolkienAI ships with no built-in bots. Tap + New to make your first one: give it a name, a job, and a personality in your own words.")
        }
        item { Spacer(Modifier.height(4.dp)) }
    }
}

@Composable
private fun Notice(title: String, body: String) {
    val cs = MaterialTheme.colorScheme
    Surface(color = cs.surfaceContainerLow, shape = MaterialTheme.shapes.large, border = BorderStroke(1.dp, cs.outlineVariant),
        modifier = Modifier.fillMaxWidth()) {
        Column(Modifier.padding(18.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
            Text(title, style = MaterialTheme.typography.titleMedium)
            Text(body, color = cs.onSurfaceVariant, style = MaterialTheme.typography.bodyMedium)
        }
    }
}

/** One bot: avatar drawn in code, name, role tag, last-activity preview, thread count. */
@Composable
private fun TeamCardRow(card: TeamCard, onClick: () -> Unit) {
    val cs = MaterialTheme.colorScheme
    Surface(
        color = cs.surfaceContainer, shape = RoundedCornerShape(24.dp),
        border = BorderStroke(1.dp, if (card.needsYou) cs.tertiary else cs.outlineVariant),
        modifier = Modifier.fillMaxWidth().clip(RoundedCornerShape(24.dp)).clickable(onClick = onClick)
            .semantics { contentDescription = "bot ${card.name}" },
    ) {
        Row(Modifier.padding(14.dp), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(14.dp)) {
            BotAvatar(card.avatar, 54.dp, status = card.status)
            Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(4.dp)) {
                Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    // The name never gives way; a long role tag is the part that is cut short.
                    Text(card.name, style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.SemiBold, maxLines = 1)
                    Pill(card.roleTag, if (card.isChief) Tone.Accent else Tone.Neutral, Modifier.weight(1f, fill = false))
                }
                Text(card.preview, color = cs.onSurfaceVariant, style = MaterialTheme.typography.bodySmall, maxLines = 2,
                    overflow = TextOverflow.Ellipsis)
            }
            Column(horizontalAlignment = Alignment.End, verticalArrangement = Arrangement.spacedBy(6.dp)) {
                if (card.isChief) Text("chat", color = cs.onSurfaceVariant, style = MaterialTheme.typography.labelSmall)
                else Text("${card.threadCount} thread${if (card.threadCount == 1) "" else "s"}", color = cs.onSurfaceVariant,
                    style = MaterialTheme.typography.labelMedium)
                when {
                    card.needsYou -> Pill("needs you", Tone.Warn, dot = true)
                    card.status == "working" -> Pill("working", Tone.Ok, dot = true)
                    card.status == "queued" -> Pill("queued", Tone.Neutral, dot = true)
                }
            }
        }
    }
}

// ---------------------------------------------------------------- bottom bar

/** "To review" (pending approvals across the team, with a count) and "+ New" (a bot or a task). */
@Composable
fun BottomBar(vm: AppViewModel) {
    val cs = MaterialTheme.colorScheme
    val n = vm.crew.reviewCount
    Surface(color = cs.surfaceContainerLow) {
        Row(Modifier.fillMaxWidth().navigationBarsPadding().padding(horizontal = 14.dp, vertical = 10.dp),
            verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(12.dp)) {
            Surface(
                color = if (n > 0) cs.tertiaryContainer else cs.surfaceContainerHigh, shape = RoundedCornerShape(50),
                border = BorderStroke(1.dp, if (n > 0) cs.tertiary else cs.outlineVariant),
                modifier = Modifier.weight(1f).height(48.dp).clip(RoundedCornerShape(50)).clickable { vm.showReview(true) }
                    .semantics { contentDescription = "To review, $n waiting" },
            ) {
                Row(Modifier.padding(horizontal = 16.dp), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                    Icon(Ico.Shield, null, tint = if (n > 0) cs.tertiary else cs.onSurfaceVariant, modifier = Modifier.size(20.dp))
                    Text("To review", style = MaterialTheme.typography.titleSmall, color = if (n > 0) cs.tertiary else cs.onSurface,
                        modifier = Modifier.weight(1f))
                    Surface(color = if (n > 0) cs.tertiary else cs.surfaceContainerHighest, shape = CircleShape) {
                        Text("$n", Modifier.padding(horizontal = 9.dp, vertical = 2.dp), style = MaterialTheme.typography.labelLarge,
                            color = if (n > 0) cs.onTertiary else cs.onSurfaceVariant)
                    }
                }
            }
            Button({ vm.showNew(NewSheet.Choice) }, Modifier.height(48.dp), shape = RoundedCornerShape(50),
                contentPadding = androidx.compose.foundation.layout.PaddingValues(horizontal = 18.dp)) {
                Icon(Ico.Plus, null, modifier = Modifier.size(18.dp))
                Spacer(Modifier.width(6.dp))
                Text("New")
            }
        }
    }
}

// ---------------------------------------------------------------- sidebar

/** The drawer: search, the inbox grouped by the owner's groups, tools, and the owner at the bottom. */
@Composable
fun Sidebar(vm: AppViewModel, close: () -> Unit, onUnpair: () -> Unit) {
    val cs = MaterialTheme.colorScheme
    var query by rememberSaveable { mutableStateOf("") }
    val shown = Departments.search(vm.crew.bots, query)
    val departments = Departments.of(shown)
    Column(Modifier.fillMaxHeight().width(312.dp)) {
        Row(Modifier.padding(start = 18.dp, end = 18.dp, top = 18.dp, bottom = 12.dp), verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(10.dp)) {
            BrandMark(30.dp)
            Text("TolkienAI", style = MaterialTheme.typography.titleLarge)
        }
        OutlinedTextField(query, { query = it }, Modifier.fillMaxWidth().padding(horizontal = 14.dp), singleLine = true,
            placeholder = { Text("Search") }, leadingIcon = { Icon(Ico.Search, null, modifier = Modifier.size(18.dp)) },
            shape = RoundedCornerShape(14.dp))
        LazyColumn(Modifier.weight(1f), contentPadding = androidx.compose.foundation.layout.PaddingValues(vertical = 8.dp)) {
            item {
                SideRow(Ico.Inbox, "Inbox", selected = vm.screen == Screen.Team, bold = true) { vm.go(Screen.Team); close() }
            }
            departments.forEach { dept ->
                item(key = "d-${dept.title}") { SectionLabel(dept.title, Modifier.padding(start = 16.dp, top = 10.dp)) }
                items(dept.bots, key = { "b-${it.id}" }) { bot ->
                    SideBot(bot, selected = (vm.screen == Screen.Chief && bot.isChief) ||
                        ((vm.screen == Screen.Bot || vm.screen == Screen.Thread) && vm.crew.openBot?.bot?.id == bot.id)) {
                        vm.openBot(bot.id); close()
                    }
                }
            }
            if (shown.isEmpty()) item { Text("No bot matches that search.", Modifier.padding(18.dp), color = cs.onSurfaceVariant,
                style = MaterialTheme.typography.bodySmall) }
            item { SectionLabel("Tools", Modifier.padding(start = 16.dp, top = 16.dp)) }
            item { SideRow(Ico.Team, "Team map", vm.screen == Screen.TeamMap) { vm.go(Screen.TeamMap); close() } }
            item { SideRow(Ico.History, "Approvals History", vm.screen == Screen.History) { vm.go(Screen.History); close() } }
            item { SideRow(Ico.Slash, "Commands", vm.screen == Screen.Commands) { vm.go(Screen.Commands); close() } }
            item { SideRow(Ico.Shelf, "Library", vm.screen == Screen.Library) { vm.go(Screen.Library); close() } }
            item { SideRow(Ico.Clock, "Routines", vm.screen == Screen.Routines) { vm.go(Screen.Routines); close() } }
            item { SideRow(Ico.Spark, "Templates", vm.screen == Screen.Templates) { vm.go(Screen.Templates); close() } }
            item { SideRow(Ico.Status, "Status", vm.screen == Screen.Status) { vm.go(Screen.Status); close() } }
        }
        HorizontalDivider(color = cs.outlineVariant)
        // The owner
        Row(Modifier.fillMaxWidth().navigationBarsPadding().padding(start = 16.dp, end = 6.dp, top = 10.dp, bottom = 10.dp),
            verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
            Surface(color = cs.surfaceContainerHighest, shape = CircleShape, modifier = Modifier.size(38.dp)) {
                Box(contentAlignment = Alignment.Center) { Text("ET", color = cs.primary, style = MaterialTheme.typography.labelLarge) }
            }
            Column(Modifier.weight(1f)) {
                Text("Errin Tolkien", style = MaterialTheme.typography.titleSmall)
                Text("owner · this phone is ${vm.nodeId.ifBlank { "paired" }}", color = cs.onSurfaceVariant,
                    style = MaterialTheme.typography.labelSmall, maxLines = 1, overflow = TextOverflow.Ellipsis)
            }
            TextButton(onUnpair) { Text("Unpair", color = cs.error) }
        }
    }
}

@Composable
private fun SideRow(icon: ImageVector, label: String, selected: Boolean, bold: Boolean = false, onClick: () -> Unit) {
    val cs = MaterialTheme.colorScheme
    Surface(color = if (selected) cs.primaryContainer else androidx.compose.ui.graphics.Color.Transparent, shape = RoundedCornerShape(12.dp),
        modifier = Modifier.fillMaxWidth().padding(horizontal = 8.dp, vertical = 1.dp).clip(RoundedCornerShape(12.dp)).clickable(onClick = onClick)) {
        Row(Modifier.padding(horizontal = 12.dp, vertical = 11.dp), verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(12.dp)) {
            Icon(icon, null, tint = if (selected || bold) cs.onSurface else cs.onSurfaceVariant, modifier = Modifier.size(20.dp))
            Text(label, style = MaterialTheme.typography.bodyLarge, fontWeight = if (bold) FontWeight.SemiBold else null)
        }
    }
}

@Composable
private fun SideBot(bot: Bot, selected: Boolean, onClick: () -> Unit) {
    val cs = MaterialTheme.colorScheme
    Surface(color = if (selected) cs.primaryContainer else androidx.compose.ui.graphics.Color.Transparent, shape = RoundedCornerShape(12.dp),
        modifier = Modifier.fillMaxWidth().padding(horizontal = 8.dp, vertical = 1.dp).clip(RoundedCornerShape(12.dp)).clickable(onClick = onClick)) {
        Row(Modifier.padding(horizontal = 10.dp, vertical = 8.dp), verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(11.dp)) {
            BotAvatar(bot.avatar, 36.dp, status = bot.status)
            Column(Modifier.weight(1f)) {
                Text(bot.name, style = MaterialTheme.typography.titleSmall, maxLines = 1, overflow = TextOverflow.Ellipsis)
                Text(if (bot.isChief) "chief · ${Transcript.statusWord(bot.status)}" else "${bot.role.ifBlank { "bot" }} · ${Transcript.statusWord(bot.status)}",
                    color = if (bot.status == "waiting-review") cs.tertiary else cs.onSurfaceVariant, style = MaterialTheme.typography.labelSmall,
                    maxLines = 1, overflow = TextOverflow.Ellipsis)
            }
            if (!bot.isChief && bot.threadCount > 0) Text("${bot.threadCount}", color = cs.onSurfaceVariant, style = MaterialTheme.typography.labelMedium)
        }
    }
}

// ---------------------------------------------------------------- a bot's page: its threads

/** Tap a bot: its threads and tasks. Tap a thread: the chat. The box at the bottom starts a new thread. */
@Composable
fun BotPage(vm: AppViewModel) {
    val detail = vm.crew.openBot ?: return
    val cs = MaterialTheme.colorScheme
    val bot = detail.bot
    Column(Modifier.fillMaxSize()) {
        LazyColumn(Modifier.weight(1f), contentPadding = ScreenPadding, verticalArrangement = Arrangement.spacedBy(10.dp)) {
            item {
                Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    Text("Threads", style = MaterialTheme.typography.titleLarge, modifier = Modifier.weight(1f))
                    Pill("${bot.tasks.open} open · ${bot.tasks.done} done" + if (bot.tasks.failed > 0) " · ${bot.tasks.failed} failed" else "", Tone.Neutral)
                }
            }
            if (detail.threads.isEmpty()) item {
                Notice("No threads yet.", "Give ${bot.name} its first task in the box below. Each task starts a thread; you can keep talking in it afterwards.")
            }
            items(detail.threads, key = { it.id }) { t ->
                Surface(color = cs.surfaceContainer, shape = MaterialTheme.shapes.large,
                    border = BorderStroke(1.dp, if (t.status == "waiting-review") cs.tertiary else cs.outlineVariant),
                    modifier = Modifier.fillMaxWidth().clip(MaterialTheme.shapes.large).clickable { vm.openThread(t.id) }
                        .semantics { contentDescription = "thread ${t.title}" }) {
                    Row(Modifier.padding(14.dp), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                        Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(3.dp)) {
                            Text(t.title, style = MaterialTheme.typography.titleSmall, maxLines = 2, overflow = TextOverflow.Ellipsis)
                            Text(Team.threadLine(t), color = if (t.status == "waiting-review") cs.tertiary else cs.onSurfaceVariant,
                                style = MaterialTheme.typography.labelSmall)
                            if (t.preview.isNotBlank()) Text(t.preview, color = cs.onSurfaceVariant, style = MaterialTheme.typography.bodySmall,
                                maxLines = 2, overflow = TextOverflow.Ellipsis)
                        }
                        Icon(Ico.ChevronRight, null, tint = cs.onSurfaceVariant, modifier = Modifier.size(20.dp))
                    }
                }
            }
        }
        Surface(color = cs.surfaceContainerLow) {
            Row(Modifier.fillMaxWidth().padding(horizontal = 14.dp, vertical = 10.dp), verticalAlignment = Alignment.CenterVertically) {
                Button({ vm.newThread() }, Modifier.fillMaxWidth().height(48.dp), shape = RoundedCornerShape(50),
                    colors = ButtonDefaults.filledTonalButtonColors()) {
                    Icon(Ico.Plus, null, modifier = Modifier.size(18.dp)); Spacer(Modifier.width(8.dp)); Text("New thread with ${bot.name}")
                }
            }
        }
    }
}

// ---------------------------------------------------------------- team map

/** Departments as cards holding their bots, the chief above them, and how work flows between them. */
@OptIn(ExperimentalLayoutApi::class)
@Composable
fun TeamMapScreen(vm: AppViewModel) {
    val cs = MaterialTheme.colorScheme
    val crew = vm.crew
    val chief = crew.chief
    val departments = crew.departments.filter { d -> d.bots.any { !it.isChief } || d.group.isNotEmpty() }
    LazyColumn(Modifier.fillMaxSize(), contentPadding = ScreenPadding, horizontalAlignment = Alignment.CenterHorizontally) {
        item {
            Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                Column(Modifier.weight(1f)) {
                    Text("Team map", style = MaterialTheme.typography.headlineMedium)
                    Text("Your bots, their departments, and how the work flows.", color = cs.onSurfaceVariant, style = MaterialTheme.typography.bodySmall)
                }
                Button({ vm.showNew(NewSheet.NewBot()) }, shape = RoundedCornerShape(50),
                    modifier = Modifier.semantics { contentDescription = "Add a bot" }) {
                    Icon(Ico.Plus, null, modifier = Modifier.size(16.dp)); Spacer(Modifier.width(6.dp)); Text("Add")
                }
            }
            Spacer(Modifier.height(14.dp))
        }
        if (chief != null) item {
            Surface(color = cs.primaryContainer, shape = RoundedCornerShape(22.dp), border = BorderStroke(1.dp, cs.primary.copy(alpha = 0.6f)),
                modifier = Modifier.clip(RoundedCornerShape(22.dp)).clickable { vm.openChief() }) {
                Row(Modifier.padding(horizontal = 18.dp, vertical = 12.dp), verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                    BotAvatar(chief.avatar, 44.dp, status = chief.status)
                    Column(Modifier.weight(1f, fill = false)) {
                        Text(chief.name, style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.SemiBold)
                        Text("the chief · hands out the work", color = cs.onSurfaceVariant, style = MaterialTheme.typography.labelSmall,
                            maxLines = 1, overflow = TextOverflow.Ellipsis)
                    }
                    Pill(chief.brainEffective.ifBlank { "brain" }, Tone.Neutral)
                }
            }
        }
        if (departments.isEmpty()) item {
            Spacer(Modifier.height(16.dp))
            Notice("No departments yet.", "A department is just a group you name on a bot. Tap Add to make a bot and name its group — the card appears here.")
        }
        items(departments, key = { "map-${it.title}" }) { dept ->
            Flow(if (dept.group.isEmpty()) "hands work to" else "hands work to ${dept.title}")
            Surface(color = cs.surfaceContainerLow, shape = RoundedCornerShape(24.dp), border = BorderStroke(1.dp, cs.outlineVariant),
                modifier = Modifier.fillMaxWidth()) {
                Column(Modifier.padding(14.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Text(dept.title, style = MaterialTheme.typography.titleMedium, modifier = Modifier.weight(1f))
                        Text("${dept.bots.count { !it.isChief }} bot(s)", color = cs.onSurfaceVariant, style = MaterialTheme.typography.labelSmall)
                        if (dept.group.isNotEmpty()) TextButton({ vm.showNew(NewSheet.NewBot(dept.group)) },
                            modifier = Modifier.semantics { contentDescription = "Add a bot to ${dept.title}" }) { Text("+ Add") }
                    }
                    FlowRow(horizontalArrangement = Arrangement.spacedBy(10.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
                        dept.bots.filter { !it.isChief }.forEach { bot -> MapBot(bot) { vm.openBot(bot.id) } }
                    }
                }
            }
        }
        item { Spacer(Modifier.height(8.dp)) }
    }
}

/** The arrow between the chief and a department: who hands work to whom. */
@Composable
private fun Flow(label: String) {
    val cs = MaterialTheme.colorScheme
    Row(Modifier.padding(vertical = 4.dp), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        Canvas(Modifier.size(width = 18.dp, height = 34.dp)) {
            val x = size.width / 2
            drawLine(cs.primary, Offset(x, 0f), Offset(x, size.height - 3f), strokeWidth = 3f, cap = StrokeCap.Round)
            val head = Path().apply {
                moveTo(x - size.width * 0.38f, size.height * 0.68f); lineTo(x, size.height); lineTo(x + size.width * 0.38f, size.height * 0.68f)
            }
            drawPath(head, cs.primary, style = androidx.compose.ui.graphics.drawscope.Stroke(3f, cap = StrokeCap.Round))
        }
        Text(label, color = cs.onSurfaceVariant, style = MaterialTheme.typography.labelSmall)
    }
}

/** A bot on the map: avatar, name, role tag, model badge. */
@Composable
private fun MapBot(bot: Bot, onClick: () -> Unit) {
    val cs = MaterialTheme.colorScheme
    Surface(color = cs.surfaceContainer, shape = RoundedCornerShape(18.dp),
        border = BorderStroke(1.dp, if (bot.status == "waiting-review") cs.tertiary else cs.outlineVariant),
        modifier = Modifier.width(158.dp).clip(RoundedCornerShape(18.dp)).clickable(onClick = onClick)) {
        Column(Modifier.padding(12.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                BotAvatar(bot.avatar, 36.dp, status = bot.status)
                Text(bot.name, style = MaterialTheme.typography.titleSmall, maxLines = 1, overflow = TextOverflow.Ellipsis)
            }
            Text(bot.role.ifBlank { "no role yet" }, color = cs.onSurfaceVariant, style = MaterialTheme.typography.bodySmall, maxLines = 2,
                overflow = TextOverflow.Ellipsis)
            Pill(bot.brainEffective.ifBlank { "default brain" } + if (bot.brainKind == "abliterated") " · abliterated" else "",
                if (bot.brainKind == "abliterated") Tone.Warn else Tone.Neutral)
        }
    }
}

// ---------------------------------------------------------------- approvals history

/** Past decisions only. Anything still waiting lives in its chat and under "To review", never here. */
@Composable
fun ApprovalsHistoryScreen(vm: AppViewModel) {
    val cs = MaterialTheme.colorScheme
    val past = vm.crew.history
    val names = vm.crew.bots.associate { it.id to it.name }
    if (past.isEmpty()) {
        EmptyState(Illustration.Approvals, "No past decisions yet",
            "When you approve or deny something, it is kept here. Requests still waiting for you are in their chat and under To review.",
            Modifier.fillMaxSize())
        return
    }
    LazyColumn(Modifier.fillMaxSize(), contentPadding = ScreenPadding, verticalArrangement = Arrangement.spacedBy(12.dp)) {
        item {
            Text("Approvals History", style = MaterialTheme.typography.headlineMedium)
            Text("Past decisions only — ${past.size} so far.", color = cs.onSurfaceVariant, style = MaterialTheme.typography.bodySmall)
        }
        items(past, key = { it.id }) { a ->
            ApprovalCard(a, busy = true, decide = { _, _ -> },
                who = listOf(names[a.botId.ifBlank { "chief" }]?.let { "asked by $it" } ?: "", a.door.takeIf { it.isNotBlank() }?.let { "through $it" } ?: "")
                    .filter { it.isNotBlank() }.joinToString(" · "))
        }
    }
}
