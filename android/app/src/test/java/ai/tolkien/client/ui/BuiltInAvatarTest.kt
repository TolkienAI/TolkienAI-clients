package ai.tolkien.client.ui

import ai.tolkien.client.api.Bot
import ai.tolkien.client.api.LastActivity
import java.time.Instant
import kotlin.test.assertEquals
import org.testng.annotations.Test

class BuiltInAvatarTest {
    @Test
    fun catalogAndFallback() {
        assertEquals(listOf("Robot", "Murmur", "Hollow", "Facet"), BuiltInAvatar.entries.map { it.label })
        assertEquals(BuiltInAvatar.Robot, BuiltInAvatar.resolve(null, isChief = true))
        assertEquals(BuiltInAvatar.Murmur, BuiltInAvatar.resolve(null, isChief = false))
        assertEquals(BuiltInAvatar.Facet, BuiltInAvatar.resolve("faces-facet", isChief = true))
        assertEquals(BuiltInAvatar.Robot, BuiltInAvatar.resolve("faces-robot", isChief = false))
        for (retired in listOf("perch", "slosh", "nibble", "burr", "moth", "skein", "tether", "folk-pixel")) {
            assertEquals(BuiltInAvatar.Murmur, BuiltInAvatar.resolve(retired, isChief = true))
        }
    }

    @Test
    fun recentRunStateSettlesBackToIdle() {
        val bot = Bot.chiefOnly().copy(lastActivity = LastActivity("2026-11-27T20:00:00Z", "task", "done", ""))
        assertEquals("done", avatarStatus(bot, now = Instant.parse("2026-11-27T20:10:00Z")))
        assertEquals("idle", avatarStatus(bot, now = Instant.parse("2026-11-27T20:31:00Z")))
        assertEquals("typing", avatarStatus(bot, typing = true))
        assertEquals("waiting-review", avatarStatus(bot.copy(status = "waiting-review"), typing = true))
    }
}
