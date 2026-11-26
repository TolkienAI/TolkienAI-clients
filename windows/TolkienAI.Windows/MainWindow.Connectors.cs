using System.Diagnostics;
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
    private readonly IConnectorSecretStore _connectorSecrets = new ConnectorCredentialStore();
    private IReadOnlyList<ConnectorSummary> _connectors = Array.Empty<ConnectorSummary>();
    private ConnectorAuthStart? _activeConnectorSignIn;
    private string _activeConnectorName = "";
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
            SettingsConnectorsSummary.Text = connected == 0
                ? "Nothing is connected yet — sign in below to turn one on. Every bot's abilities start off until you choose them."
                : connected < list.Count
                    ? $"{connected} of {list.Count} connected — sign in below to add more. Every bot's abilities start off until you choose them."
                    : $"All {list.Count} are connected. Every bot's abilities start off until you choose them.";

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

    private async void OnConnectorSignIn(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ConnectorRow row }) return;
        if (_client is null || string.IsNullOrEmpty(Token))
        {
            ShowConnectorFeedback("Pair this PC with your TolkienAI service first.", isError: true);
            return;
        }
        try
        {
            ShowConnectorFeedback($"Starting secure sign-in for {row.Name}?");
            var start = await _client.StartConnectorSignInAsync(Token, row.Id);
            _activeConnectorSignIn = start;
            _activeConnectorName = row.Name;
            ShowSignInBanner(row.Name, start);

            if (!string.IsNullOrWhiteSpace(start.LaunchUrl))
            {
                if (ConnectorSignInGuard.IsSafeAuthUrl(start.LaunchUrl))
                {
                    LaunchExternalAuthUrl(start.LaunchUrl);
                    ShowConnectorFeedback($"Opened {row.Name} sign-in in your browser. Finish there, then click 'I finished signing in ? check status'.");
                }
                else
                {
                    ShowConnectorFeedback("Refused to open an unsafe sign-in URL (only HTTPS or tailnet addresses are allowed).", isError: true);
                }
            }
            else if (start.IsDeviceCode)
            {
                ShowConnectorFeedback($"Enter code {start.UserCode} at {start.VerificationUri}, then check status below.");
            }
        }
        catch (ApiException ex) when (ex.HttpCode is 404 or 405 or 501)
        {
            HideSignInBanner();
            ShowConnectorFeedback(
                $"Your TolkienAI service does not expose in-app sign-in (/api/v1/connectors/{row.Id}/auth/start) yet. " +
                $"Update the service to sign in directly here, or follow {row.SetupDoc}. Never paste API keys in chat.",
                isError: true);
        }
        catch (Exception ex)
        {
            HideSignInBanner();
            ShowConnectorFeedback("Could not start sign-in: " + ConnectorRedactor.Redact(ex.Message), isError: true);
        }
    }

    private void ShowSignInBanner(string name, ConnectorAuthStart start)
    {
        if (ConnectorSignInBanner is null) return;
        ConnectorSignInTitle.Text = $"Sign in to {name}";
        ConnectorSignInDetail.Text = string.IsNullOrWhiteSpace(start.Note)
            ? $"Complete {name} sign-in in your browser. Each bot's abilities stay off until you turn them on, and anything that writes waits for your OK first. You'll never be asked to paste a password or key into chat — it's kept safely on this computer."
            : start.Note;
        if (ConnectorDeviceCodeBox is not null && ConnectorDeviceCodeText is not null)
        {
            ConnectorDeviceCodeBox.Visibility = start.IsDeviceCode ? Visibility.Visible : Visibility.Collapsed;
            ConnectorDeviceCodeText.Text = start.UserCode;
        }
        if (ConnectorOpenBrowserButton is not null)
            ConnectorOpenBrowserButton.Visibility = !string.IsNullOrWhiteSpace(start.LaunchUrl) ? Visibility.Visible : Visibility.Collapsed;
        if (ConnectorAuthCodeBox is not null) ConnectorAuthCodeBox.Password = "";
        ConnectorSignInBanner.Visibility = Visibility.Visible;
    }

    private void HideSignInBanner()
    {
        _activeConnectorSignIn = null;
        _activeConnectorName = "";
        if (ConnectorAuthCodeBox is not null) ConnectorAuthCodeBox.Password = "";
        if (ConnectorSignInBanner is not null) ConnectorSignInBanner.Visibility = Visibility.Collapsed;
    }

    private void LaunchExternalAuthUrl(string url)
    {
        if (!ConnectorSignInGuard.IsSafeAuthUrl(url)) return;
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch { }
    }

    private void OnConnectorOpenSignInUrl(object sender, RoutedEventArgs e)
    {
        var url = _activeConnectorSignIn?.LaunchUrl;
        if (string.IsNullOrWhiteSpace(url)) return;
        if (!ConnectorSignInGuard.IsSafeAuthUrl(url))
        {
            ShowConnectorFeedback("Refused to open an unsafe sign-in URL.", isError: true);
            return;
        }
        LaunchExternalAuthUrl(url);
    }

    private async void OnConnectorPollSignIn(object sender, RoutedEventArgs e)
    {
        var active = _activeConnectorSignIn;
        if (active is null || _client is null || string.IsNullOrEmpty(Token)) return;
        try
        {
            if (ConnectorCheckSignInButton is not null) ConnectorCheckSignInButton.IsEnabled = false;
            var res = await _client.PollConnectorSignInAsync(Token, active.ConnectorId, active.State);
            await HandleSignInResultAsync(_activeConnectorName, res);
        }
        catch (Exception ex)
        {
            ShowConnectorFeedback("Could not check sign-in status: " + ConnectorRedactor.Redact(ex.Message), isError: true);
        }
        finally
        {
            if (ConnectorCheckSignInButton is not null) ConnectorCheckSignInButton.IsEnabled = true;
        }
    }

    private async void OnConnectorCompleteSignIn(object sender, RoutedEventArgs e)
    {
        var active = _activeConnectorSignIn;
        var code = ConnectorAuthCodeBox?.Password?.Trim() ?? "";
        if (active is null || _client is null || string.IsNullOrEmpty(Token)) return;
        if (string.IsNullOrEmpty(code))
        {
            ShowConnectorFeedback("Enter the one-time callback code from your browser first.", isError: true);
            return;
        }
        try
        {
            if (ConnectorSubmitCodeButton is not null) ConnectorSubmitCodeButton.IsEnabled = false;
            var res = await _client.CompleteConnectorSignInAsync(Token, active.ConnectorId, active.State, code);
            if (ConnectorAuthCodeBox is not null) ConnectorAuthCodeBox.Password = "";
            await HandleSignInResultAsync(_activeConnectorName, res);
        }
        catch (Exception ex)
        {
            ShowConnectorFeedback("Could not finish sign-in: " + ConnectorRedactor.Redact(ex.Message), isError: true);
        }
        finally
        {
            if (ConnectorSubmitCodeButton is not null) ConnectorSubmitCodeButton.IsEnabled = true;
        }
    }

    private async Task HandleSignInResultAsync(string name, ConnectorAuthResult res)
    {
        if (res.IsConnected)
        {
            if (!string.IsNullOrWhiteSpace(res.ClientToken))
            {
                _connectorSecrets.Save(new ConnectorSecret(res.ConnectorId, res.Account, res.ClientToken));
            }
            HideSignInBanner();
            var acct = string.IsNullOrWhiteSpace(res.Account) ? "" : $" ({res.Account})";
            ShowConnectorFeedback($"{name} connected{acct}. Each bot's abilities stay off until you turn them on in Bot Settings > Permissions, and anything that writes still waits for your OK first.");
            await LoadConnectorsAsync();
            return;
        }
        if (res.IsPending)
        {
            ShowConnectorFeedback(string.IsNullOrWhiteSpace(res.Message)
                ? $"Still waiting for {name} sign-in to complete in your browser."
                : ConnectorRedactor.Redact(res.Message));
            return;
        }
        HideSignInBanner();
        ShowConnectorFeedback(string.IsNullOrWhiteSpace(res.Message)
            ? $"{name} sign-in was not completed ({res.Status})."
            : ConnectorRedactor.Redact(res.Message), isError: true);
    }

    private void OnConnectorCancelSignIn(object sender, RoutedEventArgs e)
    {
        HideSignInBanner();
        ShowConnectorFeedback("Sign-in cancelled.");
    }

    private async void OnConnectorDisconnect(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ConnectorRow row }) return;
        if (_client is null || string.IsNullOrEmpty(Token)) return;
        try
        {
            await _client.DisconnectConnectorAsync(Token, row.Id);
            _connectorSecrets.Clear(row.Id);
            ShowConnectorFeedback($"{row.Name} disconnected and local secure credentials cleared.");
            await LoadConnectorsAsync();
        }
        catch (Exception ex)
        {
            ShowConnectorFeedback("Could not disconnect: " + ConnectorRedactor.Redact(ex.Message), isError: true);
        }
    }
}
