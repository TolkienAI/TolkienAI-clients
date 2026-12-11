package ai.tolkien.client.rooms

import ai.tolkien.client.api.ApiClient
import ai.tolkien.client.api.Room
import ai.tolkien.client.api.RoomMessageResult
import ai.tolkien.client.settings.Load

/** What the Rooms page draws. */
data class RoomsState(
    val list: Load<List<Room>> = Load.Idle,
    /** The room open in the editor/chat pane, or null when nothing is selected. */
    val selected: Room? = null,
    val sending: Boolean = false,
    /** Who answered the last message sent to [selected], and why — cleared on a new selection. */
    val lastResult: RoomMessageResult? = null,
    /** What was actually sent for [lastResult]: the server never echoes it back. */
    val lastSentText: String? = null,
    /** Past exchanges for [selected] kept on this phone (the server never reloads these); oldest first. */
    val history: List<RoomHistoryEntry> = emptyList(),
)

/**
 * The Rooms page's working parts: list, create, edit, delete a room, and send it a message. Plain
 * Kotlin like [ai.tolkien.client.templates.TemplatesController]; the view-model wraps it. Calls throw
 * ApiException except where caught to update [RoomsState.sending].
 */
class RoomsController(
    private val api: ApiClient,
    private val history: RoomHistory,
    private val token: () -> String,
    private val onChange: (RoomsState) -> Unit = {},
) {
    var state = RoomsState(); private set
    private fun set(next: RoomsState) { state = next; onChange(next) }

    suspend fun refresh() {
        if (state.list !is Load.Ready) set(state.copy(list = Load.Loading))
        set(state.copy(list = Load.of("GET /api/v1/rooms") { api.rooms(token()) }))
    }

    /** Open [room] in the editor/chat pane (null closes it). Clears the last send result. */
    fun select(room: Room?) { set(state.copy(selected = room, lastResult = null, lastSentText = null,
        history = room?.let { history.forRoom(it.id) } ?: emptyList())) }

    suspend fun create(name: String, members: List<String>, mode: String = "manual"): Room {
        val room = api.createRoom(token(), name, members, mode)
        refresh()
        set(state.copy(selected = room))
        return room
    }

    /** Send only what changed; a null argument leaves that field as it is on the server. */
    suspend fun edit(id: String, name: String? = null, members: List<String>? = null, mode: String? = null): Room {
        val room = api.editRoom(token(), id, name, members, mode)
        refresh()
        set(state.copy(selected = room))
        return room
    }

    suspend fun delete(id: String) {
        api.deleteRoom(token(), id)
        history.forget(id)
        refresh()
        if (state.selected?.id == id) set(state.copy(selected = null, history = emptyList()))
    }

    suspend fun send(id: String, text: String): RoomMessageResult {
        set(state.copy(sending = true))
        try {
            val result = api.sendRoomMessage(token(), id, text)
            history.append(id, RoomHistoryEntry(
                who = "${result.name} answered — ${formatHow(result.how)}",
                why = result.why,
                sentText = text,
                said = result.said,
                taskNote = result.task?.let { "Queued as a task for ${it.botName.ifBlank { result.name }} — status: ${it.status}" },
                sentAt = System.currentTimeMillis(),
            ))
            set(state.copy(sending = false, lastResult = result, lastSentText = text, history = history.forRoom(id)))
            return result
        } catch (e: Throwable) {
            set(state.copy(sending = false))
            throw e
        }
    }

    private fun formatHow(how: String) = when (how) {
        "mention" -> "named"
        "task" -> "/task"
        "auto" -> "auto pick"
        "lead" -> "the lead"
        else -> how
    }
}
