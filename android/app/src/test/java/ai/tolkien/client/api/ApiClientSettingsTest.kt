package ai.tolkien.client.api

import kotlinx.coroutines.runBlocking
import kotlin.test.Test
import kotlin.test.assertContentEquals
import kotlin.test.assertEquals
import kotlin.test.assertFailsWith
import kotlin.test.assertFalse
import kotlin.test.assertNull
import kotlin.test.assertTrue

/**
 * A bot's settings and the owner's tools against a fake service that answers with the shapes the served
 * contract writes down (tolkienai/docs/API-CONTRACT.md, section 10): what the app sends, and what it reads.
 */
class ApiClientSettingsTest {
    // (isUndoConflict lives beside undoChange in SettingsApi.kt)
    private fun <T> withServer(block: (FakeServer, ApiClient) -> T): T = FakeServer().use { s -> block(s, JvmApiClient(s.url)) }

    private val missing = """{"ok":false,"error":"No such page or endpoint.","code":"not_found"}"""

    private val card = """{"id":"wren","name":"Wren","role":"drafts blog posts","is_chief":false,"group":"writing",
        "avatar":{"color":"#d98c5f","glyph":"W"},"status":"idle","brain":null,"brain_effective":"gemini","brain_kind":"standard",
        "tools":["read_file","write_file"],"personality":"Dry wit.\nShort sentences.","thread_count":0}"""

    /** Section 10.1's example, nearly word for word. */
    val detail = """{"ok":true,"bot":$card,"tasks":[],"threads":[],
      "identity":{"name":"Wren","blurb":"drafts blog posts",
        "avatar":{"color":"#d98c5f","glyph":"W","style":"mascot","shape":"circle","body":"drop","expression":"wink","features":"light","image":null},
        "options":{"styles":["glyph","mascot","image"],"shapes":["mascot","circle","rounded","square"],
          "bodies":["pebble","orb","tile","drop","bell","hex","kite","star","cloud","leaf"],
          "expressions":["calm","happy","grin","wink","curious","focused","sleepy","surprised","proud","shy"],
          "features":["light","dark"],"colors":["#6fb39f","#d98c5f"],"image_types":["image/png","image/jpeg","image/gif","image/webp"],"image_max_bytes":196608},
        "generate":{"available":false,"provider":null,"why":"No image provider is configured on the service."},
        "editable":["name","blurb","avatar"]},
      "soul":{"text":"Dry wit.\nShort sentences.","max_chars":20000,"where":"added to this bot's prompt on every task"},
      "model":{"brain":null,"effective":"gemini","kind":"standard","editable":true,"note":"",
        "choices":[{"name":"gemini","label":"Gemini (free API tier)","kind":"standard","model":"gemini-flash-latest","state":"ready","configured":true,"available":true,"missing":""},
                   {"name":"radium","label":"Radium","kind":"standard","model":"","state":"not_configured","configured":false,"available":false,"missing":"There is no Radium brain in this service yet."}]},
      "permissions":{"tools":["read_file","write_file"],"ask_first":["write_file"],"editable":true,
        "available":[{"name":"read_file","family":"files","description":"Read a file.","policy":"runs without asking — inside the workspace folder only"}],
        "policy":{"command_policy":"STRICT","command_execution_enabled":true,"allowlisted_forms":14}},
      "access":{"doors":{"app":true,"web":true},"devices":null,"editable":true,"service_doors":{"app":true,"web":true,"telegram":true},
        "telegram":{"available":false,"why":"The Telegram door talks to the chief only."}},
      "voice":{"read_aloud":false,"voice":"","alerts":{"approval_needed":true,"task_done":true,"task_failed":false},
        "playback":{"available":false,"why":"Read-aloud is not built yet."}}}"""

