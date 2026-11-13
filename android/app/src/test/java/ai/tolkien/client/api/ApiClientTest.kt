package ai.tolkien.client.api

import kotlinx.coroutines.runBlocking
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertFailsWith
import kotlin.test.assertFalse
import kotlin.test.assertNull
import kotlin.test.assertTrue

class ApiClientTest {
    private fun <T> withServer(block: (FakeServer, ApiClient) -> T): T = FakeServer().use { s ->
        block(s, ApiClient(s.url, allowLoopback = true, connectTimeoutMs = 2_000, readTimeoutMs = 3_000, chatTimeoutMs = 3_000))
    }

    @Test fun pairSendsCodeAndPlatformWithoutAuthAndReadsServedReply() = withServer { s, c ->
        s.on("POST /api/v1/pair", 200,
            """{"ok":true,"node_id":"n-1a2b3c4d","token":"tok-secret","name":"Pixel 9","capabilities":["chat","approvals","status"]}""")
        val r = runBlocking { c.pair(" ABCD-2345 ", "Pixel 9") }
        assertEquals("n-1a2b3c4d", r.nodeId); assertEquals("tok-secret", r.token)
        assertEquals("Pixel 9", r.name); assertEquals(listOf("chat", "approvals", "status"), r.capabilities)
        val req = s.seen.single()
        assertNull(req.auth, "pairing is unauthenticated")
        assertEquals("application/json", req.contentType)
        assertTrue(req.body.contains("\"code\":\"ABCD-2345\"")); assertTrue(req.body.contains("\"platform\":\"android\""))
    }

    @Test fun pairWithWrongCodeIsUnauthorizedNotAToken() = withServer { s, c ->
        s.on("POST /api/v1/pair", 401, """{"ok":false,"error":"That code is wrong, used or expired.","code":"unauthorized"}""")
        val e = assertFailsWith<ApiException> { runBlocking { c.pair("NOPE", "x") } }
        assertEquals(401, e.httpCode); assertEquals("unauthorized", e.code); assertTrue(e.isUnauthorized)
    }

    @Test fun pairRateLimited() = withServer { s, c ->
        s.on("POST /api/v1/pair", 429, """{"ok":false,"error":"Too many wrong codes.","code":"rate_limited"}""")
        assertEquals("rate_limited", assertFailsWith<ApiException> { runBlocking { c.pair("A", "x") } }.code)
    }

    @Test fun pairReplyWithoutTokenIsAnError() = withServer { s, c ->
        s.on("POST /api/v1/pair", 200, """{"ok":true,"node_id":"n-1"}""")
        assertEquals("bad_response", assertFailsWith<ApiException> { runBlocking { c.pair("A", "x") } }.code)
    }

    @Test fun statusSendsBearerAndParsesBrainsDoorsAndUsage() = withServer { s, c ->
        s.on("GET /api/status", 200, """{"ok":true,"version":"0.4.0","started_at":"2026-11-13T08:00:00-0500",
            "brains":{"gemini":{"label":"Gemini","kind":"standard","model":"flash","state":"ready","detail":null,"owner_action":""},
                      "local":{"label":"Local","kind":"abliterated","model":"m","state":"needs_login","detail":"sign in","owner_action":"run tolkienai login"}},
            "default_brain":"gemini","policy":{"command_policy":"STRICT"},"approvals_pending":2,
            "doors":{"app":true,"web":false},"paired_nodes":3,
            "usage":{"all_time":{"total":{"turns":10,"input_tokens":100,"output_tokens":50,"total_tokens":150,"est_cost_usd":0.25,"turns_usage_unknown":1}},
                     "since_reset":{"total":{"turns":2,"total_tokens":30}}},"new_unknown_field":{"x":1}}""")
        val st = runBlocking { c.status("TOK") }
        assertEquals("Bearer TOK", s.seen.single().auth)
        assertEquals("0.4.0", st.version); assertEquals("STRICT", st.commandPolicy)
        assertEquals(2, st.approvalsPending); assertEquals(3, st.pairedNodes)
        assertEquals(mapOf("app" to true, "web" to false), st.doors)
        val gem = st.brains.first { it.name == "gemini" }
        assertTrue(gem.ready); assertEquals("", gem.detail, "JSON null reads as empty, never the text 'null'")
        val loc = st.brains.first { it.name == "local" }
        assertFalse(loc.ready); assertEquals("needs_login", loc.state); assertEquals("run tolkienai login", loc.ownerAction)
        assertEquals(150, st.allTime.totalTokens); assertEquals(0.25, st.allTime.estCostUsd)
        assertEquals(2, st.sinceReset.turns); assertEquals(0, st.sinceReset.inputTokens)
    }

    @Test fun statusToleratesAnEmptyObject() = withServer { s, c ->
        s.on("GET /api/status", 200, "{}")
        val st = runBlocking { c.status("T") }
        assertEquals("", st.version); assertTrue(st.brains.isEmpty()); assertEquals(0, st.allTime.turns)
    }

