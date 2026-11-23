package ai.tolkien.client.relay

import java.time.Instant

/** Platform SMS sender abstraction (implemented by AndroidSmsDispatcher using SmsManager). */
fun interface SmsDispatcher {
    /** Sends [body] verbatim to [to]. Must not modify or truncate approved text. */
    fun sendExact(to: String, body: String): Result<Unit>
}

/** Platform call placer abstraction (implemented by AndroidCallDispatcher using ACTION_CALL). */
fun interface CallDispatcher {
    /** Dials [to] via ACTION_CALL. Owner talks; no AI call-answering. */
    fun placeCall(to: String): Result<Unit>
}

sealed class RelayPollOutcome {
    object InertUnpaired : RelayPollOutcome()
    object Disabled : RelayPollOutcome()
    object WaitingForAck : RelayPollOutcome()
    object RevokedUnpaired : RelayPollOutcome()
    data class Blocked(val reason: String, val alternatives: List<ConnectorAlternative>) : RelayPollOutcome()
    data class Processed(
        val executed: Int,
        val failed: Int,
        val ignoredUnapproved: Int,
    ) : RelayPollOutcome()
    data class Error(val code: String, val message: String) : RelayPollOutcome()
}

/**
 * Pure-Kotlin execution engine for the Android SMS and Phone Calls relay.
 *
 * Security invariants enforced here (Sable requirements 1, 2, 4, 5):
 * 1. Unpaired relay is completely inert — zero network calls, zero SMS sends, zero calls placed.
 * 2. Both SMS and Calls relay capabilities start OFF by default; disabled means inert.
 * 3. Only jobs fetched from the authenticated service carrying a non-blank service-issued
 *    [SmsJob.approvalId] / [CallJob.approvalId] are executed. Any job missing an approval id
 *    is ignored/rejected and never executed.
 * 4. Sends/dials the EXACT approved recipient/number and message body verbatim.
 * 5. Single-in-flight batching: never fetches the next batch while prior jobs remain unacknowledged.
 * 6. HTTP 401 immediately clears the stored relay credential and halts further work.
 * 7. All logging uses [RelayLog] with redacted fields — phone numbers and SMS bodies never touch logs.
 */
