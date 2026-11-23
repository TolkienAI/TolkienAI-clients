package ai.tolkien.client.relay

import ai.tolkien.client.api.Approval
import ai.tolkien.client.api.bool
import ai.tolkien.client.api.objs
import ai.tolkien.client.api.str
import ai.tolkien.client.api.strList
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive

// ---------------------------------------------------------------- Relay wire models (connectors-relay-contract.md)

data class SmsJob(
    val jobId: String,
    val approvalId: String,
    val to: String,
    val body: String,
    val createdAt: String = "",
) {
    override fun toString(): String = "SmsJob(jobId=$jobId, approvalId=$approvalId, to=[REDACTED], body=[REDACTED])"

    companion object {
        fun from(o: JsonObject): SmsJob = SmsJob(
            jobId = o.str("job_id"),
            approvalId = o.str("approval_id"),
            to = o.str("to"),
            body = o.str("body"),
            createdAt = o.str("created_at"),
        )
    }
}

data class CallJob(
    val jobId: String,
    val approvalId: String,
    val to: String,
    val createdAt: String = "",
) {
    override fun toString(): String = "CallJob(jobId=$jobId, approvalId=$approvalId, to=[REDACTED])"

    companion object {
        fun from(o: JsonObject): CallJob = CallJob(
            jobId = o.str("job_id"),
            approvalId = o.str("approval_id"),
            to = o.str("to"),
            createdAt = o.str("created_at"),
        )
    }
}

data class InboundSms(
    val from: String,
    val body: String,
    val receivedAt: String,
    val deviceMessageId: String,
) {
    fun toJson(): JsonObject = JsonObject(
        linkedMapOf(
            "from" to JsonPrimitive(from),
            "body" to JsonPrimitive(body),
            "received_at" to JsonPrimitive(receivedAt),
            "device_message_id" to JsonPrimitive(deviceMessageId),
        ),
    )

    override fun toString(): String =
        "InboundSms(deviceMessageId=$deviceMessageId, from=[REDACTED], body=[REDACTED])"
}

data class CallLogEntry(
    val number: String,
    val direction: String, // "outgoing" | "incoming" | "missed"
    val durationSeconds: Int,
    val at: String,
    val deviceCallId: String,
) {
    fun toJson(): JsonObject = JsonObject(
        linkedMapOf(
            "number" to JsonPrimitive(number),
            "direction" to JsonPrimitive(direction),
            "duration_seconds" to JsonPrimitive(durationSeconds),
            "at" to JsonPrimitive(at),
            "device_call_id" to JsonPrimitive(deviceCallId),
        ),
    )

    override fun toString(): String =
        "CallLogEntry(deviceCallId=$deviceCallId, direction=$direction, number=[REDACTED])"
}

enum class JobResultStatus(val wire: String) {
    Sent("sent"),
    Failed("failed"),
    CallPlaced("call_placed"),
    CallFailed("call_failed"),
}

data class RelayJobResult(
    val approvalId: String,
    val status: JobResultStatus,
    val error: String? = null,
    val completedAt: String,
) {
    fun toJson(): JsonObject {
        val m = linkedMapOf<String, kotlinx.serialization.json.JsonElement>(
            "approval_id" to JsonPrimitive(approvalId),
            "status" to JsonPrimitive(status.wire),
            "completed_at" to JsonPrimitive(completedAt),
        )
        if (!error.isNullOrBlank()) {
            m["error"] = JsonPrimitive(RelayRedactor.redact(error))
        }
        return JsonObject(m)
    }
}

/** Local UI-only record of calls placed by the relay (stores ONLY masked number). */
data class RelayLocalCallRecord(
    val jobId: String,
    val approvalId: String,
    val maskedNumber: String,
    val status: String,
    val at: String,
)

// ---------------------------------------------------------------- Play / Sideload & Permission Policy

enum class DistributionChannel { Sideload, PlayStore }

