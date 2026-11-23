package ai.tolkien.client.relay

import ai.tolkien.client.Dest
import ai.tolkien.client.NavState
import ai.tolkien.client.Screen
import ai.tolkien.client.Tab
import ai.tolkien.client.api.Approval
import ai.tolkien.client.api.FakeServer
import ai.tolkien.client.api.parseObject
import kotlinx.coroutines.runBlocking
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertIs
import kotlin.test.assertNotNull
import kotlin.test.assertNull
import kotlin.test.assertTrue

/**
 * Security and functional tests for the Android Phone Relay & Connectors catalog.
 * Maps directly to Sable's security requirements 1–6:
 *  1. Credential isolation (no secrets in toString/logs; OAuth/Slack tokens never enter client models).
 *  2. Approval-gated execution only (missing approval_id ignored; exact content sent; unpaired inert).
 *  3. Full un-truncated SMS text + recipient and phone number preview before approval.
 *  4. Redaction of phone numbers, SMS bodies, and bearer tokens from all logs.
 *  5. Abilities OFF by default; Play-vs-sideload & permission policies never produce a hard no.
 *  6. Settings states (connected, not connected, blocked with alternatives) & real HTTP contract check.
 */
class PhoneRelayTests {

    private class FakeRelayGateway : RelayGateway {
        var pendingSms: List<SmsJob> = emptyList()
        var pendingCalls: List<CallJob> = emptyList()
        var failWith: RelayHttpException? = null
        var fetchSmsCalls = 0
        var fetchCallsCalls = 0
        val reportedResults = mutableListOf<Pair<String, RelayJobResult>>()
        val forwardedInbound = mutableListOf<InboundSms>()
        val pushedCallLogs = mutableListOf<List<CallLogEntry>>()

        override suspend fun fetchPendingSms(relayCredential: String): List<SmsJob> {
            fetchSmsCalls++
            failWith?.let { throw it }
            return pendingSms
        }

        override suspend fun sendInboundSms(relayCredential: String, sms: InboundSms): String {
            failWith?.let { throw it }
            forwardedInbound += sms
            return "msg-${forwardedInbound.size}"
        }

        override suspend fun fetchPendingCalls(relayCredential: String): List<CallJob> {
            fetchCallsCalls++
            failWith?.let { throw it }
            return pendingCalls
        }

        override suspend fun reportJobResult(relayCredential: String, jobId: String, result: RelayJobResult): String {
            failWith?.let { throw it }
            reportedResults += jobId to result
            return "acknowledged"
        }

        override suspend fun pushCallLog(relayCredential: String, entries: List<CallLogEntry>): Int {
            failWith?.let { throw it }
            pushedCallLogs += entries
            return entries.size
        }
    }

    private fun readySmsPolicy() = PhoneRelayPolicy.evaluateSms(
        channel = DistributionChannel.Sideload,
        smsPermissionsGranted = true,
        holdsDefaultSmsRole = false,
    )

    private fun readyCallsPolicy() = PhoneRelayPolicy.evaluateCalls(
        callPhonePermissionGranted = true,
        readCallLogPermissionGranted = false,
    )

    // ---- Requirement 2 & 5: Unpaired relay is inert; abilities OFF by default ----

    @Test fun unpairedRelayIsCompletelyInert() = runBlocking {
        val creds = InMemoryRelayCredentialStore()
        val gw = FakeRelayGateway().apply {
            pendingSms = listOf(SmsJob("job-1", "apr-1", "+15555550199", "Hi there"))
            pendingCalls = listOf(CallJob("job-2", "apr-2", "+15555550199"))
        }
        val sentSms = mutableListOf<Pair<String, String>>()
        val placedCalls = mutableListOf<String>()
        val engine = PhoneRelayEngine(
            credentials = creds,
            gateway = gw,
            smsSender = SmsDispatcher { to, body -> sentSms += to to body; Result.success(Unit) },
            callPlacer = CallDispatcher { to -> placedCalls += to; Result.success(Unit) },
            log = RecordingRelayLog(),
        ).apply {
            smsRelayEnabled = true
            callsRelayEnabled = true
            callLogSyncEnabled = true
        }

        assertEquals(RelayPollOutcome.InertUnpaired, engine.pollSmsOnce(readySmsPolicy()))
        assertEquals(RelayPollOutcome.InertUnpaired, engine.pollCallsOnce(readyCallsPolicy()))
        assertEquals(
            RelayPollOutcome.InertUnpaired,
            engine.forwardInboundSms(InboundSms("+15555550123", "Hello", "2026-11-23T12:00:00Z", "dev-1")),
        )
        assertEquals(
            RelayPollOutcome.InertUnpaired,
            engine.syncCallLog(listOf(CallLogEntry("+15555550123", "outgoing", 42, "2026-11-23T12:00:00Z", "c-1"))),
        )

        assertEquals(0, gw.fetchSmsCalls)
        assertEquals(0, gw.fetchCallsCalls)
        assertTrue(sentSms.isEmpty())
        assertTrue(placedCalls.isEmpty())
        assertTrue(gw.forwardedInbound.isEmpty())
        assertTrue(gw.pushedCallLogs.isEmpty())
    }

