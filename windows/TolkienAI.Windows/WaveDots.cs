using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace TolkienAI.Windows;

/// <summary>
/// The typing dots: three gold dots that rise and settle one after another, so a wave runs through them, then rest
/// a beat. When Windows is set to show no animations they stay still (brightest first) instead.
/// </summary>
public sealed class WaveDots : StackPanel
{
    /// <summary>One wave and its rest.</summary>
    public static readonly TimeSpan Period = TimeSpan.FromMilliseconds(1000);
    /// <summary>How far behind its neighbour each dot starts.</summary>
    public static readonly TimeSpan Stagger = TimeSpan.FromMilliseconds(120);
    /// <summary>Up and back down again, for one dot.</summary>
    public static readonly TimeSpan Swell = TimeSpan.FromMilliseconds(360);
    /// <summary>How high a dot rises, in pixels.</summary>
    public const double Lift = 5;

    public WaveDots()
    {
        Orientation = Orientation.Horizontal;
        VerticalAlignment = VerticalAlignment.Center;
        IsHitTestVisible = false;
        for (var i = 0; i < 3; i++)
            Children.Add(new Ellipse
            {
                Width = 7,
                Height = 7,
                Margin = new Thickness(0, Lift, i < 2 ? 5 : 0, 0), // room above for the rise: the row never changes height
                Fill = (Brush)Application.Current.Resources["Gold"],
                RenderTransform = new TranslateTransform(),
            });
        // Only while it can be seen: the chat's dots sit collapsed most of the time and should cost nothing then.
        IsVisibleChanged += (_, e) => { if ((bool)e.NewValue) Start(); else Stop(); };
    }

    /// <summary>True while the wave is running (false when Windows asks for no animations).</summary>
    public bool Moving { get; private set; }

    /// <summary>How far up each dot is right now (0 at rest, -Lift at the top of its rise).</summary>
    public IEnumerable<double> Heights => Children.OfType<Ellipse>().Select(d => ((TranslateTransform)d.RenderTransform).Y);

    /// <summary>Dot <paramref name="dot"/>'s rise and fall over one beat: it starts Stagger after the dot before it.</summary>
    public static DoubleAnimationUsingKeyFrames Rise(int dot)
    {
        var start = TimeSpan.FromTicks(Stagger.Ticks * dot);
        var rise = new DoubleAnimationUsingKeyFrames { Duration = Period, RepeatBehavior = RepeatBehavior.Forever };
        rise.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        rise.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(start)));
        rise.KeyFrames.Add(new EasingDoubleKeyFrame(-Lift, KeyTime.FromTimeSpan(start + Swell / 2), new SineEase { EasingMode = EasingMode.EaseOut }));
        rise.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(start + Swell), new SineEase { EasingMode = EasingMode.EaseIn }));
        rise.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(Period)));
        rise.Freeze();
        return rise;
    }

    /// <summary>The same dot brightens as it rises.</summary>
    private static DoubleAnimationUsingKeyFrames Glow(int dot)
    {
        var start = TimeSpan.FromTicks(Stagger.Ticks * dot);
        var glow = new DoubleAnimationUsingKeyFrames { Duration = Period, RepeatBehavior = RepeatBehavior.Forever };
        glow.KeyFrames.Add(new DiscreteDoubleKeyFrame(0.45, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        glow.KeyFrames.Add(new DiscreteDoubleKeyFrame(0.45, KeyTime.FromTimeSpan(start)));
        glow.KeyFrames.Add(new LinearDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(start + Swell / 2)));
        glow.KeyFrames.Add(new LinearDoubleKeyFrame(0.45, KeyTime.FromTimeSpan(start + Swell)));
        glow.KeyFrames.Add(new DiscreteDoubleKeyFrame(0.45, KeyTime.FromTimeSpan(Period)));
        glow.Freeze();
        return glow;
    }

    /// <summary>Starts the wave (it starts by itself whenever the dots become visible).</summary>
    public void Start()
    {
        var dots = Children.OfType<Ellipse>().ToList();
        if (!SystemParameters.ClientAreaAnimation)
        {
            for (var i = 0; i < dots.Count; i++) dots[i].Opacity = 1.0 - i * 0.28;
            Moving = false;
            return;
        }
        for (var i = 0; i < dots.Count; i++)
        {
            ((TranslateTransform)dots[i].RenderTransform).BeginAnimation(TranslateTransform.YProperty, Rise(i));
            dots[i].BeginAnimation(OpacityProperty, Glow(i));
        }
        Moving = true;
    }

    /// <summary>Stops the wave (it stops by itself when the dots are hidden).</summary>
    public void Stop()
    {
        foreach (var dot in Children.OfType<Ellipse>())
        {
            dot.RenderTransform.BeginAnimation(TranslateTransform.YProperty, null);
            dot.BeginAnimation(OpacityProperty, null);
        }
        Moving = false;
    }
}
