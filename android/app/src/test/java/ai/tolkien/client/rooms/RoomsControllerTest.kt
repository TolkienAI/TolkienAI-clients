package ai.tolkien.client.rooms

import ai.tolkien.client.api.ApiException
import ai.tolkien.client.api.FakeServer
import ai.tolkien.client.api.JvmApiClient
import ai.tolkien.client.settings.Load
import kotlinx.coroutines.runBlocking
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertFailsWith
import kotlin.test.assertIs
import kotlin.test.assertNull
import kotlin.test.assertTrue

/** [RoomsController] against a fake server: load states, selection, and the create/edit/delete/send flow. */
class RoomsControllerTest {
    private fun <T> withServer(block: (FakeServer, RoomsController) -> T): T = FakeServer().use { s ->
        block(s, RoomsController(JvmApiClient(s.url), InMemoryRoomHistory(), { "T" }))
    }

    private val writers = """{"id":"r-1","name":"Writers","members":["wren"],"mode":"manual","lead":"chief","created_at":"x"}"""

    @Test fun refreshGoesLoadingThenReady() = withServer { s, c ->
        s.on("GET /api/v1/rooms", 200, """{"ok":true,"rooms":[$writers]}""")
        assertEquals(Load.Idle, c.state.list)
        runBlocking { c.refresh() }
        val ready = assertIs<Load.Ready<List<ai.tolkien.client.api.Room>>>(c.state.list)
        assertEquals("Writers", ready.value.single().name)
    }

    @Test fun refreshOfAServiceWithoutRoomsIsMissingNotFailed() = withServer { s, c ->
        // A service older than Rooms has no such path at all: 404 "No such page or endpoint.", as the contract defines.
        s.on("GET /api/v1/rooms", 404, """{"ok":false,"error":"No such page or endpoint.","code":"not_found"}""")
        runBlocking { c.refresh() }
        assertIs<Load.Missing>(c.state.list)
        Unit
    }

    @Test fun refreshOfAForbiddenDeviceIsFailed() = withServer { s, c ->
        s.on("GET /api/v1/rooms", 403, """{"ok":false,"error":"This device was not given the 'chat' capability.","code":"forbidden"}""")
        runBlocking { c.refresh() }
        val failed = assertIs<Load.Failed>(c.state.list)
        assertTrue(failed.message.contains("chat"))
    }

    @Test fun selectSetsTheRoomAndClearsAnyPriorResult() = withServer { s, c ->
        s.on("GET /api/v1/rooms", 200, """{"ok":true,"rooms":[$writers]}""")
        runBlocking { c.refresh() }
        val room = (c.state.list as Load.Ready).value.single()
        c.select(room)
        assertEquals(room, c.state.selected)
        c.select(null)
        assertNull(c.state.selected)
    }

    @Test fun createSelectsTheNewRoomAndRefreshesTheList() = withServer { s, c ->
        s.on("POST /api/v1/rooms", 200, """{"ok":true,"room":$writers}""")
        s.on("GET /api/v1/rooms", 200, """{"ok":true,"rooms":[$writers]}""")
        val room = runBlocking { c.create("Writers", listOf("wren")) }
        assertEquals("r-1", room.id)
        assertEquals("r-1", c.state.selected?.id)
        assertEquals(1, (c.state.list as Load.Ready).value.size)
    }

    @Test fun editSelectsTheUpdatedRoom() = withServer { s, c ->
        s.on("PUT /api/v1/rooms/r-1", 200, """{"ok":true,"room":{"id":"r-1","name":"Writers","members":["wren"],"mode":"auto","lead":"chief","created_at":"x"}}""")
        s.on("GET /api/v1/rooms", 200, """{"ok":true,"rooms":[]}""")
        val room = runBlocking { c.edit("r-1", mode = "auto") }
        assertTrue(room.isAuto); assertEquals("r-1", c.state.selected?.id)
    }

