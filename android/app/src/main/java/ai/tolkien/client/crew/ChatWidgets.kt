package ai.tolkien.client.crew

import ai.tolkien.client.relay.ConnectorSignInGuard
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.booleanOrNull
import kotlinx.serialization.json.contentOrNull

enum class ChatWidgetKind {
    Buttons,
    Picker,
    Form,
    CredentialRequest,
    SignInHandoff,
}

data class ChatWidgetOption(
    val id: String,
    val label: String,
    val value: String,
    val style: String = "secondary",
)

data class ChatWidgetField(
    val id: String,
    val label: String,
    val kind: String = "text",
    val placeholder: String = "",
    val required: Boolean = false,
    val options: List<String> = emptyList(),
    val defaultValue: String = "",
)

data class ChatWidget(
    val id: String,
    val kind: ChatWidgetKind,
    val title: String,
    val description: String,
    val options: List<ChatWidgetOption> = emptyList(),
    val multiSelect: Boolean = false,
    val fields: List<ChatWidgetField> = emptyList(),
    val submitLabel: String = "",
    val botName: String = "",
    val purpose: String = "",
    val secretKeyName: String = "",
    val providerId: String = "",
    val fieldLabel: String = "",
    val placeholder: String = "",
    val cancelLabel: String = "",
    val serviceName: String = "",
    val actionUrl: String = "",
)

data class ParsedChatWidgets(
    val displayText: String,
    val widgets: List<ChatWidget>,
)

sealed class FormFormatResult {
    data class Ok(val reply: String) : FormFormatResult()
    data class Error(val message: String) : FormFormatResult()
}

/**
 * Strict, safe parser and formatter for native interactive chat widgets.
 * Security invariants:
 * - Only native buttons, pickers, forms, and secure credential request cards are accepted;
 *   html, script, webview, iframe, url, and unknown widget types are rejected silently.
 * - Strict caps on widget count, options, fields, byte size, and string lengths.
 * - Owner messages are never parsed for widgets.
 * - No action ever auto-fires; user tap sends a visible plain-text chat reply
 *   (and for CredentialRequest, the secret goes straight to the vault / Keystore and never enters chat).
 */
object ChatWidgetParser {
    const val MAX_WIDGETS_PER_MESSAGE = 3
    const val MAX_OPTIONS_PER_WIDGET = 8
    const val MAX_FIELDS_PER_FORM = 6
    const val MAX_BLOCK_BYTES = 16 * 1024
    const val MAX_TITLE_LENGTH = 120
    const val MAX_DESCRIPTION_LENGTH = 240
    const val MAX_LABEL_LENGTH = 80
    const val MAX_VALUE_LENGTH = 200
    const val MAX_PLACEHOLDER_LENGTH = 120
    const val MAX_SUBMIT_LABEL_LENGTH = 40
    const val MAX_USER_INPUT_LENGTH = 500
    const val MAX_SECRET_KEY_LENGTH = 64

    private val jsonParser = Json {
        ignoreUnknownKeys = true
        isLenient = false
    }

    private val fenceRegex = Regex(
        "```[ \\t]*(?:tolkien-widget|widget)[ \\t]*\\r?\\n([\\s\\S]*?)\\r?\\n?```",
        setOf(RegexOption.IGNORE_CASE),
    )

    private val allowedStyles = setOf("primary", "secondary", "danger")
    private val allowedFieldKinds = setOf("text", "multiline", "choice")

