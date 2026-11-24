package ai.tolkien.client.crew

import ai.tolkien.client.api.ToolUse
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertNull

class BrowserActivityParserTest {

    @Test
    fun ignoresToolUsesFromOtherTools() {
        val uses = listOf(ToolUse("web_fetch", "ok", "web_fetch: https://example.com"))
        assertEquals(emptyList(), BrowserActivityParser.parse(uses))
    }

    @Test
    fun parsesEachBrowserActionKind() {
        val uses = listOf(
            ToolUse("browser", "ok", "browser: open https://example.com/pricing"),
            ToolUse("browser", "ok", "browser: click link 3"),
            ToolUse("browser", "ok", "browser: fill form 0"),
            ToolUse("browser", "ok", "browser: submit form 0"),
            ToolUse("browser", "ok", "browser: back"),
            ToolUse("browser", "ok", "browser: read"),
        )
        val parsed = BrowserActivityParser.parse(uses)
        assertEquals(listOf(
            BrowserActionKind.Open, BrowserActionKind.Click, BrowserActionKind.Fill,
            BrowserActionKind.Submit, BrowserActionKind.Back, BrowserActionKind.Read,
        ), parsed.map { it.kind })
        assertEquals("https://example.com/pricing", parsed[0].target)
        assertEquals("link 3", parsed[1].target)
        assertEquals("Opened https://example.com/pricing", parsed[0].summary)
        assertEquals("Clicked link 3", parsed[1].summary)
    }

    @Test
    fun currentPageUrlFollowsTheLastOpenOrClickOnly() {
        val activities = BrowserActivityParser.parse(listOf(
            ToolUse("browser", "ok", "browser: open https://a.example"),
            ToolUse("browser", "ok", "browser: click link 1"),
            ToolUse("browser", "ok", "browser: fill form 0"),
        ))
        assertEquals("link 1", BrowserActivityParser.currentPageUrl(activities))
    }

    @Test
    fun currentPageUrlIsNullWithNoOpenOrClickYet() {
        val activities = BrowserActivityParser.parse(listOf(ToolUse("browser", "ok", "browser: read")))
        assertNull(BrowserActivityParser.currentPageUrl(activities))
    }
}
