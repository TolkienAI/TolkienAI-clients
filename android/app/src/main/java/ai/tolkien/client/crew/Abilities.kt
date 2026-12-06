package ai.tolkien.client.crew

import java.util.Locale

/**
 * The fixed catalog of a bot's basic & interactive abilities (mirrors Windows'
 * TolkienAI.Client.Core/Crew.cs BasicAbilityCatalog). All of them start OFF by default (abilities
 * off by default, server commit 2d08d73); the owner switches each on in one click from the bot's
 * page.
 */
data class BasicAbilityInfo(
    val id: String,
    val title: String,
    val description: String,
    val category: String = "Read-only",
    val needsApproval: Boolean = false,
    val isInteractiveDefault: Boolean = false,
)

object BasicAbilityCatalog {
    private val defaults = listOf(
        BasicAbilityInfo("web_search", "Web search", "Look up current facts and answers online (keyless, read-only).",
            "Read-only", needsApproval = false, isInteractiveDefault = true),
        BasicAbilityInfo("web_fetch", "Read web pages", "Fetch and read public web pages you share with this bot.",
            "Read-only", needsApproval = false, isInteractiveDefault = true),
        BasicAbilityInfo("read_file", "Read files", "Inspect files in folders you allow for this bot.",
            "Read-only", needsApproval = false, isInteractiveDefault = true),
        BasicAbilityInfo("network_tools", "Network tools", "Run local network diagnostics and checks (ping, DNS, LAN scan) with your approval.",
            "Network", needsApproval = true, isInteractiveDefault = true),
        BasicAbilityInfo("run_command", "Run commands", "Run interactive terminal commands in allowed folders; changes ask for your approval.",
            "Interactive", needsApproval = true, isInteractiveDefault = true),
        BasicAbilityInfo("write_file", "Edit files", "Create or edit files in allowed folders with your approval.",
            "Interactive", needsApproval = true, isInteractiveDefault = false),
    )

    /** The fixed ability ids recommended as a one-click interactive default set. */
    val recommendedInteractiveIds: List<String> = defaults.filter { it.isInteractiveDefault }.map { it.id }

    /**
     * The full catalog: the fixed six abilities, plus any additional ability id the service reports
     * (today only the "web family", but treated as open-ended) that is not already in the fixed list.
     * Every entry still starts OFF by default.
     */
    fun catalog(serverAbilityIds: Collection<String>? = null): List<BasicAbilityInfo> {
        val byId = defaults.associateBy { it.id.lowercase(Locale.ROOT) }
        val out = defaults.toMutableList()
        val seen = byId.keys.toMutableSet()
        for (raw in serverAbilityIds ?: emptyList()) {
            val id = raw.trim()
            if (id.isEmpty()) continue
            val key = id.lowercase(Locale.ROOT)
            if (!seen.add(key)) continue
            out += BasicAbilityInfo(id, humanize(id), "Bot ability (starts off by default).", "Interactive", needsApproval = true)
        }
        return out
    }

    private fun humanize(id: String): String {
        val words = id.replace('_', ' ').replace('-', ' ').trim()
        return if (words.isEmpty()) id else words[0].uppercaseChar() + words.substring(1)
    }
}
