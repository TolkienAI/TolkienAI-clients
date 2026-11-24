package ai.tolkien.client.api

import kotlinx.serialization.json.JsonObject

/**
 * Plain-English description of one reasoning level (checklist §0).
 * Every client explains what each level is, when to use it, and when NOT to use it in-app.
 */
data class ReasoningLevelInfo(
    val id: String,
    val title: String,
    val shortLabel: String,
    val whatItIs: String,
    val whenToUse: String,
    val whenNotToUse: String,
    val isDefault: Boolean = false,
)

/**
 * Canonical reasoning-level catalog, normalization, and formatting rules shared with Windows Core.
 */
object ReasoningLevels {
    const val OFF = "off"
    const val LOW = "low"
    const val MEDIUM = "medium"
    const val HIGH = "high"
    const val MAX = "max"

    const val DEFAULT_ID = MEDIUM

    const val FAST_MODE_TITLE = "Fast mode"
    const val FAST_MODE_DESCRIPTION =
        "Priority speed processing where the provider offers it. Separate from reasoning depth."

    val all: List<ReasoningLevelInfo> = listOf(
        ReasoningLevelInfo(
            id = OFF,
            title = "Off / None",
            shortLabel = "Off",
            whatItIs = "No extra thinking — answers right away.",
            whenToUse = "Quick lookups, simple facts, casual chit-chat.",
            whenNotToUse = "Anything multi-step, coding, or careful reasoning.",
        ),
        ReasoningLevelInfo(
            id = LOW,
            title = "Low",
            shortLabel = "Low",
            whatItIs = "Light thinking — fast, concise reasoning.",
            whenToUse = "Simple edits, short answers, quick rewrites.",
            whenNotToUse = "Debugging, complex planning, or subtle tradeoffs.",
        ),
        ReasoningLevelInfo(
            id = MEDIUM,
            title = "Medium (default)",
            shortLabel = "Medium",
            whatItIs = "Balanced thinking — solid quality without long waits.",
            whenToUse = "Most everyday work, writing, and ordinary tasks.",
            whenNotToUse = "Speed/cost-critical bursts or the hardest problems.",
            isDefault = true,
        ),
        ReasoningLevelInfo(
            id = HIGH,
            title = "High",
            shortLabel = "High",
            whatItIs = "Deep thinking — thorough step-by-step analysis.",
            whenToUse = "Code, architecture, detailed analysis, and plans.",
            whenNotToUse = "Simple chat — slower and costs more tokens.",
        ),
        ReasoningLevelInfo(
            id = MAX,
            title = "Max",
            shortLabel = "Max",
            whatItIs = "Deepest thinking — maximum effort and verification passes.",
            whenToUse = "Hardest problems, security audits, critical decisions.",
            whenNotToUse = "Routine work — slowest and priciest.",
        ),
    )

    fun normalize(raw: String?): String? = when ((raw ?: "").trim().lowercase()) {
        "" -> null
        "off", "none", "0" -> OFF
        "low", "minimal" -> LOW
        "medium", "med", "default" -> MEDIUM
        "high" -> HIGH
        "max", "xhigh", "ultra" -> MAX
        else -> null
    }

    fun normalizeOrDefault(raw: String?): String = normalize(raw) ?: DEFAULT_ID

    fun info(id: String?): ReasoningLevelInfo {
        val norm = normalizeOrDefault(id)
        return all.first { it.id == norm }
    }

    fun effective(chatOverride: String?, botDefault: String?): Pair<String, Boolean> {
        val over = normalize(chatOverride)
        if (over != null) return over to true
        return normalizeOrDefault(botDefault) to false
    }

    fun formatChip(chatOverride: String?, botDefault: String?, fastMode: Boolean): String {
        val (levelId, isOverride) = effective(chatOverride, botDefault)
        val info = info(levelId)
        val parts = mutableListOf("Reasoning: ${info.shortLabel}")
        if (isOverride) parts += "chat"
        if (fastMode) parts += "Fast"
        return parts.joinToString(" · ")
    }

    fun fromJson(o: JsonObject?): String? {
        if (o == null) return null
        for (k in listOf("reasoning_level", "reasoning_effort", "effort", "reasoning")) {
            val norm = normalize(o.str(k))
            if (norm != null) return norm
        }
        return null
    }
}
