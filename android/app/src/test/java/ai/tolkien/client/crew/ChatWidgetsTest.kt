package ai.tolkien.client.crew

import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertTrue

class ChatWidgetsTest {

    @Test
    fun buttonsWidgetParsesAndStripsFenceFromProse() {
        val msg = "Pick the next step:\n```tolkien-widget\n" +
            """{"type":"buttons","title":"Deploy target","buttons":[{"label":"Staging","value":"deploy staging","style":"primary"},{"label":"Cancel","style":"danger"}]}""" +
            "\n```"
        val parsed = ChatWidgetParser.parse(msg, allowWidgets = true)
        assertEquals("Pick the next step:", parsed.displayText)
        assertEquals(1, parsed.widgets.size)
        val w = parsed.widgets[0]
        assertEquals(ChatWidgetKind.Buttons, w.kind)
        assertEquals(2, w.options.size)
        assertEquals("primary", w.options[0].style)
        assertEquals("danger", w.options[1].style)
        assertEquals("Deploy target: deploy staging", ChatWidgetParser.formatButtonReply(w, w.options[0]))
    }

    @Test
    fun ownerMessagesNeverParseWidgets() {
        val msg = "```widget\n{\"type\":\"buttons\",\"buttons\":[{\"label\":\"Go\"}]}\n```"
        val parsed = ChatWidgetParser.parse(msg, allowWidgets = false)
        assertTrue(parsed.widgets.isEmpty())
        assertEquals(msg, parsed.displayText)
    }

    @Test
    fun pickerAndFormParseValidateAndFormat() {
        val pickerMsg = "```widget\n{\"type\":\"picker\",\"title\":\"Envs\",\"multi\":true,\"options\":[\"Dev\",\"Staging\",\"Prod\"]}\n```"
        val p = ChatWidgetParser.parse(pickerMsg, allowWidgets = true)
        assertEquals("", p.displayText)
        assertEquals(1, p.widgets.size)
        assertTrue(p.widgets[0].multiSelect)
        assertEquals(
            "Envs: Dev, Prod",
            ChatWidgetParser.formatPickerReply(p.widgets[0], listOf(p.widgets[0].options[0], p.widgets[0].options[2])),
        )

        val formMsg = "Details:\n```tolkien-widget\n" +
            """{"type":"form","title":"Release","fields":[{"id":"ver","label":"Version","required":true},{"id":"ch","label":"Channel","type":"choice","options":["Beta","Stable"]}]}""" +
            "\n```"
        val f = ChatWidgetParser.parse(formMsg, allowWidgets = true)
        assertEquals(1, f.widgets.size)
        assertEquals(ChatWidgetKind.Form, f.widgets[0].kind)
        val missing = ChatWidgetParser.formatFormReply(f.widgets[0], mapOf("ver" to "  "))
        assertTrue(missing is FormFormatResult.Error)
        val ok = ChatWidgetParser.formatFormReply(f.widgets[0], mapOf("ver" to "0.5.3", "ch" to "Beta"))
        assertTrue(ok is FormFormatResult.Ok)
        val text = (ok as FormFormatResult.Ok).reply
        assertTrue(text.contains("- Version: 0.5.3"))
        assertTrue(text.contains("- Channel: Beta"))
    }

    @Test
    fun rejectsDangerousTypesMalformedJsonOversizedAndEnforcesCaps() {
        val dangerous = "Hi\n```tolkien-widget\n{\"type\":\"html\",\"html\":\"<script>alert(1)</script>\"}\n```\n" +
            "```widget\n{\"type\":\"webview\",\"url\":\"https://evil.test\"}\n```\n" +
            "```widget\n{broken json\n```"
        assertTrue(ChatWidgetParser.parse(dangerous, allowWidgets = true).widgets.isEmpty())

        val huge = "```widget\n{\"type\":\"buttons\",\"buttons\":[{\"label\":\"" + "A".repeat(20_000) + "\"}]}\n```"
        assertTrue(ChatWidgetParser.parse(huge, allowWidgets = true).widgets.isEmpty())

        val manyButtons = (1..15).joinToString(",") { "{\"label\":\"Btn $it\"}" }
        val manyWidgets = (1..5).joinToString(",") { "{\"type\":\"buttons\",\"title\":\"W$it\\u0007\",\"buttons\":[$manyButtons]}" }
        val capped = ChatWidgetParser.parse("```tolkien-widget\n[$manyWidgets]\n```", allowWidgets = true)
        assertEquals(ChatWidgetParser.MAX_WIDGETS_PER_MESSAGE, capped.widgets.size)
        assertEquals(ChatWidgetParser.MAX_OPTIONS_PER_WIDGET, capped.widgets[0].options.size)
        assertFalse(capped.widgets[0].title.contains('\u0007'))

        val manyFields = (1..10).joinToString(",") { "{\"label\":\"Field $it\"}" }
        val cappedForm = ChatWidgetParser.parse("```widget\n{\"type\":\"form\",\"fields\":[$manyFields]}\n```", allowWidgets = true)
        assertEquals(1, cappedForm.widgets.size)
        assertEquals(ChatWidgetParser.MAX_FIELDS_PER_FORM, cappedForm.widgets[0].fields.size)
    }
}
