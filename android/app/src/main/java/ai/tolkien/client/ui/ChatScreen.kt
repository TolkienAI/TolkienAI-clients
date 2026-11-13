package ai.tolkien.client.ui

import ai.tolkien.client.AppViewModel
import ai.tolkien.client.ChatLine
import androidx.compose.animation.core.RepeatMode
import androidx.compose.animation.core.animateFloat
import androidx.compose.animation.core.infiniteRepeatable
import androidx.compose.animation.core.rememberInfiniteTransition
import androidx.compose.animation.core.tween
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.AssistChip
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.IconButtonDefaults
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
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
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.scale
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardCapitalization
import androidx.compose.ui.unit.dp
import ai.tolkien.client.R

@Composable
fun ChatScreen(vm: AppViewModel, onReviewApprovals: () -> Unit) {
    var draft by rememberSaveable { mutableStateOf("") }
    val listState = rememberLazyListState()
    val cs = MaterialTheme.colorScheme
    LaunchedEffect(vm.chat.size, vm.sending) {
        val n = vm.chat.size + if (vm.sending) 1 else 0
        if (n > 0) listState.animateScrollToItem(n - 1)
    }
    vm.confirm?.let { c ->
        AlertDialog(
            onDismissRequest = vm::cancelConfirm,
            icon = { Icon(painterResource(R.drawable.ic_shield), null, tint = cs.tertiary) },
            title = { Text("This brain needs your confirmation") },
            text = { Text(c.warning) },
            confirmButton = { TextButton({ vm.send(c.text, confirmWarning = true) }) { Text("I understand, send") } },
            dismissButton = { TextButton(vm::cancelConfirm) { Text("Cancel") } },
        )
    }
    Column(Modifier.fillMaxSize()) {
        Box(Modifier.weight(1f).fillMaxWidth()) {
            if (vm.chat.isEmpty() && !vm.sending) {
                EmptyState(Illustration.Chat, "Ask TolkienAI anything",
                    "Same agent as the terminal and the web face: your allowlist, your approvals, your token counter.",
                    Modifier.align(Alignment.Center)) {
                    Spacer(Modifier.size(14.dp))
                    Column(horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(2.dp)) {
                        listOf("What can you do?", "Summarise how you are doing today").forEach { s ->
                            AssistChip(onClick = { vm.send(s) }, label = { Text(s) })
                        }
                    }
                }
            } else {
                LazyColumn(Modifier.fillMaxSize(), state = listState, contentPadding = ScreenPadding,
                    verticalArrangement = Arrangement.spacedBy(10.dp)) {
                    items(vm.chat) { Bubble(it) }
                    if (vm.sending) item { Thinking(vm.approvals.count { it.pending }, onReviewApprovals) }
                }
            }
        }
        Composer(draft, { draft = it }, vm.sending) { vm.send(draft); draft = "" }
    }
}

@Composable
private fun Bubble(line: ChatLine) {
    val cs = MaterialTheme.colorScheme
    val mine = line.fromOwner
    Row(Modifier.fillMaxWidth(), horizontalArrangement = if (mine) Arrangement.End else Arrangement.Start,
        verticalAlignment = Alignment.Top) {
        if (!mine) {
            BrandMark(26.dp, Modifier.padding(top = 4.dp, end = 8.dp))
        }
        Surface(
            color = if (mine) cs.primaryContainer else cs.surfaceContainer,
            shape = RoundedCornerShape(topStart = 18.dp, topEnd = 18.dp,
                bottomStart = if (mine) 18.dp else 4.dp, bottomEnd = if (mine) 4.dp else 18.dp),
            border = if (mine) null else androidx.compose.foundation.BorderStroke(1.dp, cs.outlineVariant),
            modifier = Modifier.widthIn(max = 320.dp),
        ) {
            Column(Modifier.padding(horizontal = 14.dp, vertical = 10.dp)) {
                SelectionContainer { Text(line.text, style = MaterialTheme.typography.bodyLarge) }
                if (line.footer.isNotBlank()) {
                    Spacer(Modifier.size(6.dp))
                    Text(line.footer, color = cs.onSurfaceVariant, style = MaterialTheme.typography.labelSmall)
                }
            }
        }
    }
}

@Composable
private fun Thinking(pendingApprovals: Int, onReview: () -> Unit) {
    val cs = MaterialTheme.colorScheme
    val t = rememberInfiniteTransition(label = "dots")
    Row(verticalAlignment = Alignment.CenterVertically) {
        BrandMark(26.dp, Modifier.padding(end = 8.dp), spinning = true)
        Surface(color = cs.surfaceContainer, shape = RoundedCornerShape(18.dp),
            border = androidx.compose.foundation.BorderStroke(1.dp, cs.outlineVariant)) {
            Row(Modifier.padding(horizontal = 16.dp, vertical = 14.dp), horizontalArrangement = Arrangement.spacedBy(6.dp),
                verticalAlignment = Alignment.CenterVertically) {
                for (i in 0..2) {
                    val a = t.animateFloat(0.4f, 1f, infiniteRepeatable(tween(600, delayMillis = i * 160), RepeatMode.Reverse), label = "d$i").value
                    Box(Modifier.size(8.dp).scale(a).clip(CircleShape).background(cs.primary.copy(alpha = a), CircleShape))
                }
                if (pendingApprovals > 0) {
                    Spacer(Modifier.size(6.dp))
                    TextButton(onClick = onReview) { Text("Waiting on your yes ($pendingApprovals)") }
                }
            }
        }
    }
}

@Composable
private fun Composer(text: String, onText: (String) -> Unit, sending: Boolean, onSend: () -> Unit) {
    val cs = MaterialTheme.colorScheme
    Surface(color = cs.surfaceContainerLow, tonalElevation = 0.dp) {
        Row(Modifier.fillMaxWidth().padding(horizontal = 12.dp, vertical = 10.dp), verticalAlignment = Alignment.Bottom,
            horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            OutlinedTextField(
                value = text, onValueChange = onText, modifier = Modifier.weight(1f),
                placeholder = { Text("Message TolkienAI") }, maxLines = 5, shape = RoundedCornerShape(24.dp),
                keyboardOptions = KeyboardOptions(capitalization = KeyboardCapitalization.Sentences, imeAction = ImeAction.Default),
            )
            IconButton(
                onClick = onSend, enabled = text.isNotBlank() && !sending,
                modifier = Modifier.size(52.dp),
                colors = IconButtonDefaults.filledIconButtonColors(
                    containerColor = cs.primary, contentColor = cs.onPrimary,
                    disabledContainerColor = cs.surfaceContainerHighest, disabledContentColor = cs.onSurfaceVariant),
            ) { Icon(painterResource(R.drawable.ic_send), "Send") }
        }
    }
}
