using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using TolkienAI.Client;

namespace TolkienAI.Windows;

/// <summary>
/// Subtle, silent WPF mascot reactions for the active chat header and busy avatars.
/// Runs ONLY while visible and active; stops completely on Idle, Collapsed, or window Close.
/// </summary>
public partial class MainWindow
{
    private MascotReactionKind _activeChatReaction = MascotReactionKind.Idle;
    private Storyboard? _chatAvatarStoryboard;
    private Storyboard? _busyAvatarStoryboard;

    private void UpdateMascotReactions(AvatarState face, bool isStuck = false, bool hasError = false)
    {
        if (!IsVisible || ChatView.Visibility != Visibility.Visible)
        {
            StopMascotReactions();
            return;
        }

        var spec = MascotReactionEngine.Resolve(face, isStuck, hasError);
        if (spec.Kind != _activeChatReaction)
        {
            _activeChatReaction = spec.Kind;
            ApplyMascotReaction(ChatAvatar, ref _chatAvatarStoryboard, spec);
        }

        if (ChatBusy.Visibility == Visibility.Visible)
        {
            if (_busyAvatarStoryboard is null)
                ApplyMascotReaction(ChatBusyAvatar, ref _busyAvatarStoryboard, MascotReactionEngine.SpecFor(MascotReactionKind.Working));
        }
        else if (_busyAvatarStoryboard is not null)
        {
            StopStoryboard(ChatBusyAvatar, ref _busyAvatarStoryboard);
        }
    }

    private void StopMascotReactions()
    {
        _activeChatReaction = MascotReactionKind.Idle;
        StopStoryboard(ChatAvatar, ref _chatAvatarStoryboard);
        StopStoryboard(ChatBusyAvatar, ref _busyAvatarStoryboard);
    }

    private static void StopStoryboard(UIElement target, ref Storyboard? slot)
    {
        if (slot is not null)
        {
            try { slot.Stop(); } catch { }
            slot = null;
        }
        ResetAvatarTransform(target);
    }

    private static (ScaleTransform Scale, TranslateTransform Translate) EnsureAvatarTransform(UIElement target)
    {
        target.RenderTransformOrigin = new Point(0.5, 0.5);
        if (target.RenderTransform is TransformGroup tg && tg.Children.Count >= 2
            && tg.Children[0] is ScaleTransform s && tg.Children[1] is TranslateTransform tr)
        {
            return (s, tr);
        }
        var scale = new ScaleTransform(1.0, 1.0);
        var translate = new TranslateTransform(0.0, 0.0);
        var group = new TransformGroup();
        group.Children.Add(scale);
        group.Children.Add(translate);
        target.RenderTransform = group;
        return (scale, translate);
    }

    private static void ResetAvatarTransform(UIElement target)
    {
        if (target.RenderTransform is TransformGroup tg && tg.Children.Count >= 2
            && tg.Children[0] is ScaleTransform s && tg.Children[1] is TranslateTransform tr)
        {
            s.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            s.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            tr.BeginAnimation(TranslateTransform.XProperty, null);
            tr.BeginAnimation(TranslateTransform.YProperty, null);
            s.ScaleX = 1.0;
            s.ScaleY = 1.0;
            tr.X = 0.0;
            tr.Y = 0.0;
        }
    }

    private static void ApplyMascotReaction(UIElement target, ref Storyboard? slot, MascotReactionSpec spec)
    {
        StopStoryboard(target, ref slot);
        if (!spec.ShouldAnimate) return;

        var (scale, translate) = EnsureAvatarTransform(target);
        var sb = new Storyboard();
        var ease = new SineEase { EasingMode = EasingMode.EaseInOut };

        if (spec.Kind == MascotReactionKind.Problem && spec.ShakeX > 0)
        {
            var shake = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(spec.DurationMs) };
            shake.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0.0)));
            shake.KeyFrames.Add(new LinearDoubleKeyFrame(-spec.ShakeX, KeyTime.FromPercent(0.2)));
            shake.KeyFrames.Add(new LinearDoubleKeyFrame(spec.ShakeX, KeyTime.FromPercent(0.45)));
            shake.KeyFrames.Add(new LinearDoubleKeyFrame(-spec.ShakeX * 0.6, KeyTime.FromPercent(0.7)));
            shake.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1.0)));
            Storyboard.SetTarget(shake, translate);
            Storyboard.SetTargetProperty(shake, new PropertyPath(TranslateTransform.XProperty));
            sb.Children.Add(shake);
        }
        else
        {
            var halfMs = Math.Max(140, spec.DurationMs / 2);
            var repeat = spec.IsLooping ? RepeatBehavior.Forever : new RepeatBehavior(1);

            var sx = new DoubleAnimation(1.0, spec.ScalePeak, TimeSpan.FromMilliseconds(halfMs))
            {
                AutoReverse = true,
                RepeatBehavior = repeat,
                EasingFunction = ease,
            };
            var sy = new DoubleAnimation(1.0, spec.ScalePeak, TimeSpan.FromMilliseconds(halfMs))
            {
                AutoReverse = true,
                RepeatBehavior = repeat,
                EasingFunction = ease,
            };
            var ty = new DoubleAnimation(0.0, spec.OffsetY, TimeSpan.FromMilliseconds(halfMs))
            {
                AutoReverse = true,
                RepeatBehavior = repeat,
                EasingFunction = ease,
            };

            Storyboard.SetTarget(sx, scale);
            Storyboard.SetTargetProperty(sx, new PropertyPath(ScaleTransform.ScaleXProperty));
            Storyboard.SetTarget(sy, scale);
            Storyboard.SetTargetProperty(sy, new PropertyPath(ScaleTransform.ScaleYProperty));
            Storyboard.SetTarget(ty, translate);
            Storyboard.SetTargetProperty(ty, new PropertyPath(TranslateTransform.YProperty));
            sb.Children.Add(sx);
            sb.Children.Add(sy);
            sb.Children.Add(ty);
        }

        slot = sb;
        sb.Begin();
    }
}