    @Test fun abilitiesStartOffByDefaultAndDoNothingUntilTurnedOn() = runBlocking {
        val creds = InMemoryRelayCredentialStore().apply {
            save("https://relay.example.test", "android-1", "secret-relay-cred-256bit")
        }
        val gw = FakeRelayGateway().apply {
            pendingSms = listOf(SmsJob("job-1", "apr-1", "+15555550199", "Should not send"))
            pendingCalls = listOf(CallJob("job-2", "apr-2", "+15555550199"))
        }
        val engine = PhoneRelayEngine(
            credentials = creds,
            gateway = gw,
            smsSender = SmsDispatcher { _, _ -> error("must not send while OFF") },
            callPlacer = CallDispatcher { _ -> error("must not dial while OFF") },
            log = RecordingRelayLog(),
        )

        assertFalse(engine.smsRelayEnabled)
        assertFalse(engine.callsRelayEnabled)
        assertFalse(engine.callLogSyncEnabled)
        assertEquals(RelayPollOutcome.Disabled, engine.pollSmsOnce(readySmsPolicy()))
        assertEquals(RelayPollOutcome.Disabled, engine.pollCallsOnce(readyCallsPolicy()))
        assertEquals(0, gw.fetchSmsCalls)
        assertEquals(0, gw.fetchCallsCalls)
    }

    // ---- Requirement 2: Job without approval_id ignored; exact approved content sent ----

    @Test fun smsJobWithoutApprovalIdIsIgnoredAndNeverSent() = runBlocking {
        val creds = InMemoryRelayCredentialStore().apply {
            save("https://relay.example.test", "android-1", "secret-relay-cred-256bit")
        }
        val gw = FakeRelayGateway().apply {
            pendingSms = listOf(
                SmsJob("job-no-approval", "", "+15555550100", "Unapproved message"),
                SmsJob("job-blank-approval", "   ", "+15555550101", "Whitespace approval"),
                SmsJob("job-ok", "apr-9001", "+15555550102", "Exact approved text with line 1\nand line 2!"),
            )
        }
        val sent = mutableListOf<Pair<String, String>>()
        val log = RecordingRelayLog()
        val engine = PhoneRelayEngine(
            credentials = creds,
            gateway = gw,
            smsSender = SmsDispatcher { to, body -> sent += to to body; Result.success(Unit) },
            callPlacer = CallDispatcher { Result.success(Unit) },
            log = log,
            clockIso = { "2026-11-23T15:00:00Z" },
        ).apply { smsRelayEnabled = true }

        val out = engine.pollSmsOnce(readySmsPolicy())
        val processed = assertIs<RelayPollOutcome.Processed>(out)
        assertEquals(1, processed.executed)
        assertEquals(0, processed.failed)
        assertEquals(2, processed.ignoredUnapproved)

        // Exact approved recipient and message sent verbatim.
        assertEquals(listOf("+15555550102" to "Exact approved text with line 1\nand line 2!"), sent)
        assertEquals(1, gw.reportedResults.size)
        assertEquals("job-ok", gw.reportedResults[0].first)
        assertEquals("apr-9001", gw.reportedResults[0].second.approvalId)
        assertEquals(JobResultStatus.Sent, gw.reportedResults[0].second.status)

        // Requirement 4: Zero phone numbers or SMS bodies in recorded logs.
        val allLogText = log.lines.joinToString("\n")
        assertFalse(allLogText.contains("5555550100"))
        assertFalse(allLogText.contains("5555550102"))
        assertFalse(allLogText.contains("Exact approved text"))
        assertFalse(allLogText.contains("Unapproved message"))
    }

