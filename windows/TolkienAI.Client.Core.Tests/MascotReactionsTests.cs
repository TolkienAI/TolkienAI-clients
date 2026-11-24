using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

internal static class MascotReactionsTests
{
    public static void Run(T t)
    {
        var idle = MascotReactionEngine.Resolve(AvatarState.Idle);
        t.Check("mascot: idle does not animate or loop", !idle.ShouldAnimate && !idle.IsLooping && idle.DurationMs == 0);

        var working = MascotReactionEngine.Resolve(AvatarState.Working);
        t.Check("mascot: working loops gently with subtle scale/bob",
            working.Kind == MascotReactionKind.Working && working.ShouldAnimate && working.IsLooping && working.ScalePeak > 1.0 && working.ScalePeak <= 1.15);

        var thinking = MascotReactionEngine.Resolve(AvatarState.Thinking);
        t.Check("mascot: thinking maps to Working reaction", thinking.Kind == MascotReactionKind.Working);

        var done = MascotReactionEngine.Resolve(AvatarState.Done);
        t.Check("mascot: done plays one-shot celebration pop",
            done.Kind == MascotReactionKind.Done && done.ShouldAnimate && !done.IsLooping && done.ScalePeak > 1.05);

        var needsYou = MascotReactionEngine.Resolve(AvatarState.NeedsYou);
        t.Check("mascot: needs-you loops gently to invite attention",
            needsYou.Kind == MascotReactionKind.NeedsYou && needsYou.ShouldAnimate && needsYou.IsLooping);

        var problem = MascotReactionEngine.Resolve(AvatarState.Failed);
        t.Check("mascot: failed plays one-shot subtle shake",
            problem.Kind == MascotReactionKind.Problem && problem.ShouldAnimate && !problem.IsLooping && problem.ShakeX > 0);

        var stuck = MascotReactionEngine.Resolve(AvatarState.Working, isStuck: true);
        t.Check("mascot: stuck overrides working to Problem reaction", stuck.Kind == MascotReactionKind.Problem);

        t.Check("mascot: ResolveFromStatus maps running/waiting-review/done/failed/idle",
            MascotReactionEngine.ResolveFromStatus("running").Kind == MascotReactionKind.Working
            && MascotReactionEngine.ResolveFromStatus("waiting-review").Kind == MascotReactionKind.NeedsYou
            && MascotReactionEngine.ResolveFromStatus("done").Kind == MascotReactionKind.Done
            && MascotReactionEngine.ResolveFromStatus("failed").Kind == MascotReactionKind.Problem
            && MascotReactionEngine.ResolveFromStatus("idle").Kind == MascotReactionKind.Idle);
    }
}
