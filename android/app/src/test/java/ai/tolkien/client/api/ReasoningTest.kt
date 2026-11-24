package ai.tolkien.client.api

import kotlinx.coroutines.runBlocking
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.booleanOrNull
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertNotNull
import kotlin.test.assertNull
import kotlin.test.assertTrue

/**
 * Tests for Checklist §0 (Reasoning levels + Fast mode) on Android.
 */
class ReasoningTest {

    @Test
    fun fiveLevelsHavePlainEnglishDescriptions() {
        assertEquals(5, ReasoningLevels.all.size)
        assertEquals(listOf("off", "low", "medium", "high", "max"), ReasoningLevels.all.map { it.id })
        for (lvl in ReasoningLevels.all) {
            assertTrue(lvl.title.isNotBlank(), "title blank for ${lvl.id}")
            assertTrue(lvl.shortLabel.isNotBlank(), "shortLabel blank for ${lvl.id}")
            assertTrue(lvl.whatItIs.isNotBlank(), "whatItIs blank for ${lvl.id}")
            assertTrue(lvl.whenToUse.isNotBlank(), "whenToUse blank for ${lvl.id}")
            assertTrue(lvl.whenNotToUse.isNotBlank(), "whenNotToUse blank for ${lvl.id}")
        }
        assertEquals("medium", ReasoningLevels.all.single { it.isDefault }.id)
        assertTrue(ReasoningLevels.FAST_MODE_DESCRIPTION.contains("Separate from reasoning", ignoreCase = true))
    }

    @Test
    fun normalizationAndChipFormatting() {
        assertEquals("off", ReasoningLevels.normalize("none"))
        assertEquals("off", ReasoningLevels.normalize("OFF"))
        assertEquals("low", ReasoningLevels.normalize("minimal"))
        assertEquals("medium", ReasoningLevels.normalize("default"))
        assertEquals("max", ReasoningLevels.normalize("xhigh"))
        assertNull(ReasoningLevels.normalize("unknown"))
        assertEquals("medium", ReasoningLevels.normalizeOrDefault(null))

        val (eff1, over1) = ReasoningLevels.effective(null, "high")
        assertEquals("high", eff1)
        assertFalse(over1)

        val (eff2, over2) = ReasoningLevels.effective("max", "low")
        assertEquals("max", eff2)
        assertTrue(over2)

        assertEquals("Reasoning: Medium", ReasoningLevels.formatChip(null, "medium", false))
        assertEquals("Reasoning: Max · chat · Fast", ReasoningLevels.formatChip("max", "low", true))
    }

    @Test
    fun updateBodyAndWirePayloadsCarryReasoningAndFastMode() {
        val body = updateBody(BotUpdate(reasoningLevel = "high", fastMode = true))
        val model = body["model"]!!.jsonObject
        assertEquals("high", model["reasoning_level"]?.jsonPrimitive?.content)
        assertEquals(true, model["fast_mode"]?.jsonPrimitive?.booleanOrNull)
        assertNull(model["brain"])

        FakeServer().use { server ->
            server.on("POST /api/v1/chat", 200,
                """{"ok":true,"turn_id":"t1","brain":"claude","model":"claude","text":"hi","status":"ok","reasoning_level":"max","fast_mode":true,"tools_used":[],"counter":{"turn":{"total_tokens":5},"session":{"total_tokens":5}}}""")
            server.on("POST /api/v1/bots/wren/tasks", 200,
                """{"ok":true,"chief":"Sent.","bot":{"id":"wren","name":"Wren","role":"writer","is_chief":false,"status":"queued","brain_effective":"claude"},"task":{"id":"t-1","status":"queued","bot":"wren","bot_name":"Wren","title":"x","text":"x","thread":"crew-wren-t-1"}}""")
            server.on("PUT /api/v1/sessions/android-1/reasoning", 200, """{"ok":true}""")
            server.on("PUT /api/v1/sessions/android-old/reasoning", 404,
                """{"ok":false,"error":"No such page or endpoint.","code":"not_found"}""")

            val api = JvmApiClient(server.url)
            runBlocking {
                val reply = api.chat("tok", "android-1", "hello", reasoningLevel = "max", fastMode = true)
                assertEquals("max", reply.reasoningLevel)
                assertEquals(true, reply.fastMode)

                val chatReq = Json.parseToJsonElement(server.seen.last().body).jsonObject
                assertEquals("max", chatReq["reasoning_level"]?.jsonPrimitive?.content)
                assertEquals(true, chatReq["fast_mode"]?.jsonPrimitive?.booleanOrNull)

                api.assignTask("tok", "wren", "audit", reasoningLevel = "low", fastMode = false)
                val taskReq = Json.parseToJsonElement(server.seen.last().body).jsonObject
                assertEquals("low", taskReq["reasoning_level"]?.jsonPrimitive?.content)
                assertEquals(false, taskReq["fast_mode"]?.jsonPrimitive?.booleanOrNull)

                assertTrue(api.setSessionReasoning("tok", "android-1", "high", true))
                assertFalse(api.setSessionReasoning("tok", "android-old", "high", false))
            }
            val parsed = BotSettings.from(Json.parseToJsonElement(
                """{"bot":{"id":"wren","name":"Wren","role":"","is_chief":false,"status":"idle","reasoning_level":"high","fast_mode":true},"model":{"brain":"claude","effective":"claude","kind":"standard","editable":true,"reasoning_level":"high","fast_mode":true,"choices":[]}}"""
            ).jsonObject)
            assertNotNull(parsed.model)
            assertEquals("high", parsed.model!!.effectiveReasoningLevel)
            assertEquals(true, parsed.model!!.fastMode)
        }
    }
}