    fun parse(text: String?, allowWidgets: Boolean = true): ParsedChatWidgets {
        val raw = text.orEmpty()
        if (!allowWidgets || raw.isEmpty() || !raw.contains("```")) {
            return ParsedChatWidgets(raw, emptyList())
        }

        val widgets = mutableListOf<ChatWidget>()
        val sb = StringBuilder(raw.length)
        var lastIndex = 0

        for (match in fenceRegex.findAll(raw)) {
            sb.append(raw, lastIndex, match.range.first)
            val body = match.groupValues[1].trim()
            val parsed = tryParseBlock(body, widgets.size)
            if (parsed.isNotEmpty()) {
                for (w in parsed) {
                    if (widgets.size >= MAX_WIDGETS_PER_MESSAGE) break
                    widgets.add(w)
                }
            } else {
                // Keep unrecognized or malformed blocks untouched as harmless plain text.
                sb.append(match.value)
            }
            lastIndex = match.range.last + 1
        }

        if (widgets.isEmpty()) {
            return ParsedChatWidgets(raw, emptyList())
        }

        sb.append(raw, lastIndex, raw.length)
        val cleaned = sb.toString().replace(Regex("\\n{3,}"), "\n\n").trim()
        return ParsedChatWidgets(cleaned, widgets)
    }

    private fun tryParseBlock(json: String, existingCount: Int): List<ChatWidget> {
        if (json.isBlank() || json.toByteArray(Charsets.UTF_8).size > MAX_BLOCK_BYTES) {
            return emptyList()
        }
        val out = mutableListOf<ChatWidget>()
        try {
            val root: JsonElement = jsonParser.parseToJsonElement(json)
            when (root) {
                is JsonArray -> {
                    for (el in root) {
                        if (existingCount + out.size >= MAX_WIDGETS_PER_MESSAGE) break
                        val obj = el as? JsonObject ?: continue
                        tryParseWidget(obj, existingCount + out.size)?.let { out.add(it) }
                    }
                }
                is JsonObject -> {
                    val arr = root["widgets"] as? JsonArray
                    if (arr != null) {
                        for (el in arr) {
                            if (existingCount + out.size >= MAX_WIDGETS_PER_MESSAGE) break
                            val child = el as? JsonObject ?: continue
                            tryParseWidget(child, existingCount + out.size)?.let { out.add(it) }
                        }
                    } else {
                        tryParseWidget(root, existingCount)?.let { out.add(it) }
                    }
                }
                else -> Unit
            }
        } catch (_: Throwable) {
            return emptyList()
        }
        return out
    }

