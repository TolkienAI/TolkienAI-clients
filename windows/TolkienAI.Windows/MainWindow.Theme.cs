using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace TolkienAI.Windows;

// Tab-switch motion: a short fade + rise on the pane that just became visible, and the matching
// underline grow/fade on Nav and TabPill (App.xaml). Both read "TabAnimDuration" from resources,
// which this file zeroes out up front when the OS has animations turned off.
public partial class MainWindow
{
    private void ApplyReducedMotionTheme()
    {
        if (SystemParameters.ClientAreaAnimation) return;
        Application.Current.Resources["TabAnimDuration"] = new Duration(TimeSpan.Zero);
    }

    private void AnimateViewIn(FrameworkElement? panel)
    {
        if (panel is null || !SystemParameters.ClientAreaAnimation) return;
        panel.Opacity = 0;
        panel.RenderTransform = new TranslateTransform(0, 6);
        var duration = (Duration)Application.Current.Resources["TabAnimDuration"];
        var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        panel.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, duration) { EasingFunction = ease });
        ((TranslateTransform)panel.RenderTransform).BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(6, 0, duration) { EasingFunction = ease });
    }
}
