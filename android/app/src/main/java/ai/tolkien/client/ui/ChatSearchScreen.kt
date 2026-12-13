package ai.tolkien.client.ui

import ai.tolkien.client.AppViewModel
import ai.tolkien.client.Screen
import ai.tolkien.client.api.ChatHit
import ai.tolkien.client.api.Room
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Modifier
import androidx.compose.ui.semantics.*
import androidx.compose.ui.unit.dp
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.delay

data class RoomMatch(val room: Room, val snippet: String)
data class ChatMatches(val chats: List<ChatHit>, val rooms: List<RoomMatch>, val roomsUnavailable: Boolean = false)

@Composable
fun ChatSearchScreen(vm: AppViewModel) {
    var query by rememberSaveable { mutableStateOf("") }
    val term = query.trim()
    var attempt by remember { mutableIntStateOf(0) }
    var results by remember(term, attempt) { mutableStateOf<ChatMatches?>(null) }
    var error by remember(term, attempt) { mutableStateOf(false) }
    LaunchedEffect(term, attempt) {
        if (term.isEmpty()) return@LaunchedEffect
        delay(275)
        try {
            results = vm.searchChatsAndRooms(term)
        } catch (e: CancellationException) {
            throw e
        } catch (e: Exception) {
            error = true
        }
    }
    Column(Modifier.fillMaxSize().padding(16.dp)) {
        OutlinedTextField(query, { query = it }, modifier = Modifier.fillMaxWidth(),
            singleLine = true, label = { Text("Search chats and rooms") })
        val matches = results
        val count = matches?.let { it.chats.size + it.rooms.size }
        val status = when {
            term.isEmpty() -> ""
            error -> "Couldn’t load search results."
            count == null -> "Searching…"
            count == 0 -> "No results for “$term”."
            count == 1 -> "1 result"
            else -> "$count results"
        }
        val summary = if (matches?.roomsUnavailable == true) "$status Rooms are unavailable." else status
        Text(summary, Modifier.padding(vertical = 8.dp).semantics { liveRegion = LiveRegionMode.Polite })
        if (error) TextButton(onClick = { attempt++ }) { Text("Retry") }
        if (matches != null) LazyColumn {
            items(matches.chats) { hit ->
                val botName = hit.bot?.let { vm.crew.bot(it)?.name ?: it }
                SearchRow(hit.title, listOfNotNull("Chat", botName).joinToString(" · "), hit.snippet) {
                    vm.openSearchChat(hit)
                }
            }
            items(matches.rooms) { hit ->
                SearchRow(hit.room.name, "Room · on this device", hit.snippet) {
                    vm.selectRoom(hit.room)
                    vm.go(Screen.Rooms)
                }
            }
        }
    }
    ViewerSheet(vm)
}

@Composable
private fun SearchRow(title: String, location: String, snippet: String, open: () -> Unit) {
    Column(Modifier.fillMaxWidth().clickable(onClick = open).padding(vertical = 12.dp)) {
        Text(title, style = MaterialTheme.typography.titleMedium)
        Text(location, style = MaterialTheme.typography.labelMedium)
        Text(snippet, maxLines = 3)
    }
}