    private fun tryParseWidget(obj: JsonObject, index: Int): ChatWidget? {
        val typeRaw = firstString(obj, "type", "kind").lowercase()
        val kind = when (typeRaw) {
            "buttons", "button", "actions" -> ChatWidgetKind.Buttons
            "picker", "select", "choices" -> ChatWidgetKind.Picker
            "form" -> ChatWidgetKind.Form
            "credential_request", "credential", "secret_request" -> ChatWidgetKind.CredentialRequest
            "sign_in_handoff", "signin_handoff", "sign_in", "request_sign_in" -> ChatWidgetKind.SignInHandoff
            else -> return null
        }

        val id = cleanSingleLine(firstString(obj, "id"), 48).ifEmpty { "w${index + 1}" }
        val title = cleanSingleLine(firstString(obj, "title", "label", "prompt"), MAX_TITLE_LENGTH)
        val description = cleanMultiLine(firstString(obj, "description", "subtitle", "help"), MAX_DESCRIPTION_LENGTH)
        val submitLabel = cleanSingleLine(
            firstString(obj, "submit_label", "submitLabel", "confirm_label", "confirmLabel"),
            MAX_SUBMIT_LABEL_LENGTH,
        )

        return when (kind) {
            ChatWidgetKind.Buttons -> {
                val options = parseOptions(obj, "buttons", "options", "actions", "items")
                if (options.isEmpty()) null
                else ChatWidget(id, kind, title, description, options = options)
            }
            ChatWidgetKind.Picker -> {
                val options = parseOptions(obj, "options", "choices", "items")
                if (options.isEmpty()) null
                else {
                    val multi = firstBool(obj, "multi", "multi_select", "multiSelect", "multiple")
                    ChatWidget(
                        id = id,
                        kind = kind,
                        title = title,
                        description = description,
                        options = options,
                        multiSelect = multi,
                        submitLabel = submitLabel.ifEmpty { if (multi) "Send selection" else "Confirm" },
                    )
                }
            }
            ChatWidgetKind.Form -> {
                val fields = parseFields(obj)
                if (fields.isEmpty()) null
                else ChatWidget(
                    id = id,
                    kind = kind,
                    title = title,
                    description = description,
                    fields = fields,
                    submitLabel = submitLabel.ifEmpty { "Submit" },
                )
            }
            ChatWidgetKind.CredentialRequest -> {
                val botName = cleanSingleLine(firstString(obj, "bot_name", "botName", "bot", "requester"), MAX_LABEL_LENGTH)
                val purpose = cleanMultiLine(firstString(obj, "purpose", "reason", "why", "description"), MAX_DESCRIPTION_LENGTH)
                val secretKey = sanitizeSecretKeyName(
                    firstString(obj, "secret_name", "secretName", "key_name", "keyName", "name", "provider", "id"),
                )
                if (secretKey.isEmpty()) return null
                val providerId = sanitizeSecretKeyName(firstString(obj, "provider_id", "providerId", "provider")).lowercase()
                val fieldLabel = cleanSingleLine(firstString(obj, "field_label", "fieldLabel", "label"), MAX_LABEL_LENGTH)
                    .ifEmpty { "Secret or API key" }
                val placeholder = cleanSingleLine(firstString(obj, "placeholder", "hint"), MAX_PLACEHOLDER_LENGTH)
                    .ifEmpty { "Enter secret (never shown in chat)" }
                val cancelLabel = cleanSingleLine(firstString(obj, "cancel_label", "cancelLabel", "decline_label"), MAX_SUBMIT_LABEL_LENGTH)
                    .ifEmpty { "Decline" }
                ChatWidget(
                    id = id,
                    kind = kind,
                    title = title.ifEmpty { "Save credential ($secretKey)" },
                    description = description,
                    submitLabel = submitLabel.ifEmpty { "Save securely" },
                    botName = botName,
                    purpose = purpose,
                    secretKeyName = secretKey,
                    providerId = providerId,
                    fieldLabel = fieldLabel,
                    placeholder = placeholder,
                    cancelLabel = cancelLabel,
                )
            }
            ChatWidgetKind.SignInHandoff -> {
                val botName = cleanSingleLine(firstString(obj, "bot_name", "botName", "bot", "requester"), MAX_LABEL_LENGTH)
                val service = cleanSingleLine(firstString(obj, "service", "service_name", "serviceName", "site", "provider"), MAX_LABEL_LENGTH)
                    .ifEmpty { title }
                if (service.isEmpty()) return null
                val purpose = cleanMultiLine(firstString(obj, "purpose", "reason", "why", "instructions", "description"), MAX_DESCRIPTION_LENGTH)
                val rawUrl = firstString(obj, "url", "sign_in_url", "signInUrl", "action_url", "actionUrl").trim()
                val safeUrl = if (ConnectorSignInGuard.isSafeAuthUrl(rawUrl, allowLoopback = false)) rawUrl else ""
                val cancelLabel = cleanSingleLine(firstString(obj, "cancel_label", "cancelLabel"), MAX_SUBMIT_LABEL_LENGTH)
                    .ifEmpty { "Cancel" }
                ChatWidget(
                    id = id,
                    kind = kind,
                    title = title.ifEmpty { "Sign in to $service" },
                    description = description,
                    submitLabel = submitLabel.ifEmpty { "I signed in" },
                    botName = botName,
                    purpose = purpose,
                    cancelLabel = cancelLabel,
                    serviceName = service,
                    actionUrl = safeUrl,
                )
            }
        }
    }

    fun sanitizeSecretKeyName(raw: String?): String {
        if (raw.isNullOrBlank()) return ""
        val sb = StringBuilder(minOf(raw.length, MAX_SECRET_KEY_LENGTH))
        for (ch in raw.trim()) {
            if ((ch in 'a'..'z') || (ch in 'A'..'Z') || (ch in '0'..'9') || ch == '_' || ch == '-') {
                sb.append(ch)
                if (sb.length >= MAX_SECRET_KEY_LENGTH) break
            }
        }
        return sb.toString().trim('_', '-')
    }