    @Test fun chatBodyHasNoConfirmFlagByDefaultAndReadsServedFields() = withServer { s, c ->
        s.on("POST /api/v1/chat", 200, """{"ok":true,"turn_id":"t1","session_id":"android-n-1","brain":"gemini","model":"flash",
            "text":"hello there","status":"complete","note":"","tools_used":[{"tool":"run_command","status":"ok","action":"run command: uname -a"}],
            "counter":{"turn":{"total_tokens":12},"session":{"total_tokens":40}},"reminder":{"text":"abliterated brain active","switch_options":["gemini"]}}""")
        val r = runBlocking { c.chat("T", "android-n-1", "hi") }
        val body = s.seen.single().body
        assertFalse(body.contains("confirm_warning")); assertFalse(body.contains("\"brain\""))
        assertTrue(body.contains("\"session_id\":\"android-n-1\""))
        assertEquals("hello there", r.text); assertEquals("flash", r.model); assertEquals("complete", r.status)
        assertEquals(ToolUse("run_command", "ok", "run command: uname -a"), r.toolsUsed.single())
        assertEquals(12, r.turn.totalTokens); assertEquals(40, r.session.totalTokens)
        assertEquals("abliterated brain active", r.reminder)
    }

    @Test fun chatResendsWithJsonTrueAfterTheOwnersConfirmation() = withServer { s, c ->
        s.on("POST /api/v1/chat", 503, """{"ok":false,"error":"Needs confirmation.","code":"brain_blocked",
            "needs_confirmation":true,"warning":"This brain has no safety training. Continue?"}""")
        val e = assertFailsWith<ApiException> { runBlocking { c.chat("T", "s", "hi", brain = "local") } }
        assertEquals("brain_blocked", e.code); assertTrue(e.needsConfirmation)
        assertEquals("This brain has no safety training. Continue?", e.warning)
        s.on("POST /api/v1/chat", 200, """{"ok":true,"text":"ok"}""")
        runBlocking { c.chat("T", "s", "hi", brain = "local", confirmWarning = true) }
        assertTrue(s.seen.last().body.contains("\"confirm_warning\":true"), "must be the JSON boolean true")
    }

    @Test fun brainBlockedWithoutHandshakeIsNotAConfirmation() = withServer { s, c ->
        s.on("POST /api/v1/chat", 503, """{"ok":false,"error":"The app door is switched off.","code":"brain_blocked"}""")
        val e = assertFailsWith<ApiException> { runBlocking { c.chat("T", "s", "hi") } }
        assertFalse(e.needsConfirmation); assertEquals("The app door is switched off.", e.message)
    }

    @Test fun chatConflictAndBrainErrorCarryServerWords() = withServer { s, c ->
        s.on("POST /api/v1/chat", 409, """{"ok":false,"error":"A turn is already running here.","code":"conflict"}""")
        assertEquals("conflict", assertFailsWith<ApiException> { runBlocking { c.chat("T", "s", "x") } }.code)
        s.on("POST /api/v1/chat", 502, """{"ok":false,"error":"Brain failed.","code":"brain_error","owner_action":"run tolkienai login"}""")
        val e = assertFailsWith<ApiException> { runBlocking { c.chat("T", "s", "x") } }
        assertEquals("run tolkienai login", e.ownerAction); assertEquals(502, e.httpCode)
    }

    @Test fun historyQueryIsEncodedAndRolesMap() = withServer { s, c ->
        s.on("GET /api/v1/chat/history", 200, """{"ok":true,"messages":[{"role":"user","text":"a","at":"t"},{"role":"assistant","text":"b","at":"t","brain":"gemini"}]}""")
        val h = runBlocking { c.history("T", "android-n-1", 50) }
        assertEquals("/api/v1/chat/history?session_id=android-n-1&limit=50", s.seen.single().path)
        assertEquals(listOf(true, false), h.map { it.fromOwner }); assertEquals("gemini", h[1].brain)
    }

    @Test fun historyMissingOnTheServerIsA404() = withServer { _, c ->
        assertEquals(404, assertFailsWith<ApiException> { runBlocking { c.history("T", "s") } }.httpCode)
    }

    @Test fun approvalsParseServedRecord() = withServer { s, c ->
        s.on("GET /api/v1/approvals", 200, """{"ok":true,"approvals":[{"id":"a-1a2b3c4d","status":"pending","kind":"command",
            "action":"run command: echo hi","why_asked":"not on the allowlist","agent_reason":"to test","effects":"prints hi",
            "created_at":"c","expires_at":"e","expires_epoch":1794000600.0,"session":"android-n-1","door":"app","brain":"gemini",
            "decided_at":null,"decided_by":null,"decision_note":""}]}""")
        val a = runBlocking { c.approvals("T") }.single()
        assertEquals("/api/v1/approvals?include_closed=false", s.seen.single().path)
        assertEquals("run command: echo hi", a.action); assertTrue(a.pending); assertFalse(a.isBuildMerge)
        assertEquals("", a.decidedBy, "null decided_by reads as empty"); assertEquals(1794000600.0, a.expiresEpoch)
    }

