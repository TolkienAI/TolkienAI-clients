package ai.tolkien.client.settings

import ai.tolkien.client.api.Avatar
import ai.tolkien.client.api.Bot
import ai.tolkien.client.api.BotDetail
import ai.tolkien.client.api.BotSettings
import ai.tolkien.client.api.BotUpdate
import ai.tolkien.client.api.Bucket
import ai.tolkien.client.api.IdentitySettings
import ai.tolkien.client.api.ModelSettings
import ai.tolkien.client.api.SoulSettings
import ai.tolkien.client.api.TaskCounts
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertNull

class SettingsUndoTest {
    private fun settings(brain: String?) = BotSettings(
        detail = BotDetail(
            Bot("lin", "Lin", "Backend", false, "engineering", Avatar("#d98c5f", "L"), "idle",
                brain, brain ?: "gemini", "standard", emptyList(), "Dry wit.", null, 0, TaskCounts(), Bucket(), Bucket(), "", ""),
            emptyList(), emptyList(),
        ),
        identity = IdentitySettings("Lin", "Backend", Avatar("#d98c5f", "L"), null, false, "", "", emptyList()),
        soul = SoulSettings("Dry wit.", 2000, "soul.md"),
        model = ModelSettings(brain, brain ?: "chief's default", "standard", true, "", emptyList()),
        permissions = null, access = null, voice = null,
    )

    @Test fun undoesOneChangedFieldBackToWhatItWasBefore() {
        val prior = settings(brain = "gemini")
        val update = BotUpdate(brain = "chatgpt")
        val inverse = SettingsUndo.inverseOf(update, prior)
        assertEquals("gemini", inverse.brain)
        assertNull(inverse.name)
        assertNull(inverse.soul)
    }

    @Test fun undoesSeveralFieldsChangedAtOnceInOneStep() {
        val prior = settings(brain = "gemini")
        val update = BotUpdate(name = "Lin II", soul = "Something new.", brain = "")
        val inverse = SettingsUndo.inverseOf(update, prior)
        assertEquals("Lin", inverse.name)
        assertEquals("Dry wit.", inverse.soul)
        assertEquals("gemini", inverse.brain)
    }

    @Test fun defaultBrainRestoresAsTheServiceDefaultSentinel() {
        val prior = settings(brain = null)
        val update = BotUpdate(brain = "gemini")
        val inverse = SettingsUndo.inverseOf(update, prior)
        assertEquals("", inverse.brain)
    }
}
