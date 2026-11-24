package ai.tolkien.client.ui

import ai.tolkien.client.AppViewModel
import ai.tolkien.client.settings.Load
import ai.tolkien.client.settings.missingNote
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.FilterChip
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import java.time.Duration

/** A settings page: the content scrolls, the main action stays pinned at the bottom in thumb reach. */
@Composable
fun SectionPage(
    modifier: Modifier = Modifier,
    action: (@Composable () -> Unit)? = null,
    content: @Composable ColumnScope.() -> Unit,
) {
    val cs = MaterialTheme.colorScheme
    Column(modifier.fillMaxSize()) {
        Column(Modifier.weight(1f).fillMaxWidth().verticalScroll(rememberScrollState()).padding(horizontal = 16.dp, vertical = 12.dp),
            verticalArrangement = Arrangement.spacedBy(14.dp), content = content)
        if (action != null) Surface(color = cs.surfaceContainerLow) {
            Box(Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 10.dp)) { action() }
        }
    }
}

/** The pinned Save: disabled until something changed, "Saving…" while it goes. */
@Composable
fun SaveBar(vm: AppViewModel, changed: Boolean, label: String = "Save", onSave: () -> Unit) {
    Button(onSave, Modifier.fillMaxWidth().height(50.dp), enabled = changed && !vm.working) {
        Text(when { vm.working -> "Saving…"; changed -> label; else -> "Nothing to save" })
    }
}

/** A titled card inside a settings page. */
@Composable
fun SettingCard(title: String, modifier: Modifier = Modifier, subtitle: String = "", trailing: @Composable () -> Unit = {},
         content: @Composable ColumnScope.() -> Unit) {
    val cs = MaterialTheme.colorScheme
    Surface(color = cs.surfaceContainer, shape = MaterialTheme.shapes.large, border = BorderStroke(1.dp, cs.outlineVariant),
        modifier = modifier.fillMaxWidth()) {
        Column(Modifier.padding(14.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Column(Modifier.weight(1f)) {
                    Text(title, style = MaterialTheme.typography.titleMedium)
                    if (subtitle.isNotBlank()) Text(subtitle, color = cs.onSurfaceVariant, style = MaterialTheme.typography.bodySmall)
                }
                trailing()
            }
            content()
        }
    }
}

@Composable
fun Faint(text: String, modifier: Modifier = Modifier) =
    Text(text, modifier, color = MaterialTheme.colorScheme.onSurfaceVariant, style = MaterialTheme.typography.bodySmall)

@Composable
fun Caps(text: String) =
    Text(text.uppercase(), color = MaterialTheme.colorScheme.onSurfaceVariant, style = MaterialTheme.typography.labelSmall,
        fontWeight = FontWeight.SemiBold)

/**
 * Draws a [Load]: a spinner while it reads, the honest empty state when the service has no such
 * endpoint, the service's words (and Try again) when it refused, and [content] when it is ready.
 */
@Composable
fun <T> Loaded(load: Load<T>, what: String, retry: () -> Unit, content: @Composable (T) -> Unit) {
    when (load) {
        is Load.Ready -> content(load.value)
        is Load.Missing -> Honest(what, missingNote(what, load.endpoint))
        is Load.Failed -> {
            Pill("could not read", Tone.Bad)
            Text(load.message, style = MaterialTheme.typography.bodyMedium)
            OutlinedButton(retry) { Text("Try again") }
        }
        else -> Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
            CircularProgressIndicator(Modifier.size(18.dp), strokeWidth = 2.dp)
            Faint("Reading from the service…")
        }
    }
}

/** An honest empty state: what is not there, and exactly why. Never stands in for real data. */
@Composable
fun Honest(title: String, why: String, icon: ImageVector = Ico.Lock) {
    val cs = MaterialTheme.colorScheme
    Surface(color = cs.surfaceContainerLow, shape = MaterialTheme.shapes.medium, border = BorderStroke(1.dp, cs.outlineVariant),
        modifier = Modifier.fillMaxWidth()) {
        Row(Modifier.padding(14.dp), horizontalArrangement = Arrangement.spacedBy(12.dp)) {
            Icon(icon, null, tint = cs.tertiary, modifier = Modifier.size(20.dp))
            Column(verticalArrangement = Arrangement.spacedBy(4.dp)) {
                Text("$title — not available", style = MaterialTheme.typography.titleSmall)
                Text(why, color = cs.onSurfaceVariant, style = MaterialTheme.typography.bodySmall)
            }
        }
    }
}

/** "Are you sure?" for anything that deletes or undoes. */
@Composable
fun ConfirmDialog(title: String, body: String, yes: String, onYes: () -> Unit, onNo: () -> Unit, extra: (@Composable () -> Unit)? = null) {
    val cs = MaterialTheme.colorScheme
    AlertDialog(onDismissRequest = onNo, title = { Text(title) },
        text = { Column(verticalArrangement = Arrangement.spacedBy(10.dp)) { Text(body); extra?.invoke() } },
        confirmButton = { TextButton({ onNo(); onYes() }) { Text(yes, color = cs.error) } },
        dismissButton = { TextButton(onNo) { Text("Cancel") } })
}

/** Pick one of the groups in use, or name a new one: a group exists as soon as a bot carries its name. */
@OptIn(ExperimentalLayoutApi::class)
@Composable
fun GroupPicker(group: String, existing: List<String>, onChange: (String) -> Unit) {
    OutlinedTextField(group, { if (it.length <= 40) onChange(it) }, Modifier.fillMaxWidth(), singleLine = true,
        label = { Text("Group — pick one below or name a new one") })
    if (existing.isNotEmpty()) FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        existing.forEach { g -> FilterChip(selected = g.equals(group.trim(), ignoreCase = true), onClick = { onChange(g) }, label = { Text(g) }) }
        FilterChip(selected = group.isBlank(), onClick = { onChange("") }, label = { Text("no group") })
    }
}

/** "389 B", "2.4 KB", "1.1 MB". */
fun bytes(n: Long): String = when {
    n <= 0 -> ""
    n < 1024 -> "$n B"
    n < 1024 * 1024 -> "%.1f KB".format(n / 1024.0)
    else -> "%.1f MB".format(n / (1024.0 * 1024))
}

/** "just now", "13 minutes ago", "3 days ago", or the date; "" when the time cannot be read. */
fun ago(iso: String, nowEpoch: Double = System.currentTimeMillis() / 1000.0): String {
    val e = ai.tolkien.client.crew.Times.epoch(iso)
    if (e == 0.0) return ""
    val d = Duration.ofSeconds((nowEpoch - e).toLong().coerceAtLeast(0))
    return when {
        d.toMinutes() < 1 -> "just now"
        d.toMinutes() < 60 -> "${d.toMinutes()} minute${if (d.toMinutes() == 1L) "" else "s"} ago"
        d.toHours() < 24 -> "${d.toHours()} hour${if (d.toHours() == 1L) "" else "s"} ago"
        d.toDays() < 30 -> "${d.toDays()} day${if (d.toDays() == 1L) "" else "s"} ago"
        else -> ai.tolkien.client.crew.Times.short(e)
    }
}

/** Size and age, joined; empty parts left out. */
fun sizeAge(size: Long, at: String): String = listOf(bytes(size), ago(at)).filter { it.isNotBlank() }.joinToString(" · ")

@Composable
fun CenterNote(text: String) = Box(Modifier.fillMaxSize().padding(32.dp), contentAlignment = Alignment.Center) { Faint(text) }