    @Test fun callJobWithoutApprovalIdIsIgnoredAndApprovedCallDialsExactNumber() = runBlocking {
        val creds = InMemoryRelayCredentialStore().apply {
            save("https://relay.example.test", "android-1", "secret-relay-cred-256bit")
        }
        val gw = FakeRelayGateway().apply {
            pendingCalls = listOf(
                CallJob("call-unapproved", "", "+15555550144"),
                CallJob("call-ok", "apr-call-7", "+15555550188"),
            )
        }
        val dialed = mutableListOf<String>()
        val log = RecordingRelayLog()
        val engine = PhoneRelayEngine(
            credentials = creds,
            gateway = gw,
            smsSender = SmsDispatcher { _, _ -> Result.success(Unit) },
            callPlacer = CallDispatcher { to -> dialed += to; Result.success(Unit) },
            log = log,
            clockIso = { "2026-11-23T15:05:00Z" },
        ).apply { callsRelayEnabled = true }

        val out = assertIs<RelayPollOutcome.Processed>(engine.pollCallsOnce(readyCallsPolicy()))
        assertEquals(1, out.executed)
        assertEquals(1, out.ignoredUnapproved)
        assertEquals(listOf("+15555550188"), dialed)
        assertEquals(JobResultStatus.CallPlaced, gw.reportedResults.single().second.status)

        // Local UI call record stores ONLY masked number.
        val localRec = engine.recentCallLog.single()
        assertFalse(localRec.maskedNumber.contains("5555550188"))
        assertTrue(localRec.maskedNumber.endsWith("0188"))

        // Logs never contain raw phone numbers.
        val allLogText = log.lines.joinToString("\n")
        assertFalse(allLogText.contains("5555550144"))
        assertFalse(allLogText.contains("5555550188"))
    }

    @Test fun http401ImmediatelyClearsStoredRelayCredential() = runBlocking {
        val creds = InMemoryRelayCredentialStore().apply {
            save("https://relay.example.test", "android-1", "revoked-secret-token")
        }
        val gw = FakeRelayGateway().apply {
            failWith = RelayHttpException(401, "unauthenticated", "Token revoked")
        }
        val engine = PhoneRelayEngine(
            credentials = creds,
            gateway = gw,
            smsSender = SmsDispatcher { _, _ -> Result.success(Unit) },
            callPlacer = CallDispatcher { Result.success(Unit) },
            log = RecordingRelayLog(),
        ).apply { smsRelayEnabled = true }

        assertEquals(RelayPollOutcome.RevokedUnpaired, engine.pollSmsOnce(readySmsPolicy()))
        assertFalse(creds.isPaired)
        assertNull(creds.credential())
        // Subsequent polls are inert.
        assertEquals(RelayPollOutcome.InertUnpaired, engine.pollSmsOnce(readySmsPolicy()))
    }

    // ---- Requirement 4: Redaction of phone numbers, SMS bodies, and bearer tokens ----

    @Test fun redactorStripsPhoneNumbersSmsBodiesAndBearerTokens() {
        val raw = """
            Failed sending {"to":"+1 (555) 234-5678","body":"Meet me at 7pm secret code 9921","Authorization":"Bearer tok_super_secret_123"}
            caller +44 20 7946 0958 message: Don't tell anyone
        """.trimIndent()
        val safe = RelayRedactor.redact(raw)

        assertFalse(safe.contains("555"))
        assertFalse(safe.contains("234-5678"))
        assertFalse(safe.contains("7946"))
        assertFalse(safe.contains("Meet me at 7pm"))
        assertFalse(safe.contains("Don't tell anyone"))
        assertFalse(safe.contains("tok_super_secret_123"))
        assertTrue(safe.contains("[REDACTED]"))

        // Data class toString() also redacts PII.
        val sms = SmsJob("j1", "a1", "+15559990000", "Private SMS body text")
        assertFalse(sms.toString().contains("5559990000"))
        assertFalse(sms.toString().contains("Private SMS body text"))
        val call = CallJob("j2", "a2", "+15559991111")
        assertFalse(call.toString().contains("5559991111"))
        val inbound = InboundSms("+15559992222", "Incoming private body", "2026-11-23T12:00:00Z", "m1")
        assertFalse(inbound.toString().contains("5559992222"))
        assertFalse(inbound.toString().contains("Incoming private body"))

        // Allowlisted structured log drops non-allowlisted sensitive keys.
        val line = RelayRedactor.formatEvent(
            "sms_job_reported",
            mapOf("job_id" to "job-7", "to" to "+15551234567", "body" to "Secret text", "status" to "sent"),
        )
        assertTrue(line.contains("job_id=job-7"))
        assertTrue(line.contains("status=sent"))
        assertFalse(line.contains("5551234567"))
        assertFalse(line.contains("Secret text"))
    }

