using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using TolkienAI.Client;

namespace TolkienAI.Windows;

public partial class MainWindow
{
    private bool _advanced;
    private bool _modeSync;

    /// <summary>
    /// Bot settings only Advanced shows. Simple keeps Overview, Identity, Soul, Recall (Memory), Voice &amp; alerts,
    /// Permissions (basic abilities), and History so everyday customization is accessible without switching to Advanced.
    /// </summary>
    private IEnumerable<Border> AdvancedSections =>
        new[] { CardSkills, CardLibrary, CardRoutines, CardAccess, CardModel, CardCommands, CardUsage };

    internal bool Advanced => _advanced;

    private void OnModePicked(object sender, RoutedEventArgs e)
    {
        if (_modeSync || sender is not RadioButton { IsChecked: true } picked) return;
        ApplyMode(picked == ModeAdvanced || picked == MenuModeAdvanced, save: true);
    }

    private void OnSheetMode(object sender, RoutedEventArgs e) => ApplyMode(!_advanced, save: true);

    /// <summary>
    /// Switches Simple / Advanced everywhere at once. Outside settings, toggling Advanced visibly reveals
    /// power-user navigation tabs (Starters, Decision log, Status), the chat token counter + LLM override picker,
    /// the advanced mode badge on the main view, and extra menu items.
    /// </summary>
    private void ApplyMode(bool advanced, bool save)
    {
        _advanced = advanced;
        _modeSync = true;
        try
        {
            ModeSimple.IsChecked = MenuModeSimple.IsChecked = !advanced;
            ModeAdvanced.IsChecked = MenuModeAdvanced.IsChecked = advanced;
        }
        finally { _modeSync = false; }
        if (save)
        {
            _prefs.UiMode = UiModes.Save(advanced);
            _prefs.Save();
        }

        var advancedOnly = advanced ? Visibility.Visible : Visibility.Collapsed;
        NavTemplates.Visibility = advancedOnly;
        NavHistory.Visibility = advancedOnly;
        NavStatus.Visibility = advancedOnly;
        TokenChip.Visibility = advancedOnly;
        BrainButton.Visibility = advancedOnly;
        MenuUsageRow.Visibility = advancedOnly;
        MenuActivity.Visibility = advancedOnly;
        if (ModeViewBadge is not null)
        {
            ModeViewBadge.Text = advanced ? "◆ Advanced · all tabs & controls" : "○ Simple · essentials";
            ModeViewBadge.Foreground = (System.Windows.Media.Brush)FindResource(advanced ? "Gold" : "TextFaint");
        }
        PanelModeLine.Text = advanced
            ? "Showing every setting (Advanced)."
            : "Simple shows the essentials (including permissions and free local Voice). Skills, library, routines, access, LLM (brain), commands and usage are in Advanced.";
        PanelModeAction.Text = advanced ? "Back to Simple" : "Show every setting";
        PanelModeIcon.Data = (System.Windows.Media.Geometry)FindResource(advanced ? "IcoSimple" : "IcoAdvanced");
        System.Windows.Automation.AutomationProperties.SetName(PanelModeSwitch, PanelModeAction.Text);
        if (!advanced && _view is View.Templates or View.History or View.Status) Go(View.Chief);
        ApplyPanelSearch();
    }

    private void OnTabStripWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is not ScrollViewer strip || strip.ScrollableWidth <= 0) return;
        strip.ScrollToHorizontalOffset(strip.HorizontalOffset - e.Delta);
        e.Handled = true;
    }
}