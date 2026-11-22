package ai.tolkien.client.settings

import ai.tolkien.client.api.ApiClient
import ai.tolkien.client.api.Avatar
import ai.tolkien.client.api.BotFields
import ai.tolkien.client.api.BotUpdate
import ai.tolkien.client.api.DeviceRule
import ai.tolkien.client.api.JvmApiClient
import ai.tolkien.client.api.Routine
import ai.tolkien.client.api.Schedule
import ai.tolkien.client.api.avatarBytes
import ai.tolkien.client.api.botSettings
import ai.tolkien.client.api.isUndoConflict
import ai.tolkien.client.crew.CrewController
import kotlinx.coroutines.delay
import kotlinx.coroutines.runBlocking
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive
import org.testng.SkipException
import org.testng.annotations.BeforeClass
import org.testng.annotations.Test
import java.io.ByteArrayOutputStream
import java.net.URL
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertNull
import kotlin.test.assertTrue

/**
 * Every bot-settings section, end to end: the app's own SettingsController, CrewController and ApiClient
 * against a scratch TolkienAI service (tools/crew_rig.py — the real backend routes in a throwaway home,
 * a stand-in brain, loopback only). Skipped unless TOLKIENAI_RIG_URL and TOLKIENAI_RIG_CONTROL are set.
 */
class SettingsAcceptanceTest {
    /** A small, valid PNG (one gold square), written by hand: the test JVM has no image library. */
    private fun goldSquarePng(side: Int): ByteArray {
        fun chunk(out: ByteArrayOutputStream, type: String, data: ByteArray) {
            val crc = java.util.zip.CRC32().apply { update(type.toByteArray()); update(data) }
            out.write(java.nio.ByteBuffer.allocate(4).putInt(data.size).array()); out.write(type.toByteArray()); out.write(data)
            out.write(java.nio.ByteBuffer.allocate(4).putInt(crc.value.toInt()).array())
        }
        val raw = ByteArrayOutputStream()
        repeat(side) { raw.write(0); repeat(side) { raw.write(0xF0); raw.write(0xC0); raw.write(0x60) } }
        val z = java.util.zip.Deflater().run { setInput(raw.toByteArray()); finish(); val b = ByteArray(65536); ByteArray(deflate(b)).also { b.copyInto(it, 0, 0, it.size) } }
        val out = ByteArrayOutputStream()
        out.write(byteArrayOf(0x89.toByte(), 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A))
        chunk(out, "IHDR", java.nio.ByteBuffer.allocate(13).putInt(side).putInt(side).put(8).put(2).put(0).put(0).put(0).array())
        chunk(out, "IDAT", z)
        chunk(out, "IEND", ByteArray(0))
        return out.toByteArray()
    }

    private val url = System.getenv("TOLKIENAI_RIG_URL")
    private val control = System.getenv("TOLKIENAI_RIG_CONTROL")
    private lateinit var api: ApiClient
    private lateinit var crew: CrewController
    private lateinit var ctl: SettingsController
    private var token = ""
    private var nodeId = ""

    private fun say(text: String) = println("ACCEPT  $text")
    private fun controlGet(path: String) = Json.parseToJsonElement(URL(control + path).readText()).jsonObject

    private suspend fun until(what: String, timeoutMs: Long = 20_000, check: suspend () -> Boolean) {
        val deadline = System.currentTimeMillis() + timeoutMs
        while (System.currentTimeMillis() < deadline) { if (check()) return; delay(250) }
        error("did not happen in time: $what")
    }

    @BeforeClass fun pair() {
        if (url.isNullOrBlank() || control.isNullOrBlank()) throw SkipException("no scratch rig configured")
        api = JvmApiClient(url)
        runBlocking {
            val code = controlGet("/code?name=settings-acceptance").getValue("code").jsonPrimitive.content
            val paired = api.pair(code, "Settings acceptance (jvm)")
            token = paired.token; nodeId = paired.nodeId
            crew = CrewController(api, { token }, "android-${paired.nodeId}")
            ctl = SettingsController(api, { token })
            crew.refreshTeam()
            if (!api.botSettings(token, "chief").modern) throw SkipException("this service has no bot settings yet (section 10 of the served contract)")
            if (crew.state.bot("wren") == null) crew.createBot(BotFields(name = "Wren", role = "drafts blog posts", group = "writing"))
            say("service ${api.health()["version"]?.jsonPrimitive?.content} at $url · paired as $nodeId (code and token not shown)")
        }
    }