class PhoneRelayEngine(
    private val credentials: RelayCredentialStorage,
    private val gateway: RelayGateway,
    private val smsSender: SmsDispatcher,
    private val callPlacer: CallDispatcher,
    private val log: RelayLog = AndroidRelayLog,
    private val clockIso: () -> String = { Instant.now().toString() },
) {
    /** Abilities start OFF by default (Security Requirement 5). */
    @Volatile var smsRelayEnabled: Boolean = false
    @Volatile var callsRelayEnabled: Boolean = false
    @Volatile var callLogSyncEnabled: Boolean = false

    private val unackedSmsJobs = mutableSetOf<String>()
    private val unackedCallJobs = mutableSetOf<String>()
    private val _recentCallLog = mutableListOf<RelayLocalCallRecord>()
    val recentCallLog: List<RelayLocalCallRecord> get() = _recentCallLog.toList()

    /** Polls /relay/v1/sms/pending and executes strictly approval-gated SMS jobs. */
    suspend fun pollSmsOnce(policy: SmsRelayPolicyState): RelayPollOutcome {
        val cred = activeCredential() ?: return RelayPollOutcome.InertUnpaired
        if (!smsRelayEnabled) return RelayPollOutcome.Disabled
        if (policy.smsBlocked) {
            log.record(RelayLogLevel.INFO, "sms_poll_blocked", mapOf("reason" to "policy_or_permission"))
            return RelayPollOutcome.Blocked(policy.blockedReason, policy.alternatives)
        }
        if (unackedSmsJobs.isNotEmpty()) {
            log.record(RelayLogLevel.WARN, "sms_poll_waiting_ack", mapOf("count" to unackedSmsJobs.size.toString()))
            return RelayPollOutcome.WaitingForAck
        }

        val jobs = try {
            gateway.fetchPendingSms(cred)
        } catch (e: RelayHttpException) {
            return handleHttpError("sms_poll", e)
        }

        var sent = 0
        var failed = 0
        var ignored = 0
        for (job in jobs) {
            if (!isValidApprovedSmsJob(job)) {
                ignored++
                log.record(
                    RelayLogLevel.WARN,
                    "sms_job_rejected_unapproved",
                    mapOf("job_id" to job.jobId.ifBlank { "missing" }, "reason" to "missing_approval_or_payload"),
                )
                continue
            }
            unackedSmsJobs += job.jobId
            val sendResult = runCatching { smsSender.sendExact(job.to, job.body) }
                .fold(onSuccess = { it }, onFailure = { Result.failure(it) })
            val resultPayload = if (sendResult.isSuccess) {
                sent++
                RelayJobResult(
                    approvalId = job.approvalId,
                    status = JobResultStatus.Sent,
                    completedAt = clockIso(),
                )
            } else {
                failed++
                RelayJobResult(
                    approvalId = job.approvalId,
                    status = JobResultStatus.Failed,
                    error = RelayRedactor.redact(sendResult.exceptionOrNull()?.message ?: "sms_send_failed"),
                    completedAt = clockIso(),
                )
            }
            try {
                gateway.reportJobResult(cred, job.jobId, resultPayload)
                unackedSmsJobs -= job.jobId
                log.record(
                    RelayLogLevel.INFO,
                    "sms_job_reported",
                    mapOf("job_id" to job.jobId, "approval_id" to job.approvalId, "status" to resultPayload.status.wire),
                )
            } catch (e: RelayHttpException) {
                if (e.isUnauthenticated) {
                    unackedSmsJobs.clear()
                    return handleHttpError("sms_result", e)
                }
                if (e.isApprovalMismatch) {
                    // Terminal refusal by server; drop from in-flight so it is never re-sent.
                    unackedSmsJobs -= job.jobId
                }
                log.record(
                    RelayLogLevel.ERROR,
                    "sms_result_report_failed",
                    mapOf("job_id" to job.jobId, "code" to e.errorCode, "http_code" to e.httpCode.toString()),
                )
            }
        }
        return RelayPollOutcome.Processed(executed = sent, failed = failed, ignoredUnapproved = ignored)
    }

    /** Polls /relay/v1/calls/pending and places strictly approval-gated calls via ACTION_CALL. */
    suspend fun pollCallsOnce(policy: CallsRelayPolicyState): RelayPollOutcome {
        val cred = activeCredential() ?: return RelayPollOutcome.InertUnpaired
        if (!callsRelayEnabled) return RelayPollOutcome.Disabled
        if (policy.callsBlocked) {
            log.record(RelayLogLevel.INFO, "calls_poll_blocked", mapOf("reason" to "missing_call_permission"))
            return RelayPollOutcome.Blocked(policy.blockedReason, policy.alternatives)
        }
        if (unackedCallJobs.isNotEmpty()) {
            return RelayPollOutcome.WaitingForAck
        }

        val jobs = try {
            gateway.fetchPendingCalls(cred)
        } catch (e: RelayHttpException) {
            return handleHttpError("calls_poll", e)
        }

        var placed = 0
        var failed = 0
        var ignored = 0
        for (job in jobs) {
            if (!isValidApprovedCallJob(job)) {
                ignored++
                log.record(
                    RelayLogLevel.WARN,
                    "call_job_rejected_unapproved",
                    mapOf("job_id" to job.jobId.ifBlank { "missing" }, "reason" to "missing_approval_or_number"),
                )
                continue
            }
            unackedCallJobs += job.jobId
            val callResult = runCatching { callPlacer.placeCall(job.to) }
                .fold(onSuccess = { it }, onFailure = { Result.failure(it) })
            val at = clockIso()
            val status = if (callResult.isSuccess) {
                placed++
                JobResultStatus.CallPlaced
            } else {
                failed++
                JobResultStatus.CallFailed
            }
            recordLocalCall(
                RelayLocalCallRecord(
                    jobId = job.jobId,
                    approvalId = job.approvalId,
                    maskedNumber = RelayRedactor.maskPhoneForUi(job.to),
                    status = status.wire,
                    at = at,
                ),
            )
            val resultPayload = RelayJobResult(
                approvalId = job.approvalId,
                status = status,
                error = callResult.exceptionOrNull()?.message?.let(RelayRedactor::redact),
                completedAt = at,
            )
            try {
                gateway.reportJobResult(cred, job.jobId, resultPayload)
                unackedCallJobs -= job.jobId
                log.record(
                    RelayLogLevel.INFO,
                    "call_job_reported",
                    mapOf("job_id" to job.jobId, "approval_id" to job.approvalId, "status" to status.wire),
                )
            } catch (e: RelayHttpException) {
                if (e.isUnauthenticated) {
                    unackedCallJobs.clear()
                    return handleHttpError("call_result", e)
                }
                if (e.isApprovalMismatch) {
                    unackedCallJobs -= job.jobId
                }
                log.record(
                    RelayLogLevel.ERROR,
                    "call_result_report_failed",
                    mapOf("job_id" to job.jobId, "code" to e.errorCode, "http_code" to e.httpCode.toString()),
                )
            }
        }
        return RelayPollOutcome.Processed(executed = placed, failed = failed, ignoredUnapproved = ignored)
    }

    /** Forwards an incoming SMS to POST /relay/v1/sms/inbound only when paired and SMS relay is ON. */
    suspend fun forwardInboundSms(sms: InboundSms): RelayPollOutcome {
        val cred = activeCredential() ?: return RelayPollOutcome.InertUnpaired
        if (!smsRelayEnabled) return RelayPollOutcome.Disabled
        if (sms.from.isBlank() || sms.body.isBlank() || sms.deviceMessageId.isBlank()) {
            log.record(RelayLogLevel.WARN, "inbound_sms_invalid", mapOf("reason" to "missing_required_fields"))
            return RelayPollOutcome.Error("invalid_payload", "Inbound SMS missing required fields.")
        }
        return try {
            val messageId = gateway.sendInboundSms(cred, sms)
            log.record(
                RelayLogLevel.INFO,
                "inbound_sms_forwarded",
                mapOf("device_message_id" to sms.deviceMessageId, "message_id" to messageId),
            )
            RelayPollOutcome.Processed(executed = 1, failed = 0, ignoredUnapproved = 0)
        } catch (e: RelayHttpException) {
            handleHttpError("inbound_sms", e)
        }
    }

    /** Pushes device call-log entries only when paired and optional call-log sync is explicitly ON. */
    suspend fun syncCallLog(entries: List<CallLogEntry>): RelayPollOutcome {
        val cred = activeCredential() ?: return RelayPollOutcome.InertUnpaired
        if (!callLogSyncEnabled) return RelayPollOutcome.Disabled
        if (entries.isEmpty()) return RelayPollOutcome.Processed(0, 0, 0)
        return try {
            val accepted = gateway.pushCallLog(cred, entries)
            log.record(RelayLogLevel.INFO, "call_log_synced", mapOf("count" to accepted.toString()))
            RelayPollOutcome.Processed(executed = accepted, failed = 0, ignoredUnapproved = 0)
        } catch (e: RelayHttpException) {
            handleHttpError("call_log", e)
        }
    }

    /** Clears pending ack trackers when pairing is revoked or reset. */
    fun resetSessionState() {
        unackedSmsJobs.clear()
        unackedCallJobs.clear()
    }

    private fun activeCredential(): String? {
        if (!credentials.isPaired) return null
        return credentials.credential()?.takeIf { it.isNotBlank() }
    }

    private fun isValidApprovedSmsJob(job: SmsJob): Boolean =
        job.jobId.isNotBlank() && job.approvalId.isNotBlank() && job.to.isNotBlank() && job.body.isNotBlank()

    private fun isValidApprovedCallJob(job: CallJob): Boolean =
        job.jobId.isNotBlank() && job.approvalId.isNotBlank() && job.to.isNotBlank()

    private fun recordLocalCall(record: RelayLocalCallRecord) {
        _recentCallLog.add(0, record)
        while (_recentCallLog.size > 30) _recentCallLog.removeAt(_recentCallLog.lastIndex)
    }

    private fun handleHttpError(stage: String, e: RelayHttpException): RelayPollOutcome {
        if (e.isUnauthenticated) {
            credentials.clear()
            resetSessionState()
            log.record(RelayLogLevel.WARN, "${stage}_unauthenticated", mapOf("http_code" to "401"))
            return RelayPollOutcome.RevokedUnpaired
        }
        log.record(
            RelayLogLevel.ERROR,
            "${stage}_http_error",
            mapOf("code" to e.errorCode, "http_code" to e.httpCode.toString()),
        )
        return RelayPollOutcome.Error(e.errorCode, RelayRedactor.redact(e.message ?: "Relay request failed."))
    }
}
