package ai.tolkien.client.crew

import kotlin.test.Test
import kotlin.test.assertEquals

class VoiceNotesTest {

    @Test
    fun formatsDurationAsMinutesColonSeconds() {
        assertEquals("0:00", VoiceNotes.formatDuration(0))
        assertEquals("0:07", VoiceNotes.formatDuration(7))
        assertEquals("0:59", VoiceNotes.formatDuration(59))
        assertEquals("1:00", VoiceNotes.formatDuration(60))
        assertEquals("1:23", VoiceNotes.formatDuration(83))
        assertEquals("2:05", VoiceNotes.formatDuration(125))
    }

    @Test
    fun formatDurationClampsNegativeToZero() {
        assertEquals("0:00", VoiceNotes.formatDuration(-5))
    }

    @Test
    fun maxDurationIsTwoMinutes() {
        assertEquals(120, VoiceNotes.MAX_DURATION_SECONDS)
    }

    @Test
    fun fileNameIsStableAndEndsInM4a() {
        val name = VoiceNotes.fileName(1732450000.0)
        assertEquals("voice-note-1732450000.m4a", name)
    }
}
