package ai.tolkien.client.voice

import ai.tolkien.client.crew.ChatItem
import ai.tolkien.client.crew.ChatWidgetParser
import android.content.Context
import android.content.Intent
import android.media.AudioAttributes
import android.media.AudioFocusRequest
import android.media.AudioManager
import android.os.Build
import android.speech.tts.TextToSpeech
import android.speech.tts.UtteranceProgressListener
import java.util.UUID

/**
 * Discovered system TTS voice option.
 */
data class VoiceOption(
    val name: String,
    val label: String,
    val localeDisplayName: String = "",
    val isNetworkRequired: Boolean = false,
)

/**
 * Discovered system TTS speech engine option.
 */
data class VoiceEngineOption(
    val packageName: String,
    val label: String,
    val isDefault: Boolean = false,
)

/**
 * Helper to open Android TTS system settings or query installed speech engines.
 * Never throws and never shows a dead-end error (Standing Rule Item 8).
 */
object AndroidVoiceSettingsHelper {
    const val ACTION_TTS_SETTINGS = "com.android.settings.TTS_SETTINGS"

    fun openSettings(context: Context): Boolean {
        val intents = listOf(
            Intent(ACTION_TTS_SETTINGS),
            Intent(TextToSpeech.Engine.ACTION_INSTALL_TTS_DATA),
            Intent(android.provider.Settings.ACTION_SETTINGS),
        )
        for (intent in intents) {
            try {
                intent.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
                context.startActivity(intent)
                return true
            } catch (_: Throwable) {
            }
        }
        return false
    }

    fun getAvailableEngines(context: Context): List<VoiceEngineOption> {
        val app = context.applicationContext
        val pm = app.packageManager ?: return emptyList()
        val intent = Intent(TextToSpeech.Engine.INTENT_ACTION_TTS_SERVICE)
        val resolveList = runCatching { pm.queryIntentServices(intent, 0) }.getOrDefault(emptyList())
        val defaultTts = runCatching {
            android.provider.Settings.Secure.getString(app.contentResolver, "tts_default_synth")
        }.getOrNull().orEmpty()

        return resolveList.map { res ->
            val pkg = res.serviceInfo?.packageName.orEmpty()
            val label = runCatching { res.loadLabel(pm).toString() }.getOrDefault(pkg)
            VoiceEngineOption(packageName = pkg, label = label, isDefault = pkg == defaultTts)
        }.filter { it.packageName.isNotBlank() }
    }
}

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
 * (gracefully falling back to the phone's default voice), audio focus management,
 * speech rate control, and clean stop/shutdown lifecycle.
 */
class AndroidVoiceSpeaker(
    private val context: Context,
    initialSpeechRate: Float = 1.0f,
    initialEnginePackage: String? = null,
    private val onState: (speaking: Boolean, label: String, error: String?) -> Unit,
) {
    var speechRate: Float = initialSpeechRate.coerceIn(0.5f, 2.0f)
    var enginePackage: String? = initialEnginePackage
        private set

    private data class PendingSpeech(val text: String, val voiceName: String, val label: String)

    private val audioManager = context.applicationContext.getSystemService(Context.AUDIO_SERVICE) as? AudioManager
    private var focusRequest: AudioFocusRequest? = null
    private val focusChangeListener = AudioManager.OnAudioFocusChangeListener { focusChange ->
        if (focusChange == AudioManager.AUDIOFOCUS_LOSS ||
            focusChange == AudioManager.AUDIOFOCUS_LOSS_TRANSIENT ||
            focusChange == AudioManager.AUDIOFOCUS_LOSS_TRANSIENT_CAN_DUCK
        ) {
            stop()
        }
    }

    private var tts: TextToSpeech? = null
    private var ready = false
    private var initializing = false
    private var pending: PendingSpeech? = null
    private var currentUtteranceId: String? = null
    private var activeLabel: String = ""

    fun setEngine(pkg: String?) {
        if (pkg != enginePackage) {
            stop()
            shutdown()
            enginePackage = pkg
        }
    }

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
            initTts()
        }
    }

    private fun initTts() {
        initializing = true
        val app = context.applicationContext
        val pkg = enginePackage
        val listener = TextToSpeech.OnInitListener { status ->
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
                abandonAudioFocus()
                onState(false, "", "Android text-to-speech could not start on this phone.")
            }
        }
        try {
            tts = if (pkg.isNullOrBlank()) {
                TextToSpeech(app, listener)
            } else {
                TextToSpeech(app, listener, pkg)
            }
        } catch (_: Throwable) {
            initializing = false
            ready = false
            pending = null
            abandonAudioFocus()
            onState(false, "", "Text-to-speech is unavailable on this device.")
        }
    }

    fun stop() {
        pending = null
        currentUtteranceId = null
        activeLabel = ""
        runCatching { tts?.stop() }
        abandonAudioFocus()
        onState(false, "", null)
    }

    fun shutdown() {
        pending = null
        currentUtteranceId = null
        activeLabel = ""
        runCatching { tts?.stop() }
        runCatching { tts?.shutdown() }
        abandonAudioFocus()
        tts = null
        ready = false
        initializing = false
    }

    private fun requestAudioFocus() {
        val am = audioManager ?: return
        runCatching {
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
                val attr = AudioAttributes.Builder()
                    .setUsage(AudioAttributes.USAGE_ASSISTANCE_ACCESSIBILITY)
                    .setContentType(AudioAttributes.CONTENT_TYPE_SPEECH)
                    .build()
                val req = AudioFocusRequest.Builder(AudioManager.AUDIOFOCUS_GAIN_TRANSIENT_MAY_DUCK)
                    .setAudioAttributes(attr)
                    .setOnAudioFocusChangeListener(focusChangeListener)
                    .build()
                focusRequest = req
                am.requestAudioFocus(req)
            } else {
                @Suppress("DEPRECATION")
                am.requestAudioFocus(focusChangeListener, AudioManager.STREAM_MUSIC, AudioManager.AUDIOFOCUS_GAIN_TRANSIENT_MAY_DUCK)
            }
        }
    }

    private fun abandonAudioFocus() {
        val am = audioManager ?: return
        runCatching {
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
                focusRequest?.let { am.abandonAudioFocusRequest(it) }
                focusRequest = null
            } else {
                @Suppress("DEPRECATION")
                am.abandonAudioFocus(focusChangeListener)
            }
        }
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
                    abandonAudioFocus()
                    onState(false, "", null)
                }
            }

            @Deprecated("Deprecated in Android API")
            override fun onError(utteranceId: String?) {
                if (utteranceId == currentUtteranceId) {
                    currentUtteranceId = null
                    activeLabel = ""
                    abandonAudioFocus()
                    onState(false, "", "Could not speak that reply.")
                }
            }

            override fun onError(utteranceId: String?, errorCode: Int) {
                if (utteranceId == currentUtteranceId) {
                    currentUtteranceId = null
                    activeLabel = ""
                    abandonAudioFocus()
                    onState(false, "", "Could not speak that reply.")
                }
            }
        })
    }

    private fun speakNow(clean: String, voiceName: String, label: String) {
        val engine = tts ?: return
        requestAudioFocus()
        runCatching { engine.setSpeechRate(speechRate.coerceIn(0.5f, 2.0f)) }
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
            abandonAudioFocus()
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
