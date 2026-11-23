package ai.tolkien.client.ui

import ai.tolkien.client.api.AttachmentRules
import ai.tolkien.client.api.BrainStatus
import ai.tolkien.client.api.ChatAttachment
import ai.tolkien.client.api.FakeServer
import ai.tolkien.client.api.JvmApiClient
import ai.tolkien.client.api.ServiceStatus
import ai.tolkien.client.api.VisionModelResolver
import ai.tolkien.client.api.VisionState
import ai.tolkien.client.api.parseObject
import kotlinx.coroutines.runBlocking
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertNotNull
import kotlin.test.assertNull
import kotlin.test.assertTrue

class AttachmentsTest {
    private fun img(name: String = "shot.png", size: Long = 2048L) = ChatAttachment(
        id = "img-1",
        name = name,
        mimeType = "image/png",
        sizeBytes = size,
        base64Data = "iVBORw0KGgo=",
    )

    private fun txt(name: String = "notes.txt", size: Long = 512L) = ChatAttachment(
        id = "txt-1",
        name = name,
        mimeType = "text/plain",
        sizeBytes = size,
        base64Data = "aGVsbG8=",
        textPreview = "hello world",
    )

    @Test fun attachmentClassifiesImageVsFileAndBadgesByShapeText() {
        val image = img()
        val file = txt()
        assertTrue(image.isImage)
        assertEquals("IMG", image.kindBadge)
        assertFalse(file.isImage)
        assertEquals("FILE", file.kindBadge)
    }

    @Test fun validateAddEnforcesCountAndSizeWithActionableAlternatives() {
        assertNull(AttachmentRules.validateAdd(emptyList(), "a.png", "image/png", 1024L))
        val tooBig = AttachmentRules.validateAdd(emptyList(), "huge.png", "image/png", AttachmentRules.MAX_FILE_BYTES + 1)
        assertNotNull(tooBig)
        assertTrue(tooBig.contains("resize", ignoreCase = true) || tooBig.contains("compress", ignoreCase = true))

        val full = List(AttachmentRules.MAX_COUNT) { idx -> img("p$idx.png", 100L) }
        val overCount = AttachmentRules.validateAdd(full, "extra.png", "image/png", 100L)
        assertNotNull(overCount)
        assertTrue(overCount.contains("remove", ignoreCase = true))
    }

    @Test fun formatOutgoingSummaryListsAttachmentsAndCaption() {
        val out = AttachmentRules.formatOutgoingSummary("Check this error", listOf(img("err.png", 4096L)))
        assertTrue(out.contains("[Image: err.png"))
        assertTrue(out.contains("Check this error"))
    }

    @Test fun visionResolverKeepsActiveVisionBrain() {
        val brains = listOf(
            BrainStatus("claude", "Claude", "cloud", "claude-sonnet-4", "ready", "", ""),
            BrainStatus("local", "Ollama", "local", "llama3.1:8b", "ready", "", ""),
        )
        val decision = VisionModelResolver.resolve(listOf(img()), "claude", "local", brains)
        assertEquals(VisionState.ACTIVE_READY, decision.state)
        assertEquals("claude", decision.effectiveBrain)
        assertEquals("VISION READY", decision.badge)
    }

    @Test fun visionResolverAutoSwitchesWhenActiveBrainIsTextOnly() {
        val brains = listOf(
            BrainStatus("local", "Ollama", "local", "llama3.1:8b", "ready", "", "", supportsVision = false),
            BrainStatus("gemini", "Gemini", "cloud", "gemini-2.5-flash", "ready", "", "", supportsVision = true),
        )
        val decision = VisionModelResolver.resolve(listOf(img()), "local", "local", brains)
        assertEquals(VisionState.AUTO_SWITCHED, decision.state)
        assertEquals("gemini", decision.effectiveBrain)
        assertEquals("VISION AUTO", decision.badge)
    }

    @Test fun visionResolverGuidesWithoutHardNoWhenNoVisionModelReady() {
        val brains = listOf(
            BrainStatus("local", "Ollama", "local", "llama3.1:8b", "ready", "", "", supportsVision = false),
            BrainStatus("claude", "Claude", "cloud", "claude-sonnet-4", "needs_key", "", "", supportsVision = true),
        )
        val decision = VisionModelResolver.resolve(listOf(img()), "local", "local", brains)
        assertEquals(VisionState.MISSING_VISION_MODEL, decision.state)
        assertTrue(decision.message.contains("LLM (brain) settings", ignoreCase = true))
        assertFalse(decision.message.contains("you can't", ignoreCase = true))
    }

    @Test fun visionResolverSkipsWhenOnlyNonImageFileAttached() {
        val brains = listOf(BrainStatus("local", "Ollama", "local", "llama3.1:8b", "ready", "", ""))
        val decision = VisionModelResolver.resolve(listOf(txt()), "local", "local", brains)
        assertEquals(VisionState.NOT_NEEDED, decision.state)
        assertFalse(decision.needed)
    }

    @Test fun statusParsesSupportsVisionFlag() {
        val raw = parseObject(
            """{"version":"0.6","default_brain":"g","brains":{"g":{"label":"Gemini","kind":"cloud","model":"gemini-2.5","state":"ready","supports_vision":true}}}""",
        )
        val st = ServiceStatus.from(raw)
        assertEquals(true, st.brains.first().supportsVision)
    }

    @Test fun apiClientChatAndAssignTaskIncludeAttachmentsArrayWhenPresent() = runBlocking {
        FakeServer().use { server ->
            server.on(
                "POST /api/v1/chat",
                200,
                """{"turn_id":"t1","brain":"gemini","model":"gemini-2.5","text":"Saw the image.","status":"ok","counter":{"turn":{"total_tokens":42},"session":{"total_tokens":42}}}""",
            )
            server.on(
                "POST /api/v1/bots/wren/tasks",
                200,
                """{"task":{"id":"k1","status":"queued","bot":"wren","thread":"th1"},"chief":"Sent to Wren.","bot":{"id":"wren","name":"Wren","role":"writer"}}""",
            )

            val api = JvmApiClient(server.url)
            api.chat("TOK", "s1", "What is this?", brain = "gemini", attachments = listOf(img()))
            val req1 = server.seen[0]
            assertTrue(req1.body.contains("\"attachments\""))
            assertTrue(req1.body.contains("\"shot.png\""))
            assertTrue(req1.body.contains("\"image/png\""))

            api.assignTask("TOK", "wren", "Inspect file", attachments = listOf(txt()), brain = "gemini")
            val req2 = server.seen[1]
            assertTrue(req2.body.contains("\"attachments\""))
            assertTrue(req2.body.contains("\"notes.txt\""))
            assertTrue(req2.body.contains("\"brain\":\"gemini\""))
        }
    }
}