    @Test fun deleteClearsTheSelectionWhenItWasTheDeletedRoom() = withServer { s, c ->
        s.on("DELETE /api/v1/rooms/r-1", 200, """{"ok":true}""")
        s.on("GET /api/v1/rooms", 200, """{"ok":true,"rooms":[]}""")
        s.on("POST /api/v1/rooms", 200, """{"ok":true,"room":$writers}""")
        runBlocking { c.create("Writers", listOf("wren")) }
        runBlocking { c.delete("r-1") }
        assertNull(c.state.selected)
    }

    @Test fun sendTracksSendingAndStoresTheResult() = withServer { s, c ->
        s.on("POST /api/v1/rooms/r-1/messages", 200,
            """{"ok":true,"room":"r-1","mode":"manual","answered_by":"wren","name":"Wren","how":"mention","why":"you named it","said":"Handed to Wren.","task":null}""")
        assertTrue(!c.state.sending)
        val result = runBlocking { c.send("r-1", "@wren hi") }
        assertEquals("Wren", result.name); assertEquals(result, c.state.lastResult)
        assertEquals("@wren hi", c.state.lastSentText); assertTrue(!c.state.sending)
    }

    @Test fun sendClearsSendingOnFailureAndRethrows() = withServer { s, c ->
        s.on("POST /api/v1/rooms/r-1/messages", 500, """{"ok":false,"error":"boom","code":"server_error"}""")
        assertFailsWith<ApiException> { runBlocking { c.send("r-1", "hi") } }
        assertTrue(!c.state.sending)
        assertNull(c.state.lastResult)
    }

    // --- Room message history survives a force-stop/relaunch (the service only keeps room
    // metadata, never the messages sent through a room, so this phone must). ---

    @Test fun sendAppendsToHistoryAndSelectReloadsIt() = FakeServer().use { s ->
        s.on("POST /api/v1/rooms/r-1/messages", 200,
            """{"ok":true,"room":"r-1","mode":"manual","answered_by":"wren","name":"Wren","how":"mention","why":"you named it","said":"Handed to Wren.","task":null}""")
        val shared = InMemoryRoomHistory()
        val c = RoomsController(JvmApiClient(s.url), shared, { "T" })
        runBlocking { c.send("r-1", "@wren hi") }
        assertEquals(1, c.state.history.size)
        assertEquals("@wren hi", c.state.history.single().sentText)
    }

    @Test fun historySurvivesAFreshControllerSimulatingForceStopAndRelaunch() = FakeServer().use { s ->
        s.on("POST /api/v1/rooms/r-1/messages", 200,
            """{"ok":true,"room":"r-1","mode":"manual","answered_by":"wren","name":"Wren","how":"mention","why":"you named it","said":"Handed to Wren.","task":null}""")
        s.on("GET /api/v1/rooms", 200, """{"ok":true,"rooms":[$writers]}""")
        val shared = InMemoryRoomHistory()
        val first = RoomsController(JvmApiClient(s.url), shared, { "T" })
        runBlocking { first.send("r-1", "@wren hi") }

        // A fresh controller over the same on-phone store, as after a force-stop + reopen.
        val afterRelaunch = RoomsController(JvmApiClient(s.url), shared, { "T" })
        runBlocking { afterRelaunch.refresh() }
        val room = (afterRelaunch.state.list as Load.Ready).value.single()
        afterRelaunch.select(room)
        assertEquals(1, afterRelaunch.state.history.size)
        assertEquals("@wren hi", afterRelaunch.state.history.single().sentText)
    }

    @Test fun deleteForgetsTheRoomsHistory() = withServer { s, c ->
        s.on("POST /api/v1/rooms/r-1/messages", 200,
            """{"ok":true,"room":"r-1","mode":"manual","answered_by":"wren","name":"Wren","how":"mention","why":"you named it","said":"Handed to Wren.","task":null}""")
        s.on("DELETE /api/v1/rooms/r-1", 200, """{"ok":true}""")
        s.on("GET /api/v1/rooms", 200, """{"ok":true,"rooms":[]}""")
        s.on("POST /api/v1/rooms", 200, """{"ok":true,"room":$writers}""")
        runBlocking { c.create("Writers", listOf("wren")) }
        runBlocking { c.send("r-1", "@wren hi") }
        assertEquals(1, c.state.history.size)
        runBlocking { c.delete("r-1") }
        assertTrue(c.state.history.isEmpty())
    }
}
