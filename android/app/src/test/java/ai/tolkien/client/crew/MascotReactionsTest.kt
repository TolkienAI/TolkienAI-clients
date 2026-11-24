package ai.tolkien.client.crew

import org.testng.annotations.Test
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertTrue

class MascotReactionsTest {
    @Test
    fun mapsStatusesToSubtleSilentMascotReactions() {
        val idle = MascotReactionEngine.resolveFromStatus("idle")
        assertFalse(idle.shouldAnimate)
        assertFalse(idle.isLooping)
        assertEquals(0, idle.durationMs)

        val working = MascotReactionEngine.resolveFromStatus("running")
        assertEquals(MascotReactionKind.Working, working.kind)
        assertTrue(working.shouldAnimate && working.isLooping)
        assertTrue(working.scalePeak > 1.0f && working.scalePeak <= 1.15f)

        val done = MascotReactionEngine.resolveFromStatus("done")
        assertEquals(MascotReactionKind.Done, done.kind)
        assertTrue(done.shouldAnimate && !done.isLooping)

        val needsYou = MascotReactionEngine.resolveFromStatus("waiting-review")
        assertEquals(MascotReactionKind.NeedsYou, needsYou.kind)
        assertTrue(needsYou.shouldAnimate && needsYou.isLooping)

        val problem = MascotReactionEngine.resolveFromStatus("failed")
        assertEquals(MascotReactionKind.Problem, problem.kind)
        assertTrue(problem.shouldAnimate && !problem.isLooping && problem.shakeXDp > 0f)

        val errorOverridesBusy = MascotReactionEngine.resolveFromStatus("running", isBusy = true, hasError = true)
        assertEquals(MascotReactionKind.Problem, errorOverridesBusy.kind)
    }
}