data class ConnectorAlternative(
    val id: String,
    val label: String,
    val detail: String,
    val actionKind: String, // "sideload_guide" | "sms_composer" | "open_dialer" | "use_gmail_slack" | "grant_permission" | "request_sms_role" | "pair_relay"
)

data class SmsRelayPolicyState(
    val channel: DistributionChannel,
    val smsPermissionsGranted: Boolean,
    val holdsDefaultSmsRole: Boolean,
    val smsBlocked: Boolean,
    val statusSummary: String,
    val blockedReason: String = "",
    val alternatives: List<ConnectorAlternative> = emptyList(),
)

data class CallsRelayPolicyState(
    val callPhonePermissionGranted: Boolean,
    val readCallLogPermissionGranted: Boolean,
    val callsBlocked: Boolean,
    val statusSummary: String,
    val blockedReason: String = "",
    val alternatives: List<ConnectorAlternative> = emptyList(),
)

/**
 * Evaluates Play vs Sideload SMS policy and permission states with zero silent failures
 * and strict adherence to the no-hard-no rule (every blocked state offers concrete choices).
 */
object PhoneRelayPolicy {
    fun evaluateSms(
        channel: DistributionChannel,
        smsPermissionsGranted: Boolean,
        holdsDefaultSmsRole: Boolean,
    ): SmsRelayPolicyState {
        if (channel == DistributionChannel.PlayStore) {
            return SmsRelayPolicyState(
                channel = channel,
                smsPermissionsGranted = smsPermissionsGranted,
                holdsDefaultSmsRole = holdsDefaultSmsRole,
                smsBlocked = true,
                statusSummary = "Blocked in Google Play build (alternatives available)",
                blockedReason = "Google Play policy restricts direct SMS relay permissions in store builds. " +
                    "Full SMS read & send works in the direct sideloaded APK.",
                alternatives = listOf(
                    ConnectorAlternative(
                        id = "sideload_apk",
                        label = "Use direct sideloaded APK",
                        detail = "Install the sideloaded TolkienAI Android APK for full SMS read & approved send relay.",
                        actionKind = "sideload_guide",
                    ),
                    ConnectorAlternative(
                        id = "sms_composer",
                        label = "Compose in your SMS app",
                        detail = "Open approved messages prefilled in your phone's default SMS app (no SMS permission needed).",
                        actionKind = "sms_composer",
                    ),
                    ConnectorAlternative(
                        id = "gmail_slack",
                        label = "Use Gmail or Slack instead",
                        detail = "Route messages through Gmail or Slack connectors without Play SMS restrictions.",
                        actionKind = "use_gmail_slack",
                    ),
                ),
            )
        }
        if (!smsPermissionsGranted) {
            return SmsRelayPolicyState(
                channel = channel,
                smsPermissionsGranted = false,
                holdsDefaultSmsRole = holdsDefaultSmsRole,
                smsBlocked = true,
                statusSummary = "Direct sideload build · SMS permission needed",
                blockedReason = "Android has not granted SMS access yet. Turn on SMS relay and allow SEND_SMS, RECEIVE_SMS, and READ_SMS when asked.",
                alternatives = listOf(
                    ConnectorAlternative(
                        id = "grant_sms",
                        label = "Allow SMS permissions",
                        detail = "Ask Android for SEND_SMS, RECEIVE_SMS, and READ_SMS now (requested only when you turn SMS relay on).",
                        actionKind = "grant_permission",
                    ),
                    ConnectorAlternative(
                        id = "sms_role",
                        label = "Set default SMS role (optional)",
                        detail = "Request Android's SMS role if your device or carrier requires it for full SMS relay.",
                        actionKind = "request_sms_role",
                    ),
                    ConnectorAlternative(
                        id = "sms_composer",
                        label = "Compose in your SMS app",
                        detail = "Prefill messages in your existing SMS app without granting SMS permissions.",
                        actionKind = "sms_composer",
                    ),
                ),
            )
        }
        val roleNote = if (holdsDefaultSmsRole) " · Default SMS role active" else " · Standard SMS permissions active"
        return SmsRelayPolicyState(
            channel = channel,
            smsPermissionsGranted = true,
            holdsDefaultSmsRole = holdsDefaultSmsRole,
            smsBlocked = false,
            statusSummary = "Direct sideload build · Ready$roleNote",
        )
    }

