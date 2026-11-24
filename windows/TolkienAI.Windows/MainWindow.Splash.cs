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
    // Plays the bundled Fable splash video (Assets/video/tolkienai-splash.mp4, 4.0 s, silent H.264 on #15171a)
    // while the shell loads live underneath. If the video is missing, fails to decode, or reduced motion is on,
    // falls back silently to the faceted static/vector splash mark (no-hard-no: never shows an error).
    // Dismisses immediately on any click or keypress, when the video ends, or at SplashCap at the latest.

    /// <summary>Ready sooner than this (in fallback mode), the opening still shows this long, so it never flickers.</summary>
    internal static readonly TimeSpan SplashFloor = TimeSpan.FromMilliseconds(700);
    /// <summary>However slow the start or video, the opening never stays longer than this.</summary>
    internal static readonly TimeSpan SplashCap = TimeSpan.FromMilliseconds(4500);
    private static readonly TimeSpan SplashFade = TimeSpan.FromMilliseconds(220);
    private static readonly TimeSpan SplashVideoOpenTimeout = TimeSpan.FromMilliseconds(950);

    private DispatcherTimer? _splashTimer;
    private DispatcherTimer? _splashVideoWatchdog;
    private DateTime _splashSince;
    private bool _splashVideoActive;
    private bool _splashVideoOpened;
    private bool _splashReadyCalled;

    /// <summary>Headless test seam: lets SplashReady dismiss on SplashFloor rather than waiting for full 4 s video playback.</summary>
    internal bool FastSplashForTest { get; set; }

    /// <summary>Is the opening on screen (fading out counts)?</summary>
    internal bool SplashUp => SplashLayer.Visibility == Visibility.Visible;

    /// <summary>True when the bundled splash video player is currently mounted and active.</summary>
    internal bool SplashVideoActive => _splashVideoActive && SplashVideo.Visibility == Visibility.Visible;

    /// <summary>True when the static/vector fallback splash art is currently visible.</summary>
    internal bool SplashUsingFallback => SplashStaticArt.Visibility == Visibility.Visible;

    /// <summary>Starts the splash video (or silent fallback) and the time limit, once per showing.</summary>
    private void BeginSplash()
    {
        if (_splashTimer is not null || !SplashUp) return;
        _splashSince = DateTime.UtcNow;
        _splashReadyCalled = false;
        _splashTimer = new DispatcherTimer { Interval = SplashCap };
        _splashTimer.Tick += (_, _) => LeaveSplash();
        _splashTimer.Start();

        if (SystemParameters.ClientAreaAnimation && MotionVideoAssets.TryGetSplashUri(out var uri) && uri is not null)
        {
            TryStartSplashVideo(uri);
        }
        else
        {
            ShowStaticSplashArt(animate: SystemParameters.ClientAreaAnimation);
        }
    }

    private void TryStartSplashVideo(Uri uri)
    {
        StopSplashVideo();
        try
        {
            _splashVideoActive = true;
            _splashVideoOpened = false;
            SplashStaticArt.Visibility = Visibility.Collapsed;
            SplashVideo.Visibility = Visibility.Visible;
            SplashVideo.Source = uri;
            SplashVideo.Position = TimeSpan.Zero;
            SplashVideo.Play();

            _splashVideoWatchdog = new DispatcherTimer { Interval = SplashVideoOpenTimeout };
            _splashVideoWatchdog.Tick += (_, _) =>
            {
                _splashVideoWatchdog?.Stop();
                _splashVideoWatchdog = null;
                if (_splashVideoActive && !_splashVideoOpened) FallbackSplashToStatic();
            };
            _splashVideoWatchdog.Start();
        }
        catch (Exception)
        {
            // No-hard-no: any playback/codec/COM exception falls back silently to the static splash art.
            FallbackSplashToStatic();
        }
    }

    private void OnSplashVideoOpened(object sender, RoutedEventArgs e)
    {
        _splashVideoWatchdog?.Stop();
        _splashVideoWatchdog = null;
        if (!SplashUp || !_splashVideoActive) return;
        _splashVideoOpened = true;
    }

    private void OnSplashVideoEnded(object sender, RoutedEventArgs e)
    {
        _splashVideoWatchdog?.Stop();
        _splashVideoWatchdog = null;
        if (!SplashUp) return;
        LeaveSplash();
    }

    private void OnSplashVideoFailed(object? sender, ExceptionRoutedEventArgs e)
    {
        // No-hard-no: fall back silently to static splash art; never show an error.
        FallbackSplashToStatic();
    }

    private void FallbackSplashToStatic()
    {
        StopSplashVideo();
        ShowStaticSplashArt(animate: SystemParameters.ClientAreaAnimation);
        if (_splashReadyCalled && SplashUp) ScheduleSplashFloorDismiss();
    }

    private void ShowStaticSplashArt(bool animate)
    {
        SplashStaticArt.Visibility = Visibility.Visible;
        if (animate) Choreograph(); // Windows set to show no animations: the mark stands still
    }

    private void StopSplashVideo()
    {
        _splashVideoWatchdog?.Stop();
        _splashVideoWatchdog = null;
        _splashVideoActive = false;
        _splashVideoOpened = false;
        try
        {
            SplashVideo.Stop();
            SplashVideo.Close();
            SplashVideo.Source = null;
        }
        catch (Exception)
        {
            // Swallow media teardown errors so hiding the splash never crashes.
        }
        SplashVideo.Visibility = Visibility.Collapsed;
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

    /// <summary>The app is drawn and usable: the opening can go (once SplashFloor elapsed, or when the splash video finishes).</summary>
    private void SplashReady()
    {
        if (!SplashUp) return;
        BeginSplash();
        _splashReadyCalled = true;
        if (_splashVideoActive && _splashVideoOpened && !FastSplashForTest) return;
        ScheduleSplashFloorDismiss();
    }

    private void ScheduleSplashFloorDismiss()
    {
        var left = SplashFloor - (DateTime.UtcNow - _splashSince);
        if (left <= TimeSpan.Zero) { LeaveSplash(); return; }
        _splashTimer?.Stop();
        if (_splashTimer is not null)
        {
            _splashTimer.Interval = left;
            _splashTimer.Start();
        }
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

    /// <summary>Gone, at once — stops and releases the splash video so nothing runs while hidden.</summary>
    private void HideSplash()
    {
        _splashTimer?.Stop();
        StopSplashVideo();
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
        StopSplashVideo();
        SplashLayer.BeginAnimation(OpacityProperty, null);
        SplashLayer.Opacity = 1;
        SplashLayer.IsHitTestVisible = true;
        SplashLayer.Visibility = Visibility.Visible;
        BeginSplash();
    }

    /// <summary>For the self-test: what the start-up calls once the team is drawn.</summary>
    internal void SplashReadyForTest()
    {
        FastSplashForTest = true;
        SplashReady();
    }

    /// <summary>For the self-test: trigger the silent video-failure fallback path.</summary>
    internal void SimulateSplashVideoFailureForTest() => FallbackSplashToStatic();

    /// <summary>
    /// For the self-test's fallback picture: the static opening as it stands once the motion is over (a window that is
    /// never shown may never run its animation clock, so the picture would otherwise catch the first frame).
    /// </summary>
    internal void SplashLastFrameForTest()
    {
        StopSplashVideo();
        SplashStaticArt.Visibility = Visibility.Visible;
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
