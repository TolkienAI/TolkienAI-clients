package ai.tolkien.client.voice

import kotlin.test.Test
import kotlin.test.assertEquals

class VoiceInputMergerTest {

    @Test
    fun appendsIntoEmptyDraftWithNoLeadingSpace() {
        assertEquals("hello there", VoiceInputMerger.append("", "hello there"))
    }

    @Test
    fun addsOneSpaceBetweenExistingTextAndHeardPhrase() {
        assertEquals("send the report to Lin", VoiceInputMerger.append("send the report", "to Lin"))
    }

    @Test
    fun doesNotDoubleASpaceAlreadyAtTheEndOfTheDraft() {
        assertEquals("send the report to Lin", VoiceInputMerger.append("send the report ", "to Lin"))
    }

    @Test
    fun trimsStrayWhitespaceFromTheHeardPhrase() {
        assertEquals("hello there", VoiceInputMerger.append("", "  hello there  "))
    }

    @Test
    fun blankHeardPhraseLeavesTheDraftUnchanged() {
        assertEquals("send the report", VoiceInputMerger.append("send the report", "   "))
    }
}
