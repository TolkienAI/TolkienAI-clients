using System.Windows;
using System.Windows.Media.Animation;

namespace TolkienAI.Windows;

// Every motion timing in one place.
//
// The template storyboards (Nav, TabPill in App.xaml) read their duration once via {x:Static}, so the
// value is baked into the Storyboard like a literal: a live {DynamicResource} there crashes WPF's Style
// sealing with "Cannot freeze this Storyboard timeline tree for use across threads". Code-driven motion
// checks Enabled at the moment it runs, so the Windows "Animation effects" switch applies to it without
// a restart.
public static class UiMotion
{
    /// <summary>Self-test hook: false makes every code-driven transition land at once.</summary>
    internal static bool? ForceForTest;

    /// <summary>The Windows "Animation effects" setting, read at call time.</summary>
    public static bool Enabled => ForceForTest ?? SystemParameters.ClientAreaAnimation;

    public static readonly TimeSpan Fast = TimeSpan.FromMilliseconds(90);    // hover, press, knob
    public static readonly TimeSpan Exit = TimeSpan.FromMilliseconds(110);   // anything leaving
    public static readonly TimeSpan Tab = TimeSpan.FromMilliseconds(140);    // indicator, tab chrome
    public static readonly TimeSpan Enter = TimeSpan.FromMilliseconds(180);  // content arriving
    public static readonly TimeSpan ScrimIn = TimeSpan.FromMilliseconds(120);

    public static readonly IEasingFunction Out = Frozen(new CubicEase { EasingMode = EasingMode.EaseOut });
    public static readonly IEasingFunction In = Frozen(new QuadraticEase { EasingMode = EasingMode.EaseIn });

    /// <summary>How far arriving content travels up or down, in pixels.</summary>
    public const double Rise = 8;

    /// <summary>How far it travels sideways when moving along the top strip.</summary>
    public const double Slide = 12;

    public static Duration TabAnimDuration { get; } =
        SystemParameters.ClientAreaAnimation ? new Duration(Tab) : new Duration(TimeSpan.Zero);

    private static IEasingFunction Frozen(EasingFunctionBase ease)
    {
        ease.Freeze();
        return ease;
    }
}
