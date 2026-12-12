package ai.tolkien.client.settings

import android.Manifest
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.os.Build

/**
 * Settings that belong to this phone, not to the service: private mode, the brain picked for the
 * chief's chat, first-run onboarding completion, each bot's read-aloud voice and alert switches,
 * and the local phone-relay ON/OFF switches (ALL OFF by default). None of it is secret; it lives
 * in the app's private preferences beside (not inside) the Keystore-sealed pairing and relay
 * credentials, and is wiped on unpair.
 */
class DevicePrefs(context: Context) {
    private val prefs = context.applicationContext.getSharedPreferences("device", Context.MODE_PRIVATE)

    /** Private mode: the chief answers as plain Q&A — no tools, no history, no crew hand-offs. */
    var privateMode: Boolean
        get() = prefs.getBoolean("private_mode", false)
        set(v) { prefs.edit().putBoolean("private_mode", v).apply() }

    /** The brain asked for in the chief's chat; "" = the service's default. */
    var chatBrain: String
        get() = prefs.getString("chat_brain", "") ?: ""
        set(v) { prefs.edit().putString("chat_brain", v).apply() }

    /** SMS relay toggle on this phone — strictly OFF by default (Security Requirement 5). */
    var smsRelayEnabled: Boolean
        get() = prefs.getBoolean("relay_sms_enabled", false)
        set(v) { prefs.edit().putBoolean("relay_sms_enabled", v).apply() }

    /** Phone calls relay toggle on this phone — strictly OFF by default (Security Requirement 5). */
    var callsRelayEnabled: Boolean
        get() = prefs.getBoolean("relay_calls_enabled", false)
        set(v) { prefs.edit().putBoolean("relay_calls_enabled", v).apply() }

    /** Optional device call-log sync toggle — strictly OFF by default, requested separately. */
    var callLogSyncEnabled: Boolean
        get() = prefs.getBoolean("relay_call_log_sync_enabled", false)
        set(v) { prefs.edit().putBoolean("relay_call_log_sync_enabled", v).apply() }

    /** Whether the first-run onboarding video flow has been seen or skipped on this phone. */
    var onboardingSeen: Boolean
        get() = prefs.getBoolean("onboarding_seen", false)
        set(v) { prefs.edit().putBoolean("onboarding_seen", v).apply() }

    /** Bot ids whose one-time "set up this bot" first-run card the owner has dismissed on this phone. */
    var dismissedFirstRunBots: Set<String>
        get() = prefs.getStringSet("dismissed_first_run_bots", emptySet()) ?: emptySet()
        set(v) { prefs.edit().putStringSet("dismissed_first_run_bots", v).apply() }

    /** Hands-free Conversation mode (wake phrase + continuous voice) -- OFF by default, this phone only. */
    var conversationModeEnabled: Boolean
        get() = prefs.getBoolean("conversation_mode_enabled", false)
        set(v) { prefs.edit().putBoolean("conversation_mode_enabled", v).apply() }

    /** The phrase Conversation mode listens for before it starts your message. Never a borrowed name. */
    var wakePhrase: String
        get() = prefs.getString("wake_phrase", "Tolkien") ?: "Tolkien"
        set(v) { prefs.edit().putString("wake_phrase", v.ifBlank { "Tolkien" }).apply() }

    /** Global read-aloud toggle on this phone: automatically speak assistant replies in chat. */
    var globalReadAloud: Boolean
        get() = prefs.getBoolean("read_aloud_global", false)
        set(v) { prefs.edit().putBoolean("read_aloud_global", v).apply() }

    /** Speech rate multiplier for text-to-speech read aloud: 0.5f to 2.0f, default 1.0f. */
    var speechRate: Float
        get() = prefs.getFloat("speech_rate", 1.0f).coerceIn(0.5f, 2.0f)
        set(v) { prefs.edit().putFloat("speech_rate", v.coerceIn(0.5f, 2.0f)).apply() }

    /** Default TTS voice name on this phone; "" = phone's system default voice. */
    var defaultVoice: String
        get() = prefs.getString("voice_default", "") ?: ""
        set(v) { prefs.edit().putString("voice_default", v).apply() }

    /** Specific TTS engine package name on this phone; "" = phone's system default engine. */
    var ttsEngine: String
        get() = prefs.getString("tts_engine", "") ?: ""
        set(v) { prefs.edit().putString("tts_engine", v).apply() }

    fun readAloud(botId: String): Boolean = prefs.getBoolean("read_aloud.$botId", false)
    fun setReadAloud(botId: String, on: Boolean) = prefs.edit().putBoolean("read_aloud.$botId", on).apply()

    /** The device voice's name (TextToSpeech), or "" for the phone's default voice. */
    fun voice(botId: String): String = prefs.getString("voice.$botId", "") ?: ""
    fun setVoice(botId: String, name: String) = prefs.edit().putString("voice.$botId", name).apply()

    fun alert(botId: String, kind: AlertKind): Boolean = prefs.getBoolean("alert.$botId.${kind.name}", false)
    fun setAlert(botId: String, kind: AlertKind, on: Boolean) = prefs.edit().putBoolean("alert.$botId.${kind.name}", on).apply()

