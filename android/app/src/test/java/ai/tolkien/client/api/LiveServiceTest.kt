package ai.tolkien.client.api

import kotlinx.coroutines.async
import kotlinx.coroutines.delay
import kotlinx.coroutines.runBlocking
import org.testng.SkipException
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertTrue

/**
 * End-to-end against a REAL TolkienAI service, using the very same ApiClient the app ships.
 * Skipped unless TOLKIENAI_LIVE_URL and TOLKIENAI_LIVE_CODE are in the environment (a fresh one-time code
 * from `tolkienai pair`). Prints only counts and node ids; the code and the token are never printed.
 */
class LiveServiceTest {
    private val url = System.getenv("TOLKIENAI_LIVE_URL")
    private val code = System.getenv("TOLKIENAI_LIVE_CODE")

    @Test fun pairStatusChatAndApprovalRoundTrip() {
        if (url.isNullOrBlank() || code.isNullOrBlank()) throw SkipException("no live service configured")
        val c = ApiClient(url, allowLoopback = true, readTimeoutMs = 30_000, chatTimeoutMs = 180_000)
        runBlocking {
            println("LIVE health: " + c.health().str("version"))
            val paired = c.pair(code, "Android test (jvm)")
            val token = paired.token
            println("LIVE pair OK: node=${paired.nodeId} capabilities=${paired.capabilities}")
            assertTrue(paired.capabilities.containsAll(listOf("chat", "approvals", "status")))
            try {
                val me = c.me(token)
                println("LIVE me: ${me.id} ${me.platform}")
                assertEquals("android", me.platform)

                val st = c.status(token)
                println("LIVE status: v${st.version} default=${st.defaultBrain} brains=" +
                    st.brains.joinToString { "${it.name}:${it.state}" } + " policy=${st.commandPolicy} paired=${st.pairedNodes}")
                assertTrue(st.version.isNotBlank() && st.brains.isNotEmpty())

                val session = "android-${paired.nodeId}"
                val reply = c.chat(token, session, "Reply with exactly one word: pong")
                println("LIVE chat: brain=${reply.brain} status=${reply.status} tokens=${reply.turn.totalTokens} text='${reply.text.take(80)}'")
                assertTrue(reply.text.isNotBlank())
                val hist = c.history(token, session)
                println("LIVE history: ${hist.size} messages")
                assertTrue(hist.size >= 2)

                // An approval: ask for a command that is NOT on the allowlist. The turn blocks until we decide.
                val turn = async {
                    c.chat(token, "$session-appr",
                        "Use your command tool to run exactly this command and show me its output: echo tolkienai-android-test")
                }
                var found: Approval? = null
                repeat(60) {
                    if (found == null) {
                        found = c.approvals(token).firstOrNull { it.pending && it.session.contains(paired.nodeId) }
                        if (found == null) delay(2_000)
                    }
                }
                val a = found ?: error("no approval request appeared (the brain may not have called the tool)")
                println("LIVE approval appeared: ${a.id} kind=${a.kind} action='${a.action}' door=${a.door}")
                val d = c.decide(token, a.id, approve = true)
                println("LIVE approval decided: ${d.approval.status} by ${d.approval.decidedBy}")
                assertEquals("node:${paired.nodeId}", d.approval.decidedBy)
                val after = turn.await()
                println("LIVE chat after approval: tools=${after.toolsUsed.map { it.status }} text='${after.text.take(80)}'")
            } finally {
                c.unpair(token)
                println("LIVE unpaired the test node")
            }
        }
    }
}
