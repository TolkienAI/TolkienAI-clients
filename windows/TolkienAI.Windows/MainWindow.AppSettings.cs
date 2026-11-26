using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;

namespace TolkienAI.Windows;

// The app-level Settings overlay (the gear by the owner's name) — how the app behaves, never a bot's own
// panel. Pure local preference, so it saves straight to LocalPrefs with no server round trip and no
// SaveStepAsync (that helper refills a BotDetail from the server, which this has none of).
// Also hosts the app-wide Connectors catalog (status-only) and Android phone relay pairing bar.
public partial class MainWindow
{
    private IInputElement? _focusBeforeSettings;

    private void OnSettingsOpen(object sender, RoutedEventArgs e)
    {
        SettingsMaxThreads.Text = _prefs.MaxOpenThreads.ToString();
        SettingsMaxThreadsError.Visibility = Visibility.Collapsed;
        SettingsSaved.Visibility = Visibility.Collapsed;
        SettingsSave.IsEnabled = false;
        if (ConnectorRelayFeedback is not null) ConnectorRelayFeedback.Visibility = Visibility.Collapsed;
        _focusBeforeSettings = Keyboard.FocusedElement;
        SettingsScroll.ScrollToTop();
        SettingsOverlay.Visibility = Visibility.Visible;
        SettingsCloseButton.Focus();
        _ = LoadConnectorsAsync();
    }

    private void OnSettingsClose(object sender, RoutedEventArgs e) => CloseAppSettings();

    private void CloseAppSettings()
    {
        ConnectorRelayCode.Clear();
        ConnectorAuthCodeBox.Clear();
        SettingsOverlay.Visibility = Visibility.Collapsed;
        _focusBeforeSettings?.Focus();
        _focusBeforeSettings = null;
    }

    private void OnSettingsMaxThreadsChanged(object sender, TextChangedEventArgs e)
    {
        SettingsSaved.Visibility = Visibility.Collapsed;
        var text = SettingsMaxThreads.Text.Trim();
        var ok = int.TryParse(text, out var n) && n is >= 1 and <= 20;
        SettingsMaxThreadsError.Text = ok || text.Length == 0 ? "" : "Pick a number from 1 to 20.";
        SettingsMaxThreadsError.Visibility = SettingsMaxThreadsError.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        SettingsSave.IsEnabled = ok && n != _prefs.MaxOpenThreads;
    }

    private static void AnnounceSettingsChange(TextBlock feedback)
    {
        System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(feedback)
            ?.RaiseAutomationEvent(System.Windows.Automation.Peers.AutomationEvents.LiveRegionChanged);
    }

    private void OnSettingsSave(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(SettingsMaxThreads.Text.Trim(), out var n) || n is < 1 or > 20) return;
        _prefs.MaxOpenThreads = n;
        _prefs.Save();
        SettingsSave.IsEnabled = false;
        SettingsSaved.Visibility = Visibility.Visible;
        AnnounceSettingsChange(SettingsSaved);
        if (_view is View.Threads or View.Thread) RenderThreads(); // the cap shown there changes too
    }
}
