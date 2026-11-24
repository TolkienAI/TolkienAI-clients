package ai.tolkien.client.settings

import java.util.Locale

data class CronPreset(val label: String, val expression: String)

data class RunRoutineResult(
    val started: Boolean,
    val message: String,
    val taskId: String = "",
    val unsupportedEndpoint: Boolean = false,
)

/**
 * 5-field cron parser, validator, and plain-English describer (minute hour dom month dow).
 * Shared contract with Windows CronSchedule.cs.
 */
object CronSchedule {
    val PRESETS: List<CronPreset> = listOf(
        CronPreset("Weekdays 9:00", "0 9 * * 1-5"),
        CronPreset("Every 15 min", "*/15 * * * *"),
        CronPreset("Every hour", "0 * * * *"),
        CronPreset("Daily 8:30", "30 8 * * *"),
        CronPreset("Mon 9:00", "0 9 * * 1"),
    )

    private val MONTH_NAMES = mapOf(
        "jan" to 1, "feb" to 2, "mar" to 3, "apr" to 4, "may" to 5, "jun" to 6,
        "jul" to 7, "aug" to 8, "sep" to 9, "oct" to 10, "nov" to 11, "dec" to 12,
    )

    private val DOW_NAMES = mapOf(
        "sun" to 0, "mon" to 1, "tue" to 2, "wed" to 3, "thu" to 4, "fri" to 5, "sat" to 6,
    )

    private val DOW_LABELS = listOf("Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat")

    fun normalize(raw: String?): String =
        (raw ?: "").trim().split(Regex("\\s+")).filter { it.isNotEmpty() }.joinToString(" ")

    /** Returns null when valid, or an actionable plain-English error message. */
    fun validate(raw: String?): String? {
        val norm = normalize(raw)
        if (norm.isEmpty()) return "Enter a 5-field cron schedule (minute hour day month weekday), e.g. 0 9 * * 1-5."
        val parts = norm.split(' ')
        if (parts.size != 5) return "Cron needs exactly 5 fields (minute hour day month weekday); got ${parts.size}."

        validateField(parts[0], 0, 59, null, "minute")?.let { return it }
        validateField(parts[1], 0, 23, null, "hour")?.let { return it }
        validateField(parts[2], 1, 31, null, "day of month")?.let { return it }
        validateField(parts[3], 1, 12, MONTH_NAMES, "month")?.let { return it }
        validateField(parts[4], 0, 7, DOW_NAMES, "weekday")?.let { return it }
        return null
    }

    private fun validateField(field: String, min: Int, max: Int, names: Map<String, Int>?, label: String): String? {
        for (seg in field.split(',')) {
            if (seg.isEmpty()) return "Empty value in $label field."
            val slash = seg.split('/')
            if (slash.size > 2) return "Invalid step '$seg' in $label field."
            if (slash.size == 2) {
                val step = slash[1].toIntOrNull()
                if (step == null || step <= 0 || step > max - min + 1) {
                    return "Step '${slash[1]}' in $label field must be a positive number."
                }
            }
            val rangePart = slash[0]
            if (rangePart == "*") continue
            val dash = rangePart.split('-')
            if (dash.size > 2) return "Invalid range '$rangePart' in $label field."
            val start = parseAtom(dash[0], min, max, names)
                ?: return "Value '${dash[0]}' in $label field must be between $min and $max."
            if (dash.size == 2) {
                val end = parseAtom(dash[1], min, max, names)
                    ?: return "Value '${dash[1]}' in $label field must be between $min and $max."
                if (start > end) return "Range '$rangePart' in $label field starts after its end."
            }
        }
        return null
    }

    private fun parseAtom(atom: String, min: Int, max: Int, names: Map<String, Int>?): Int? {
        val low = atom.lowercase(Locale.US)
        val v = names?.get(low) ?: low.toIntOrNull() ?: return null
        return if (v in min..max) v else null
    }

    fun describe(raw: String?): String {
        if (validate(raw) != null) return "Invalid cron expression"
        val p = normalize(raw).split(' ')
        val (min, hour, dom, mon, dow) = p

        if (min == "*" && hour == "*" && dom == "*" && mon == "*" && dow == "*") return "Every minute"
        if (min.startsWith("*/") && hour == "*" && dom == "*" && mon == "*" && dow == "*") {
            return "Every ${min.substring(2)} minutes"
        }
        val m0 = min.toIntOrNull()
        if (m0 != null && hour == "*" && dom == "*" && mon == "*" && dow == "*") {
            return if (m0 == 0) "Every hour on the hour" else "Every hour at :${m0.toString().padStart(2, '0')}"
        }
        if (m0 != null && hour.startsWith("*/") && dom == "*" && mon == "*" && dow == "*") {
            return if (m0 == 0) "Every ${hour.substring(2)} hours" else "Every ${hour.substring(2)} hours at :${m0.toString().padStart(2, '0')}"
        }
        val hh = hour.toIntOrNull()
        if (m0 != null && hh != null && mon == "*") {
            val clock = "${hh.toString().padStart(2, '0')}:${m0.toString().padStart(2, '0')}"
            if (dom == "*" && dow == "*") return "Every day at $clock"
            if (dom == "*" && (dow.equals("1-5", true) || dow.equals("mon-fri", true))) return "Weekdays (Mon\u2013Fri) at $clock"
            if (dom == "*" && dow.lowercase(Locale.US) in setOf("0,6", "6,0", "sat,sun", "sun,sat")) return "Weekends at $clock"
            val singleDow = if (dom == "*") parseAtom(dow, 0, 7, DOW_NAMES) else null
            if (singleDow != null) return "Every ${DOW_LABELS[singleDow % 7]} at $clock"
            if (dom != "*" && dow == "*") return "Day $dom of every month at $clock"
            if (dom == "*" && dow != "*") return "On weekdays ($dow) at $clock"
        }
        return "Cron: $min $hour $dom $mon $dow"
    }
}