    /** Per-bot reasoning default fallback when the service does not store reasoning_level yet. */
    fun botReasoning(botId: String): String? = prefs.getString("bot_reasoning.$botId", null)?.takeIf { it.isNotBlank() }
    fun setBotReasoning(botId: String, level: String?) {
        val ed = prefs.edit()
        if (level.isNullOrBlank()) ed.remove("bot_reasoning.$botId") else ed.putString("bot_reasoning.$botId", level)
        ed.apply()
    }

    fun botFastMode(botId: String): Boolean? =
        if (prefs.contains("bot_fast.$botId")) prefs.getBoolean("bot_fast.$botId", false) else null
    fun setBotFastMode(botId: String, on: Boolean?) {
        val ed = prefs.edit()
        if (on == null) ed.remove("bot_fast.$botId") else ed.putBoolean("bot_fast.$botId", on)
        ed.apply()
    }

    /** Per-chat reasoning override ("chief" or thread/bot key); null = inherit bot default. */
    fun chatReasoningOverride(chatKey: String): String? =
        prefs.getString("chat_reasoning.$chatKey", null)?.takeIf { it.isNotBlank() }
    fun setChatReasoningOverride(chatKey: String, level: String?) {
        val ed = prefs.edit()
        if (level.isNullOrBlank()) ed.remove("chat_reasoning.$chatKey") else ed.putString("chat_reasoning.$chatKey", level)
        ed.apply()
    }

    fun chatFastModeOverride(chatKey: String): Boolean? =
        if (prefs.contains("chat_fast.$chatKey")) prefs.getBoolean("chat_fast.$chatKey", false) else null
    fun setChatFastModeOverride(chatKey: String, on: Boolean?) {
        val ed = prefs.edit()
        if (on == null) ed.remove("chat_fast.$chatKey") else ed.putBoolean("chat_fast.$chatKey", on)
        ed.apply()
    }

    /**
     * Topics marked "don't relearn" on this device, per bot (normalized names, NeverRelearnTopics).
     * The service has no relearn-prevention flag yet, so this is a device-only reminder, never
     * enforced server-side: it does not stop the bot from saving the same fact again elsewhere.
     */
    fun neverRelearn(botId: String, name: String): Boolean =
        neverRelearnTopics(botId).contains(NeverRelearnTopics.normalize(name))

    fun neverRelearnTopics(botId: String): Set<String> =
        prefs.getStringSet("never_relearn.$botId", emptySet()) ?: emptySet()

    fun setNeverRelearn(botId: String, name: String, on: Boolean) {
        val current = neverRelearnTopics(botId).toMutableSet()
        if (on) current.add(NeverRelearnTopics.normalize(name)) else current.remove(NeverRelearnTopics.normalize(name))
        prefs.edit().putStringSet("never_relearn.$botId", current).apply()
    }

    fun avatarPicks(): Map<String, String> = prefs.all.mapNotNull { (key, value) ->
        if (key.startsWith("avatar_pick.") && value is String) key.removePrefix("avatar_pick.") to value else null
    }.toMap()

    fun setAvatarPick(botId: String, pick: String?) {
        val key = "avatar_pick.$botId"
        val editor = prefs.edit()
        if (pick == null) editor.remove(key) else editor.putString(key, pick)
        editor.apply()
    }

    fun clear() = prefs.edit().clear().apply()
}

/** Posts the alerts the owner switched on. Shown only while the app is running: there is no push in v1. */
class Notifier(private val context: Context) {
    private val manager = context.getSystemService(NotificationManager::class.java)

    init {
        manager?.createNotificationChannel(NotificationChannel(CHANNEL, "Bot alerts", NotificationManager.IMPORTANCE_DEFAULT).apply {
            description = "A bot needs your yes, finishes or fails a task or job, finishes a chat turn, " +
                "or sends you a message (only while the app is open)."
        })
    }

    fun allowed(): Boolean = Build.VERSION.SDK_INT < 33 ||
        context.checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) == PackageManager.PERMISSION_GRANTED

    fun post(event: AlertEvent) {
        if (!allowed() || manager == null) return
        val open = context.packageManager.getLaunchIntentForPackage(context.packageName)?.apply {
            flags = Intent.FLAG_ACTIVITY_SINGLE_TOP or Intent.FLAG_ACTIVITY_CLEAR_TOP
        }
        val tap = open?.let { PendingIntent.getActivity(context, 0, it, PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT) }
        val n = android.app.Notification.Builder(context, CHANNEL)
            .setSmallIcon(ai.tolkien.client.R.drawable.ic_shield)
            .setContentTitle(event.title)
            .setContentText(event.text)
            .setStyle(android.app.Notification.BigTextStyle().bigText(event.text))
            .setAutoCancel(true)
            .apply { if (tap != null) setContentIntent(tap) }
            .build()
        manager.notify(event.key.hashCode(), n)
    }

    companion object { const val CHANNEL = "bot-alerts" }
}
