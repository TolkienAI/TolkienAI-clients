package ai.tolkien.client.ui

import ai.tolkien.client.crew.ChatWidget
import ai.tolkien.client.crew.ChatWidgetKind
import ai.tolkien.client.crew.ChatWidgetParser
import ai.tolkien.client.crew.FormFormatResult
import ai.tolkien.client.relay.ConnectorSignInGuard
import android.content.Intent
import android.net.Uri
import androidx.compose.ui.platform.LocalContext
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.FilterChip
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateMapOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.input.PasswordVisualTransformation
import androidx.compose.ui.text.input.PlatformImeOptions
import androidx.compose.ui.unit.dp
import kotlinx.coroutines.launch

/**
 * Native Jetpack Compose cards for interactive chat widgets
 * (Buttons, Pickers, Forms, and Secure Credential Requests).
 * Security invariants:
 * - Native Compose controls only (no WebView, no HTML, no JavaScript).
 * - Every action fires ONLY on an explicit user tap.
 * - Credential requests use masked password input with autocorrect and IME personalized learning
 *   disabled, save directly to vault or Android Keystore, clear the field immediately, and NEVER
 *   write the secret to chat history, logs, notifications, or preferences.
 */
@OptIn(ExperimentalLayoutApi::class)
@Composable
fun ChatWidgetCard(
    messageKey: String,
    widget: ChatWidget,
    submittedSummary: String?,
    enabled: Boolean,
    onSubmitReply: (widgetStateKey: String, replyText: String, summary: String) -> Unit,
    onSubmitCredential: (suspend (ChatWidget, String) -> Result<Pair<String, String>>)? = null,
) {
    val cs = MaterialTheme.colorScheme
    val stateKey = "$messageKey::${widget.id}"
    val interactive = enabled && submittedSummary == null
    var validationError by remember(stateKey) { mutableStateOf("") }
    var busy by remember(stateKey) { mutableStateOf(false) }
    val scope = rememberCoroutineScope()
    val context = LocalContext.current

    Surface(
        color = cs.surfaceContainer,
        shape = RoundedCornerShape(14.dp),
        border = BorderStroke(1.dp, cs.outlineVariant),
        modifier = Modifier.fillMaxWidth(),
    ) {
        Column(
            Modifier.padding(horizontal = 12.dp, vertical = 10.dp),
            verticalArrangement = Arrangement.spacedBy(8.dp),
        ) {
            if (widget.title.isNotBlank()) {
                Text(widget.title, style = MaterialTheme.typography.titleSmall, color = cs.onSurface)
            }
            if (widget.description.isNotBlank()) {
                Text(widget.description, style = MaterialTheme.typography.bodySmall, color = cs.onSurfaceVariant)
            }

            when (widget.kind) {
                ChatWidgetKind.Buttons -> {
                    FlowRow(
                        horizontalArrangement = Arrangement.spacedBy(8.dp),
                        verticalArrangement = Arrangement.spacedBy(6.dp),
                    ) {
                        widget.options.forEach { opt ->
                            val onTap = {
                                val reply = ChatWidgetParser.formatButtonReply(widget, opt)
                                if (reply.isNotBlank()) {
                                    onSubmitReply(stateKey, reply, "Sent: ${opt.label}")
                                }
                            }
                            when (opt.style) {
                                "primary" -> Button(onClick = onTap, enabled = interactive) {
                                    Text(opt.label)
                                }
                                "danger" -> Button(
                                    onClick = onTap,
                                    enabled = interactive,
                                    colors = ButtonDefaults.buttonColors(
                                        containerColor = cs.errorContainer,
                                        contentColor = cs.onErrorContainer,
                                    ),
                                ) { Text(opt.label) }
                                else -> OutlinedButton(onClick = onTap, enabled = interactive) {
                                    Text(opt.label)
                                }
                            }
                        }
                    }
                }

                ChatWidgetKind.Picker -> {
                    var selectedIds by remember(stateKey) { mutableStateOf(setOf<String>()) }
                    FlowRow(
                        horizontalArrangement = Arrangement.spacedBy(6.dp),
                        verticalArrangement = Arrangement.spacedBy(4.dp),
                    ) {
                        widget.options.forEach { opt ->
                            val isSelected = opt.id in selectedIds
                            FilterChip(
                                selected = isSelected,
                                enabled = interactive,
                                onClick = {
                                    validationError = ""
                                    selectedIds = if (widget.multiSelect) {
                                        if (isSelected) selectedIds - opt.id else selectedIds + opt.id
                                    } else {
                                        if (isSelected) emptySet() else setOf(opt.id)
                                    }
                                },
                                label = { Text(opt.label) },
                            )
                        }
                    }
                    Button(
                        enabled = interactive,
                        onClick = {
                            val chosen = widget.options.filter { it.id in selectedIds }
                            if (chosen.isEmpty()) {
                                validationError = "Choose an option first."
                                return@Button
                            }
                            validationError = ""
                            val reply = ChatWidgetParser.formatPickerReply(widget, chosen)
                            val labelList = chosen.joinToString(", ") { it.label }
                            onSubmitReply(stateKey, reply, "Sent: $labelList")
                        },
                    ) {
                        Text(widget.submitLabel.ifBlank { "Confirm" })
                    }
                }

                ChatWidgetKind.Form -> {
                    val values = remember(stateKey) {
                        mutableStateMapOf<String, String>().apply {
                            widget.fields.forEach { f ->
                                val init = f.defaultValue.ifBlank {
                                    if (f.kind == "choice") f.options.firstOrNull().orEmpty() else ""
                                }
                                put(f.id, init)
                            }
                        }
                    }

                    widget.fields.forEach { field ->
                        Column(verticalArrangement = Arrangement.spacedBy(4.dp)) {
                            Text(
                                text = if (field.required) "${field.label} *" else field.label,
                                style = MaterialTheme.typography.labelMedium,
                                color = cs.onSurfaceVariant,
                            )
                            if (field.kind == "choice" && field.options.isNotEmpty()) {
                                FlowRow(
                                    horizontalArrangement = Arrangement.spacedBy(6.dp),
                                    verticalArrangement = Arrangement.spacedBy(4.dp),
                                ) {
                                    field.options.forEach { optLabel ->
                                        val selected = values[field.id] == optLabel
                                        FilterChip(
                                            selected = selected,
                                            enabled = interactive,
                                            onClick = {
                                                validationError = ""
                                                values[field.id] = optLabel
                                            },
                                            label = { Text(optLabel) },
                                        )
                                    }
                                }
                            } else {
                                OutlinedTextField(
                                    value = values[field.id].orEmpty(),
                                    onValueChange = { next ->
                                        validationError = ""
                                        values[field.id] = next.take(ChatWidgetParser.MAX_USER_INPUT_LENGTH)
                                    },
                                    enabled = interactive,
                                    singleLine = field.kind != "multiline",
                                    minLines = if (field.kind == "multiline") 2 else 1,
                                    maxLines = if (field.kind == "multiline") 4 else 1,
                                    placeholder = if (field.placeholder.isNotBlank()) {
                                        { Text(field.placeholder) }
                                    } else null,
                                    modifier = Modifier.fillMaxWidth(),
                                )
                            }
                        }
                    }

                    Spacer(Modifier.height(2.dp))
                    Button(
                        enabled = interactive,
                        onClick = {
                            when (val res = ChatWidgetParser.formatFormReply(widget, values.toMap())) {
                                is FormFormatResult.Error -> validationError = res.message
                                is FormFormatResult.Ok -> {
                                    validationError = ""
                                    onSubmitReply(stateKey, res.reply, "Form submitted.")
                                }
                            }
                        },
                    ) {
                        Text(widget.submitLabel.ifBlank { "Submit" })
                    }
                }

                ChatWidgetKind.CredentialRequest -> {
                    // Secret stays in local transient memory only, never saved in ViewModel or chat history.
                    var secretInput by remember(stateKey) { mutableStateOf("") }
                    if (widget.botName.isNotBlank()) {
                        Text(
                            text = "Requested by ${widget.botName}",
                            style = MaterialTheme.typography.labelMedium,
                            color = cs.primary,
                        )
                    }
                    if (widget.purpose.isNotBlank()) {
                        Text(
                            text = "Purpose: ${widget.purpose}",
                            style = MaterialTheme.typography.bodySmall,
                            color = cs.onSurfaceVariant,
                        )
                    }
                    Text(
                        text = "${widget.fieldLabel.ifBlank { "Secret" }} (${widget.secretKeyName})",
                        style = MaterialTheme.typography.labelMedium,
                        color = cs.onSurfaceVariant,
                    )
                    OutlinedTextField(
                        value = secretInput,
                        onValueChange = { next ->
                            validationError = ""
                            secretInput = next.take(512)
                        },
                        enabled = interactive && !busy,
                        singleLine = true,
                        visualTransformation = PasswordVisualTransformation(),
                        keyboardOptions = KeyboardOptions(
                            keyboardType = KeyboardType.Password,
                            autoCorrectEnabled = false,
                            imeAction = ImeAction.Done,
                            platformImeOptions = PlatformImeOptions(privateImeOptions = "nm"),
                        ),
                        placeholder = {
                            Text(widget.placeholder.ifBlank { "Enter secret (never sent to chat)" })
                        },
                        modifier = Modifier.fillMaxWidth(),
                    )
                    Text(
                        text = "Saved directly to your vault or Android Keystore. Never shown in chat history or logs.",
                        style = MaterialTheme.typography.labelSmall,
                        color = cs.onSurfaceVariant,
                    )
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        Button(
                            enabled = interactive && !busy && onSubmitCredential != null,
                            onClick = {
                                val raw = secretInput
                                secretInput = ""
                                if (raw.isBlank()) {
                                    validationError = "Enter a value first, or tap Decline."
                                    return@Button
                                }
                                validationError = ""
                                busy = true
                                scope.launch {
                                    try {
                                        val res = onSubmitCredential?.invoke(widget, raw)
                                        if (res != null && res.isSuccess) {
                                            val (reply, summary) = res.getOrThrow()
                                            onSubmitReply(stateKey, reply, summary)
                                        } else {
                                            validationError = "Could not save securely. Check vault status and try again."
                                        }
                                    } finally {
                                        busy = false
                                    }
                                }
                            },
                        ) {
                            Text(if (busy) "Saving..." else widget.submitLabel.ifBlank { "Save securely" })
                        }
                        OutlinedButton(
                            enabled = interactive && !busy,
                            onClick = {
                                secretInput = ""
                                validationError = ""
                                val reply = ChatWidgetParser.formatCredentialDeclinedReply(widget)
                                onSubmitReply(stateKey, reply, "Declined — nothing was saved.")
                            },
                        ) {
                            Text(widget.cancelLabel.ifBlank { "Decline" })
                        }
                    }
                }

                ChatWidgetKind.SignInHandoff -> {
                    // Text-only sign-in handoff: never collects passwords or verification codes.
                    if (widget.botName.isNotBlank()) {
                        Text(
                            text = "Requested by ${widget.botName}",
                            style = MaterialTheme.typography.labelMedium,
                            color = cs.primary,
                        )
                    }
                    if (widget.serviceName.isNotBlank()) {
                        Text(
                            text = "Service: ${widget.serviceName}",
                            style = MaterialTheme.typography.labelMedium,
                            color = cs.onSurface,
                        )
                    }
                    if (widget.purpose.isNotBlank()) {
                        Text(
                            text = widget.purpose,
                            style = MaterialTheme.typography.bodySmall,
                            color = cs.onSurfaceVariant,
                        )
                    }
                    Text(
                        text = "Sign in directly on the site yourself. TolkienAI never asks for your password or verification code here.",
                        style = MaterialTheme.typography.labelSmall,
                        color = cs.onSurfaceVariant,
                    )
                    val safeUrl = widget.actionUrl.takeIf {
                        ConnectorSignInGuard.isSafeAuthUrl(it, allowLoopback = false)
                    }
                    FlowRow(
                        horizontalArrangement = Arrangement.spacedBy(8.dp),
                        verticalArrangement = Arrangement.spacedBy(6.dp),
                    ) {
                        if (safeUrl != null) {
                            OutlinedButton(
                                enabled = interactive,
                                onClick = {
                                    if (!ConnectorSignInGuard.isSafeAuthUrl(safeUrl, allowLoopback = false)) {
                                        validationError = "Refused to open an unsafe sign-in link."
                                    } else {
                                        validationError = ""
                                        runCatching {
                                            context.startActivity(Intent(Intent.ACTION_VIEW, Uri.parse(safeUrl)))
                                        }.onFailure {
                                            validationError = "Could not open browser for sign-in."
                                        }
                                    }
                                },
                            ) {
                                Text("Open sign-in page")
                            }
                        }
                        Button(
                            enabled = interactive,
                            onClick = {
                                validationError = ""
                                val reply = ChatWidgetParser.formatSignInConfirmedReply(widget)
                                onSubmitReply(stateKey, reply, "Confirmed sign-in (no secret shared).")
                            },
                        ) {
                            Text(widget.submitLabel.ifBlank { "I signed in" })
                        }
                        OutlinedButton(
                            enabled = interactive,
                            onClick = {
                                validationError = ""
                                val reply = ChatWidgetParser.formatSignInCancelledReply(widget)
                                onSubmitReply(stateKey, reply, "Sign-in cancelled.")
                            },
                        ) {
                            Text(widget.cancelLabel.ifBlank { "Cancel" })
                        }
                    }
                }
            }

            if (validationError.isNotBlank()) {
                Text(validationError, style = MaterialTheme.typography.labelSmall, color = cs.error)
            }
            if (!submittedSummary.isNullOrBlank()) {
                Text(submittedSummary, style = MaterialTheme.typography.labelSmall, color = cs.primary)
            }
        }
    }
}