    fun evaluateCalls(
        callPhonePermissionGranted: Boolean,
        readCallLogPermissionGranted: Boolean,
    ): CallsRelayPolicyState {
        if (!callPhonePermissionGranted) {
            return CallsRelayPolicyState(
                callPhonePermissionGranted = false,
                readCallLogPermissionGranted = readCallLogPermissionGranted,
                callsBlocked = true,
                statusSummary = "CALL_PHONE permission needed (dialer alternative ready)",
                blockedReason = "Android has not granted CALL_PHONE yet. Your phone dials approved calls and you talk — no AI call-answering.",
                alternatives = listOf(
                    ConnectorAlternative(
                        id = "grant_call",
                        label = "Allow Phone calls permission",
                        detail = "Grant CALL_PHONE so approved calls dial immediately via ACTION_CALL.",
                        actionKind = "grant_permission",
                    ),
                    ConnectorAlternative(
                        id = "open_dialer",
                        label = "Open system dialer instead",
                        detail = "Prefill the approved number in your phone's dialer (ACTION_DIAL, no permission required).",
                        actionKind = "open_dialer",
                    ),
                ),
            )
        }
        val logNote = if (readCallLogPermissionGranted) " · Device call history sync allowed" else " · Relay call log only"
        return CallsRelayPolicyState(
            callPhonePermissionGranted = true,
            readCallLogPermissionGranted = readCallLogPermissionGranted,
            callsBlocked = false,
            statusSummary = "Ready (ACTION_CALL · you talk)$logNote",
        )
    }
}

// ---------------------------------------------------------------- Connectors Settings Catalog (All 6 + Gmail)

enum class ConnectorState { Connected, NotConnected, Blocked }

/**
 * Status-only representation of one connector in Settings (Security Requirement 1).
 * Intentionally carries NO OAuth tokens, refresh tokens, Slack bot tokens, or relay secrets.
 */
data class ConnectorInfo(
    val id: String,
    val name: String,
    val category: String,
    val state: ConnectorState,
    val statusLine: String,
    val readSummary: String,
    val writeSummary: String,
    val tools: List<String>,
    val setupSteps: List<String>,
    val setupDoc: String,
    val blockedReason: String = "",
    val alternatives: List<ConnectorAlternative> = emptyList(),
    val isPhoneRelay: Boolean = false,
)

data class RelayLocalStatus(
    val isPaired: Boolean,
    val smsEnabled: Boolean,
    val callsEnabled: Boolean,
    val callLogSyncEnabled: Boolean,
    val smsPolicy: SmsRelayPolicyState,
    val callsPolicy: CallsRelayPolicyState,
)

object ConnectorsCatalog {
    val coreConnectorIds = listOf("gmail", "calendar", "drive", "slack", "sms", "calls")

