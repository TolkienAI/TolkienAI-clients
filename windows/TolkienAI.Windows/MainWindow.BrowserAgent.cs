using System.Windows;
using System.Windows.Media;
using TolkienAI.Client;

namespace TolkienAI.Windows;

// Browser agent view (parity batch 2 item 7): what the chief's browser tool has done this chat, read from
// its own tool log (CrewSession.BrowserActivity) — never a new service read. Chief-only: the browser tool
// is never handed to crew bots or offered in Private, so unlike BrainChipBox this chip never shows there.
public partial class MainWindow
{
    private bool HasBrowserTool() => _lastStatus?.Tools.Select(ToolName).Any(n => n == "browser") == true;

    private void UpdateBrowserChip()
    {
        if (BrowserChip is null || BrowserChipBox is null || _crew is null) return;
        var show = _view == View.Chief && DetailPanel.Visibility != Visibility.Visible && HasBrowserTool();
        BrowserChipBox.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show) return;
        var count = _crew.BrowserActivity.Count;
        BrowserChip.Text = count == 0 ? "browser agent" : $"browser: {count} step{(count == 1 ? "" : "s")}";
    }

    private void OnBrowserButton(object sender, RoutedEventArgs e)
    {
        if (_crew is null || BrowserMenu is null) return;
        var activity = _crew.BrowserActivity;
        var currentUrl = BrowserActivityParser.CurrentPageUrl(activity);
        if (BrowserCurrentPage is not null) BrowserCurrentPage.Visibility = currentUrl is null ? Visibility.Collapsed : Visibility.Visible;
        if (BrowserCurrentPageText is not null) BrowserCurrentPageText.Text = currentUrl ?? "";
        if (BrowserEmptyText is not null) BrowserEmptyText.Visibility = activity.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (BrowserOptions is not null)
            BrowserOptions.ItemsSource = activity.Reverse().Select(a => new BrowserActivityRow
            {
                Summary = a.Summary,
                Icon = (Geometry)Application.Current.Resources[BrowserIconKey(a.Kind)],
                IconBrush = a.Status == "ok" ? (Brush)Application.Current.Resources["TextDim"] : (Brush)Application.Current.Resources["Warn"],
            }).ToList();
        BrowserMenu.IsOpen = true;
    }

    private static string BrowserIconKey(BrowserActionKind kind) => kind switch
    {
        BrowserActionKind.Open => "IcoGlobe",
        BrowserActionKind.Click => "IcoChevron",
        BrowserActionKind.Fill => "IcoFile",
        BrowserActionKind.Submit => "IcoCheck",
        BrowserActionKind.Back => "IcoBack",
        BrowserActionKind.Read => "IcoSearch",
        _ => "IcoGlobe",
    };
}