    @Test fun botSettingsReadsEverySection() = withServer { s, c ->
        s.on("GET /api/v1/bots/wren", 200, detail)
        val b = runBlocking { c.botSettings("T", "wren") }
        assertTrue(b.modern)
        assertEquals("drafts blog posts", b.blurb)
        assertEquals(Avatar("#d98c5f", "W", "mascot", "circle", "drop", "wink", "light"), b.look)
        assertTrue(b.look.isMascot); assertFalse(b.look.hasImage)
        assertEquals(10, b.identity!!.options!!.bodies.size); assertEquals(196608, b.identity!!.options!!.imageMaxBytes)
        assertFalse(b.identity!!.generateAvailable); assertEquals("No image provider is configured on the service.", b.identity!!.generateWhy)
        assertEquals("Dry wit.\nShort sentences.", b.soulText); assertEquals(20000, b.soul!!.maxChars)
        assertNull(b.brain, "null = the chief's default")
        val radium = b.model!!.choices.single { it.name == "radium" }
        assertFalse(radium.available); assertEquals("There is no Radium brain in this service yet.", radium.missing)
        assertEquals(listOf("write_file"), b.permissions!!.askFirst); assertEquals("STRICT", b.permissions!!.commandPolicy)
        assertEquals("runs without asking — inside the workspace folder only", b.permissions!!.available.single().policy)
        assertEquals(mapOf("app" to true, "web" to true), b.access!!.doors); assertNull(b.access!!.devices, "null = every paired device")
        assertFalse(b.access!!.telegramAvailable)
        assertEquals(mapOf("approval_needed" to true, "task_done" to true, "task_failed" to false), b.voice!!.alerts)
    }

    @Test fun anOlderServiceHasNoSectionsAndTheCardStandsIn() = withServer { s, c ->
        s.on("GET /api/v1/bots/wren", 200, """{"ok":true,"bot":$card,"tasks":[],"threads":[]}""")
        val b = runBlocking { c.botSettings("T", "wren") }
        assertFalse(b.modern); assertNull(b.access); assertNull(b.voice); assertNull(b.permissions)
        assertEquals("drafts blog posts", b.blurb); assertEquals("Dry wit.\nShort sentences.", b.soulText)
        assertEquals(listOf("read_file", "write_file"), b.tools)
    }

    @Test fun thePictureComesWithItsAddress() = withServer { s, c ->
        s.on("GET /api/v1/bots/wren", 200, detail.replace(""""style":"mascot","shape":"circle","body":"drop","expression":"wink","features":"light","image":null""",
            """"style":"image","shape":"circle","body":"drop","expression":"wink","features":"light",
               "image":{"type":"image/jpeg","bytes":20480,"updated_at":"2026-11-15T01:00:00-0800","url":"/api/v1/bots/wren/avatar"}"""))
        val look = runBlocking { c.botSettings("T", "wren") }.look
        assertTrue(look.hasImage); assertEquals("/api/v1/bots/wren/avatar", look.imageUrl)
        assertEquals("/api/v1/bots/wren/avatar#2026-11-15T01:00:00-0800", look.imageKey)
    }

    @Test fun theCrewDetailCarriesTheLookToo() = withServer { s, c ->
        s.on("GET /api/v1/bots/wren", 200, detail)
        val d = runBlocking { c.bot("T", "wren") }
        assertEquals("mascot", d.bot.avatar.style); assertEquals("drop", d.bot.avatar.body); assertEquals("#d98c5f", d.bot.avatar.color)
    }

    @Test fun putSendsEachChangeInsideItsSectionAndNothingElse() = withServer { s, c ->
        s.on("PUT /api/v1/bots/wren", 200, detail)
        runBlocking { c.saveBot("T", "wren", BotUpdate(blurb = "drafts posts", look = Avatar("#d98c5f", "W", "mascot", "circle", "drop", "wink", "dark"))) }
        assertEquals("""{"identity":{"blurb":"drafts posts","avatar":{"color":"#d98c5f","glyph":"W","style":"mascot","shape":"circle","body":"drop","expression":"wink","features":"dark"}}}""",
            s.seen.single().body)
        runBlocking { c.saveBot("T", "wren", BotUpdate(soul = "New soul.")) }
        assertEquals("""{"soul":{"text":"New soul."}}""", s.seen.last().body)
        runBlocking { c.saveBot("T", "wren", BotUpdate(brain = "")) }
        assertEquals("""{"model":{"brain":null}}""", s.seen.last().body)
        runBlocking { c.saveBot("T", "wren", BotUpdate(tools = listOf("read_file"), askFirst = listOf("read_file"))) }
        assertEquals("""{"permissions":{"tools":["read_file"],"ask_first":["read_file"]}}""", s.seen.last().body)
        runBlocking { c.saveBot("T", "wren", BotUpdate(doors = mapOf("app" to true, "web" to false), devices = DeviceRule(listOf("n-1a2b3c4d")))) }
        assertEquals("""{"access":{"doors":{"app":true,"web":false},"devices":["n-1a2b3c4d"]}}""", s.seen.last().body)
        runBlocking { c.saveBot("T", "wren", BotUpdate(devices = DeviceRule(null))) }
        assertEquals("""{"access":{"devices":null}}""", s.seen.last().body)
        runBlocking { c.saveBot("T", "wren", BotUpdate(readAloud = true, alerts = mapOf("task_done" to false))) }
        assertEquals("""{"voice":{"read_aloud":true,"alerts":{"task_done":false}}}""", s.seen.last().body)
        assertTrue(s.seen.all { it.method == "PUT" && it.path == "/api/v1/bots/wren" })
    }

