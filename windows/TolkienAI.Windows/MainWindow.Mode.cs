using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using TolkienAI.Client;

namespace TolkienAI.Windows;

public partial class MainWindow
{
    // ----- Simple or Advanced -----
    // Simple is the whole app for most days: the chief and the bots, approvals, handing out work, the team map and its
    // history, and a bot's name, face, soul, memory and past conversations. Advanced adds the rest: Templates, the token
    // counter and LLM (brain) picker, usage and the audit log, and every other bot setting. A fresh install opens in
    // Simple with no question asked. The switch (top bar, the ⋯ menu's View row, and the note under a bot's settings)
    // works at once, needs no restart, and is remembered on this PC.

    private bool _advanced;
    private bool _modeSync;                          // the four switches are being lined up: not a pick

    /// <summary>Bot settings only Advanced shows. Simple keeps Overview, Identity, Soul, Memory and History.</summary>
    private IEnumerable<Border> AdvancedSections =>
        new[] { CardSkills, CardLibrary, CardRoutines, CardAccess, CardModel, CardPermissions, CardVoice, CardCommands, CardUsage };

    /// <summary>Is the app showing everything right now?</summary>
    internal bool Advanced => _advanced;

    private void OnModePicked(object sender, RoutedEventArgs e)
    {
        if (_modeSync || sender is not RadioButton { IsChecked: true } picked) return;
        ApplyMode(picked == ModeAdvanced || picked == MenuModeAdvanced, save: true);
    }

    // The switch at the foot of a bot's settings: Simple shows every setting from there, and Advanced goes back.
    private void OnSheetMode(object sender, RoutedEventArgs e) => ApplyMode(!_advanced, save: true);

    /// <summary>Shows Simple or Advanced everywhere at once; <paramref name="save"/> remembers it on this PC.</summary>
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
        TokenChip.Visibility = advancedOnly;
        BrainButton.Visibility = advancedOnly;
        MenuUsageRow.Visibility = advancedOnly;
        MenuActivity.Visibility = advancedOnly;
        PanelModeLine.Text = advanced
            ? "Showing every setting (Advanced)."
            : "Simple shows the essentials. Skills, library, routines, access, the LLM (brain), permissions, alerts, commands and usage are in Advanced.";
        PanelModeAction.Text = advanced ? "Back to Simple" : "Show every setting";
        PanelModeIcon.Data = (System.Windows.Media.Geometry)FindResource(advanced ? "IcoSimple" : "IcoAdvanced");
        System.Windows.Automation.AutomationProperties.SetName(PanelModeSwitch, PanelModeAction.Text);
        if (!advanced && _view == View.Templates) Go(View.Chief);
        ApplyPanelSearch();
    }

    // The bench scrolls sideways: the mouse wheel moves it along instead of doing nothing.
    private void OnBenchWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is not ScrollViewer bench || bench.ScrollableWidth <= 0) return;
        bench.ScrollToHorizontalOffset(bench.HorizontalOffset - e.Delta);
        e.Handled = true;
    }
}
