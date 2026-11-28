using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace TolkienAI.Windows;

// Navigation and thread changes: the old pane fades out, then the new one arrives. The timer never holds
// up the underlying state, and the private chat is never kept on screen to fade.
public partial class MainWindow
{
    private string? _shownThreadId;
    private string? _shownThreadBotId;
    private int _navGen;
    private int _shownNavIndex;
    private FrameworkElement? _leavingPane;

    private void AnimateNavigation(View previous, View current, bool returning)
    {
        var threadId = current == View.Thread ? _crew?.OpenThreadId : null;
        var threadBotId = current == View.Thread ? _crew?.OpenBot?.Bot.Id : null;
        var changed = previous != current || _shownThreadId != threadId || _shownThreadBotId != threadBotId;
        _shownThreadId = threadId;
        _shownThreadBotId = threadBotId;
        if (!changed) return;

        // A fast second click finishes the switch in progress at once.
        var generation = ++_navGen;
        var outgoing = PanelFor(previous);
        var incoming = PanelFor(current);
        FinishLeaving(keep: incoming);

        var navIndex = CheckedNavIndex();
        var direction = navIndex < 0 ? 0 : Math.Sign(navIndex - _shownNavIndex);
        if (navIndex >= 0) _shownNavIndex = navIndex;

        var fadeOut = false;
        if (outgoing is not null && outgoing != incoming)
        {
            SettleMotion(outgoing);
            fadeOut = UiMotion.Enabled && previous != View.Private;
            if (fadeOut) BeginExit(outgoing, generation);
        }

        var delay = fadeOut ? UiMotion.Exit : TimeSpan.Zero;
        if (direction != 0 && previous != current && current != View.Thread)
            AnimateViewIn(incoming, offset: 0, sideways: direction * UiMotion.Slide, delay: delay);
        else
            AnimateViewIn(incoming, offset: returning ? -UiMotion.Rise : UiMotion.Rise, delay: delay);
    }

    /// <summary>Where the checked tab sits in the top strip, or -1.</summary>
    private int CheckedNavIndex() =>
        NavTabs?.Children.OfType<RadioButton>().ToList().FindIndex(tab => tab.IsChecked == true) ?? -1;

    private void BeginExit(FrameworkElement pane, int generation)
    {
        _leavingPane = pane;
        pane.Visibility = Visibility.Visible;
        pane.IsHitTestVisible = false;
        var fade = new DoubleAnimation(1, 0, UiMotion.Exit) { EasingFunction = UiMotion.In };
        fade.Completed += (_, _) =>
        {
            if (generation == _navGen) FinishLeaving(keep: null);
        };
        pane.BeginAnimation(OpacityProperty, fade);
    }

    private void FinishLeaving(FrameworkElement? keep)
    {
        if (_leavingPane is not { } pane) return;
        _leavingPane = null;
        // Collapse before the fade is released, so the old pane cannot flash back.
        if (pane != keep) pane.Visibility = Visibility.Collapsed;
        pane.IsHitTestVisible = true;
        pane.BeginAnimation(OpacityProperty, null);
    }

    /// <summary>The translate each pane keeps for its own transitions.</summary>
    private static TranslateTransform MotionTransform(FrameworkElement pane)
    {
        if (pane.RenderTransform is TranslateTransform { IsFrozen: false } existing) return existing;
        var created = new TranslateTransform();
        pane.RenderTransform = created;
        return created;
    }

    private static void SettleMotion(FrameworkElement pane)
    {
        pane.BeginAnimation(OpacityProperty, null);
        var move = MotionTransform(pane);
        move.BeginAnimation(TranslateTransform.XProperty, null);
        move.BeginAnimation(TranslateTransform.YProperty, null);
    }

    /// <summary>Content arriving. Base values are already the end state, so stopping early is always safe.</summary>
    private static void AnimateViewIn(FrameworkElement? panel, double offset = UiMotion.Rise, double sideways = 0,
        TimeSpan delay = default)
    {
        if (panel is null) return;

        SettleMotion(panel);
        if (!UiMotion.Enabled) return;

        var move = MotionTransform(panel);
        panel.BeginAnimation(OpacityProperty, Arrive(0, 1, delay));
        if (offset != 0) move.BeginAnimation(TranslateTransform.YProperty, Arrive(offset, 0, delay));
        if (sideways != 0) move.BeginAnimation(TranslateTransform.XProperty, Arrive(sideways, 0, delay));
    }

    /// <summary>Holds <paramref name="from"/> until <paramref name="delay"/> has passed, then eases to the end value.</summary>
    private static DoubleAnimationUsingKeyFrames Arrive(double from, double to, TimeSpan delay)
    {
        var animation = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(delay)));
        animation.KeyFrames.Add(new EasingDoubleKeyFrame(to, KeyTime.FromTimeSpan(delay + UiMotion.Enter), UiMotion.Out));
        return animation;
    }
}