    @Test fun aGroupChangeGoesThroughPatchBesideThePut() = withServer { s, c ->
        s.on("PUT /api/v1/bots/wren", 200, detail)
        s.on("PATCH /api/v1/bots/wren", 200, """{"ok":true,"changed":["group"],"bot":$card}""")
        s.on("GET /api/v1/bots/wren", 200, detail)
        runBlocking { c.saveBot("T", "wren", BotUpdate(name = "Wren", group = "words")) }
        assertEquals(listOf("PUT", "PATCH", "GET"), s.seen.map { it.method })
        assertEquals("""{"group":"words"}""", s.seen[1].body)
    }

    @Test fun anOlderServiceStillTakesTheCrewFieldsThroughPatch() = withServer { s, c ->
        s.on("PUT /api/v1/bots/wren", 405, """{"ok":false,"error":"PUT is not supported on /api/v1/bots/wren.","code":"bad_request"}""")
        s.on("PATCH /api/v1/bots/wren", 200, """{"ok":true,"changed":["role"],"bot":$card}""")
        s.on("GET /api/v1/bots/wren", 200, """{"ok":true,"bot":$card,"tasks":[],"threads":[]}""")
        runBlocking { c.saveBot("T", "wren", BotUpdate(blurb = "drafts posts", soul = "Short.", brain = "chatgpt", tools = emptyList())) }
        assertEquals("""{"role":"drafts posts","personality":"Short.","brain":"chatgpt","tools":[]}""", s.seen.single { it.method == "PATCH" }.body)
    }

    @Test fun aServiceWithNoPutHandlerAtAll501IsTheSameFallback() = withServer { s, c ->
        // service 0.5.0's HTTP layer has no do_PUT: Python's http.server answers 501 with an HTML page
        s.on("PUT /api/v1/bots/wren", 501, "<html><body>Unsupported method ('PUT')</body></html>")
        s.on("PATCH /api/v1/bots/wren", 200, """{"ok":true,"changed":["personality"],"bot":$card}""")
        s.on("GET /api/v1/bots/wren", 200, """{"ok":true,"bot":$card,"tasks":[],"threads":[]}""")
        runBlocking { c.saveBot("T", "wren", BotUpdate(soul = "Plain words.")) }
        assertEquals("""{"personality":"Plain words."}""", s.seen.single { it.method == "PATCH" }.body)
    }

    @Test fun anOlderServiceRefusesWhatOnlyPutCanStoreAndWritesNothing() = withServer { s, c ->
        s.on("PUT /api/v1/bots/wren", 405, """{"ok":false,"error":"PUT is not supported on /api/v1/bots/wren.","code":"bad_request"}""")
        val e = assertFailsWith<ApiException> { runBlocking { c.saveBot("T", "wren", BotUpdate(alerts = mapOf("task_done" to true))) } }
        assertEquals("not_supported", e.code); assertTrue(e.message!!.contains("voice and alerts"))
        assertTrue(s.seen.none { it.method == "PATCH" }, "nothing half-saved")
    }