    /**
     * Merges optional server connector status JSON with local Android relay status.
     * Deliberately reads status/metadata fields only — OAuth and Slack tokens never enter client models.
     */
    fun merge(
        serverJson: JsonObject?,
        relay: RelayLocalStatus,
        serviceHasConnectorsEndpoint: Boolean = true,
    ): List<ConnectorInfo> {
        val byId = mutableMapOf<String, JsonObject>()
        serverJson?.objs("connectors")?.forEach { obj ->
            val id = obj.str("id").lowercase()
            if (id.isNotBlank()) byId[id] = obj
        }

        fun serverConnected(id: String): Boolean =
            byId[id]?.let { it.bool("connected") || it.str("status").equals("connected", ignoreCase = true) } ?: false

        fun serverStatusNote(id: String, fallback: String): String {
            val obj = byId[id] ?: return fallback
            val account = obj.str("account").takeIf { it.isNotBlank() }
            val summary = obj.str("summary").takeIf { it.isNotBlank() }
            return listOfNotNull(account, summary).joinToString(" · ").ifBlank { fallback }
        }

        fun serverTools(id: String, defaults: List<String>): List<String> =
            byId[id]?.strList("tools")?.takeIf { it.isNotEmpty() } ?: defaults

        val offlineHint = if (!serviceHasConnectorsEndpoint) " · Service update needed for live status" else ""

        val gmailConnected = serverConnected("gmail")
        val calConnected = serverConnected("calendar")
        val driveConnected = serverConnected("drive")
        val slackConnected = serverConnected("slack")

        val smsServerConnected = serverConnected("sms")
        val smsState = when {
            relay.smsPolicy.smsBlocked -> ConnectorState.Blocked
            relay.isPaired && relay.smsEnabled -> ConnectorState.Connected
            smsServerConnected -> ConnectorState.Connected
            else -> ConnectorState.NotConnected
        }
        val smsStatusLine = when (smsState) {
            ConnectorState.Blocked -> relay.smsPolicy.statusSummary
            ConnectorState.Connected -> if (relay.isPaired && relay.smsEnabled)
                "Connected on this phone · ${relay.smsPolicy.statusSummary}"
            else serverStatusNote("sms", "Connected via phone relay")
            ConnectorState.NotConnected -> when {
                !relay.isPaired -> "Not connected · Pair this phone as relay below"
                !relay.smsEnabled -> "Paired · SMS relay is OFF (switch on below when ready)"
                else -> "Not connected"
            }
        }
        val smsAlts = if (smsState == ConnectorState.Blocked) relay.smsPolicy.alternatives else emptyList()

        val callsServerConnected = serverConnected("calls")
        val callsState = when {
            relay.isPaired && relay.callsEnabled && relay.callsPolicy.callsBlocked -> ConnectorState.Blocked
            relay.isPaired && relay.callsEnabled && !relay.callsPolicy.callsBlocked -> ConnectorState.Connected
            callsServerConnected -> ConnectorState.Connected
            else -> ConnectorState.NotConnected
        }
        val callsStatusLine = when (callsState) {
            ConnectorState.Blocked -> relay.callsPolicy.statusSummary
            ConnectorState.Connected -> if (relay.isPaired && relay.callsEnabled)
                "Connected on this phone · ${relay.callsPolicy.statusSummary}"
            else serverStatusNote("calls", "Connected via phone relay")
            ConnectorState.NotConnected -> when {
                !relay.isPaired -> "Not connected · Pair this phone as relay below"
                !relay.callsEnabled -> "Paired · Phone calls relay is OFF (switch on below when ready)"
                else -> "Not connected"
            }
        }
        val callsAlts = if (callsState == ConnectorState.Blocked) relay.callsPolicy.alternatives else emptyList()

        return listOf(
            ConnectorInfo(
                id = "gmail",
                name = "Gmail",
                category = "Google OAuth (service vault)",
                state = if (gmailConnected) ConnectorState.Connected else ConnectorState.NotConnected,
                statusLine = if (gmailConnected) serverStatusNote("gmail", "Connected on service")
                else "Not connected$offlineHint",
                readSummary = "Read & search emails (read-only OAuth scope).",
                writeSummary = "Send email — approval-gated (full recipient, subject, and body shown first).",
                tools = serverTools("gmail", listOf("gmail_list", "gmail_read", "gmail_send")),
                setupSteps = listOf(
                    "Connect Google OAuth on your TolkienAI service host (minimal Gmail scopes).",
                    "Tokens stay inside the service vault and never reach this phone.",
                    "Turn Gmail tools on per bot under Bot Settings → Permissions (OFF by default).",
                ),
                setupDoc = "docs/GMAIL-SETUP.md",
            ),
            ConnectorInfo(
                id = "calendar",
                name = "Google Calendar",
                category = "Google OAuth (service vault)",
                state = if (calConnected) ConnectorState.Connected else ConnectorState.NotConnected,
                statusLine = if (calConnected) serverStatusNote("calendar", "Connected on service")
                else "Not connected$offlineHint",
                readSummary = "List and search upcoming calendar events (calendar.readonly).",
                writeSummary = "Create, update, or delete events — approval-gated (full details shown first).",
                tools = serverTools("calendar", listOf("calendar_list", "calendar_search", "calendar_create", "calendar_update", "calendar_delete")),
                setupSteps = listOf(
                    "Uses the same Google OAuth client as Gmail with narrow Calendar scopes.",
                    "Tokens stay in the service vault and never reach client apps.",
                    "Turn Calendar tools on per bot under Bot Settings → Permissions (OFF by default).",
                ),
                setupDoc = "docs/CALENDAR-SETUP.md",
            ),
            ConnectorInfo(
                id = "drive",
                name = "Google Drive",
                category = "Google OAuth (service vault)",
                state = if (driveConnected) ConnectorState.Connected else ConnectorState.NotConnected,
                statusLine = if (driveConnected) serverStatusNote("drive", "Connected on service")
                else "Not connected$offlineHint",
                readSummary = "List, search, and read text/common docs (drive.readonly).",
                writeSummary = "Upload a file — approval-gated (filename and content summary shown first).",
                tools = serverTools("drive", listOf("drive_list", "drive_search", "drive_read", "drive_upload")),
                setupSteps = listOf(
                    "Uses the same Google OAuth client as Gmail with drive.readonly + drive.file scopes.",
                    "Tokens stay in the service vault and never reach client apps.",
                    "Turn Drive tools on per bot under Bot Settings → Permissions (OFF by default).",
                ),
                setupDoc = "docs/DRIVE-SETUP.md",
            ),
            ConnectorInfo(
                id = "slack",
                name = "Slack",
                category = "Slack Bot OAuth (service vault)",
                state = if (slackConnected) ConnectorState.Connected else ConnectorState.NotConnected,
                statusLine = if (slackConnected) serverStatusNote("slack", "Connected on service")
                else "Not connected$offlineHint",
                readSummary = "List channels and read channel messages.",
                writeSummary = "Post a Slack message — approval-gated (full channel and message shown first).",
                tools = serverTools("slack", listOf("slack_channels", "slack_read", "slack_post")),
                setupSteps = listOf(
                    "Create a Slack app and store its bot token in the service vault (docs/SLACK-SETUP.md).",
                    "Slack tokens stay in the service vault and never reach client apps.",
                    "Turn Slack tools on per bot under Bot Settings → Permissions (OFF by default).",
                ),
                setupDoc = "docs/SLACK-SETUP.md",
            ),
            ConnectorInfo(
                id = "sms",
                name = "Phone messages (SMS)",
                category = "Android phone relay",
                state = smsState,
                statusLine = smsStatusLine,
                readSummary = "Read incoming SMS messages forwarded from this paired Android phone.",
                writeSummary = "Send SMS — approval-gated (full recipient number and full SMS body shown first).",
                tools = serverTools("sms", listOf("sms_list", "sms_send")),
                setupSteps = listOf(
                    "Pair this phone as a relay below (credential sealed in Android Keystore).",
                    "Switch SMS relay ON and allow SEND_SMS, RECEIVE_SMS, and READ_SMS when prompted.",
                    "Google Play restricts full SMS in store builds; full relay works in the direct sideloaded APK.",
                    "Turn SMS tools on per bot under Bot Settings → Permissions (OFF by default).",
                ),
                setupDoc = "docs/PHONE-RELAY-SETUP.md",
                blockedReason = if (smsState == ConnectorState.Blocked) relay.smsPolicy.blockedReason else "",
                alternatives = smsAlts,
                isPhoneRelay = true,
            ),
            ConnectorInfo(
                id = "calls",
                name = "Phone calls",
                category = "Android phone relay",
                state = callsState,
                statusLine = callsStatusLine,
                readSummary = "Log relay-placed calls (and optionally sync device call history if you grant READ_CALL_LOG separately).",
                writeSummary = "Place a call via ACTION_CALL — approval-gated (full number shown first). Your phone dials and you talk; no AI call-answering.",
                tools = serverTools("calls", listOf("call_place", "call_log")),
                setupSteps = listOf(
                    "Pair this phone as a relay below (credential sealed in Android Keystore).",
                    "Switch Phone calls relay ON and allow CALL_PHONE when prompted.",
                    "Optional: enable device call history sync separately (asks for READ_CALL_LOG only then).",
                    "Turn Call tools on per bot under Bot Settings → Permissions (OFF by default).",
                ),
                setupDoc = "docs/PHONE-RELAY-SETUP.md",
                blockedReason = if (callsState == ConnectorState.Blocked) relay.callsPolicy.blockedReason else "",
                alternatives = callsAlts,
                isPhoneRelay = true,
            ),
        )
    }
}

