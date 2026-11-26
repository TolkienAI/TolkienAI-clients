using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace TolkienAI.Windows;

// One short transition for navigation and thread changes. The timer never holds up the
// underlying state or keeps an outgoing view (including private chat) alive.
public partial class MainWindow
{
    private string? _shownThreadId;
    private string? _shownThreadBotId;

    private void AnimateNavigation(View previous, View current, bool returning)
    {
        var threadId = current == View.Thread ? _crew?.OpenThreadId : null;
        var threadBotId = current == View.Thread ? _crew?.OpenBot?.Bot.Id : null;
        var changed = previous != current || _shownThreadId != threadId || _shownThreadBotId != threadBotId;
        _shownThreadId = threadId;
        _shownThreadBotId = threadBotId;
        if (!changed) return;

        var outgoing = PanelFor(previous);
        var incoming = PanelFor(current);
        if (outgoing is not null && outgoing != incoming)
        {
            outgoing.BeginAnimation(OpacityProperty, null);
            outgoing.RenderTransform = Transform.Identity;
        }

        var offset = returning ? -7 : current == View.Thread && previous == View.Thread ? 5 : 7;
        AnimateViewIn(incoming, offset);
    }

    private static void AnimateViewIn(FrameworkElement? panel, double offset = 7)
    {
        if (panel is null) return;

        panel.BeginAnimation(OpacityProperty, null);
        if (!SystemParameters.ClientAreaAnimation)
        {
            panel.RenderTransform = Transform.Identity;
            return;
        }

        var translate = new TranslateTransform();
        panel.RenderTransform = translate;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var duration = TimeSpan.FromMilliseconds(160);
        panel.BeginAnimation(OpacityProperty, new DoubleAnimation(.78, 1, duration)
        {
            EasingFunction = ease,
            FillBehavior = FillBehavior.Stop,
        });
        translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(offset, 0, duration)
        {
            EasingFunction = ease,
            FillBehavior = FillBehavior.Stop,
        });
    }
}