    @Test fun missingEndpointIsTheServicesUnknownRouteNotAMissingThing() = withServer { s, c ->
        s.on("GET /api/v1/bots/wren/skills", 404, missing)
        s.on("GET /api/v1/bots/nobody/skills", 404, """{"ok":false,"error":"There is no bot called 'nobody'.","code":"not_found"}""")
        assertTrue(assertFailsWith<ApiException> { runBlocking { c.skills("T", "wren") } }.isMissingEndpoint)
        assertFalse(assertFailsWith<ApiException> { runBlocking { c.skills("T", "nobody") } }.isMissingEndpoint)
    }

    @Test fun pictureUploadIsBase64OfTheBytesAndTheDownloadIsRawBytes() = withServer { s, c ->
        s.on("PUT /api/v1/bots/wren/avatar", 200, detail)
        val bytes = byteArrayOf(0xFF.toByte(), 0xD8.toByte(), 0xFF.toByte(), 1, 2, 3)
        runBlocking { c.uploadAvatar("T", "wren", bytes) }
        assertEquals("""{"image":"/9j/AQID"}""", s.seen.single().body)
        s.on("DELETE /api/v1/bots/wren/avatar", 200, detail)
        runBlocking { c.removeAvatar("T", "wren") }
        assertEquals("DELETE", s.seen.last().method)
        s.on("GET /api/v1/bots/wren/avatar", 200, "\u0001\u0002\u0003")
        assertContentEquals(byteArrayOf(1, 2, 3), runBlocking { c.avatarBytes("T", "/api/v1/bots/wren/avatar") })
        assertEquals("Bearer T", s.seen.last().auth)
        assertFailsWith<IllegalArgumentException> { runBlocking { c.avatarBytes("T", "/api/v1/library/file") } }
    }

    @Test fun skillsListToggleImportViewAndDelete() = withServer { s, c ->
        s.on("GET /api/v1/bots/wren/skills", 200, """{"ok":true,"skills":[{"name":"android-build","description":"Building Android apps.",
            "source":"github:someone/skills","enabled":true,"added_at":"2026-11-14T10:00:00-0800","updated_at":"2026-11-14T10:00:00-0800","bytes":2048}],
            "how":"Listed to the bot on every turn; read in full when a message is about it."}""")
        val list = runBlocking { c.skills("T", "wren") }
        assertEquals("android-build", list.skills.single().name); assertTrue(list.skills.single().enabled); assertTrue(list.how.startsWith("Listed"))
        s.on("PUT /api/v1/bots/wren/skills/android-build", 200, """{"ok":true}""")
        runBlocking { c.setSkillEnabled("T", "wren", "android-build", false) }
        assertEquals("""{"enabled":false}""", s.seen.last().body)
        s.on("POST /api/v1/bots/wren/skills/import", 200, """{"ok":true,"repo":"someone/skills","imported":[{"name":"edl"}],"updated":[{"name":"android-build"}],"skills":[]}""")
        val done = runBlocking { c.importSkills("T", "wren", " someone/skills ") }
        assertEquals("""{"repo":"someone/skills"}""", s.seen.last().body)
        assertEquals(listOf("edl"), done.imported); assertEquals(listOf("android-build"), done.updated)
        s.on("GET /api/v1/bots/wren/skills/edl", 200, """{"ok":true,"skill":{"name":"edl","text":"# EDL\nsteps"}}""")
        assertEquals("# EDL\nsteps", runBlocking { c.skillText("T", "wren", "edl") })
        s.on("DELETE /api/v1/bots/wren/skills/edl", 200, """{"ok":true}""")
        runBlocking { c.deleteSkill("T", "wren", "edl") }
        assertEquals("DELETE /api/v1/bots/wren/skills/edl", "${s.seen.last().method} ${s.seen.last().path}")
    }

