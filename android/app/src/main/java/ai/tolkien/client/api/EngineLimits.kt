package ai.tolkien.client.api

/**
 * Per-engine usage rows for the Settings "usage limits" section. The service (docs/API-CONTRACT.md
 * section 7.6) only publishes each engine's token total since the bot's last reset — no hard quota
 * and no next-reset time per engine exist in the contract yet, so this never invents either.
 */
object EngineLimits {
    data class Row(val brain: String, val tokens: Long, val costUsd: Double)

    fun rows(byBrain: List<Pair<String, Bucket>>): List<Row> =
        byBrain.map { (brain, b) -> Row(brain, b.totalTokens, b.estCostUsd) }
            .sortedByDescending { it.tokens }

    const val CAVEAT =
        "TolkienAI doesn't publish each engine's hard limit or next reset time yet — this is usage since the bot's last reset instead."
}
