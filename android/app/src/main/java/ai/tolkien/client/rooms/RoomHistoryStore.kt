package ai.tolkien.client.rooms

import ai.tolkien.client.api.long
import ai.tolkien.client.api.optStr
import ai.tolkien.client.api.str
import android.content.Context
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive

/**
 * The service's room store only keeps metadata (name, members, mode) — not the message
 * exchanges sent through a room. After a force-stop/relaunch there's nothing server-side to
 * reload, so each phone keeps its own copy, keyed by room id. Mirrors TolkienAI.Windows's
 * RoomHistoryStore. No secrets.
 */
data class RoomHistoryEntry(
    val who: String, val why: String, val sentText: String, val said: String?,
    val taskNote: String?, val sentAt: Long,
)

interface RoomHistory {
    /** Past exchanges for one room, oldest first. Empty when none have been sent yet from this phone. */
    fun forRoom(roomId: String): List<RoomHistoryEntry>
    fun append(roomId: String, entry: RoomHistoryEntry)
    fun forget(roomId: String)
}

private const val MAX_PER_ROOM = 50

/** Backed by this phone's private preferences. */
class RoomHistoryStore(context: Context) : RoomHistory {
    private val prefs = context.applicationContext.getSharedPreferences("rooms_history", Context.MODE_PRIVATE)

    override fun forRoom(roomId: String): List<RoomHistoryEntry> {
        val raw = prefs.getString(roomId, null) ?: return emptyList()
        return try {
            (Json.parseToJsonElement(raw) as? JsonArray)?.mapNotNull { (it as? JsonObject)?.toEntry() } ?: emptyList()
        } catch (e: Exception) { emptyList() }
    }

    override fun append(roomId: String, entry: RoomHistoryEntry) {
        val next = (forRoom(roomId) + entry).takeLast(MAX_PER_ROOM)
        prefs.edit().putString(roomId, JsonArray(next.map { it.toJson() }).toString()).apply()
    }

    override fun forget(roomId: String) {
        prefs.edit().remove(roomId).apply()
    }

    private fun RoomHistoryEntry.toJson(): JsonObject = JsonObject(buildMap {
        put("who", JsonPrimitive(who))
        put("why", JsonPrimitive(why))
        put("sent_text", JsonPrimitive(sentText))
        said?.let { put("said", JsonPrimitive(it)) }
        taskNote?.let { put("task_note", JsonPrimitive(it)) }
        put("sent_at", JsonPrimitive(sentAt))
    })

    private fun JsonObject.toEntry() = RoomHistoryEntry(
        who = str("who"), why = str("why"), sentText = str("sent_text"),
        said = optStr("said"), taskNote = optStr("task_note"), sentAt = long("sent_at"),
    )
}

/** Pure-JVM in-memory history for unit tests. */
class InMemoryRoomHistory : RoomHistory {
    private val data = mutableMapOf<String, List<RoomHistoryEntry>>()
    override fun forRoom(roomId: String): List<RoomHistoryEntry> = data[roomId] ?: emptyList()
    override fun append(roomId: String, entry: RoomHistoryEntry) {
        data[roomId] = (forRoom(roomId) + entry).takeLast(MAX_PER_ROOM)
    }
    override fun forget(roomId: String) { data.remove(roomId) }
}