    @Test fun memorySendsTextAndReadsTheServedShapes() = withServer { s, c ->
        s.on("GET /api/v1/bots/wren/memory", 200, """{"ok":true,"file":"MEMORY.md","text":"- likes owls","chars":12,"max_chars":20000,
            "updated_at":"2026-11-15T00:10:00-0800","where":"added to every turn the bot takes"}""")
        val m = runBlocking { c.memory("T", "wren") }
        assertEquals("MEMORY.md", m.name); assertEquals("- likes owls", m.text); assertEquals(20000, m.maxChars); assertEquals("added to every turn the bot takes", m.where)
        s.on("PUT /api/v1/bots/wren/memory", 200, """{"ok":true,"change":null}""")
        runBlocking { c.saveMemory("T", "wren", "- likes owls\n- and moths") }
        assertEquals("""{"text":"- likes owls\n- and moths"}""", s.seen.last().body)

        s.on("GET /api/v1/bots/wren/memory/topics", 200, """{"ok":true,"topics":[{"name":"clients","file":"topics/clients.md","bytes":389,"updated_at":"2026-11-12T09:00:00-0800"}]}""")
        val t = runBlocking { c.topics("T", "wren") }.single()
        assertEquals("clients", t.name); assertEquals(389, t.size); assertNull(t.text)
        s.on("POST /api/v1/bots/wren/memory/topics", 200, """{"ok":true,"topic":{"name":"my-clients","file":"topics/my-clients.md","text":"","chars":0,"max_chars":50000}}""")
        assertEquals("my-clients", runBlocking { c.createTopic("T", "wren", "My Clients") }.name)
        assertEquals("""{"name":"My Clients","text":""}""", s.seen.last().body)
        s.on("GET /api/v1/bots/wren/memory/topics/clients", 200, """{"ok":true,"topic":{"name":"clients","file":"topics/clients.md","text":"# clients","chars":9,"max_chars":50000}}""")
        val open = runBlocking { c.topic("T", "wren", "clients") }
        assertEquals("# clients", open.text); assertEquals(50000, open.maxChars)
        s.on("PUT /api/v1/bots/wren/memory/topics/clients", 200, """{"ok":true,"change":{"id":"c-1a2b3c4d"}}""")
        runBlocking { c.saveTopic("T", "wren", "clients", "# clients\n- Acme") }
        assertEquals("""{"text":"# clients\n- Acme"}""", s.seen.last().body)
        s.on("DELETE /api/v1/bots/wren/memory/topics/clients", 200, """{"ok":true}""")
        runBlocking { c.deleteTopic("T", "wren", "clients") }

        s.on("GET /api/v1/bots/wren/memory/logs", 200, """{"ok":true,"logs":[{"date":"2026-11-14","bytes":268,"updated_at":"2026-11-14T23:00:00-0800",
            "lines":3,"text":"08:00 asked about owls — done","truncated":true}],"how":"One line for each turn the bot answers."}""")
        val logs = runBlocking { c.dailyLogs("T", "wren") }
        assertEquals("2026-11-14", logs.logs.single().name); assertTrue(logs.logs.single().truncated); assertEquals(3, logs.logs.single().lines)
        assertEquals("One line for each turn the bot answers.", logs.how)

        s.on("GET /api/v1/bots/wren/memory/changes", 200, """{"ok":true,"changes":[{"id":"c-1a2b3c4d","at":"2026-11-15T00:10:00-0800","file":"MEMORY.md",
            "action":"edited","by":"node:n-1","by_name":"Pixel 9","added":1,"removed":0,"diff":"+- and moths","summary":"Pixel 9 added 1 line to MEMORY.md",
            "undo_of":null,"undone_by":null}]}""")
        val ch = runBlocking { c.memoryChanges("T", "wren") }.single()
        assertEquals("Pixel 9", ch.by); assertEquals(1, ch.added); assertFalse(ch.undone); assertEquals("edited", ch.action)
        s.on("POST /api/v1/bots/wren/memory/changes/c-1a2b3c4d/undo", 200, """{"ok":true,"change":{},"changes":[]}""")
        runBlocking { c.undoChange("T", "wren", "c-1a2b3c4d") }
        assertEquals("{}", s.seen.last().body)
        s.on("POST /api/v1/bots/wren/memory/changes/c-1a2b3c4d/undo", 409, """{"ok":false,"error":"topics/clients.md has changed since that change; undoing it would also lose the later changes.","code":"conflict"}""")
        val conflict = assertFailsWith<ApiException> { runBlocking { c.undoChange("T", "wren", "c-1a2b3c4d") } }
        assertTrue(conflict.isUndoConflict)
        s.on("POST /api/v1/bots/wren/memory/changes/c-1a2b3c4d/undo", 200, """{"ok":true,"change":{},"changes":[]}""")
        runBlocking { c.undoChange("T", "wren", "c-1a2b3c4d", force = true) }
        assertEquals("""{"force":true}""", s.seen.last().body, "force is sent only when asked for")
    }

