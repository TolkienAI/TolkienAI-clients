namespace TolkienAI.Client;

/// <summary>
/// Semantic reaction states for animated bot mascots.
/// Always silent (no sound effects) and completely inert when Idle.
/// </summary>
public enum MascotReactionKind
{
    Idle,
    Working,
    Done,
    NeedsYou,
    Problem,
}

public sealed record MascotReactionSpec(
    MascotReactionKind Kind,
    bool IsLooping,
    int DurationMs,
    double ScalePeak,
    double OffsetY,
    double ShakeX,
    string AccessibilityLabel)
{
    public bool ShouldAnimate => Kind != MascotReactionKind.Idle;
}

/// <summary>
/// Pure, deterministic mapping from bot face/live work status to subtle mascot reaction parameters.
/// </summary>
public static class MascotReactionEngine
{
    public static MascotReactionSpec SpecFor(MascotReactionKind kind) => kind switch
    {
        MascotReactionKind.Working => new MascotReactionSpec(
            Kind: MascotReactionKind.Working,
            IsLooping: true,
            DurationMs: 1100,
            ScalePeak: 1.05,
            OffsetY: -2.0,
            ShakeX: 0.0,
            AccessibilityLabel: "Working"),
        MascotReactionKind.Done => new MascotReactionSpec(
            Kind: MascotReactionKind.Done,
            IsLooping: false,
            DurationMs: 520,
            ScalePeak: 1.11,
            OffsetY: -3.0,
            ShakeX: 0.0,
            AccessibilityLabel: "Finished"),
        MascotReactionKind.NeedsYou => new MascotReactionSpec(
            Kind: MascotReactionKind.NeedsYou,
            IsLooping: true,
            DurationMs: 1400,
            ScalePeak: 1.06,
            OffsetY: -1.5,
            ShakeX: 0.0,
            AccessibilityLabel: "Needs your answer"),
        MascotReactionKind.Problem => new MascotReactionSpec(
            Kind: MascotReactionKind.Problem,
            IsLooping: false,
            DurationMs: 420,
            ScalePeak: 1.0,
            OffsetY: 0.0,
            ShakeX: 3.0,
            AccessibilityLabel: "Hit a problem"),
        _ => new MascotReactionSpec(
            Kind: MascotReactionKind.Idle,
            IsLooping: false,
            DurationMs: 0,
            ScalePeak: 1.0,
            OffsetY: 0.0,
            ShakeX: 0.0,
            AccessibilityLabel: "Idle"),
    };

    public static MascotReactionSpec Resolve(AvatarState face, bool isStuck = false, bool hasRecentError = false)
    {
        if (isStuck || hasRecentError || face == AvatarState.Failed)
            return SpecFor(MascotReactionKind.Problem);

        return face switch
        {
            AvatarState.Working or AvatarState.Thinking => SpecFor(MascotReactionKind.Working),
            AvatarState.Done => SpecFor(MascotReactionKind.Done),
            AvatarState.NeedsYou => SpecFor(MascotReactionKind.NeedsYou),
            _ => SpecFor(MascotReactionKind.Idle),
        };
    }

    public static MascotReactionSpec ResolveFromStatus(
        string? status,
        bool isBusy = false,
        bool needsApproval = false,
        bool hasError = false)
    {
        if (hasError) return SpecFor(MascotReactionKind.Problem);
        if (needsApproval) return SpecFor(MascotReactionKind.NeedsYou);
        if (isBusy) return SpecFor(MascotReactionKind.Working);

        return (status ?? "").Trim().ToLowerInvariant() switch
        {
            "working" or "running" or "thinking" => SpecFor(MascotReactionKind.Working),
            "waiting-review" or "waiting_review" or "needs-you" => SpecFor(MascotReactionKind.NeedsYou),
            "done" or "completed" => SpecFor(MascotReactionKind.Done),
            "failed" or "error" or "stuck" => SpecFor(MascotReactionKind.Problem),
            _ => SpecFor(MascotReactionKind.Idle),
        };
    }
}