    @Test(priority = 1) fun identitySoulModelPermissionsAccessVoice() = runBlocking {
        say("=== 1. Identity, Soul, Model, Permissions, Access, Voice ===")
        ctl.open("wren")
        var s = ctl.state.settings.valueOrNull!!
        assertTrue(s.modern, "the service sends the settings sections")
        say("identity: name=${s.identity!!.name} blurb='${s.blurb}' look=${s.look.style} editable=${s.identity!!.editable}")
        say("options: ${s.identity!!.options!!.bodies.size} bodies, ${s.identity!!.options!!.expressions.size} expressions · generate: ${s.identity!!.generateWhy}")
        say("model choices: " + s.model!!.choices.joinToString { "${it.name}=${if (it.available) "available" else "unavailable (${it.missing.take(60)}…)"}" })

        ctl.save(BotUpdate(blurb = "drafts and tightens blog posts", look = Avatar("#d98c5f", "W", "mascot", "rounded", "drop", "wink", "dark")))
        s = ctl.state.settings.valueOrNull!!
        assertEquals("drafts and tightens blog posts", s.blurb)
        assertEquals(Avatar("#d98c5f", "W", "mascot", "rounded", "drop", "wink", "dark"), s.look)
        crew.openBot("wren")
        assertEquals("drop", crew.state.openBot!!.bot.avatar.body, "the crew screens draw the same look")
        say("saved blurb + mascot → service now has look ${s.look.style}/${s.look.shape}/${s.look.body}/${s.look.expression}/${s.look.features}")

        val png = goldSquarePng(64)
        ctl.uploadPicture(png, s.identity!!.options!!.imageMaxBytes)
        s = ctl.state.settings.valueOrNull!!
        assertTrue(s.look.hasImage); assertEquals(png.size, api.avatarBytes(token, s.look.imageUrl).size)
        say("uploaded a ${png.size}-byte picture → style=${s.look.style}, fetched back ${png.size} bytes from ${s.look.imageUrl}")
        ctl.removePicture()
        assertEquals("mascot", ctl.state.settings.valueOrNull!!.look.style)
        say("removed the picture → style falls back to mascot")

        val soul = "You draft blog posts for the owner. ".repeat(70).trim()
        ctl.save(BotUpdate(soul = soul))
        assertEquals(soul, ctl.state.settings.valueOrNull!!.soulText)
        say("soul saved: ${soul.length} characters (over the old 2,000 limit) → read back the same")

        ctl.save(BotUpdate(brain = "gemini")); assertEquals("gemini", ctl.state.settings.valueOrNull!!.brain)
        ctl.save(BotUpdate(brain = "")); assertNull(ctl.state.settings.valueOrNull!!.brain)
        say("model: gemini, then back to the chief's default (null)")

        ctl.save(BotUpdate(tools = listOf("read_file", "write_file", "run_command"), askFirst = listOf("write_file")))
        s = ctl.state.settings.valueOrNull!!
        assertEquals(setOf("read_file", "write_file", "run_command"), s.tools.toSet()); assertEquals(listOf("write_file"), s.permissions!!.askFirst)
        say("permissions: tools=${s.tools} ask_first=${s.permissions!!.askFirst}")

        ctl.save(BotUpdate(doors = mapOf("app" to true, "web" to false), devices = DeviceRule(listOf(nodeId))))
        s = ctl.state.settings.valueOrNull!!
        assertEquals(false, s.access!!.doors["web"]); assertEquals(listOf(nodeId), s.access!!.devices)
        ctl.save(BotUpdate(doors = mapOf("web" to true), devices = DeviceRule(null)))
        assertNull(ctl.state.settings.valueOrNull!!.access!!.devices)
        say("access: web off + only this device, then back to every device · telegram: ${s.access!!.telegramWhy.take(70)}…")

        ctl.save(BotUpdate(readAloud = true, alerts = mapOf("task_done" to false)))
        s = ctl.state.settings.valueOrNull!!
        assertTrue(s.voice!!.readAloud); assertEquals(false, s.voice!!.alerts["task_done"])
        say("voice: read_aloud=${s.voice!!.readAloud} alerts=${s.voice!!.alerts} · playback: ${s.voice!!.playbackWhy.take(60)}…")
    }

