package ai.tolkien.client.ui

import ai.tolkien.client.R
import ai.tolkien.client.api.Bot
import ai.tolkien.client.api.LastActivity
import java.io.File
import java.time.Instant
import kotlin.test.assertEquals
import kotlin.test.assertNull
import kotlin.test.assertTrue
import org.testng.annotations.Test

class BuiltInAvatarTest {
    @Test
    fun catalogAndFallback() {
        assertEquals(listOf("Robot", "Murmur", "Hollow", "Facet"), BuiltInAvatar.entries.map { it.label })
        assertEquals(listOf("faces-robot", "letter", "faces-hollow", "faces-facet"), BuiltInAvatar.entries.map { it.id })
        assertEquals(BuiltInAvatar.Robot, BuiltInAvatar.resolve(null, isChief = true))
        assertEquals(BuiltInAvatar.Murmur, BuiltInAvatar.resolve(null, isChief = false))
        assertEquals(BuiltInAvatar.Facet, BuiltInAvatar.resolve("faces-facet", isChief = true))
        assertEquals(BuiltInAvatar.Hollow, BuiltInAvatar.resolve("faces-hollow", isChief = false))
        assertEquals(BuiltInAvatar.Robot, BuiltInAvatar.resolve("faces-robot", isChief = false))
        assertEquals(BuiltInAvatar.Murmur, BuiltInAvatar.resolve("letter", isChief = true))
        for (retired in listOf("perch", "slosh", "nibble", "burr", "moth", "skein", "tether", "folk-pixel")) {
            assertEquals(BuiltInAvatar.Murmur, BuiltInAvatar.resolve(retired, isChief = true))
            assertEquals(BuiltInAvatar.Murmur, BuiltInAvatar.resolve(retired, isChief = false))
        }
    }

    @Test
    fun murmurLetterAndClipResolutionMatchesDesktop() {
        assertEquals('M', murmurLetter("m", "Wren"))
        assertEquals('E', murmurLetter("", "Echo"))
        assertEquals('T', murmurLetter("   ", "TolkienAI"))
        assertNull(murmurLetter("", ""))

        for (state in listOf("idle", "working", "thinking", "done", "waiting-review", "typing")) {
            assertEquals(R.raw.avatar_motion_murmur_m, avatarMotionClip(BuiltInAvatar.Murmur, "M", state))
            assertEquals(R.raw.avatar_motion_murmur_e, avatarMotionClip(BuiltInAvatar.Murmur, "e", state))
            assertEquals(R.raw.avatar_motion_murmur_t, avatarMotionClip(BuiltInAvatar.Murmur, "", state, botName = "TolkienAI"))
            assertNull(avatarMotionClip(BuiltInAvatar.Murmur, "W", state))
            assertNull(avatarMotionClip(BuiltInAvatar.Hollow, "M", state))
            assertNull(avatarMotionClip(BuiltInAvatar.Facet, "M", state))
        }

        // Failed state always falls back to static on both Murmur and Robot
        assertNull(avatarMotionClip(BuiltInAvatar.Murmur, "M", "failed"))
        assertNull(avatarMotionClip(BuiltInAvatar.Murmur, "E", "failed"))
        assertNull(avatarMotionClip(BuiltInAvatar.Murmur, "T", "failed"))
        assertNull(avatarMotionClip(BuiltInAvatar.Robot, "T", "failed"))
        assertEquals(R.raw.avatar_motion_robot_typing, avatarMotionClip(BuiltInAvatar.Robot, "T", "typing"))
        assertEquals(R.raw.avatar_motion_robot_done, avatarMotionClip(BuiltInAvatar.Robot, "T", "done"))
    }

    @Test
    fun bundledMurmurAndCutListAssetsMatchDesktop() {
        val resDir = listOf(File("src/main/res"), File("app/src/main/res")).firstOrNull { it.isDirectory }
        assertTrue(resDir != null, "res directory must exist")

        val drawableDir = File(resDir!!, "drawable-nodpi")
        val rawDir = File(resDir, "raw")

        assertEquals(131_254L, File(drawableDir, "avatar_murmur.png").length())
        assertEquals(96_991L, File(drawableDir, "avatar_hollow.png").length())
        assertEquals(98_812L, File(drawableDir, "avatar_facet.png").length())

        assertEquals(3_010_119L, File(rawDir, "avatar_motion_murmur_m.mp4").length())
        assertEquals(3_099_074L, File(rawDir, "avatar_motion_murmur_e.mp4").length())
        assertEquals(1_798_837L, File(rawDir, "avatar_motion_murmur_t.mp4").length())

        val allResNames = resDir.walkTopDown().filter { it.isFile }.map { it.name.lowercase() }.toList()
        for (cut in listOf("perch", "slosh", "nibble", "burr", "moth", "skein", "tether")) {
            assertTrue(allResNames.none { cut in it }, "cut avatar $cut must not exist in res/")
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
