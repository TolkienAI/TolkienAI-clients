using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media.Animation;

namespace TolkienAI.Windows;

// The app-level Settings overlay (the gear by the owner's name) — how the app behaves, never a bot's own
// panel. Pure local preference, so it saves straight to LocalPrefs with no server round trip and no
// SaveStepAsync (that helper refills a BotDetail from the server, which this has none of).
// Also hosts the app-wide Connectors catalog (status-only) and Android phone relay pairing bar.
public partial class MainWindow
{
    private IInputElement? _focusBeforeSettings;
    private int _settingsGen;

    private void OnSettingsOpen(object sender, RoutedEventArgs e)
    {
        SettingsMaxThreads.Text = _prefs.MaxOpenThreads.ToString();
        SettingsMaxThreadsError.Visibility = Visibility.Collapsed;
        SettingsSaved.Visibility = Visibility.Collapsed;
        SettingsSave.IsEnabled = false;
        if (ConnectorRelayFeedback is not null) ConnectorRelayFeedback.Visibility = Visibility.Collapsed;
        PrepareRelayCodeField();
        OnToastTick(null, EventArgs.Empty);     // a pending toast must not sit on top of the dialog
        _focusBeforeSettings = Keyboard.FocusedElement;
        SettingsScroll.ScrollToTop();
        ShowSettingsOverlay();
        SettingsCloseButton.Focus();
        _ = LoadConnectorsAsync();
    }

    private void OnSettingsClose(object sender, RoutedEventArgs e) => CloseAppSettings();

    private void CloseAppSettings()
    {
        ConnectorRelayCode.Clear();
        ConnectorAuthCodeBox.Clear();
        HideSettingsOverlay();
        _focusBeforeSettings?.Focus();
        _focusBeforeSettings = null;
    }

    private void ShowSettingsOverlay()
    {
        _settingsGen++;
        SettingsOverlay.BeginAnimation(OpacityProperty, null);
        SettingsOverlay.IsHitTestVisible = true;
        SettingsOverlay.Visibility = Visibility.Visible;
        if (!UiMotion.Enabled) return;

        SettingsOverlay.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0, 1, UiMotion.ScrimIn) { FillBehavior = FillBehavior.Stop });
        // The dialog rises into place. It is never scaled: scaling blurs text mid-flight.
        AnimateViewIn(SettingsOverlay.Children.OfType<FrameworkElement>().LastOrDefault());
    }

    private void HideSettingsOverlay()
    {
        var generation = ++_settingsGen;
        if (!UiMotion.Enabled || SettingsOverlay.Visibility != Visibility.Visible)
        {
            FinishHidingSettings();
            return;
        }

        SettingsOverlay.IsHitTestVisible = false;
        var fade = new DoubleAnimation(1, 0, UiMotion.Exit) { EasingFunction = UiMotion.In };
        fade.Completed += (_, _) =>
        {
            if (generation == _settingsGen) FinishHidingSettings();
        };
        SettingsOverlay.BeginAnimation(OpacityProperty, fade);
    }

    private void FinishHidingSettings()
    {
        SettingsOverlay.Visibility = Visibility.Collapsed;
        SettingsOverlay.IsHitTestVisible = true;
        SettingsOverlay.BeginAnimation(OpacityProperty, null);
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
