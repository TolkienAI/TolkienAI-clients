using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using TolkienAI.Client;

namespace TolkienAI.Windows;

// Connectors section inside the app-level Settings overlay:
// Shows all 6 core connectors (Gmail, Google Calendar, Google Drive, Slack, Phone messages (SMS),
// Phone calls), status-only (no OAuth or Slack tokens ever reach the client), with connected /
// not-connected / blocked-with-alternatives states, what each can read vs approval-gated writes,
// Android 6-digit phone relay pairing/revocation, and direct "Turn on per bot → Permissions" links.
public partial class MainWindow
{
    private IReadOnlyList<ConnectorSummary> _connectors = Array.Empty<ConnectorSummary>();
    private int _connectorsVersion;

    private async Task LoadConnectorsAsync()
    {
        if (SettingsConnectorsList is null) return;
        var version = ++_connectorsVersion;
        // Render immediate baseline catalog so UI is never blank while loading.
        if (_connectors.Count == 0)
            RenderConnectors(ConnectorsCatalog.Merge(null, serviceHasEndpoint: true));

        if (_client is null || string.IsNullOrEmpty(Token)) return;
        try
        {
            var json = await _client.ConnectorsStatusAsync(Token);
            if (version != _connectorsVersion) return;
            RenderConnectors(ConnectorsCatalog.Merge(json, serviceHasEndpoint: json is not null));
        }
        catch (Exception ex)
        {
            if (version != _connectorsVersion) return;
            RenderConnectors(ConnectorsCatalog.Merge(null, serviceHasEndpoint: false));
            ShowConnectorFeedback("Could not refresh live connector status: " + ConnectorRedactor.Redact(ex.Message), isError: true);
        }
    }

    /// <summary>Self-test hook: injects canned connector status JSON to verify Connected, NotConnected, and Blocked states.</summary>
    internal void SetConnectorsForTest(JsonElement? serverJson, bool serviceHasEndpoint = true)
    {
        _connectorsVersion++;
        RenderConnectors(ConnectorsCatalog.Merge(serverJson, serviceHasEndpoint));
    }

    private void RenderConnectors(IReadOnlyList<ConnectorSummary> list)
    {
        _connectors = list;
        if (SettingsConnectorsList is null) return;

        var bots = _crew?.Bots ?? new List<Bot>();
        var rows = list.Select(c => new ConnectorRow(c, bots)).ToList();
        SettingsConnectorsList.ItemsSource = rows;

        var connected = list.Count(c => c.Status == ConnectorStatus.Connected);
        if (SettingsConnectorsSummary is not null)
            SettingsConnectorsSummary.Text = $"{connected} of {list.Count} connected · Abilities start OFF per bot · Writes wait for your approval";

        var relayConnected = list.Any(c => c.IsPhoneRelay && c.Status == ConnectorStatus.Connected);
        if (ConnectorRevokeRelayButton is not null)
            ConnectorRevokeRelayButton.IsEnabled = relayConnected || !string.IsNullOrWhiteSpace(ConnectorRelayCode?.Text);
    }

    private void ShowConnectorFeedback(string message, bool isError = false)
    {
        if (ConnectorRelayFeedback is null) return;
        ConnectorRelayFeedback.Text = message;
        ConnectorRelayFeedback.Foreground = (System.Windows.Media.Brush)Application.Current.Resources[isError ? "Bad" : "Accent"];
        ConnectorRelayFeedback.Visibility = string.IsNullOrWhiteSpace(message) ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void OnConnectorPairRelay(object sender, RoutedEventArgs e)
    {
        var raw = ConnectorRelayCode?.Text ?? "";
        if (!RelayPairingCodeValidator.IsValid(raw))
        {
            ShowConnectorFeedback("Enter the 6-digit pairing code shown on your Android phone (Settings → Connectors).", isError: true);
            return;
        }
        if (_client is null || string.IsNullOrEmpty(Token))
        {
            ShowConnectorFeedback("Pair this PC with your TolkienAI service first.", isError: true);
            return;
        }
        try
        {
            ConnectorPairRelayButton.IsEnabled = false;
            await _client.PairPhoneRelayAsync(Token, raw);
            if (ConnectorRelayCode is not null) ConnectorRelayCode.Text = "";
            ShowConnectorFeedback("6-digit relay code confirmed. Finish pairing on your Android phone (credential sealed in Android Keystore).");
            await LoadConnectorsAsync();
        }
        catch (ApiException ex) when (ex.HttpCode == 404)
        {
            ShowConnectorFeedback("This service build does not expose /api/v1/connectors/relay/pair yet. Update the service to pair SMS & Calls relay.", isError: true);
        }
        catch (Exception ex)
        {
            ShowConnectorFeedback("Could not confirm relay code: " + ConnectorRedactor.Redact(ex.Message), isError: true);
        }
        finally
        {
            ConnectorPairRelayButton.IsEnabled = true;
        }
    }

    private async void OnConnectorRevokeRelay(object sender, RoutedEventArgs e)
    {
        if (_client is null || string.IsNullOrEmpty(Token)) return;
        try
        {
            ConnectorRevokeRelayButton.IsEnabled = false;
            await _client.RevokePhoneRelayAsync(Token);
            ShowConnectorFeedback("Android phone relay revoked on the service. Your phone will clear its credential on its next check.");
            await LoadConnectorsAsync();
        }
        catch (ApiException ex) when (ex.HttpCode == 404)
        {
            ShowConnectorFeedback("Phone relay revoke endpoint is not enabled on this service build yet.", isError: true);
        }
        catch (Exception ex)
        {
            ShowConnectorFeedback("Could not revoke relay: " + ConnectorRedactor.Redact(ex.Message), isError: true);
        }
        finally
        {
            ConnectorRevokeRelayButton.IsEnabled = true;
        }
    }

    private async void OnConnectorOpenBotPermissions(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ConnectorBotLink link }) return;
        SettingsOverlay.Visibility = Visibility.Collapsed;
        await ShowPanelAsync(link.BotId);
        CardPermissions?.BringIntoView();
    }

    private void OnConnectorAlternative(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ConnectorAltRow alt }) return;
        ShowConnectorFeedback($"{alt.Label}: {alt.Detail}", isError: false);
    }
}
