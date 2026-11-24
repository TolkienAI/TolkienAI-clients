package ai.tolkien.client.voice

import ai.tolkien.client.crew.ChatItem
import ai.tolkien.client.crew.ChatWidgetParser
import android.content.Context
import android.speech.tts.TextToSpeech
import android.speech.tts.UtteranceProgressListener
import java.util.UUID

/**
 * Pure text sanitizer for Android TextToSpeech read-aloud.
 * Strips interactive widget blocks, fenced code blocks, markdown syntax, and clamps length
 * safely under Android's TTS utterance limit.
 */
object VoiceTextCleaner {
    const val MAX_SPOKEN_CHARS = 1800

    private val fencedCodeRegex = Regex("```[\\s\\S]*?```")
    private val markdownLinkRegex = Regex("\\[([^\\]]+)\\]\\(([^)]+)\\)")
    private val inlineCodeRegex = Regex("`([^`]+)`")
    private val headingOrQuoteRegex = Regex("(?m)^\\s*(?:#{1,6}|>|[-*+])\\s+")
    private val emphasisRegex = Regex("[*_~]+")
    private val whitespaceRegex = Regex("\\s+")

    fun prepare(raw: String?): String {
        val input = raw.orEmpty()
        if (input.isBlank()) return ""

        // Strip any parsed interactive widget blocks first so JSON is never read aloud.
        val withoutWidgets = ChatWidgetParser.parse(input, allowWidgets = true).displayText
        var text = fencedCodeRegex.replace(withoutWidgets, " ")
        text = markdownLinkRegex.replace(text, "$1")
        text = inlineCodeRegex.replace(text, "$1")
        text = headingOrQuoteRegex.replace(text, "")
        text = emphasisRegex.replace(text, "")
        text = whitespaceRegex.replace(text, " ").trim()

        if (text.length > MAX_SPOKEN_CHARS) {
            text = text.substring(0, MAX_SPOKEN_CHARS).trimEnd() + "\u2026"
        }
        return text
    }
}

/**
 * Pure deduplicating tracker so auto-read-aloud only speaks genuinely new assistant replies,
 * never replaying historical messages loaded when a conversation opens.
 */
class VoiceAutoSpeakTracker {
    private val seen = mutableSetOf<String>()
    private val seededConversations = mutableSetOf<String>()

    /**
     * Records existing messages for [conversationKey] on first sight without speaking them.
     * On subsequent updates, returns the newest unspoken non-owner, non-error message if [enabled].
     */
    fun nextToSpeak(
        conversationKey: String,
        items: List<ChatItem>,
        enabled: Boolean,
    ): ChatItem.Message? {
        val messages = items.filterIsInstance<ChatItem.Message>()
        if (conversationKey !in seededConversations) {
            seededConversations.add(conversationKey)
            messages.forEach { seen.add(it.key) }
            return null
        }

        val unseenReplies = messages.filter { m ->
            !m.fromOwner && !m.isError && m.key !in seen
        }
        messages.forEach { seen.add(it.key) }

        if (!enabled || unseenReplies.isEmpty()) return null
        return unseenReplies.last()
    }

    fun markSeen(messageKey: String) {
        seen.add(messageKey)
    }

    fun reset() {
        seen.clear()
        seededConversations.clear()
    }
}

/**
 * Native Android TextToSpeech speaker with lazy initialization, voice selection
 * (gracefully falling back to the phone's default voice), and clean stop/shutdown lifecycle.
 */
class AndroidVoiceSpeaker(
    private val context: Context,
    private val onState: (speaking: Boolean, label: String, error: String?) -> Unit,
) {
    private data class PendingSpeech(val text: String, val voiceName: String, val label: String)

    private var tts: TextToSpeech? = null
    private var ready = false
    private var initializing = false
    private var pending: PendingSpeech? = null
    private var currentUtteranceId: String? = null
    private var activeLabel: String = ""

    fun speak(rawText: String, voiceName: String = "", label: String = "reply") {
        val clean = VoiceTextCleaner.prepare(rawText)
        if (clean.isBlank()) {
            onState(false, "", "Nothing to read aloud in that message.")
            return
        }
        if (ready && tts != null) {
            speakNow(clean, voiceName, label)
            return
        }
        pending = PendingSpeech(clean, voiceName, label)
        if (!initializing) {
            initializing = true
            try {
                tts = TextToSpeech(context.applicationContext) { status ->
                    initializing = false
                    if (status == TextToSpeech.SUCCESS) {
                        ready = true
                        attachListener()
                        val queued = pending
                        pending = null
                        if (queued != null) {
                            speakNow(queued.text, queued.voiceName, queued.label)
                        }
                    } else {
                        ready = false
                        pending = null
                        onState(false, "", "Android text-to-speech could not start on this phone.")
                    }
                }
            } catch (_: Throwable) {
                initializing = false
                ready = false
                pending = null
                onState(false, "", "Text-to-speech is unavailable on this device.")
            }
        }
    }

    fun stop() {
        pending = null
        currentUtteranceId = null
        activeLabel = ""
        runCatching { tts?.stop() }
        onState(false, "", null)
    }

    fun shutdown() {
        pending = null
        currentUtteranceId = null
        activeLabel = ""
        runCatching { tts?.stop() }
        runCatching { tts?.shutdown() }
        tts = null
        ready = false
        initializing = false
    }

    private fun attachListener() {
        tts?.setOnUtteranceProgressListener(object : UtteranceProgressListener() {
            override fun onStart(utteranceId: String?) {
                if (utteranceId == currentUtteranceId) {
                    onState(true, activeLabel, null)
                }
            }

            override fun onDone(utteranceId: String?) {
                if (utteranceId == currentUtteranceId) {
                    currentUtteranceId = null
                    activeLabel = ""
                    onState(false, "", null)
                }
            }

            @Deprecated("Deprecated in Android API")
            override fun onError(utteranceId: String?) {
                if (utteranceId == currentUtteranceId) {
                    currentUtteranceId = null
                    activeLabel = ""
                    onState(false, "", "Could not speak that reply.")
                }
            }

            override fun onError(utteranceId: String?, errorCode: Int) {
                if (utteranceId == currentUtteranceId) {
                    currentUtteranceId = null
                    activeLabel = ""
                    onState(false, "", "Could not speak that reply.")
                }
            }
        })
    }

    private fun speakNow(clean: String, voiceName: String, label: String) {
        val engine = tts ?: return
        applyVoice(engine, voiceName)
        val id = UUID.randomUUID().toString()
        currentUtteranceId = id
        activeLabel = label
        onState(true, label, null)
        val res = runCatching {
            engine.speak(clean, TextToSpeech.QUEUE_FLUSH, null, id)
        }.getOrDefault(TextToSpeech.ERROR)
        if (res != TextToSpeech.SUCCESS) {
            currentUtteranceId = null
            activeLabel = ""
            onState(false, "", "Could not start speech playback.")
        }
    }

    private fun applyVoice(engine: TextToSpeech, voiceName: String) {
        if (voiceName.isBlank()) {
            runCatching { engine.defaultVoice?.let { engine.voice = it } }
            return
        }
        runCatching {
            val match = engine.voices.orEmpty().firstOrNull { it.name == voiceName }
            if (match != null) {
                engine.voice = match
            } else {
                engine.defaultVoice?.let { engine.voice = it }
            }
        }
    }
}
