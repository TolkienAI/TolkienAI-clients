package ai.tolkien.client.settings

import ai.tolkien.client.api.ApiClient
import ai.tolkien.client.api.Bot
import ai.tolkien.client.api.BotSettings
import ai.tolkien.client.api.BotUpdate
import ai.tolkien.client.api.BotUsage
import ai.tolkien.client.api.CustomCommand
import ai.tolkien.client.api.HistoryEntry
import ai.tolkien.client.api.HistoryMessage
import ai.tolkien.client.api.Library
import ai.tolkien.client.api.LibraryText
import ai.tolkien.client.api.LogList
import ai.tolkien.client.api.MemoryChange
import ai.tolkien.client.api.MemoryFile
import ai.tolkien.client.api.NodeInfo
import ai.tolkien.client.api.Routine
import ai.tolkien.client.api.RoutineList
import ai.tolkien.client.api.SkillImport
import ai.tolkien.client.api.SkillList
import ai.tolkien.client.api.botHistory
import ai.tolkien.client.api.botSettings
import ai.tolkien.client.api.botUsage
import ai.tolkien.client.api.commands
import ai.tolkien.client.api.consultBot
import ai.tolkien.client.api.createRoutine
import ai.tolkien.client.api.createTopic
import ai.tolkien.client.api.dailyLogs
import ai.tolkien.client.api.deleteCommand
import ai.tolkien.client.api.deleteRoutine
import ai.tolkien.client.api.runRoutine
import ai.tolkien.client.api.deleteSkill
import ai.tolkien.client.api.deleteTopic
import ai.tolkien.client.api.importSkills
import ai.tolkien.client.api.library
import ai.tolkien.client.api.libraryFile
import ai.tolkien.client.api.memory
import ai.tolkien.client.api.memoryChanges
import ai.tolkien.client.api.nodes
import ai.tolkien.client.api.removeAvatar
import ai.tolkien.client.api.routines
import ai.tolkien.client.api.saveBot
import ai.tolkien.client.api.saveCommand
import ai.tolkien.client.api.saveMemory
import ai.tolkien.client.api.saveTopic
import ai.tolkien.client.api.setRoutineEnabled
import ai.tolkien.client.api.setSkillEnabled
import ai.tolkien.client.api.skillText
import ai.tolkien.client.api.skills
import ai.tolkien.client.api.topic
import ai.tolkien.client.api.topics
import ai.tolkien.client.api.undoChange
import ai.tolkien.client.api.uploadAvatar

/** Where a section's numbers came from, when not its own endpoint. */
enum class Source { Endpoint, BotCard, Threads }

/** A read-only text the owner opened: a skill, a log, a library file, a past conversation. */
data class Viewer(val title: String, val meta: String, val body: Load<String>)

/** Everything the settings screens draw for the open bot, plus the owner's commands, library and routines. */
data class SettingsState(
    val botId: String = "",
    val settings: Load<BotSettings> = Load.Idle,
    val skills: Load<SkillList> = Load.Idle,
    val memory: Load<MemoryFile> = Load.Idle,
    val topics: Load<List<MemoryFile>> = Load.Idle,
    /** The topic file open in the editor. */
    val topic: Load<MemoryFile> = Load.Idle,
    val logs: Load<LogList> = Load.Idle,
    val changes: Load<List<MemoryChange>> = Load.Idle,
    val usage: Load<BotUsage> = Load.Idle,
    val usageSource: Source = Source.Endpoint,
    val history: Load<List<HistoryEntry>> = Load.Idle,
    val historySource: Source = Source.Endpoint,
    val commands: Load<List<CustomCommand>> = Load.Idle,
    val library: Load<Library> = Load.Idle,
    val routines: Load<RoutineList> = Load.Idle,
    val devices: Load<List<NodeInfo>> = Load.Idle,
    val viewer: Viewer? = null,
)

