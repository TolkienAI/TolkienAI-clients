package ai.tolkien.client.settings

import ai.tolkien.client.api.AccessSettings
import ai.tolkien.client.api.Avatar
import ai.tolkien.client.api.Bot
import ai.tolkien.client.api.BotDetail
import ai.tolkien.client.api.BotSettings
import ai.tolkien.client.api.BotUpdate
import ai.tolkien.client.api.Bucket
import ai.tolkien.client.api.DeviceRule
import ai.tolkien.client.api.IdentitySettings
import ai.tolkien.client.api.ModelSettings
import ai.tolkien.client.api.PermissionSettings
import ai.tolkien.client.api.SoulSettings
import ai.tolkien.client.api.TaskCounts
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertNotNull
import kotlin.test.assertNull

class SettingsUndoTest {
    private fun settings(
        brain: String?,
        access: AccessSettings? = null,
        permissions: PermissionSettings? = null,
    ) = BotSettings(
        detail = BotDetail(
            Bot("lin", "Lin", "Backend", false, "engineering", Avatar("#d98c5f", "L"), "idle",
                brain, brain ?: "gemini", "standard", emptyList(), "Dry wit.", null, 0, TaskCounts(), Bucket(), Bucket(), "", ""),
            emptyList(), emptyList(),
        ),
        identity = IdentitySettings("Lin", "Backend", Avatar("#d98c5f", "L"), null, false, "", "", emptyList()),
        soul = SoulSettings("Dry wit.", 2000, "soul.md"),
        model = ModelSettings(brain, brain ?: "chief's default", "standard", true, "", emptyList()),
        permissions = permissions, access = access, voice = null,
    )

    @Test fun undoesOneChangedFieldBackToWhatItWasBefore() {
        val prior = settings(brain = "gemini")
        val update = BotUpdate(brain = "chatgpt")
        val inverse = assertNotNull(SettingsUndo.inverseOf(update, prior))
        assertEquals("gemini", inverse.brain)
        assertNull(inverse.name)
        assertNull(inverse.soul)
    }

    @Test fun undoesSeveralFieldsChangedAtOnceInOneStep() {
        val prior = settings(brain = "gemini")
        val update = BotUpdate(name = "Lin II", soul = "Something new.", brain = "")
        val inverse = assertNotNull(SettingsUndo.inverseOf(update, prior))
        assertEquals("Lin", inverse.name)
        assertEquals("Dry wit.", inverse.soul)
        assertEquals("gemini", inverse.brain)
    }

    @Test fun defaultBrainRestoresAsTheServiceDefaultSentinel() {
        val prior = settings(brain = null)
        val update = BotUpdate(brain = "gemini")
        val inverse = assertNotNull(SettingsUndo.inverseOf(update, prior))
        assertEquals("", inverse.brain)
    }

    @Test fun undoesAccessChangeWhenAccessWasActuallyLoaded() {
        val prior = settings(brain = "gemini", access = AccessSettings(mapOf("app" to true), listOf("node-1"), true, emptyMap(), false, ""))
        val update = BotUpdate(doors = mapOf("app" to false), devices = DeviceRule(emptyList()))
        val inverse = assertNotNull(SettingsUndo.inverseOf(update, prior))
        assertEquals(mapOf("app" to true), inverse.doors)
        assertEquals(listOf("node-1"), inverse.devices?.ids)
    }

    @Test fun refusesAccessUndoWhenAccessWasNeverLoaded() {
        // Access never loaded: there is no real prior section to put back. Falling back to an empty
        // one would read as "every device allowed" -- wider than it may really have been -- so the
        // undo must be refused outright rather than guessed.
        val prior = settings(brain = "gemini", access = null)
        val update = BotUpdate(doors = mapOf("app" to false))
        assertNull(SettingsUndo.inverseOf(update, prior))
    }

    @Test fun refusesDeviceUndoWhenAccessWasNeverLoaded() {
        val prior = settings(brain = "gemini", access = null)
        val update = BotUpdate(devices = DeviceRule(emptyList()))
        assertNull(SettingsUndo.inverseOf(update, prior))
    }

    @Test fun refusesPermissionsUndoWhenPermissionsWereNeverLoaded() {
        val prior = settings(brain = "gemini", permissions = null)
        val update = BotUpdate(askFirst = listOf("shell"))
        assertNull(SettingsUndo.inverseOf(update, prior))
    }

    @Test fun otherFieldsStillUndoWhenAccessIsUntouched() {
        val prior = settings(brain = "gemini", access = null)
        val update = BotUpdate(brain = "chatgpt")
        val inverse = assertNotNull(SettingsUndo.inverseOf(update, prior))
        assertEquals("gemini", inverse.brain)
    }
}