    // ---- Requirement 3: Full SMS recipient & text + full phone number shown before approval ----

    @Test fun phoneApprovalPreviewShowsFullRecipientAndLongSmsBodyWithoutTruncation() {
        val longBody = (1..20).joinToString(" ") { "Paragraph-$it complete approved message sentence." }
        val escapedAction = """{\"to\":\"+15558675309\",\"body\":\"$longBody\"}"""
        val approval = Approval.from(
            parseObject("""{"id":"apr-sms-1","kind":"sms_send","action":"$escapedAction","status":"pending"}"""),
        )
        val preview = PhoneApprovalPreview.parse(approval)
        assertNotNull(preview)
        assertTrue(preview.isSms)
        assertFalse(preview.isCall)
        assertEquals("+15558675309", preview.recipient)
        assertEquals(longBody, preview.fullBody)
        assertFalse(preview.fullBody.endsWith("…"))
    }

    @Test fun phoneApprovalPreviewShowsFullPhoneNumberForCall() {
        val approval = Approval.from(
            parseObject("""{"id":"apr-call-1","kind":"call_place","action":"{\"to\":\"+14155550192\"}","status":"pending"}"""),
        )
        val preview = PhoneApprovalPreview.parse(approval)
        assertNotNull(preview)
        assertTrue(preview.isCall)
        assertEquals("+14155550192", preview.recipient)
        assertTrue(preview.headerNote.contains("no AI call-answering", ignoreCase = true))
    }

    // ---- Requirement 1, 5, 6: All 6 connectors, states (connected, not connected, blocked with alternatives) ----

    @Test fun connectorsCatalogCoversAllSixConnectorsWithConnectedNotConnectedAndBlockedStates() {
        // Server returns Gmail & Slack connected plus bogus token fields (which MUST never be retained).
        val serverJson = parseObject(
            """
            {
              "connectors": [
                {"id":"gmail","connected":true,"account":"owner@example.com","access_token":"ya29.secret_never_read"},
                {"id":"calendar","connected":false},
                {"id":"drive","connected":false},
                {"id":"slack","connected":true,"summary":"Workspace #general","bot_token":"xoxb-secret-never-read"},
                {"id":"sms","connected":false},
                {"id":"calls","connected":false}
              ]
            }
            """.trimIndent(),
        )
        val playSmsPolicy = PhoneRelayPolicy.evaluateSms(
            channel = DistributionChannel.PlayStore,
            smsPermissionsGranted = false,
            holdsDefaultSmsRole = false,
        )
        val noPermCallsPolicy = PhoneRelayPolicy.evaluateCalls(
            callPhonePermissionGranted = false,
            readCallLogPermissionGranted = false,
        )
        val list = ConnectorsCatalog.merge(
            serverJson = serverJson,
            relay = RelayLocalStatus(
                isPaired = false,
                smsEnabled = false,
                callsEnabled = false,
                callLogSyncEnabled = false,
                smsPolicy = playSmsPolicy,
                callsPolicy = noPermCallsPolicy,
            ),
        )

        assertEquals(listOf("gmail", "calendar", "drive", "slack", "sms", "calls"), list.map { it.id })
        val byId = list.associateBy { it.id }

        // Connected states
        assertEquals(ConnectorState.Connected, byId["gmail"]!!.state)
        assertEquals(ConnectorState.Connected, byId["slack"]!!.state)
        // Not connected states
        assertEquals(ConnectorState.NotConnected, byId["calendar"]!!.state)
        assertEquals(ConnectorState.NotConnected, byId["drive"]!!.state)
        assertEquals(ConnectorState.NotConnected, byId["calls"]!!.state)
        // Blocked with concrete alternatives (Play Store build — no hard no!)
        val sms = byId["sms"]!!
        assertEquals(ConnectorState.Blocked, sms.state)
        assertTrue(sms.blockedReason.contains("Google Play", ignoreCase = true))
        assertTrue(sms.alternatives.size >= 3)
        assertTrue(sms.alternatives.any { it.actionKind == "sideload_guide" })
        assertTrue(sms.alternatives.any { it.actionKind == "sms_composer" })
        assertTrue(sms.alternatives.any { it.actionKind == "use_gmail_slack" })

        // Requirement 1: OAuth and Slack tokens never enter ConnectorInfo strings.
        val dump = list.joinToString("\n") { it.toString() }
        assertFalse(dump.contains("ya29.secret_never_read"))
        assertFalse(dump.contains("xoxb-secret-never-read"))
    }

