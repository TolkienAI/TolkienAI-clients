package ai.tolkien.client.api

import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertTrue

class EngineLimitsTest {

    @Test
    fun rowsAreSortedByTokensDescending() {
        val byBrain = listOf(
            "gemini" to Bucket(totalTokens = 200, estCostUsd = 0.1),
            "claude" to Bucket(totalTokens = 500, estCostUsd = 0.4),
            "chatgpt" to Bucket(totalTokens = 20, estCostUsd = 0.01),
        )
        val rows = EngineLimits.rows(byBrain)
        assertEquals(listOf("claude", "gemini", "chatgpt"), rows.map { it.brain })
        assertEquals(500, rows.first().tokens)
    }

    @Test
    fun emptyInputProducesEmptyRows() {
        assertEquals(emptyList(), EngineLimits.rows(emptyList()))
    }

    @Test
    fun caveatIsHonestAboutMissingLimitAndResetData() {
        assertTrue(EngineLimits.CAVEAT.contains("limit", ignoreCase = true))
        assertTrue(EngineLimits.CAVEAT.contains("reset", ignoreCase = true))
    }
}
