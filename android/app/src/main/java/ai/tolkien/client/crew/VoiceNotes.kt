package ai.tolkien.client.crew

/**
 * Pure rules for voice notes: a recorded memo attached to the chief chat, never uploaded (the
 * service has no audio endpoint — this stays on the device, same spirit as a local draft). Thin
 * framework glue (MediaRecorder/MediaPlayer) lives in voice/VoiceNoteRecorder.kt; everything
 * testable without Android lives here, same split as BrowserActivity.kt.
 */
object VoiceNotes {
    /** Recording auto-stops here so a voice note stays a quick aside, not a long upload-free file. */
    const val MAX_DURATION_SECONDS = 120

    fun formatDuration(seconds: Int): String {
        val clamped = seconds.coerceAtLeast(0)
        val m = clamped / 60
        val s = clamped % 60
        return "$m:${s.toString().padStart(2, '0')}"
    }

    fun fileName(epochSeconds: Double): String = "voice-note-${epochSeconds.toLong()}.m4a"
}
