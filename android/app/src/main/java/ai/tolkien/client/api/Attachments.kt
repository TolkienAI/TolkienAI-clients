package ai.tolkien.client.api

import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import java.util.Locale

/**
 * A staged image or file attachment for chat (#55).
 *
 * Wire shape is a clearly marked stub contract matching the planned service attachments payload:
 * `{ "name", "mime_type", "size_bytes", "data_base64" }`. The service does not yet expose an
 * attachments endpoint; the client sends this shape when attachments are staged and falls back
 * honestly if an older service rejects or ignores it.
 */
data class ChatAttachment(
    val id: String,
    val name: String,
    val mimeType: String,
    val sizeBytes: Long,
    val base64Data: String,
    val textPreview: String? = null,
) {
    val isImage: Boolean get() = mimeType.startsWith("image/", ignoreCase = true)
    /** Shape-distinct text badge (never rely on color alone). */
    val kindBadge: String get() = if (isImage) "IMG" else "FILE"

    /** Stub wire contract for service #55 attachments array. */
    fun toJson(): JsonObject = JsonObject(
        linkedMapOf(
            "name" to JsonPrimitive(name),
            "mime_type" to JsonPrimitive(mimeType),
            "size_bytes" to JsonPrimitive(sizeBytes),
            "data_base64" to JsonPrimitive(base64Data),
        ),
    )
}

object AttachmentRules {
    const val MAX_COUNT = 4
    const val MAX_FILE_BYTES = 10L * 1024 * 1024
    const val MAX_TOTAL_BYTES = 20L * 1024 * 1024
    const val MAX_INLINE_TEXT_BYTES = 64 * 1024

    private val TEXT_EXTENSIONS = setOf(
        "txt", "md", "markdown", "json", "yaml", "yml", "xml", "csv", "tsv", "log",
        "kt", "kts", "java", "cs", "py", "js", "ts", "tsx", "jsx", "html", "css",
        "sql", "sh", "ps1", "bat", "toml", "ini", "cfg", "env", "gradle", "properties",
    )

    fun isTextLike(name: String, mimeType: String): Boolean {
        val m = mimeType.lowercase(Locale.US)
        if (m.startsWith("text/") || m == "application/json" || m == "application/xml" || m == "application/x-yaml") {
            return true
        }
        val ext = name.substringAfterLast('.', "").lowercase(Locale.US)
        return ext.isNotEmpty() && ext in TEXT_EXTENSIONS
    }

    /**
     * Validates adding a new attachment. Returns null if allowed, or an actionable message with
     * alternatives (never a hard "no").
     */
    fun validateAdd(current: List<ChatAttachment>, name: String, mimeType: String, sizeBytes: Long): String? {
        if (current.size >= MAX_COUNT) {
            return "Up to $MAX_COUNT attachments fit per message — remove one or send a second message."
        }
        if (sizeBytes <= 0L) {
            return "$name looks empty — pick another file or paste text directly into chat."
        }
        if (sizeBytes > MAX_FILE_BYTES) {
            return "$name (${formatSize(sizeBytes)}) is over the ${formatSize(MAX_FILE_BYTES)} per-file limit — resize or compress it, or share a smaller excerpt."
        }
        val nextTotal = current.sumOf { it.sizeBytes } + sizeBytes
        if (nextTotal > MAX_TOTAL_BYTES) {
            return "Total attachments would exceed ${formatSize(MAX_TOTAL_BYTES)} — send the staged items first, then attach $name."
        }
        return null
    }

    fun formatSize(bytes: Long): String = when {
        bytes < 1024L -> "$bytes B"
        bytes < 1024L * 1024L -> String.format(Locale.US, "%.1f KB", bytes / 1024.0)
        else -> String.format(Locale.US, "%.1f MB", bytes / (1024.0 * 1024.0))
    }

    /** Local chat bubble summary so the user always sees what they attached. */
    fun formatOutgoingSummary(text: String, attachments: List<ChatAttachment>): String {
        if (attachments.isEmpty()) return text.trim()
        val tags = attachments.joinToString("\n") { att ->
            val kind = if (att.isImage) "Image" else "File"
            "[$kind: ${att.name} \u00b7 ${formatSize(att.sizeBytes)}]"
        }
        val body = text.trim()
        return if (body.isEmpty()) tags else "$tags\n\n$body"
    }

