using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace TolkienAI.Windows;

public partial class MainWindow
{
    // ----- the opening -----
    // The faceted mark draws itself while the app loads behind it: the ring's eleven facets gather clockwise into place,
    // the T's bar runs across and its stem drops, the spark turns into place, the name rises under it. About a second.
    // Nothing waits for it: the shell is built and live underneath the whole time. It goes when the app is ready (held to
    // SplashFloor, so it never just flickers), after SplashCap at the latest, and at once on any click or key.

    /// <summary>Ready sooner than this, the opening still shows this long, so it never just flickers.</summary>
    internal static readonly TimeSpan SplashFloor = TimeSpan.FromMilliseconds(700);
    /// <summary>However slow the start, the opening never stays longer than this.</summary>
    internal static readonly TimeSpan SplashCap = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan SplashFade = TimeSpan.FromMilliseconds(220);

    private DispatcherTimer? _splashTimer;
    private DateTime _splashSince;

    /// <summary>Is the opening on screen (fading out counts)?</summary>
    internal bool SplashUp => SplashLayer.Visibility == Visibility.Visible;

    /// <summary>Starts the motion and the time limit, once per showing.</summary>
    private void BeginSplash()
    {
        if (_splashTimer is not null || !SplashUp) return;
        _splashSince = DateTime.UtcNow;
        _splashTimer = new DispatcherTimer { Interval = SplashCap };
        _splashTimer.Tick += (_, _) => LeaveSplash();
        _splashTimer.Start();
        if (SystemParameters.ClientAreaAnimation) Choreograph(); // Windows set to show no animations: the mark stands still
    }

    private void Choreograph()
    {
        var facets = SplashMark.Children.OfType<Canvas>().Where(c => "facet".Equals(c.Tag)).ToList();
        for (var i = 0; i < facets.Count; i++)
        {
            // clockwise from the top, each a beat after the last, settling in towards the centre as it appears
            var at = Ms(35 * i);
            var settle = new ScaleTransform(1.14, 1.14, 100, 100);
            facets[i].RenderTransform = settle;
            facets[i].Opacity = 0;
            facets[i].BeginAnimation(OpacityProperty, Tween(0, 1, at, 260));
            settle.BeginAnimation(ScaleTransform.ScaleXProperty, Tween(1.14, 1, at, 260));
            settle.BeginAnimation(ScaleTransform.ScaleYProperty, Tween(1.14, 1, at, 260));
        }

        var bar = new ScaleTransform(0, 1, 100, 69);
        SplashTBar.RenderTransform = bar;
        bar.BeginAnimation(ScaleTransform.ScaleXProperty, Tween(0, 1, Ms(300), 260));
        var stem = new ScaleTransform(1, 0, 100, 76.5);
        SplashTStem.RenderTransform = stem;
        stem.BeginAnimation(ScaleTransform.ScaleYProperty, Tween(0, 1, Ms(420), 260));

        var grow = new ScaleTransform(0, 0, 156.25, 43.75);
        var turn = new RotateTransform(-120, 156.25, 43.75);
        SplashSpark.RenderTransform = new TransformGroup { Children = { grow, turn } };
        var pop = Tween(0, 1, Ms(560), 380, new BackEase { Amplitude = 0.35, EasingMode = EasingMode.EaseOut });
        grow.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
        grow.BeginAnimation(ScaleTransform.ScaleYProperty, pop);
        turn.BeginAnimation(RotateTransform.AngleProperty, Tween(-120, 0, Ms(560), 380));

        SplashWord.Opacity = 0;
        SplashWord.BeginAnimation(OpacityProperty, Tween(0, 1, Ms(620), 320));
        ((TranslateTransform)SplashWord.RenderTransform).BeginAnimation(TranslateTransform.YProperty, Tween(8, 0, Ms(620), 320));
        var rule = (ScaleTransform)SplashRule.RenderTransform;
        rule.ScaleX = 0;
        rule.BeginAnimation(ScaleTransform.ScaleXProperty, Tween(0, 1, Ms(760), 300));
    }

    private static TimeSpan Ms(int ms) => TimeSpan.FromMilliseconds(ms);