    @Test fun sideloadedPairedRelayShowsSmsAndCallsConnectedAndBlockedWithAlternativesWhenPermissionMissing() {
        val blockedCalls = PhoneRelayPolicy.evaluateCalls(
            callPhonePermissionGranted = false,
            readCallLogPermissionGranted = false,
        )
        val readySms = readySmsPolicy()
        val list = ConnectorsCatalog.merge(
            serverJson = null,
            relay = RelayLocalStatus(
                isPaired = true,
                smsEnabled = true,
                callsEnabled = true,
                callLogSyncEnabled = false,
                smsPolicy = readySms,
                callsPolicy = blockedCalls,
            ),
        ).associateBy { it.id }

        assertEquals(ConnectorState.Connected, list["sms"]!!.state)
        assertEquals(ConnectorState.Blocked, list["calls"]!!.state)
        assertTrue(list["calls"]!!.alternatives.any { it.actionKind == "open_dialer" })
        assertTrue(list["calls"]!!.alternatives.any { it.actionKind == "grant_permission" })
    }

    @Test fun pairingCodeFormatAndFiveMinuteTtl() {
        val now = 1_700_000_000_000L
        val code = RelayPairingCode.generate(now)
        assertTrue(RelayPairingCode.isValidFormat(code.code))
        assertFalse(code.isExpired(now + 299_000L))
        assertTrue(code.isExpired(now + 300_000L))
        assertFalse(RelayPairingCode.isValidFormat("12345"))
        assertFalse(RelayPairingCode.isValidFormat("12ab56"))
    }

    @Test fun connectorsScreenLivesUnderSettingsTab() {
        val n = NavState().select(Tab.Settings).push(Dest(Screen.Connectors))
        assertEquals(Tab.Settings, n.tab)
        assertEquals(Screen.Connectors, n.screen)
        assertEquals(Screen.AppSettings, n.back()!!.screen)
    }

    // ---- End-to-end wire contract test for RelayApiClient (/relay/v1/...) ----

    @Test fun relayApiClientMatchesContractEndpointsAndBearerHeader() = runBlocking {
        FakeServer().use { server ->
            server.on(
                "GET /relay/v1/sms/pending",
                200,
                """{"jobs":[{"job_id":"j-sms-1","approval_id":"apr-1","to":"+15555550123","body":"Hello world","created_at":"2026-11-23T12:00:00Z"}]}""",
            )
            server.on(
                "GET /relay/v1/calls/pending",
                200,
                """{"jobs":[{"job_id":"j-call-1","approval_id":"apr-2","to":"+15555550124","created_at":"2026-11-23T12:01:00Z"}]}""",
            )
            server.on("POST /relay/v1/sms/inbound", 200, """{"message_id":"msg-99"}""")
            server.on("POST /relay/v1/jobs/j-sms-1/result", 200, """{"status":"acknowledged"}""")
            server.on("POST /relay/v1/calls/log", 200, """{"accepted":1}""")

            val api = RelayApiClient(server.url, allowLoopback = true)
            val cred = "relay-token-xyz"

            val smsJobs = api.fetchPendingSms(cred)
            assertEquals(1, smsJobs.size)
            assertEquals("apr-1", smsJobs[0].approvalId)

            val callJobs = api.fetchPendingCalls(cred)
            assertEquals(1, callJobs.size)
            assertEquals("apr-2", callJobs[0].approvalId)

            val msgId = api.sendInboundSms(cred, InboundSms("+15555550123", "Inbound hi", "2026-11-23T12:02:00Z", "dev-1"))
            assertEquals("msg-99", msgId)

            val ack = api.reportJobResult(
                cred,
                "j-sms-1",
                RelayJobResult("apr-1", JobResultStatus.Sent, null, "2026-11-23T12:03:00Z"),
            )
            assertEquals("acknowledged", ack)

            val accepted = api.pushCallLog(
                cred,
                listOf(CallLogEntry("+15555550124", "outgoing", 18, "2026-11-23T12:04:00Z", "call-1")),
            )
            assertEquals(1, accepted)

            assertTrue(server.seen.all { it.auth == "Bearer relay-token-xyz" })
            assertEquals(
                listOf(
                    "GET /relay/v1/sms/pending",
                    "GET /relay/v1/calls/pending",
                    "POST /relay/v1/sms/inbound",
                    "POST /relay/v1/jobs/j-sms-1/result",
                    "POST /relay/v1/calls/log",
                ),
                server.seen.map { "${it.method} ${it.path}" },
            )
        }
    }
}
