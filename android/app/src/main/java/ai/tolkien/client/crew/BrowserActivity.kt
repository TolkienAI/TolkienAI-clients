package ai.tolkien.client.crew

import ai.tolkien.client.api.ToolUse

/** What one `browser` tool call did, read from its own action text (the plugin's `action_text`,
 * the same line the owner's audit log carries) — never a new service read. */
enum class BrowserActionKind { Open, Read, Click, Fill, Submit, Back, Other }

data class BrowserActivity(val kind: BrowserActionKind, val target: String, val status: String, val raw: String) {
    /** A short line for the activity list. */
    val summary: String
        get() = when (kind) {
            BrowserActionKind.Open -> "Opened $target"
            BrowserActionKind.Read -> "Read the current page again"
            BrowserActionKind.Click -> "Clicked ${target.ifBlank { "a link" }}"
            BrowserActionKind.Fill -> "Filled in ${target.ifBlank { "a form" }} (nothing sent yet)"
            BrowserActionKind.Submit -> "Submitted ${target.ifBlank { "a form" }}"
            BrowserActionKind.Back -> "Went back a page"
            BrowserActionKind.Other -> raw.removePrefix("browser:").trim().ifBlank { raw }
        }
}

/**
 * Parses the chief's `tools_used` for this turn (already served by `/chat`, the same list the
 * message footer builds from in [ai.tolkien.client.crew.Transcript]) into a structured feed for
 * the Browser agent view. No new service read: the plugin logs only the address and the action,
 * never the page title, so "current page" below is the address of the last open/click only.
 */
object BrowserActivityParser {
    private val OPEN = Regex("^browser: open (.+)$")
    private val CLICK = Regex("^browser: click (link \\d+)$")
    private val FILL = Regex("^browser: fill (form \\d+)$")
    private val SUBMIT = Regex("^browser: submit (form \\d+)")

    fun parse(toolsUsed: List<ToolUse>): List<BrowserActivity> =
        toolsUsed.filter { it.tool == "browser" }.map(::toActivity)

    /** The address of the page the agent is most likely looking at right now, if any action said so. */
    fun currentPageUrl(activities: List<BrowserActivity>): String? =
        activities.lastOrNull { it.kind == BrowserActionKind.Open || it.kind == BrowserActionKind.Click }?.target

    private fun toActivity(use: ToolUse): BrowserActivity {
        val action = use.action
        OPEN.find(action)?.let { return BrowserActivity(BrowserActionKind.Open, it.groupValues[1].trim(), use.status, action) }
        CLICK.find(action)?.let { return BrowserActivity(BrowserActionKind.Click, it.groupValues[1], use.status, action) }
        FILL.find(action)?.let { return BrowserActivity(BrowserActionKind.Fill, it.groupValues[1], use.status, action) }
        SUBMIT.find(action)?.let { return BrowserActivity(BrowserActionKind.Submit, it.groupValues[1], use.status, action) }
        if (action == "browser: back") return BrowserActivity(BrowserActionKind.Back, "", use.status, action)
        if (action == "browser: read") return BrowserActivity(BrowserActionKind.Read, "", use.status, action)
        return BrowserActivity(BrowserActionKind.Other, "", use.status, action)
    }
}
