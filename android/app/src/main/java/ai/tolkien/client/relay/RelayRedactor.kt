package ai.tolkien.client.relay

import android.util.Log

/**
 * Redaction boundary for the Android phone relay (Security Requirement 4).
 *
 * Phone numbers, SMS bodies, call targets, and bearer/relay credentials must NEVER
 * appear in logcat, crash notes, diagnostic buffers, or reports. Every relay log
 * line passes through [RelayRedactor.redact] and an explicit key allowlist.
 */
object RelayRedactor {
    private val jsonSensitiveField = Regex(
        """("(?:body|from|to|number|phone|text|message|token|relay_token|access_token|refresh_token|bot_token|authorization|secret|credential)"\s*:\s*")((?:\\.|[^"\\])*)(")""",
        RegexOption.IGNORE_CASE,
    )
    private val bearerToken = Regex("""(?i)\bBearer\s+[A-Za-z0-9._~+/=-]{6,}""")
    private val uriTarget = Regex("""(?i)\b(tel|smsto|sms):[^\s,;\"')]+""")
    private val bodyLabelSensitive = Regex(
        """(?im)\b(body|message|text)\s*[:=]\s*[^\r\n]+""",
    )
    private val kvSensitive = Regex(
        """(?i)\b(from|to|number|phone|token|relay_token|credential)\s*[:=]\s*([^\s,;\}\]]+)""",
    )
    // E.164 (+15555550123), parenthesized US ((555) 555-0123), dashed/dotted/spaced numbers (7+ digits).
    private val phoneNumber = Regex(
        """(?<![A-Za-z0-9_])(?:\+?\d[\d\s().-]{6,18}\d)(?![A-Za-z0-9_])""",
    )

    private val allowedLogKeys = setOf(
        "job_id", "message_id", "device_message_id", "approval_id",
        "status", "code", "http_code", "count", "reason", "endpoint", "kind",
    )

    /** Removes phone numbers, SMS bodies, and bearer/relay tokens from arbitrary text. */
    fun redact(raw: String): String {
        if (raw.isEmpty()) return raw
        var s = jsonSensitiveField.replace(raw) { m -> "${m.groupValues[1]}[REDACTED]${m.groupValues[3]}" }
        s = bearerToken.replace(s, "Bearer [REDACTED]")
        s = uriTarget.replace(s) { m -> "${m.groupValues[1]}:[REDACTED]" }
        s = bodyLabelSensitive.replace(s) { m -> "${m.groupValues[1]}=[REDACTED]" }
        s = kvSensitive.replace(s) { m -> "${m.groupValues[1]}=[REDACTED]" }
        s = phoneNumber.replace(s) { m ->
            val digits = m.value.count(Char::isDigit)
            // Preserve ISO dates (2026-11-23) and short non-phone numbers; redact 7+ digit phone shapes.
            if (digits >= 7 && !looksLikeIsoDate(m.value)) "[REDACTED_PHONE]" else m.value
        }
        return s
    }

    /** Formats a structured log line with allowlisted keys and redacted values only. */
    fun formatEvent(event: String, fields: Map<String, String>): String {
        val safeParts = buildList {
            add("event=${redact(event)}")
            for ((k, v) in fields) {
                val key = k.lowercase()
                if (key in allowedLogKeys) {
                    add("$key=${redact(v)}")
                } else {
                    add("$key=[REDACTED]")
                }
            }
        }
        return safeParts.joinToString(" ")
    }

    /** Safe UI-only display mask for local call-log rows (last 4 digits only, never full number). */
    fun maskPhoneForUi(number: String): String {
        val digits = number.filter(Char::isDigit)
        if (digits.length < 4) return "••••"
        return "•••" + digits.takeLast(4)
    }

    private fun looksLikeIsoDate(candidate: String): Boolean {
        val trimmed = candidate.trim()
        return trimmed.length == 10 &&
            trimmed[4] == '-' && trimmed[7] == '-' &&
            trimmed.substring(0, 4).all(Char::isDigit) &&
            trimmed.substring(5, 7).all(Char::isDigit) &&
            trimmed.substring(8, 10).all(Char::isDigit)
    }
}

enum class RelayLogLevel { INFO, WARN, ERROR }

interface RelayLog {
    fun record(level: RelayLogLevel, event: String, fields: Map<String, String> = emptyMap())
}

/** Logcat sink that enforces [RelayRedactor.formatEvent] on every relay log entry. */
object AndroidRelayLog : RelayLog {
    private const val TAG = "TolkienRelay"

    override fun record(level: RelayLogLevel, event: String, fields: Map<String, String>) {
        val line = RelayRedactor.formatEvent(event, fields)
        runCatching {
            when (level) {
                RelayLogLevel.INFO -> Log.i(TAG, line)
                RelayLogLevel.WARN -> Log.w(TAG, line)
                RelayLogLevel.ERROR -> Log.e(TAG, line)
            }
        }
    }
}

/** In-memory log sink for JVM unit tests to verify zero leakage of numbers, bodies, or tokens. */
class RecordingRelayLog : RelayLog {
    val lines = mutableListOf<String>()

    override fun record(level: RelayLogLevel, event: String, fields: Map<String, String>) {
        lines += "${level.name} " + RelayRedactor.formatEvent(event, fields)
    }
}