    /**
     * Secret-free confirmation message sent to chat after saving directly to vault or Android Keystore.
     */
    fun formatCredentialSavedReply(widget: ChatWidget, storedInVault: Boolean): String {
        val key = sanitizeSecretKeyName(widget.secretKeyName).ifEmpty { "credential" }
        val where = if (storedInVault) "your TolkienAI vault" else "this device's secure store"
        return "Saved $key securely in $where. You can continue."
    }

    fun formatSignInConfirmedReply(widget: ChatWidget): String {
        val service = cleanSingleLine(widget.serviceName, MAX_LABEL_LENGTH)
        return if (service.isEmpty()) "Done — sign-in completed. You can continue."
        else "Done — signed in to $service. You can continue."
    }

    fun formatSignInCancelledReply(widget: ChatWidget): String {
        val service = cleanSingleLine(widget.serviceName, MAX_LABEL_LENGTH)
        return if (service.isEmpty()) "Cancelled sign-in."
        else "Cancelled sign-in for $service."
    }

    fun formatCredentialDeclinedReply(widget: ChatWidget): String {
        val key = sanitizeSecretKeyName(widget.secretKeyName)
        return if (key.isEmpty()) "Declined credential request. Nothing was saved."
        else "Declined credential request for $key. Nothing was saved."
    }

    private fun parseOptions(obj: JsonObject, vararg keys: String): List<ChatWidgetOption> {
        val arr = keys.firstNotNullOfOrNull { obj[it] as? JsonArray } ?: return emptyList()
        val out = mutableListOf<ChatWidgetOption>()
        for ((i, item) in arr.withIndex()) {
            if (out.size >= MAX_OPTIONS_PER_WIDGET) break
            when (item) {
                is JsonPrimitive -> if (item.isString) {
                    val label = cleanSingleLine(item.content, MAX_LABEL_LENGTH)
                    if (label.isNotEmpty()) out.add(ChatWidgetOption("o${i + 1}", label, label))
                }
                is JsonObject -> {
                    val label = cleanSingleLine(firstString(item, "label", "title", "text"), MAX_LABEL_LENGTH)
                    if (label.isEmpty()) continue
                    val value = cleanSingleLine(firstString(item, "value", "reply", "payload"), MAX_VALUE_LENGTH).ifEmpty { label }
                    val id = cleanSingleLine(firstString(item, "id"), 48).ifEmpty { "o${i + 1}" }
                    val styleRaw = cleanSingleLine(firstString(item, "style", "tone", "variant"), 16).lowercase()
                    val style = if (styleRaw in allowedStyles) styleRaw else "secondary"
                    out.add(ChatWidgetOption(id, label, value, style))
                }
                else -> Unit
            }
        }
        return out
    }

    private fun parseFields(obj: JsonObject): List<ChatWidgetField> {
        val arr = obj["fields"] as? JsonArray ?: return emptyList()
        val out = mutableListOf<ChatWidgetField>()
        for ((i, el) in arr.withIndex()) {
            if (out.size >= MAX_FIELDS_PER_FORM) break
            val item = el as? JsonObject ?: continue
            val label = cleanSingleLine(firstString(item, "label", "title", "name"), MAX_LABEL_LENGTH)
            if (label.isEmpty()) continue
            val id = cleanSingleLine(firstString(item, "id", "name"), 48).ifEmpty { "f${i + 1}" }
            var kindRaw = cleanSingleLine(firstString(item, "type", "kind"), 16).lowercase()
            if (kindRaw == "select") kindRaw = "choice"
            if (kindRaw == "textarea") kindRaw = "multiline"
            var kind = if (kindRaw in allowedFieldKinds) kindRaw else "text"
            val placeholder = cleanSingleLine(firstString(item, "placeholder", "hint"), MAX_PLACEHOLDER_LENGTH)
            val required = firstBool(item, "required")
            val def = cleanSingleLine(firstString(item, "default", "default_value", "defaultValue", "value"), MAX_VALUE_LENGTH)

            val options = mutableListOf<String>()
            if (kind == "choice") {
                val optArr = item["options"] as? JsonArray
                if (optArr != null) {
                    for (o in optArr) {
                        if (options.size >= MAX_OPTIONS_PER_WIDGET) break
                        val text = when (o) {
                            is JsonPrimitive -> if (o.isString) cleanSingleLine(o.content, MAX_LABEL_LENGTH) else ""
                            is JsonObject -> cleanSingleLine(firstString(o, "label", "value"), MAX_LABEL_LENGTH)
                            else -> ""
                        }
                        if (text.isNotEmpty() && text !in options) options.add(text)
                    }
                }
                if (options.isEmpty()) kind = "text"
            }

            out.add(ChatWidgetField(id, label, kind, placeholder, required, options, def))
        }
        return out
    }

