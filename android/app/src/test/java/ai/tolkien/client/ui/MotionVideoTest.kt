package ai.tolkien.client.ui

import org.testng.Assert.assertEquals
import org.testng.Assert.assertTrue
import org.testng.annotations.Test
import java.io.File
import java.security.MessageDigest
import kotlin.math.abs

class MotionVideoTest {

    @Test
    fun centerCropPortrait9x16FillsHeightAndKeepsCenterSafe608Column() {
        val crop = CenterCropMath.computeScale(viewWidth = 1080, viewHeight = 1920, videoWidth = 1920, videoHeight = 1080)
        assertEquals(crop.scaleY, 1f, 0.0001f)
        // (16/9) / (9/16) = 256 / 81 = 3.1604938
        assertEquals(crop.scaleX, 256f / 81f, 0.001f)
        val visibleSourceWidth = CenterCropMath.visibleSourceWidth(1080, 1920, 1920, 1080)
        // 1920 / (256/81) = 607.5 px (~608 px center-safe width from the brief)
        assertTrue(abs(visibleSourceWidth - 607.5f) < 0.5f, "expected ~607.5 px visible width, got $visibleSourceWidth")
    }

    @Test
    fun centerCropTallPhone20x9CropsSidesWithoutLetterboxing() {
        val crop = CenterCropMath.computeScale(viewWidth = 1080, viewHeight = 2400, videoWidth = 1920, videoHeight = 1080)
        assertEquals(crop.scaleY, 1f, 0.0001f)
        assertTrue(crop.scaleX > 3.9f, "expected scaleX > 3.9 to fill full height, got ${crop.scaleX}")
    }

    @Test
    fun centerCropLandscape16x9HasUnitScale() {
        val crop = CenterCropMath.computeScale(viewWidth = 1920, viewHeight = 1080, videoWidth = 1920, videoHeight = 1080)
        assertEquals(crop.scaleX, 1f, 0.0001f)
        assertEquals(crop.scaleY, 1f, 0.0001f)
    }

    @Test
    fun centerCropUltraWideCropsTopAndBottomWithoutLetterboxing() {
        val crop = CenterCropMath.computeScale(viewWidth = 2560, viewHeight = 1080, videoWidth = 1920, videoHeight = 1080)
        assertEquals(crop.scaleX, 1f, 0.0001f)
        assertEquals(crop.scaleY, 2560f / 1920f, 0.001f)
    }

    @Test
    fun centerCropHandlesZeroOrNegativeDimensionsSafely() {
        assertEquals(CenterCropMath.computeScale(0, 1920, 1920, 1080), CropScale(1f, 1f))
        assertEquals(CenterCropMath.computeScale(1080, 0, 1920, 1080), CropScale(1f, 1f))
        assertEquals(CenterCropMath.computeScale(1080, 1920, 0, 1080), CropScale(1f, 1f))
        assertEquals(CenterCropMath.computeScale(-10, 1920, 1920, 1080), CropScale(1f, 1f))
    }

    @Test
    fun playbackRulesTransitionCleanlyAndFallbackSilently() {
        assertEquals(MotionPlaybackRules.initial(animationsEnabled = true), MotionPlaybackPhase.Loading)
        assertEquals(MotionPlaybackRules.initial(animationsEnabled = false), MotionPlaybackPhase.Fallback)

        val playing = MotionPlaybackRules.onOpened(MotionPlaybackPhase.Loading)
        assertEquals(playing, MotionPlaybackPhase.Playing)
        assertEquals(MotionPlaybackRules.onCompleted(playing), MotionPlaybackPhase.Completed)

        // Timeout only triggers fallback while still loading, never interrupts Playing
        assertEquals(MotionPlaybackRules.onOpenTimeout(MotionPlaybackPhase.Loading), MotionPlaybackPhase.Fallback)
        assertEquals(MotionPlaybackRules.onOpenTimeout(MotionPlaybackPhase.Playing), MotionPlaybackPhase.Playing)

        // Any failure always falls back silently
        assertEquals(MotionPlaybackRules.onFailed(), MotionPlaybackPhase.Fallback)
    }

    @Test
    fun bundledRawVideosExistWithExactApprovedSizesAndHashes() {
        val rawDir = listOf(
            File("src/main/res/raw"),
            File("app/src/main/res/raw"),
        ).firstOrNull { it.isDirectory }
        assertTrue(rawDir != null, "res/raw directory must exist")

        val splash = File(rawDir!!, "tolkienai_splash.mp4")
        val onboarding = File(rawDir, "tolkienai_onboarding.mp4")

        assertTrue(splash.isFile, "tolkienai_splash.mp4 must be bundled in res/raw")
        assertTrue(onboarding.isFile, "tolkienai_onboarding.mp4 must be bundled in res/raw")

        assertEquals(splash.length(), 227_757L, "splash video byte size must match approved asset")
        assertEquals(onboarding.length(), 424_723L, "onboarding video byte size must match approved asset")

        assertEquals(sha256(splash), "c7db0affa32be50a84539970fb00467a748aa84f3014dd610b407e3d38a375c4")
        assertEquals(sha256(onboarding), "0b9391d4d098b770eb66409dad88e3953bf1d62890ff1c722115a84824cf2bcb")
    }

    private fun sha256(file: File): String {
        val md = MessageDigest.getInstance("SHA-256")
        md.update(file.readBytes())
        return md.digest().joinToString("") { "%02x".format(it) }
    }
}
