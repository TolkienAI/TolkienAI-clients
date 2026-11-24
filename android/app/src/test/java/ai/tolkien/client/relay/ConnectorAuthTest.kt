package ai.tolkien.client.relay

import ai.tolkien.client.api.FakeServer
import ai.tolkien.client.api.JvmApiClient
import kotlinx.coroutines.runBlocking
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertTrue

/**
 * Tests for Checklist §1: In-app connector sign-in, URL guard, Keystore store contract, and API endpoints.
 */
class ConnectorAuthTest {

    @Test
    fun urlGuardRejectsUnsafeSchemesAndPublicHttp() {
        assertTrue(ConnectorSignInGuard.isSafeAuthUrl("https://accounts.google.com/o/oauth2/v2/auth"))
        assertTrue(ConnectorSignInGuard.isSafeAuthUrl("http://100.88.1.2:8787/oauth/start"))
        assertFalse(ConnectorSignInGuard.isSafeAuthUrl("javascript:alert(1)"))
        assertFalse(ConnectorSignInGuard.isSafeAuthUrl("file:///etc/passwd"))
        assertFalse(ConnectorSignInGuard.isSafeAuthUrl("data:text/html,hi"))
        assertFalse(ConnectorSignInGuard.isSafeAuthUrl("http://example.com/auth"))
        assertFalse(ConnectorSignInGuard.isSafeAuthUrl("https://user:pass@accounts.google.com/auth"))
        assertFalse(ConnectorSignInGuard.isSafeAuthUrl("http://127.0.0.1:8787/auth"))
        assertTrue(ConnectorSignInGuard.isSafeAuthUrl("http://127.0.0.1:8787/auth", allowLoopback = true))
    }

    @Test
    fun secretStoreRoundTripsAndNeverLeaksInToString() {
        val store = InMemoryConnectorSecretStore()
        val sec = ConnectorSecret("gmail", "alice@example.com", "secret-token-abc")
        assertFalse(sec.toString().contains("secret-token-abc"))
        store.save(sec)
        assertTrue(store.hasSecret("gmail"))
        assertEquals("secret-token-abc", store.load("gmail")?.secret)
        store.clear("gmail")
        assertFalse(store.hasSecret("gmail"))
    }

    @Test
    fun signInStartPollCompleteAndDisconnectWireShapes() {
        FakeServer().use { server ->
            server.on("POST /api/v1/connectors/gmail/auth/start", 200,
                """{"ok":true,"connector_id":"gmail","flow":"browser","auth_url":"https://accounts.google.com/o/oauth2/auth","state":"st-1","expires_in":300}""")
            server.on("GET /api/v1/connectors/gmail/auth/poll", 200,
                """{"ok":true,"connector_id":"gmail","status":"pending","message":"Waiting."}""")
            server.on("POST /api/v1/connectors/gmail/auth/complete", 200,
                """{"ok":true,"connector_id":"gmail","status":"connected","account":"alice@example.com","scopes":["gmail.readonly"],"client_token":"sealed-999"}""")
            server.on("DELETE /api/v1/connectors/gmail/auth", 200, """{"ok":true}""")
            server.on("DELETE /api/v1/connectors/slack/auth", 404,
                """{"ok":false,"error":"No such page or endpoint.","code":"not_found"}""")

            val api = JvmApiClient(server.url)
            runBlocking {
                val start = api.startConnectorSignIn("tok", "gmail")
                assertEquals("https://accounts.google.com/o/oauth2/auth", start.launchUrl)
                assertEquals("st-1", start.state)

                val poll = api.pollConnectorSignIn("tok", "gmail", "st-1")
                assertTrue(poll.isPending)

                val done = api.completeConnectorSignIn("tok", "gmail", "st-1", "code-999")
                assertTrue(done.isConnected)
                assertEquals("alice@example.com", done.account)
                assertFalse(done.toString().contains("sealed-999"))

                assertTrue(api.disconnectConnector("tok", "gmail"))
                assertFalse(api.disconnectConnector("tok", "slack"))
            }
        }
    }
}