    private static DoubleAnimation Tween(double from, double to, TimeSpan at, int ms, IEasingFunction? ease = null) =>
        new(from, to, Ms(ms)) { BeginTime = at, EasingFunction = ease ?? new CubicEase { EasingMode = EasingMode.EaseOut } };

    /// <summary>The app is drawn and usable: the opening can go (once it has shown for SplashFloor).</summary>
    private void SplashReady()
    {
        if (!SplashUp) return;
        BeginSplash();
        var left = SplashFloor - (DateTime.UtcNow - _splashSince);
        if (left <= TimeSpan.Zero) { LeaveSplash(); return; }
        _splashTimer!.Stop();
        _splashTimer.Interval = left;
        _splashTimer.Start();
    }

    /// <summary>Fades the opening out. The app underneath takes clicks and keys from this moment.</summary>
    private void LeaveSplash()
    {
        _splashTimer?.Stop();
        if (!SplashUp || !SplashLayer.IsHitTestVisible) return;
        SplashLayer.IsHitTestVisible = false;
        if (!SystemParameters.ClientAreaAnimation) { HideSplash(); return; }
        SplashLayer.BeginAnimation(OpacityProperty, new DoubleAnimation(0, SplashFade) { EasingFunction = new QuadraticEase() });
        var done = new DispatcherTimer { Interval = SplashFade };   // a timer, not the animation's end: it fires even when nothing is drawn
        done.Tick += (_, _) => { done.Stop(); HideSplash(); };
        done.Start();
    }

    /// <summary>Gone, at once.</summary>
    private void HideSplash()
    {
        _splashTimer?.Stop();
        SplashLayer.Visibility = Visibility.Collapsed;
        SplashLayer.BeginAnimation(OpacityProperty, null);
        SplashLayer.Opacity = 1;
    }

    // A click or any key ends the opening at once. While it is fully up that click or key does nothing else (so a stray
    // Enter sends nothing); once it is fading, the app underneath has it.
    private void OnSplashKey(object sender, KeyEventArgs e)
    {
        if (!SplashUp) return;
        e.Handled = SplashLayer.IsHitTestVisible;
        HideSplash();
    }

    private void OnSplashMouse(object sender, MouseButtonEventArgs e)
    {
        if (!SplashUp) return;
        e.Handled = SplashLayer.IsHitTestVisible;
        HideSplash();
    }

    /// <summary>For the self-test: put the opening back up, as at launch.</summary>
    internal void ShowSplashForTest()
    {
        _splashTimer?.Stop();
        _splashTimer = null;
        SplashLayer.BeginAnimation(OpacityProperty, null);
        SplashLayer.Opacity = 1;
        SplashLayer.IsHitTestVisible = true;
        SplashLayer.Visibility = Visibility.Visible;
        BeginSplash();
    }

    /// <summary>For the self-test: what the start-up calls once the team is drawn.</summary>
    internal void SplashReadyForTest() => SplashReady();

    /// <summary>
    /// For the self-test's picture: the opening as it stands once the motion is over (a window that is never shown
    /// may never run its animation clock, so the picture would otherwise catch the first frame).
    /// </summary>
    internal void SplashLastFrameForTest()
    {
        foreach (var facet in SplashMark.Children.OfType<Canvas>().Where(c => "facet".Equals(c.Tag)))
        {
            facet.BeginAnimation(OpacityProperty, null);
            facet.Opacity = 1;
            facet.RenderTransform = Transform.Identity;
        }
        SplashTBar.RenderTransform = Transform.Identity;
        SplashTStem.RenderTransform = Transform.Identity;
        SplashSpark.RenderTransform = Transform.Identity;
        SplashWord.BeginAnimation(OpacityProperty, null);
        SplashWord.Opacity = 1;
        var rise = (TranslateTransform)SplashWord.RenderTransform;
        rise.BeginAnimation(TranslateTransform.YProperty, null);
        rise.Y = 0;
        var rule = (ScaleTransform)SplashRule.RenderTransform;
        rule.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        rule.ScaleX = 1;
    }
}
