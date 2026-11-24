package ai.tolkien.client.voice

import ai.tolkien.client.crew.ChatItem
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertNotNull
import kotlin.test.assertNull
import kotlin.test.assertTrue

class AndroidVoiceSpeakerTest {

    @Test
    fun cleanerStripsMarkdownCodeAndWidgetsAndCapsLength() {
        val raw = """
            ## Build summary
            **All checks** passed! See [report](https://example.com) and run `gradle test`.
            ```kotlin
            val hidden = 123
            ```
            ```tolkien-widget
            {"type":"buttons","buttons":[{"label":"Ship"}]}
            ```
        """.trimIndent()
        val spoken = VoiceTextCleaner.prepare(raw)
        assertTrue(spoken.contains("Build summary"))
        assertTrue(spoken.contains("All checks passed!"))
        assertTrue(spoken.contains("report"))
        assertFalse(spoken.contains("https://example.com"))
        assertFalse(spoken.contains("val hidden"))
        assertFalse(spoken.contains("tolkien-widget"))
        assertFalse(spoken.contains("**"))

        val huge = "word ".repeat(800)
        val clamped = VoiceTextCleaner.prepare(huge)
        assertTrue(clamped.length <= VoiceTextCleaner.MAX_SPOKEN_CHARS + 1)
        assertTrue(clamped.endsWith("\u2026"))
    }

    @Test
    fun autoSpeakTrackerSeedsHistoryAndSpeaksOnlyNewReplies() {
        val tracker = VoiceAutoSpeakTracker()
        val m1 = ChatItem.Message("k1", fromOwner = false, speaker = "TolkienAI", text = "Old reply", epoch = 1.0)
        val m2 = ChatItem.Message("k2", fromOwner = true, speaker = "You", text = "New question", epoch = 2.0)
        val m3 = ChatItem.Message("k3", fromOwner = false, speaker = "TolkienAI", text = "Fresh answer", epoch = 3.0)
        val err = ChatItem.Message("k4", fromOwner = false, speaker = "TolkienAI", text = "Error", epoch = 4.0, isError = true)

        // First call seeds existing history without speaking
        assertNull(tracker.nextToSpeak("chief", listOf(m1), enabled = true))
        // Owner message is not spoken
        assertNull(tracker.nextToSpeak("chief", listOf(m1, m2), enabled = true))
        // New assistant reply IS spoken when enabled
        val next = tracker.nextToSpeak("chief", listOf(m1, m2, m3), enabled = true)
        assertNotNull(next)
        assertEquals("k3", next.key)
        // Same message is never spoken twice
        assertNull(tracker.nextToSpeak("chief", listOf(m1, m2, m3), enabled = true))
        // Error messages are skipped
        assertNull(tracker.nextToSpeak("chief", listOf(m1, m2, m3, err), enabled = true))

        // Disabled mode records seen without speaking
        val m5 = ChatItem.Message("k5", fromOwner = false, speaker = "TolkienAI", text = "Muted reply", epoch = 5.0)
        assertNull(tracker.nextToSpeak("chief", listOf(m1, m2, m3, err, m5), enabled = false))
        assertNull(tracker.nextToSpeak("chief", listOf(m1, m2, m3, err, m5), enabled = true))
    }
}
