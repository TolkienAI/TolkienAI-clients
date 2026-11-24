package ai.tolkien.client.crew

/**
 * Semantic reaction states for animated bot mascots.
 * Always silent (zero sound) and performs zero animation work when Idle.
 */
enum class MascotReactionKind {
    Idle,
    Working,
    Done,
    NeedsYou,
    Problem,
}

data class MascotReactionSpec(
    val kind: MascotReactionKind,
    val isLooping: Boolean,
    val durationMs: Int,
    val scalePeak: Float,
    val offsetYDp: Float,
    val shakeXDp: Float,
    val accessibilityLabel: String,
) {
    val shouldAnimate: Boolean get() = kind != MascotReactionKind.Idle
}

object MascotReactionEngine {
    fun specFor(kind: MascotReactionKind): MascotReactionSpec = when (kind) {
        MascotReactionKind.Working -> MascotReactionSpec(
            kind = MascotReactionKind.Working,
            isLooping = true,
            durationMs = 1100,
            scalePeak = 1.05f,
            offsetYDp = -2f,
            shakeXDp = 0f,
            accessibilityLabel = "Working",
        )
        MascotReactionKind.Done -> MascotReactionSpec(
            kind = MascotReactionKind.Done,
            isLooping = false,
            durationMs = 520,
            scalePeak = 1.11f,
            offsetYDp = -3f,
            shakeXDp = 0f,
            accessibilityLabel = "Finished",
        )
        MascotReactionKind.NeedsYou -> MascotReactionSpec(
            kind = MascotReactionKind.NeedsYou,
            isLooping = true,
            durationMs = 1400,
            scalePeak = 1.06f,
            offsetYDp = -1.5f,
            shakeXDp = 0f,
            accessibilityLabel = "Needs your answer",
        )
        MascotReactionKind.Problem -> MascotReactionSpec(
            kind = MascotReactionKind.Problem,
            isLooping = false,
            durationMs = 420,
            scalePeak = 1.0f,
            offsetYDp = 0f,
            shakeXDp = 3f,
            accessibilityLabel = "Hit a problem",
        )
        MascotReactionKind.Idle -> MascotReactionSpec(
            kind = MascotReactionKind.Idle,
            isLooping = false,
            durationMs = 0,
            scalePeak = 1.0f,
            offsetYDp = 0f,
            shakeXDp = 0f,
            accessibilityLabel = "Idle",
        )
    }

    fun resolveFromStatus(
        status: String?,
        isBusy: Boolean = false,
        needsApproval: Boolean = false,
        hasError: Boolean = false,
    ): MascotReactionSpec {
        if (hasError) return specFor(MascotReactionKind.Problem)
        if (needsApproval) return specFor(MascotReactionKind.NeedsYou)
        if (isBusy) return specFor(MascotReactionKind.Working)
        return when ((status ?: "").trim().lowercase()) {
            "working", "running", "thinking" -> specFor(MascotReactionKind.Working)
            "waiting-review", "waiting_review", "needs-you" -> specFor(MascotReactionKind.NeedsYou)
            "done", "completed" -> specFor(MascotReactionKind.Done)
            "failed", "error", "stuck" -> specFor(MascotReactionKind.Problem)
            else -> specFor(MascotReactionKind.Idle)
        }
    }
}
