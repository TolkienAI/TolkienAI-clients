package ai.tolkien.client.voice

import android.content.Context
import android.content.Intent
import android.os.Bundle
import android.speech.RecognitionListener
import android.speech.RecognizerIntent
import android.speech.SpeechRecognizer

/**
 * Pure text joiner so a heard phrase lands in the composer with sane spacing: never a doubled
 * space, never glued mid-word to whatever was typed before it.
 */
object VoiceInputMerger {
    fun append(current: String, heard: String): String {
        val trimmedHeard = heard.trim()
        if (trimmedHeard.isEmpty()) return current
        if (current.isEmpty() || current.endsWith(" ")) return current + trimmedHeard
        return "$current $trimmedHeard"
    }
}

/**
 * Native on-device speech recognition for the composer's mic button. Partial words stream back
 * via [onPartial] while listening; the final phrase via [onFinal]. [onState] reports listening
 * on/off and any user-facing error (a quiet room — no match / timeout — reports no error at all).
 * Thin Android glue only; the text-merging logic lives in [VoiceInputMerger] so it can be unit
 * tested without the framework, same split as [AndroidVoiceSpeaker].
 */
class AndroidVoiceInputController(
    private val context: Context,
    private val onPartial: (String) -> Unit,
    private val onFinal: (String) -> Unit,
    private val onState: (listening: Boolean, error: String?) -> Unit,
) {
    private var recognizer: SpeechRecognizer? = null

    fun start() {
        if (recognizer != null) return
        if (!SpeechRecognizer.isRecognitionAvailable(context)) {
            onState(false, "Voice input isn't available on this device — type your message instead.")
            return
        }
        val r = runCatching { SpeechRecognizer.createSpeechRecognizer(context) }.getOrNull()
        if (r == null) {
            onState(false, "Voice input isn't available on this device — type your message instead.")
            return
        }
        recognizer = r
        r.setRecognitionListener(object : RecognitionListener {
            override fun onReadyForSpeech(params: Bundle?) { onState(true, null) }
            override fun onBeginningOfSpeech() {}
            override fun onRmsChanged(rmsdB: Float) {}
            override fun onBufferReceived(buffer: ByteArray?) {}
            override fun onEndOfSpeech() {}
            override fun onError(error: Int) {
                val message = when (error) {
                    SpeechRecognizer.ERROR_NO_MATCH, SpeechRecognizer.ERROR_SPEECH_TIMEOUT -> null
                    SpeechRecognizer.ERROR_INSUFFICIENT_PERMISSIONS -> "TolkienAI needs microphone access for voice input."
                    else -> "Voice input stopped — try again, or type your message."
                }
                cleanup()
                onState(false, message)
            }
            override fun onResults(results: Bundle?) {
                val text = results?.getStringArrayList(SpeechRecognizer.RESULTS_RECOGNITION)?.firstOrNull().orEmpty()
                cleanup()
                onState(false, null)
                if (text.isNotBlank()) onFinal(text)
            }
            override fun onPartialResults(partialResults: Bundle?) {
                val text = partialResults?.getStringArrayList(SpeechRecognizer.RESULTS_RECOGNITION)?.firstOrNull()
                if (!text.isNullOrBlank()) onPartial(text)
            }
            override fun onEvent(eventType: Int, params: Bundle?) {}
        })
        val intent = Intent(RecognizerIntent.ACTION_RECOGNIZE_SPEECH).apply {
            putExtra(RecognizerIntent.EXTRA_LANGUAGE_MODEL, RecognizerIntent.LANGUAGE_MODEL_FREE_FORM)
            putExtra(RecognizerIntent.EXTRA_PARTIAL_RESULTS, true)
            putExtra(RecognizerIntent.EXTRA_CALLING_PACKAGE, context.packageName)
        }
        runCatching { r.startListening(intent) }.onFailure {
            cleanup()
            onState(false, "Could not start voice input — try again.")
        }
    }

    fun stop() {
        runCatching { recognizer?.stopListening() }
        cleanup()
        onState(false, null)
    }

    fun destroy() {
        runCatching { recognizer?.cancel() }
        runCatching { recognizer?.destroy() }
        recognizer = null
    }

    private fun cleanup() {
        runCatching { recognizer?.destroy() }
        recognizer = null
    }
}