/**
 * Loads and saves a bot's settings. Plain Kotlin like [ai.tolkien.client.crew.CrewController]: the
 * view-model mirrors [state] into Compose and the tests drive this class against a fake service.
 * A save throws [ai.tolkien.client.api.ApiException] with the service's words (or an
 * IllegalArgumentException for a form the app refuses before sending); reads never throw except
 * for a 401 (the phone was unpaired) — they become [Load.Failed] or [Load.Missing].
 */
class SettingsController(
    private val api: ApiClient,
    private val token: () -> String,
    private val onChange: (SettingsState) -> Unit = {},
) {
    var state = SettingsState(); private set
    private fun set(next: SettingsState) { state = next; onChange(next) }
    private fun bot(id: String) = "/api/v1/bots/$id"

    /** Open a bot's settings: its settings are read at once, the rest as sections are opened. */
    suspend fun open(botId: String) {
        if (state.botId != botId) set(SettingsState(botId = botId, commands = state.commands, library = state.library,
            routines = state.routines, devices = state.devices))
        reloadSettings()
    }

    suspend fun reloadSettings() {
        val id = state.botId
        if (id.isEmpty()) return
        if (state.settings !is Load.Ready) set(state.copy(settings = Load.Loading))
        val s = Load.of(bot(id)) { api.botSettings(token(), id) }
        if (state.botId == id) set(state.copy(settings = s))
    }

    // ---- saving the bot ----

    suspend fun save(update: BotUpdate): BotSettings {
        val saved = api.saveBot(token(), state.botId, update)
        set(state.copy(settings = Load.Ready(saved)))
        return saved
    }

    /** A picture the app already cropped and shrunk; the service checks its type and size again. */
    suspend fun uploadPicture(bytes: ByteArray, maxBytes: Long): BotSettings {
        require(maxBytes <= 0 || bytes.size <= maxBytes) { "That picture is still too big after shrinking (${bytes.size} bytes; the service takes $maxBytes)." }
        val saved = api.uploadAvatar(token(), state.botId, bytes)
        set(state.copy(settings = Load.Ready(saved)))
        return saved
    }

    suspend fun removePicture(): BotSettings {
        val saved = api.removeAvatar(token(), state.botId)
        set(state.copy(settings = Load.Ready(saved)))
        return saved
    }

    // ---- skills ----

    suspend fun loadSkills() {
        val id = state.botId
        if (state.skills !is Load.Ready) set(state.copy(skills = Load.Loading))
        val s = Load.of("${bot(id)}/skills") { api.skills(token(), id) }
        if (state.botId == id) set(state.copy(skills = s))
    }

    suspend fun setSkill(name: String, enabled: Boolean) { api.setSkillEnabled(token(), state.botId, name, enabled); loadSkills() }

    suspend fun deleteSkill(name: String) { api.deleteSkill(token(), state.botId, name); loadSkills() }

    suspend fun importSkills(repo: String): SkillImport {
        val r = repo.trim()
        require(r.contains('/')) { "Give it as owner/repo, or paste the repository's github.com address." }
        val done = api.importSkills(token(), state.botId, r)
        loadSkills()
        return done
    }

    suspend fun viewSkill(name: String) {
        val id = state.botId
        set(state.copy(viewer = Viewer(name, "SKILL.md", Load.Loading)))
        val t = Load.of("${bot(id)}/skills/{name}") { api.skillText(token(), id, name) }
        set(state.copy(viewer = Viewer(name, "SKILL.md", t)))
    }

    // ---- memory ----

    suspend fun loadMemory() {
        val id = state.botId
        if (state.memory !is Load.Ready) set(state.copy(memory = Load.Loading))
        val m = Load.of("${bot(id)}/memory") { api.memory(token(), id) }
        val t = Load.of("${bot(id)}/memory/topics") { api.topics(token(), id) }
        val l = Load.of("${bot(id)}/memory/logs") { api.dailyLogs(token(), id) }
        val c = Load.of("${bot(id)}/memory/changes") { api.memoryChanges(token(), id) }
        if (state.botId == id) set(state.copy(memory = m, topics = t, logs = l, changes = c))
    }

    suspend fun saveMemory(text: String) { api.saveMemory(token(), state.botId, text); loadMemory() }

    suspend fun openTopic(name: String) {
        val id = state.botId
        set(state.copy(topic = Load.Loading))
        val t = Load.of("${bot(id)}/memory/topics/{name}") { api.topic(token(), id, name) }
        if (state.botId == id) set(state.copy(topic = t))
    }

    fun closeTopic() = set(state.copy(topic = Load.Idle))

    suspend fun saveTopic(name: String, text: String) {
        api.saveTopic(token(), state.botId, name, text)
        loadMemory()
        openTopic(name)
    }

    /** A new topic file, opened in the editor under the name the service gave it. */
    suspend fun createTopic(rawName: String): String {
        Topics.problem(rawName, state.topics.valueOrNull ?: emptyList())?.let { throw IllegalArgumentException(it) }
        val made = api.createTopic(token(), state.botId, rawName.trim())
        loadMemory()
        openTopic(made.name.ifBlank { Topics.slug(rawName) })
        return made.name
    }

    suspend fun deleteTopic(name: String) {
        api.deleteTopic(token(), state.botId, name)
        if (state.topic.valueOrNull?.name == name) set(state.copy(topic = Load.Idle))
        loadMemory()
    }

    suspend fun undo(changeId: String, force: Boolean = false) {
        api.undoChange(token(), state.botId, changeId, force)
        loadMemory()
        if (state.topic is Load.Ready) state.topic.valueOrNull?.let { openTopic(it.name) }
    }

    fun viewLog(log: MemoryFile) = set(state.copy(viewer = Viewer(log.name, listOfNotNull(
        log.lines.takeIf { it > 0 }?.let { "$it line${if (it == 1) "" else "s"}" },
        if (log.truncated) "shortened by the service — the full file is on your service host" else null).joinToString(" · "),
        log.text?.let { Load.Ready(it) } ?: Load.Failed("The service listed this log without its text."))))

    fun closeViewer() = set(state.copy(viewer = null))

    // ---- usage and history (each falls back to real crew data when the service has no such endpoint) ----

    suspend fun loadUsage(card: Bot?) {
        val id = state.botId
        val u = Load.of("${bot(id)}/usage") { api.botUsage(token(), id) }
        if (state.botId != id) return
        if (u is Load.Missing && card != null) set(state.copy(usage = Load.Ready(BotUsage(card.usageSinceReset, card.usageAllTime)), usageSource = Source.BotCard))
        else set(state.copy(usage = u, usageSource = Source.Endpoint))
    }

    suspend fun loadHistory() {
        val id = state.botId
        val h = Load.of("${bot(id)}/history") { api.botHistory(token(), id) }
        if (state.botId != id) return
        val threads = state.settings.valueOrNull?.detail?.threads
        if (h is Load.Missing && threads != null) {
            set(state.copy(history = Load.Ready(threads.map {
                HistoryEntry(true, it.lastTaskId, it.title, it.updatedAt, it.status, it.preview, it.id, it.taskCount)
            }), historySource = Source.Threads))
        } else set(state.copy(history = h, historySource = Source.Endpoint))
    }

    /** A past conversation, read-only, from the chat history. */
    suspend fun viewConversation(entry: HistoryEntry) {
        val title = "Conversation" + if (entry.door.isNotBlank()) " · ${entry.door}" else ""
        viewSession(entry.session, title)
    }

    suspend fun viewSession(id: String, title: String) {
        val loading = Viewer(title, id, Load.Loading)
        set(state.copy(viewer = loading))
        val body = Load.of("/api/v1/chat/history") { transcript(api.history(token(), id, 200)) }
        if (state.viewer === loading) set(state.copy(viewer = Viewer(title, id, body)))
    }

    // ---- commands, library, routines, devices ----

    suspend fun loadCommands() = set(state.copy(commands = Load.of("/api/v1/commands") { api.commands(token()) }))

    suspend fun saveCommand(name: String, description: String, prompt: String) {
        SlashCommands.problem(name, description, prompt)?.let { throw IllegalArgumentException(it) }
        api.saveCommand(token(), CustomCommand(name.trim().removePrefix("/").lowercase(), description.trim(), prompt.trim()))
        loadCommands()
    }

    suspend fun deleteCommand(name: String) { api.deleteCommand(token(), name); loadCommands() }

    suspend fun loadLibrary() {
        if (state.library !is Load.Ready) set(state.copy(library = Load.Loading))
        set(state.copy(library = Load.of("/api/v1/library") { api.library(token()) }))
    }

    suspend fun viewFile(path: String) {
        set(state.copy(viewer = Viewer(path, "", Load.Loading)))
        val f = Load.of("/api/v1/library/file") { api.libraryFile(token(), path) }
        val v = when (f) {
            is Load.Ready -> Viewer(path, LibraryNotes.meta(f.value), f.value.text?.let { Load.Ready(it) }
                ?: Load.Failed(f.value.note.ifBlank { "This file is not text, so it cannot be shown here." }))
            is Load.Missing -> Viewer(path, "", Load.Missing(f.endpoint))
            is Load.Failed -> Viewer(path, "", Load.Failed(f.message))
            else -> Viewer(path, "", Load.Loading)
        }
        set(state.copy(viewer = v))
    }

    suspend fun loadRoutines() {
        if (state.routines !is Load.Ready) set(state.copy(routines = Load.Loading))
        set(state.copy(routines = Load.of("/api/v1/routines") { api.routines(token()) }))
    }

    suspend fun createRoutine(r: Routine) {
        Routines.problem(r)?.let { throw IllegalArgumentException(it) }
        api.createRoutine(token(), r)
        loadRoutines()
    }

    suspend fun setRoutine(id: String, enabled: Boolean) { api.setRoutineEnabled(token(), id, enabled); loadRoutines() }

    suspend fun deleteRoutine(id: String) { api.deleteRoutine(token(), id); loadRoutines() }

    suspend fun runRoutineNow(r: Routine, fallbackSessionId: String): RunRoutineResult {
        val res = api.runRoutine(token(), r.id)
        if (res.started) {
            loadRoutines()
            return res
        }
        if (res.unsupportedEndpoint && r.text.isNotBlank()) {
            val botId = r.bot.ifBlank { "chief" }
            val assigned = api.assignTask(token(), botId, r.text, sessionId = fallbackSessionId.ifBlank { null })
            loadRoutines()
            return RunRoutineResult(
                started = true,
                message = assigned.chief.ifBlank { "Started \"${r.title.ifBlank { "routine" }}\" as a one-off task." },
                taskId = assigned.task.id,
                unsupportedEndpoint = true,
            )
        }
        return res
    }

    suspend fun loadDevices() = set(state.copy(devices = Load.of("/api/v1/nodes") { api.nodes(token()) }))

    /** Ask [botId] for advice. Consult-only: no task, no polling — the answer comes back in this one call. */
    suspend fun consult(botId: String, question: String): ConsultResult = api.consultBot(token(), botId, question)

    companion object {
        /** A conversation as plain text: who said what, in order. */
        fun transcript(messages: List<HistoryMessage>): String = messages.joinToString("\n\n") { m ->
            val who = if (m.fromOwner) "You" else if (m.isCrewReport) "TolkienAI (report)" else "TolkienAI"
            val at = if (m.at.isNotBlank()) " · " + ai.tolkien.client.crew.Times.short(m.at) else ""
            "$who$at\n${m.text}"
        }.ifBlank { "This conversation has no messages." }
    }
}

object LibraryNotes {
    fun meta(f: LibraryText): String = listOfNotNull(
        f.size.takeIf { it > 0 }?.let { "$it bytes" },
        if (f.truncated) "shortened by the service" else null,
        f.note.takeIf { it.isNotBlank() && f.text != null },
    ).joinToString(" · ")
}