    @Test fun decidePostsToTheRightPathWithNote() = withServer { s, c ->
        s.on("POST /api/v1/approvals/a-1/approve", 200, """{"ok":true,"approval":{"id":"a-1","status":"approved","decided_by":"node:n-1"}}""")
        s.on("POST /api/v1/approvals/a-1/deny", 200, """{"ok":true,"approval":{"id":"a-1","status":"denied"}}""")
        val ok = runBlocking { c.decide("T", "a-1", true) }
        assertEquals("approved", ok.approval.status); assertEquals("node:n-1", ok.approval.decidedBy); assertNull(ok.mergeStarted)
        assertEquals("denied", runBlocking { c.decide("T", "a-1", false) }.approval.status)
        assertEquals("""{"note":""}""", s.seen.first().body)
    }

    @Test fun decideBuildMergeReturnsTheMergeNote() = withServer { s, c ->
        s.on("POST /api/v1/approvals/a-9/approve", 200, """{"ok":true,"approval":{"id":"a-9","status":"approved","kind":"build_merge","job_id":"j1"},
            "merge":{"started":true,"job_id":"j1","note":"Merge handed to its own unit."}}""")
        val d = runBlocking { c.decide("T", "a-9", true) }
        assertEquals(true, d.mergeStarted); assertEquals("Merge handed to its own unit.", d.mergeNote); assertTrue(d.approval.isBuildMerge)
    }

    @Test fun decideOnAClosedRequestIsAConflictWithTheServersMessage() = withServer { s, c ->
        s.on("POST /api/v1/approvals/a-2/approve", 409, """{"ok":false,"error":"It expired - nothing changed and nothing will run.","code":"conflict"}""")
        val e = assertFailsWith<ApiException> { runBlocking { c.decide("T", "a-2", true) } }
        assertEquals("conflict", e.code); assertTrue(e.message!!.contains("nothing will run"))
    }

    @Test fun idsAreUrlEncodedSoTheyCannotEscapeTheirPath() = withServer { s, c ->
        runCatching { runBlocking { c.decide("T", "../pair", true) } }
        assertEquals("/api/v1/approvals/..%2Fpair/approve", s.seen.single().path)
    }

    @Test fun unpairSendsDeleteWithBearer() = withServer { s, c ->
        s.on("DELETE /api/v1/pair", 200, """{"ok":true}""")
        runBlocking { c.unpair("T") }
        assertEquals("DELETE", s.seen.single().method); assertEquals("Bearer T", s.seen.single().auth)
    }

    @Test fun meReadsTheNode() = withServer { s, c ->
        s.on("GET /api/v1/me", 200, """{"ok":true,"node":{"id":"n-1","name":"Pixel","platform":"android","capabilities":["chat"]}}""")
        val n = runBlocking { c.me("T") }
        assertEquals("n-1", n.id); assertEquals(listOf("chat"), n.capabilities)
    }

    @Test fun forbiddenCapabilityAndServerFaultsMapToTheirCodes() = withServer { s, c ->
        s.on("GET /api/status", 403, """{"ok":false,"error":"This device may not read status.","code":"forbidden"}""")
        assertEquals("forbidden", assertFailsWith<ApiException> { runBlocking { c.status("T") } }.code)
        s.on("GET /api/status", 500, """{"ok":false,"error":"Server fault.","code":"internal_error"}""")
        assertEquals("internal_error", assertFailsWith<ApiException> { runBlocking { c.status("T") } }.code)
    }

    @Test fun nonJsonErrorBodyStillGivesAReadableError() = withServer { s, c ->
        s.on("GET /api/status", 502, "<html>bad gateway</html>")
        val e = assertFailsWith<ApiException> { runBlocking { c.status("T") } }
        assertEquals(502, e.httpCode); assertEquals("http_502", e.code)
    }

    @Test fun redirectsAreNeverFollowed() = withServer { s, c ->
        s.redirect("GET /api/status", "http://example.invalid/steal")
        val e = assertFailsWith<ApiException> { runBlocking { c.status("T") } }
        assertEquals(302, e.httpCode); assertEquals(1, s.seen.size)
    }

    @Test fun tokenNeverAppearsInAUrl() = withServer { s, c ->
        s.on("GET /api/status", 200, "{}"); s.on("GET /api/v1/approvals", 200, "{}"); s.on("GET /api/v1/chat/history", 200, "{}")
        runBlocking { c.status("SECRETTOKEN"); c.approvals("SECRETTOKEN"); c.history("SECRETTOKEN", "s") }
        assertTrue(s.seen.none { it.path.contains("SECRETTOKEN") })
    }

    @Test fun unreachableServerIsAFriendlyError() {
        val dead = FakeServer().use { it.url }
        val c = ApiClient(dead, allowLoopback = true, connectTimeoutMs = 1_000)
        val e = assertFailsWith<ApiException> { runBlocking { c.health() } }
        assertEquals("unreachable", e.code); assertEquals(0, e.httpCode)
    }

    @Test fun clientRefusesAnOffTailnetAddress() {
        assertFailsWith<IllegalArgumentException> { ApiClient("https://example.com") }
        assertFailsWith<IllegalArgumentException> { ApiClient("http://127.0.0.1:8787") }
    }
}
