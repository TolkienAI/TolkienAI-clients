using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace TolkienAI.Windows;

// The top strip of places. It has no scrollbar: when the places do not all fit, "More" lists the ones
// that are not fully visible, and the place that is open is always scrolled into view.
public partial class MainWindow
{
    private void OnNavStripChanged(object sender, ScrollChangedEventArgs e)
    {
        if (NavStrip is null || NavMore is null) return;

        // Measured against the width the strip would have without the button, so showing it cannot flicker.
        var moreWidth = NavMore.Visibility == Visibility.Visible
            ? NavMore.ActualWidth + NavMore.Margin.Left + NavMore.Margin.Right
            : 0;
        NavMore.Visibility = NavStrip.ExtentWidth > NavStrip.ViewportWidth + moreWidth + 0.5
            ? Visibility.Visible
            : Visibility.Collapsed;

        // A tab that is only partly in the strip would read as a stray fragment, so it is not drawn; More lists it.
        // It stays in the tree and keeps its tab stop: focusing it scrolls it into view, which draws it again.
        foreach (var tab in NavTabs.Children.OfType<RadioButton>())
        {
            var whole = FullyInStrip(tab);
            tab.Opacity = whole ? 1 : 0;
            tab.IsHitTestVisible = whole;
        }

        if (e.ViewportWidthChange != 0 || e.ExtentWidthChange != 0) ShowCheckedPlace();
    }

    private void OnNavTabChecked(object sender, RoutedEventArgs e) => ShowCheckedPlace();

    private void ShowCheckedPlace() => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        NavTabs?.Children.OfType<RadioButton>().FirstOrDefault(tab => tab.IsChecked == true)?.BringIntoView());

    /// <summary>The places that exist in this mode but are cut off or scrolled out of the strip.</summary>
    internal IReadOnlyList<RadioButton> PlacesOutOfView() =>
        NavTabs.Children.OfType<RadioButton>()
            .Where(tab => tab.Visibility == Visibility.Visible && !FullyInStrip(tab))
            .ToList();

    private bool FullyInStrip(FrameworkElement tab)
    {
        if (!tab.IsDescendantOf(NavStrip)) return false;
        var bounds = tab.TransformToAncestor(NavStrip).TransformBounds(new Rect(tab.RenderSize));
        return bounds.Left >= -0.5 && bounds.Right <= NavStrip.ViewportWidth + 0.5;
    }

    private void OnNavMore(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = NavMore, Placement = PlacementMode.Bottom };
        foreach (var tab in PlacesOutOfView())
        {
            var item = new MenuItem { Header = AutomationProperties.GetName(tab).Replace(" (vault)", "") };
            AutomationProperties.SetName(item, "Go to " + item.Header);
            item.Click += (_, _) =>
            {
                tab.IsChecked = true;
                tab.BringIntoView();
            };
            menu.Items.Add(item);
        }
        menu.IsOpen = menu.Items.Count > 0;
    }
}
