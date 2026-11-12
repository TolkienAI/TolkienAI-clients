package ai.tolkien.client.ui

import ai.tolkien.client.AppViewModel
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.material3.Button
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp
import kotlinx.coroutines.delay

@Composable
fun ChatScreen(vm: AppViewModel) {
    var draft by rememberSaveable { mutableStateOf("") }
    val listState = rememberLazyListState()
    LaunchedEffect(vm.chat.size) { if (vm.chat.isNotEmpty()) listState.animateScrollToItem(vm.chat.size - 1) }
    // A turn can be waiting on an approval: keep the inbox badge fresh while it runs.
    LaunchedEffect(vm.sending) { while (vm.sending) { vm.refreshApprovals(quiet = true); delay(5_000) } }

    Column(Modifier.fillMaxSize().imePadding()) {
        LazyColumn(Modifier.weight(1f).fillMaxWidth().padding(horizontal = 12.dp), state = listState,
            verticalArrangement = Arrangement.spacedBy(8.dp)) {
            if (vm.chat.isEmpty()) item { Text("Say something to TolkienAI.", Modifier.padding(top = 24.dp)) }
            items(vm.chat) { line ->
                Row(Modifier.fillMaxWidth(),
                    horizontalArrangement = if (line.fromOwner) Arrangement.End else Arrangement.Start) {
                    Surface(
                        color = if (line.fromOwner) MaterialTheme.colorScheme.primaryContainer
                        else MaterialTheme.colorScheme.surfaceVariant,
                        shape = MaterialTheme.shapes.medium, modifier = Modifier.widthIn(max = 320.dp)) {
                        SelectionContainer {
                            Column(Modifier.padding(10.dp)) {
                                Text(line.text)
                                if (line.footer.isNotEmpty()) Text(line.footer, style = MaterialTheme.typography.labelSmall)
                            }
                        }
                    }
                }
            }
            if (vm.sending) item { Text("Thinking… (check Approvals if this takes long)", style = MaterialTheme.typography.labelMedium) }
        }
        Row(Modifier.fillMaxWidth().padding(8.dp), verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            OutlinedTextField(draft, { draft = it }, Modifier.weight(1f), placeholder = { Text("Message") }, maxLines = 5)
            Button(onClick = { vm.send(draft); draft = "" }, enabled = !vm.sending && draft.isNotBlank()) { Text("Send") }
        }
    }
}