// ---------------------------------------------------------------- Full Approval Preview (Security Requirement 3)

data class PhoneApprovalPreview(
    val isSms: Boolean,
    val isCall: Boolean,
    val recipient: String,
    val fullBody: String,
    val headerNote: String,
) {
    val isPhoneAction: Boolean get() = isSms || isCall

    companion object {
        private val toRegex = Regex("""(?im)^\s*(?:to|recipient|number|phone)\s*[:=]\s*(.+?)\s*$""")
        private val bodyRegex = Regex("""(?is)\b(?:body|message|text)\s*[:=]\s*(.+)$""")

        /**
         * Extracts the FULL SMS recipient + message body, or FULL phone number to call,
         * never truncating or ellipsizing any character before owner approval.
         */
        fun parse(approval: Approval): PhoneApprovalPreview? {
            val k = approval.kind.lowercase()
            val isSms = k.contains("sms") || k.contains("text_message")
            val isCall = k.contains("call") || k.contains("phone_call")
            if (!isSms && !isCall) return null

            val action = approval.action
            val trimmed = action.trim()

            // Try JSON object payload first (e.g. {"to": "+15555550123", "body": "Full message..."})
            if (trimmed.startsWith("{") && trimmed.endsWith("}")) {
                val parsed = runCatching {
                    kotlinx.serialization.json.Json.parseToJsonElement(trimmed) as? JsonObject
                }.getOrNull()
                if (parsed != null) {
                    val recipient = parsed.str("to").ifBlank { parsed.str("number").ifBlank { parsed.str("phone") } }
                    val body = parsed.str("body").ifBlank { parsed.str("message").ifBlank { parsed.str("text") } }
                    return PhoneApprovalPreview(
                        isSms = isSms,
                        isCall = isCall,
                        recipient = recipient.ifBlank { trimmed },
                        fullBody = body,
                        headerNote = if (isSms) {
                            "Check the full recipient and complete SMS text before approving."
                        } else {
                            "Your phone will dial this exact number and you talk (no AI call-answering)."
                        },
                    )
                }
            }

            // Otherwise parse labeled plain text ("To: +1...\nBody: ...") or fall back to full raw action.
            val recipient = toRegex.find(action)?.groupValues?.getOrNull(1)?.trim()
                ?: if (isCall) trimmed else ""
            val body = if (isSms) {
                bodyRegex.find(action)?.groupValues?.getOrNull(1)?.trim() ?: action
            } else {
                ""
            }
            return PhoneApprovalPreview(
                isSms = isSms,
                isCall = isCall,
                recipient = recipient.ifBlank { trimmed },
                fullBody = body,
                headerNote = if (isSms) {
                    "Check the full recipient and complete SMS text before approving."
                } else {
                    "Your phone will dial this exact number and you talk (no AI call-answering)."
                },
            )
        }
    }
}