    fun formatButtonReply(widget: ChatWidget, option: ChatWidgetOption): String {
        val value = cleanSingleLine(option.value.ifBlank { option.label }, MAX_VALUE_LENGTH)
        return if (widget.title.isBlank()) value else "${widget.title}: $value"
    }

    fun formatPickerReply(widget: ChatWidget, selected: List<ChatWidgetOption>): String {
        val values = selected
            .map { cleanSingleLine(it.value.ifBlank { it.label }, MAX_VALUE_LENGTH) }
            .filter { it.isNotEmpty() }
        if (values.isEmpty()) return ""
        val joined = values.joinToString(", ")
        return if (widget.title.isBlank()) joined else "${widget.title}: $joined"
    }

    fun formatFormReply(widget: ChatWidget, values: Map<String, String>): FormFormatResult {
        val lines = mutableListOf<String>()
        if (widget.title.isNotBlank()) lines.add("${widget.title}:")

        for (field in widget.fields) {
            val raw = values[field.id].orEmpty()
            val cleaned = if (field.kind == "multiline") {
                cleanMultiLine(raw, MAX_USER_INPUT_LENGTH)
            } else {
                cleanSingleLine(raw, MAX_USER_INPUT_LENGTH)
            }
            if (field.required && cleaned.isEmpty()) {
                return FormFormatResult.Error("Please fill in \"${field.label}\".")
            }
            if (cleaned.isNotEmpty()) {
                lines.add("- ${field.label}: $cleaned")
            }
        }

        if (lines.isEmpty() || (lines.size == 1 && widget.title.isNotBlank())) {
            return FormFormatResult.Error("Please enter at least one value before submitting.")
        }
        return FormFormatResult.Ok(lines.joinToString("\n"))
    }

    fun cleanSingleLine(s: String, maxLen: Int): String {
        if (s.isEmpty()) return ""
        val sb = StringBuilder(minOf(s.length, maxLen))
        for (ch in s) {
            if (ch == '\r' || ch == '\n' || ch == '\t') sb.append(' ')
            else if (!ch.isISOControl()) sb.append(ch)
            if (sb.length >= maxLen) break
        }
        return sb.toString().trim()
    }

    fun cleanMultiLine(s: String, maxLen: Int): String {
        if (s.isEmpty()) return ""
        val sb = StringBuilder(minOf(s.length, maxLen))
        for (ch in s) {
            if (ch == '\r') continue
            if (ch == '\n' || ch == '\t' || !ch.isISOControl()) sb.append(ch)
            if (sb.length >= maxLen) break
        }
        return sb.toString().trim()
    }

    private fun firstString(obj: JsonObject, vararg keys: String): String {
        for (k in keys) {
            val p = obj[k] as? JsonPrimitive ?: continue
            if (p.isString) {
                val v = p.contentOrNull
                if (!v.isNullOrBlank()) return v
            }
        }
        return ""
    }

    private fun firstBool(obj: JsonObject, vararg keys: String): Boolean {
        for (k in keys) {
            val p = obj[k] as? JsonPrimitive ?: continue
            val b = p.booleanOrNull
            if (b != null) return b
        }
        return false
    }
}
