package ai.tolkien.client.voice

/** TolkienAI's own hands-free flow: say the wake phrase, speak your message, hear the reply, keep
 * going without touching the screen again. Off by default; one toggle, one phone-wide phrase. */
enum class ConversationPhase { Idle, ListeningForWake, ListeningForMessage, WaitingForReply, Speaking }

object WakePhraseMatcher {
    /**
     * If [heard] opens with [wakePhrase] as whole words (case/punctuation-insensitive -- "tolkienish"
     * must not match "tolkien"), returns whatever follows it, trimmed (possibly empty for a bare
     * wake phrase). Otherwise null.
     */
    fun stripWakePhrase(heard: String, wakePhrase: String): String? {
        val words = normalize(heard)
        val wakeWords = normalize(wakePhrase)
        if (wakeWords.isEmpty() || words.size < wakeWords.size) return null
        for (i in wakeWords.indices) {
            if (words[i] != wakeWords[i]) return null
        }
        return words.drop(wakeWords.size).joinToString(" ")
    }

    private fun normalize(s: String): List<String> =
        s.lowercase().split(Regex("[^a-z0-9']+")).filter { it.isNotBlank() }
}

/**
 * The hands-free loop's state machine, framework-free so it is unit-testable without
 * SpeechRecognizer or TextToSpeech. The Android glue (wired into AppViewModel from
 * AndroidVoiceInputController/AndroidVoiceSpeaker callbacks) drives it.
 */
class ConversationModeSession(private val wakePhrase: String) {
    var phase: ConversationPhase = ConversationPhase.Idle
        private set

    fun start() { phase = ConversationPhase.ListeningForWake }
    fun stop() { phase = ConversationPhase.Idle }

    /** Call with each heard phrase while ListeningForWake. Returns the message to send right away
     * if the wake phrase was followed by more words in the same breath; null means keep listening
     * (either no match, or a bare wake phrase that now waits for the message separately). */
    fun onHeardWhileWaitingForWake(heard: String): String? {
        if (phase != ConversationPhase.ListeningForWake) return null
        val rest = WakePhraseMatcher.stripWakePhrase(heard, wakePhrase) ?: return null
        if (rest.isBlank()) { phase = ConversationPhase.ListeningForMessage; return null }
        phase = ConversationPhase.WaitingForReply
        return rest
    }

    /** Call with each heard phrase while ListeningForMessage (after a bare wake phrase). */
    fun onHeardMessage(heard: String): String? {
        if (phase != ConversationPhase.ListeningForMessage) return null
        if (heard.isBlank()) return null
        phase = ConversationPhase.WaitingForReply
        return heard
    }

    fun onReplyReceived() { if (phase == ConversationPhase.WaitingForReply) phase = ConversationPhase.Speaking }

    /** The reply finished playing -- loop back to listening for the next wake phrase. */
    fun onSpeakingFinished() { if (phase == ConversationPhase.Speaking) phase = ConversationPhase.ListeningForWake }
}