    /**
     * Builds a text-only fallback payload when the user opts to send text-file contents inline
     * against a service that does not support the #55 attachments array yet.
     */
    fun buildTextFallback(text: String, attachments: List<ChatAttachment>): String {
        val parts = mutableListOf<String>()
        val trimmed = text.trim()
        if (trimmed.isNotEmpty()) parts += trimmed
        attachments.forEach { att ->
            val preview = att.textPreview?.trim()
            if (!preview.isNullOrEmpty()) {
                parts += "--- Attached file: ${att.name} ---\n$preview"
            } else {
                parts += "[Attachment staged (${att.kindBadge}): ${att.name}, ${att.mimeType}, ${formatSize(att.sizeBytes)}]"
            }
        }
        return parts.joinToString("\n\n")
    }
}

enum class VisionState {
    NOT_NEEDED,
    ACTIVE_READY,
    AUTO_SWITCHED,
    MISSING_VISION_MODEL,
}

data class VisionDecision(
    val state: VisionState,
    val effectiveBrain: String?,
    val effectiveLabel: String,
    val suggestedBrain: BrainStatus?,
    val badge: String,
    val message: String,
) {
    val needed: Boolean get() = state != VisionState.NOT_NEEDED
}

/**
 * Ensures a vision-capable LLM (brain) is active whenever image attachments are staged (#55).
 * Reads explicit `supports_vision` / `vision` flags from `/api/status` when present, and falls back
 * to well-known multimodal model identifiers so existing services still get accurate vision guidance.
 */
object VisionModelResolver {
    private val KNOWN_VISION_HINTS = listOf(
        "vision", "claude-3", "claude-4", "claude-sonnet", "claude-opus", "claude-haiku",
        "gpt-4o", "gpt-4.1", "gpt-4-turbo", "gpt-5", "o3", "o4",
        "gemini", "llava", "qwen2-vl", "qwen2.5-vl", "qwen-vl", "pixtral",
        "llama-3.2-vision", "llama-4", "moondream", "minicpm-v", "gemma-3", "grok-2-vision", "grok-4",
    )

    fun supportsVision(brain: BrainStatus): Boolean {
        brain.supportsVision?.let { return it }
        val hay = "${brain.name} ${brain.label} ${brain.model}".lowercase(Locale.US)
        return KNOWN_VISION_HINTS.any { it in hay }
    }

    fun resolve(
        attachments: List<ChatAttachment>,
        selectedBrain: String,
        defaultBrain: String,
        brains: List<BrainStatus>,
    ): VisionDecision {
        val hasImage = attachments.any { it.isImage }
        if (!hasImage) {
            return VisionDecision(
                state = VisionState.NOT_NEEDED,
                effectiveBrain = selectedBrain.ifBlank { null },
                effectiveLabel = "",
                suggestedBrain = null,
                badge = "",
                message = "",
            )
        }

        val targetName = selectedBrain.ifBlank { defaultBrain }
        val active = brains.firstOrNull { it.name.equals(targetName, ignoreCase = true) }
        if (active != null && active.ready && supportsVision(active)) {
            val label = active.label.ifBlank { active.name }
            return VisionDecision(
                state = VisionState.ACTIVE_READY,
                effectiveBrain = active.name,
                effectiveLabel = label,
                suggestedBrain = active,
                badge = "VISION READY",
                message = "Vision LLM (brain) active: $label",
            )
        }

        val readyVision = brains.firstOrNull { it.ready && supportsVision(it) }
        if (readyVision != null) {
            val label = readyVision.label.ifBlank { readyVision.name }
            val currentLabel = active?.label?.ifBlank { active.name } ?: targetName.ifBlank { "current brain" }
            return VisionDecision(
                state = VisionState.AUTO_SWITCHED,
                effectiveBrain = readyVision.name,
                effectiveLabel = label,
                suggestedBrain = readyVision,
                badge = "VISION AUTO",
                message = "Using vision LLM (brain) $label for images ($currentLabel is text-only).",
            )
        }

        return VisionDecision(
            state = VisionState.MISSING_VISION_MODEL,
            effectiveBrain = selectedBrain.ifBlank { null },
            effectiveLabel = "",
            suggestedBrain = null,
            badge = "VISION NEEDED",
            message = "Images need a ready vision LLM (brain). Open LLM (brain) settings to add one, or remove images to send text.",
        )
    }
}
