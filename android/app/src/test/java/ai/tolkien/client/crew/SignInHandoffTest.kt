package ai.tolkien.client.crew

import org.testng.annotations.Test
import kotlin.test.assertEquals
import kotlin.test.assertTrue

class SignInHandoffTest {
    @Test
    fun parsesSignInHandoffAndGatesUrls() {
        val msg = """
            Please finish signing in, then confirm.
            ```tolkien-widget
            {"type":"sign_in_handoff","id":"si-1","bot_name":"Ada","service":"Google Calendar","purpose":"Sign in on the browser tab.","url":"https://accounts.google.com/signin","fields":[{"id":"pw","label":"Password"}]}
            ```
        """.trimIndent()

        val parsed = ChatWidgetParser.parse(msg, allowWidgets = true)
        assertEquals(1, parsed.widgets.size)
        val w = parsed.widgets.first()
        assertEquals(ChatWidgetKind.SignInHandoff, w.kind)
        assertEquals("Ada", w.botName)
        assertEquals("Google Calendar", w.serviceName)
        assertEquals("https://accounts.google.com/signin", w.actionUrl)
        assertTrue(w.fields.isEmpty())
        assertTrue(w.options.isEmpty())
        assertTrue(ChatWidgetParser.parse(msg, allowWidgets = false).widgets.isEmpty())

        val unsafeUrls = listOf(
            "javascript:alert(1)",
            "file:///etc/passwd",
            "data:text/html,hi",
            "http://example.com/login",
            "https://u:p@accounts.google.com",
            "http://127.0.0.1:8080/login",
        )
        for (bad in unsafeUrls) {
            val badMsg = "```tolkien-widget\n{\"type\":\"sign_in_handoff\",\"service\":\"Acme\",\"url\":\"$bad\"}\n```"
            val p = ChatWidgetParser.parse(badMsg, allowWidgets = true)
            assertEquals(1, p.widgets.size)
            assertEquals("", p.widgets.first().actionUrl, "Unsafe URL must be stripped: $bad")
        }

        val done = ChatWidgetParser.formatSignInConfirmedReply(w)
        val cancel = ChatWidgetParser.formatSignInCancelledReply(w)
        assertTrue(done.contains("Done", ignoreCase = true) && done.contains("Google Calendar"))
        assertTrue(cancel.contains("Cancelled", ignoreCase = true) && cancel.contains("Google Calendar"))
    }
}
