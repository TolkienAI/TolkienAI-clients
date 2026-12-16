package ai.tolkien.client.api

import kotlinx.coroutines.runBlocking
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertTrue

class ChatSearchTest {
    @Test fun preservesReturnedSessionAndNullableBot() = FakeServer().use { server ->
        server.on("GET /api/v1/chat/search", 200,
            """{"hits":[{"session_id":"web","title":"Planning","snippet":"A & B","bot":null},{"snippet":"no destination"}]}""")
        val hits = runBlocking { JvmApiClient(server.url).searchChats("TEST", " A & B ") }
        assertEquals(listOf(ChatHit("web", "Planning", "A & B", null)), hits)
        assertEquals("/api/v1/chat/search?q=A%20%26%20B", server.seen.single().path)
        assertEquals("Bearer TEST", server.seen.single().auth)
    }

    @Test fun handlesNoMatchesAndSkipsBlankQueries() = FakeServer().use { server ->
        server.on("GET /api/v1/chat/search", 200, """{"hits":[]}""")
        val client = JvmApiClient(server.url)
        runBlocking {
            assertTrue(client.searchChats("TEST", "  ").isEmpty())
            assertTrue(client.searchChats("TEST", "missing").isEmpty())
        }
        assertEquals(1, server.seen.size)
    }
}
