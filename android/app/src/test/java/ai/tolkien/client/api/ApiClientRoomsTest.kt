package ai.tolkien.client.api

import kotlinx.coroutines.runBlocking
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertFailsWith
import kotlin.test.assertNull
import kotlin.test.assertTrue

/** Rooms (tolkienai/router/rooms.py + web/router_routes.py) against a fake server: what is sent, what is read. */
class ApiClientRoomsTest {
    private fun <T> withServer(block: (FakeServer, ApiClient) -> T): T = FakeServer().use { s -> block(s, JvmApiClient(s.url)) }

    private val writers = """{"id":"r-1","name":"Writers","members":["wren","ada"],"mode":"manual","lead":"chief",
        "created_at":"2026-12-04T07:00:00-0800"}"""
    private val task = """{"id":"t-1","status":"queued","bot":"wren","bot_name":"Wren","title":"draft the post","text":"draft the post",
        "owner":"owner","by":"node:n-1","how":"explicit","routing":"you named it","door":"app","origin_session":null,"thread":"crew-wren-t-1",
        "created_at":"2026-12-04T07:16:39-0800","started_at":null,"finished_at":null,"updated_at":"2026-12-04T07:16:39-0800","approval_id":null,
        "progress":[],"result":null,"error":null,"note":null,"brain":null,"model":null,"tools_used":[],"total_tokens":null,"est_cost_usd":null,"report":null}"""

    @Test fun roomsListsThem() = withServer { s, c ->
        s.on("GET /api/v1/rooms", 200, """{"ok":true,"rooms":[$writers]}""")
        val rooms = runBlocking { c.rooms("T") }
        assertEquals("Bearer T", s.seen.single().auth)
        val r = rooms.single()
        assertEquals("r-1", r.id); assertEquals("Writers", r.name); assertEquals(listOf("wren", "ada"), r.members)
        assertEquals("chief", r.lead); assertTrue(!r.isAuto)
    }

    @Test fun roomReadsOneByIdAndAutoModeFlag() = withServer { s, c ->
        s.on("GET /api/v1/rooms/r-1", 200, """{"ok":true,"room":{"id":"r-1","name":"Writers","members":["wren"],"mode":"auto","lead":"chief","created_at":"x"}}""")
        val r = runBlocking { c.room("T", "r-1") }
        assertTrue(r.isAuto)
    }

    @Test fun createRoomSendsNameMembersAndMode() = withServer { s, c ->
        s.on("POST /api/v1/rooms", 200, """{"ok":true,"room":$writers}""")
        val r = runBlocking { c.createRoom("T", "Writers", listOf("wren", "ada")) }
        assertEquals("r-1", r.id)
        assertEquals("""{"name":"Writers","members":["wren","ada"],"mode":"manual"}""", s.seen.single().body)
    }

    @Test fun editRoomSendsOnlyWhatChanged() = withServer { s, c ->
        s.on("PUT /api/v1/rooms/r-1", 200, """{"ok":true,"room":$writers}""")
        runBlocking { c.editRoom("T", "r-1", mode = "auto") }
        val req = s.seen.single()
        assertEquals("PUT", req.method); assertEquals("/api/v1/rooms/r-1", req.path)
        assertEquals("""{"mode":"auto"}""", req.body)
    }

    @Test fun deleteRoomCallsDelete() = withServer { s, c ->
        s.on("DELETE /api/v1/rooms/r-1", 200, """{"ok":true}""")
        runBlocking { c.deleteRoom("T", "r-1") }
        assertEquals("DELETE", s.seen.single().method)
    }

    @Test fun sendRoomMessageNamedBotCarriesHowAndSaid() = withServer { s, c ->
        s.on("POST /api/v1/rooms/r-1/messages", 200,
            """{"ok":true,"room":"r-1","mode":"manual","answered_by":"wren","name":"Wren","how":"mention","why":"you named it","said":"Handed to Wren.","task":null}""")
        val result = runBlocking { c.sendRoomMessage("T", "r-1", "@wren draft the post") }
        assertEquals("""{"text":"@wren draft the post"}""", s.seen.single().body)
        assertEquals("mention", result.how); assertEquals("Wren", result.name); assertEquals("Handed to Wren.", result.said); assertNull(result.task)
    }

    @Test fun sendRoomMessageAutoPickCarriesTask() = withServer { s, c ->
        s.on("POST /api/v1/rooms/r-1/messages", 200,
            """{"ok":true,"room":"r-1","mode":"auto","answered_by":"wren","name":"Wren","how":"auto","why":"role matches \"post\"","said":"Handed to Wren.","task":$task}""")
        val result = runBlocking { c.sendRoomMessage("T", "r-1", "draft the post") }
        assertEquals("auto", result.how); assertEquals("t-1", result.task?.id)
    }

    @Test fun sendRoomMessageFallsBackToTheLead() = withServer { s, c ->
        s.on("POST /api/v1/rooms/r-1/messages", 200,
            """{"ok":true,"room":"r-1","mode":"manual","answered_by":"chief","name":"TolkienAI","how":"lead","why":null,"task":null}""")
        val result = runBlocking { c.sendRoomMessage("T", "r-1", "hello") }
        assertEquals("lead", result.how); assertEquals("chief", result.bot); assertNull(result.said)
    }

    @Test fun roomsPassesErrorsOnWhenTheDeviceLacksChat() = withServer { s, c ->
        s.on("GET /api/v1/rooms", 403, """{"ok":false,"error":"This device was not given the 'chat' capability.","code":"forbidden"}""")
        assertEquals("forbidden", assertFailsWith<ApiException> { runBlocking { c.rooms("T") } }.code)
    }

    @Test fun createRoomPassesErrorsOnWhenTheDeviceLacksApprovals() = withServer { s, c ->
        s.on("POST /api/v1/rooms", 403, """{"ok":false,"error":"This device was not given the 'approvals' capability.","code":"forbidden"}""")
        assertEquals("forbidden", assertFailsWith<ApiException> { runBlocking { c.createRoom("T", "Writers", emptyList()) } }.code)
    }
}
