package ai.tolkien.client.crew

import ai.tolkien.client.relay.ConnectorSecret
import ai.tolkien.client.relay.InMemoryConnectorSecretStore
import org.testng.annotations.Test
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertTrue

class CredentialCardTest {
    @Test
    fun parsesCredentialRequestAndNeverLeaksSecret() {
        val msg = """
            I need your Stripe key to read invoices.
            ```tolkien-widget
            {"type":"credential_request","id":"cred-1","title":"Stripe API key","bot_name":"Ada","purpose":"Read invoice status","secret_name":"STRIPE_API_KEY","label":"API key","submit_label":"Save to vault"}
            ```
        """.trimIndent()

        val parsed = ChatWidgetParser.parse(msg, allowWidgets = true)
        assertEquals(1, parsed.widgets.size)
        val w = parsed.widgets.first()
        assertEquals(ChatWidgetKind.CredentialRequest, w.kind)
        assertEquals("Ada", w.botName)
        assertEquals("Read invoice status", w.purpose)
        assertEquals("STRIPE_API_KEY", w.secretKeyName)
        assertTrue(ChatWidgetParser.parse(msg, allowWidgets = false).widgets.isEmpty())

        val fakeSecret = "sk_test_SUPER_SECRET_99999"
        val vaultReply = ChatWidgetParser.formatCredentialSavedReply(w, storedInVault = true)
        val localReply = ChatWidgetParser.formatCredentialSavedReply(w, storedInVault = false)
        val declineReply = ChatWidgetParser.formatCredentialDeclinedReply(w)

        assertTrue(vaultReply.contains("STRIPE_API_KEY"))
        assertFalse(vaultReply.contains(fakeSecret))
        assertFalse(localReply.contains(fakeSecret))
        assertFalse(declineReply.contains(fakeSecret))

        val store = InMemoryConnectorSecretStore()
        val rec = ConnectorSecret("vault:${w.secretKeyName}", w.botName, fakeSecret)
        store.save(rec)
        assertFalse(rec.toString().contains(fakeSecret))
        assertTrue(store.hasSecret("vault:${w.secretKeyName}"))
    }
}