    @Test fun usageAndHistoryReadTheServedShapes() = withServer { s, c ->
        s.on("GET /api/v1/bots/wren/usage", 200, """{"ok":true,"bot":"wren","since_reset":{"turns":2,"total_tokens":220},"all_time":{"turns":5,"total_tokens":550},
            "since_reset_by_brain":{"gemini":{"total_tokens":200},"chatgpt":{"total_tokens":20}},"since_reset_at":"2026-11-01T00:00:00-0700",
            "recent":[{"at":"2026-11-14T08:33:00-0800","session":"crew-wren-t-1","turn_id":"task-t-1","brain":"gemini","total_tokens":110,"est_cost_usd":0.0,"usage_known":true}]}""")
        val u = runBlocking { c.botUsage("T", "wren") }
        assertEquals(220, u.sinceReset.totalTokens); assertEquals(550, u.allTime.totalTokens)
        assertEquals(listOf("gemini", "chatgpt"), u.byBrain.map { it.first }); assertEquals(110, u.recent.single().totalTokens)
        s.on("GET /api/v1/bots/chief/history", 200, """{"ok":true,"bot":"chief",
            "conversations":[{"id":"android-n-1","door":"app","created_at":"2026-11-13T10:00:00-0800","updated_at":"2026-11-14T09:00:00-0800","messages":6,"preview":"hello"}],
            "tasks":[{"id":"t-1","status":"done","bot":"chief","title":"tidy notes","text":"tidy notes","thread":"crew-chief-t-1","created_at":"2026-11-14T10:00:00-0800",
                      "finished_at":"2026-11-14T10:01:00-0800","result":"Tidied."}]}""")
        val h = runBlocking { c.botHistory("T", "chief") }
        assertTrue(s.seen.last().path.endsWith("history?limit=50"))
        assertEquals(listOf(true, false), h.map { it.isTask }, "newest first: the task, then the conversation")
        assertEquals("crew-chief-t-1", h[0].session); assertEquals("android-n-1", h[1].session); assertEquals(6, h[1].count); assertEquals("app", h[1].door)
    }