    @Test(priority = 2) fun memoryTopicsChangesAndUndo() = runBlocking {
        say("=== 2. Memory: MEMORY.md, topic files, changes, undo ===")
        ctl.open("wren"); ctl.loadMemory()
        ctl.saveMemory("- the owner likes owls")
        assertEquals("- the owner likes owls", ctl.state.memory.valueOrNull!!.text)
        val name = ctl.createTopic("My Clients")
        assertEquals("my-clients", name)
        ctl.saveTopic(name, "# My Clients\n- Acme")
        assertEquals("# My Clients\n- Acme", ctl.state.topic.valueOrNull!!.text)
        val changes = ctl.state.changes.valueOrNull!!
        say("MEMORY.md saved · topic '$name' made and edited · ${changes.size} change(s): " + changes.take(3).joinToString(" | ") { it.summary })
        val edit = changes.first { it.file.contains(name) && it.action == "edited" }
        ctl.saveTopic(name, "# My Clients\n- Acme\n- Beta")   // a later change to the same file
        val conflict = runCatching { ctl.undo(edit.id) }.exceptionOrNull()
        assertTrue(conflict is ai.tolkien.client.api.ApiException && conflict.isUndoConflict, "undoing past a later change is refused: $conflict")
        say("undo of the first edit after a second one → refused: '${conflict!!.message}'")
        ctl.undo(edit.id, force = true); ctl.openTopic(name)
        assertFalse(ctl.state.topic.valueOrNull!!.text!!.contains("Acme"), "the forced undo put the topic back as it was before the first edit")
        say("forced, with the owner's yes → the topic is back to: '${ctl.state.topic.valueOrNull!!.text!!.trim()}'")
        ctl.deleteTopic(name)
        assertTrue(ctl.state.topics.valueOrNull!!.none { it.name == name })
        say("topic deleted; changes now ${ctl.state.changes.valueOrNull!!.size}")
    }

    @Test(priority = 3) fun commandsATaskLogsUsageAndHistory() = runBlocking {
        say("=== 3. A /command in a bot's chat, then its log, usage and history ===")
        ctl.saveCommand("tldr", "sum it up", "Sum this up in three bullets: {input}")
        val cmds = ctl.state.commands.valueOrNull!!
        assertTrue(cmds.any { it.name == "tldr" })
        val wire = SlashCommands.expand("/tldr the owl post", cmds).text
        crew.openBot("wren"); crew.startThread()
        val sent = crew.sendToBot(wire)!!
        assertEquals("Sum this up in three bullets: the owl post", sent.task.text)
        until("Wren finishes the task") { crew.refreshOpenBot(); crew.state.openBot!!.tasks.first { it.id == sent.task.id }.status == "done" }
        say("typed '/tldr the owl post' → the task text was '${sent.task.text}' → done")
        ctl.loadMemory(); ctl.loadUsage(crew.state.bot("wren")); ctl.loadHistory()
        val log = ctl.state.logs.valueOrNull!!.logs.firstOrNull()
        assertTrue((log?.text ?: "").isNotBlank(), "the service wrote a daily-log line for the turn")
        assertTrue(ctl.state.usage.valueOrNull!!.sinceReset.totalTokens > 0)
        assertTrue(ctl.state.history.valueOrNull!!.any { it.isTask && it.id == sent.task.id })
        say("daily log ${log!!.name}: '${log.text!!.lines().first().take(80)}' · usage ${ctl.state.usage.valueOrNull!!.sinceReset.totalTokens} tok · history has the task")
        ctl.deleteCommand("tldr")
        assertTrue(ctl.state.commands.valueOrNull!!.none { it.name == "tldr" })
    }

    @Test(priority = 4) fun libraryRoutinesSkillsAndPrivateChat() = runBlocking {
        say("=== 4. Library, routines, skills, private chat ===")
        ctl.loadLibrary()
        val lib = ctl.state.library.valueOrNull!!
        say("library: ${lib.files.size} file(s) · ${lib.how.take(70)}")
        lib.files.firstOrNull()?.let { f -> ctl.viewFile(f.path); say("opened ${f.path}: ${ctl.state.viewer!!.body::class.simpleName}") }

        ctl.createRoutine(Routine("", "wren", "Morning check", "Summarise what changed", Schedule("weekly", "08:30", listOf("mon", "wed")), "", true,
            sessionId = "android-$nodeId"))
        val r = ctl.state.routines.valueOrNull!!
        val made = r.routines.single { it.title == "Morning check" }
        say("routine: '${made.whenText}' next ${made.nextRunAt} · engine running=${r.running}")
        ctl.setRoutine(made.id, false)
        assertFalse(ctl.state.routines.valueOrNull!!.routines.single { it.id == made.id }.enabled)
        ctl.deleteRoutine(made.id)
        assertTrue(ctl.state.routines.valueOrNull!!.routines.none { it.id == made.id })
        say("switched off, then deleted")

        ctl.loadSkills()
        val skills = ctl.state.skills.valueOrNull!!
        say("skills: ${skills.skills.size} · ${skills.how.take(80)} (GitHub import not run here: it needs the internet)")

        val reply = api.chat(token, "android-$nodeId-private", "what is 2+2?", privateMode = true)
        assertEquals(true, reply.privateHonoured)
        val history = runCatching { api.history(token, "android-$nodeId-private") }.getOrDefault(emptyList())
        assertTrue(history.none { it.text.contains("2+2") }, "a private exchange is not written into the conversation")
        say("private chat: the reply says private=true, and the conversation keeps no record of it")
        assertEquals(setOf("name", "blurb", "avatar"), api.botSettings(token, "chief").identity!!.editable.toSet(), "the chief: its owner can set name, blurb and look")
    }
}