    @Test fun commandsLibraryAndRoutines() = withServer { s, c ->
        s.on("GET /api/v1/commands", 200, """{"ok":true,"commands":[{"name":"tldr","description":"one line","prompt":"Summarise: {input}"}]}""")
        assertEquals(CustomCommand("tldr", "one line", "Summarise: {input}"), runBlocking { c.commands("T") }.single())
        s.on("POST /api/v1/commands", 200, """{"ok":true,"command":{},"created":true,"commands":[]}""")
        runBlocking { c.saveCommand("T", CustomCommand("/tldr", "one line", "Summarise: {input}")) }
        assertEquals("""{"name":"tldr","description":"one line","prompt":"Summarise: {input}"}""", s.seen.last().body)
        s.on("DELETE /api/v1/commands/tldr", 200, """{"ok":true,"deleted":"tldr"}""")
        runBlocking { c.deleteCommand("T", "/tldr") }

        s.on("GET /api/v1/library", 200, """{"ok":true,"root":"workspace","files":[{"path":"notes/todo.md","bytes":120,"updated_at":"2026-11-14T08:00:00-0800"}],
            "folders":1,"truncated":false,"how":"The workspace folder."}""")
        assertEquals("todo.md", runBlocking { c.library("T") }.files.single().name)
        s.on("GET /api/v1/library/file", 200, """{"ok":true,"path":"notes/todo.md","bytes":120,"readable":true,"truncated":false,"text":"- milk","note":""}""")
        val f = runBlocking { c.libraryFile("T", "notes/todo.md") }
        assertEquals("- milk", f.text); assertEquals("/api/v1/library/file?path=notes%2Ftodo.md", s.seen.last().path)
        s.on("GET /api/v1/library/file", 200, """{"ok":true,"path":"pic.png","bytes":9000,"readable":false,"text":null,"note":"Not UTF-8 text."}""")
        assertNull(runBlocking { c.libraryFile("T", "pic.png") }.text)

        s.on("GET /api/v1/routines", 200, """{"ok":true,"routines":[{"id":"r-1a2b3c4d","bot":"wren","title":"","text":"Summarise my inbox",
            "schedule":{"kind":"weekly","at":"08:30","days":["mon","wed"]},"when":"every Monday and Wednesday at 08:30","enabled":true,
            "next_run_at":"2026-11-17T08:30:00-0800","runs":2,"last_error":null}],"engine":{"running":true,"how":"The crew loop runs due routines."}}""")
        val rl = runBlocking { c.routines("T") }
        assertEquals(true, rl.running); assertEquals(Schedule("weekly", "08:30", listOf("mon", "wed")), rl.routines.single().schedule)
        assertEquals("every Monday and Wednesday at 08:30", rl.routines.single().whenText); assertEquals("", rl.routines.single().lastError)
        s.on("POST /api/v1/routines", 200, """{"ok":true,"routine":{"id":"r-2"}}""")
        runBlocking { c.createRoutine("T", Routine("", "wren", "", "Summarise my inbox", Schedule("daily", "08:30"), "", true, sessionId = "android-n-1")) }
        assertEquals("""{"bot":"wren","text":"Summarise my inbox","title":"","schedule":{"kind":"daily","at":"08:30"},"enabled":true,"session_id":"android-n-1"}""", s.seen.last().body)
        runBlocking { c.createRoutine("T", Routine("", "wren", "", "x", Schedule("hourly", hours = 3), "", false)) }
        assertTrue(s.seen.last().body.contains(""""schedule":{"kind":"hourly","hours":3}"""))
        runBlocking { c.createRoutine("T", Routine("", "wren", "", "x", Schedule("until", condition = "the deploy finished", minutes = 15), "", false)) }
        assertTrue(s.seen.last().body.contains(""""schedule":{"kind":"until","condition":"the deploy finished","minutes":15}"""))

        s.on("GET /api/v1/routines", 200, """{"ok":true,"routines":[{"id":"r-2","bot":"wren","title":"","text":"wait it out",
            "schedule":{"kind":"limit_reset","brain":"anthropic"},"when":"once, when anthropic's usage limit resets","enabled":true}],
            "engine":{"running":true,"how":""}}""")
        assertEquals(Schedule("limit_reset", brain = "anthropic"), runBlocking { c.routines("T") }.routines.single().schedule)
        s.on("PUT /api/v1/routines/r-1a2b3c4d", 200, """{"ok":true}""")
        runBlocking { c.setRoutineEnabled("T", "r-1a2b3c4d", false) }
        assertEquals("""{"enabled":false}""", s.seen.last().body)
        s.on("DELETE /api/v1/routines/r-1a2b3c4d", 200, """{"ok":true,"deleted":"r-1a2b3c4d"}""")
        runBlocking { c.deleteRoutine("T", "r-1a2b3c4d") }
    }

    @Test fun privateChatSendsTheFlagAndReadsTheServicesWord() = withServer { s, c ->
        s.on("POST /api/v1/chat", 200, """{"ok":true,"turn_id":"t-1","brain":"gemini","text":"4","status":"complete","private":true,
            "counter":{"turn":{"total_tokens":12},"session":{"total_tokens":12}}}""")
        val r = runBlocking { c.chat("T", "android-n-1-private", "2+2?", privateMode = true) }
        assertEquals("""{"session_id":"android-n-1-private","text":"2+2?","private":true}""", s.seen.single().body)
        assertEquals(true, r.privateHonoured)
        s.on("POST /api/v1/chat", 200, """{"ok":true,"turn_id":"t-2","brain":"gemini","text":"4","status":"complete"}""")
        assertNull(runBlocking { c.chat("T", "s", "2+2?", privateMode = true) }.privateHonoured, "an older service does not say")
    }

    @Test fun nodesForTheAccessPage() = withServer { s, c ->
        s.on("GET /api/v1/nodes", 200, """{"ok":true,"nodes":[{"id":"n-1","name":"Pixel 9","platform":"android","capabilities":["chat"]}]}""")
        assertEquals(NodeInfo("n-1", "Pixel 9", "android", listOf("chat")), runBlocking { c.nodes("T") }.single())
    }
}
