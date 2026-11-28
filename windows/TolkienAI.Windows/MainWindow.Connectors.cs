using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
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
    private bool _relayCodeWired;
    private bool _relayRequestRunning;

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
            LogConnectorProblem("status", ex);
            ShowConnectorFeedback("Couldn’t check your connected apps. Try again in a moment.", isError: true);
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
                ? "Choose an app below to connect it, then decide which bots can use it."
                : connected < list.Count
                    ? $"{connected} of {list.Count} connected. Connect another app below or choose which bots can use one."
                    : "All apps are connected. Choose which bots can use each one below.";

        var relayConnected = list.Any(c => c.IsPhoneRelay && c.Status == ConnectorStatus.Connected);
        if (ConnectorRevokeRelayButton is not null)
            ConnectorRevokeRelayButton.Visibility = relayConnected ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowConnectorFeedback(string message, bool isError = false)
    {
        if (ConnectorRelayFeedback is null) return;
        ConnectorRelayFeedback.Text = message;
        // Lavender is good news; copper is kept for the next action and the current selection.
        ConnectorRelayFeedback.Foreground = (System.Windows.Media.Brush)Application.Current.Resources[isError ? "Bad" : "Ok"];
        ConnectorRelayFeedback.Visibility = string.IsNullOrWhiteSpace(message) ? Visibility.Collapsed : Visibility.Visible;
        if (ConnectorRelayFeedback.Visibility == Visibility.Visible) AnnounceSettingsChange(ConnectorRelayFeedback);
    }

    /// <summary>The technical detail stays in the log; the screen gets plain words.</summary>
    private static void LogConnectorProblem(string step, Exception ex) =>
        Trace.WriteLine($"connectors {step}: {ex.GetType().Name}: {ConnectorRedactor.Redact(ex.Message)}");

    // ----- the pairing-code field: digits only, Pair phone waits for all six, Enter submits -----

    private void PrepareRelayCodeField()
    {
        if (!_relayCodeWired)
        {
            _relayCodeWired = true;
            ConnectorRelayCode.PasswordChanged += (_, _) => UpdatePairPhoneButton();
            ConnectorRelayCode.PreviewTextInput += (_, e) => e.Handled = !e.Text.All(char.IsAsciiDigit);
            ConnectorRelayCode.PreviewKeyDown += OnRelayCodeKey;
            DataObject.AddPastingHandler(ConnectorRelayCode, OnRelayCodePasting);
        }
        UpdatePairPhoneButton();
    }

    private void UpdatePairPhoneButton() =>
        ConnectorPairRelayButton.IsEnabled = !_relayRequestRunning && RelayPairingCodeValidator.IsValid(ConnectorRelayCode.Password);

    private void OnRelayCodeKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space) e.Handled = true;      // a space never reaches PreviewTextInput
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        if (ConnectorPairRelayButton.IsEnabled) OnConnectorPairRelay(ConnectorPairRelayButton, new RoutedEventArgs());
    }

    private static void OnRelayCodePasting(object sender, DataObjectPastingEventArgs e)
    {
        if (e.DataObject.GetData(DataFormats.UnicodeText) is not string text || !text.All(char.IsAsciiDigit))
            e.CancelCommand();
    }

    /// <summary>A rejected code stays in the field, selected, so one typo does not wipe it.</summary>
    private void KeepRelayCodeForRetry()
    {
        ConnectorRelayCode.Focus();
        ConnectorRelayCode.SelectAll();
    }

    private async void OnConnectorPairRelay(object sender, RoutedEventArgs e)
    {
        var raw = ConnectorRelayCode.Password;
        if (!RelayPairingCodeValidator.IsValid(raw))
        {
            ShowConnectorFeedback("Enter the six-digit code shown in the Android app’s Settings under Connectors.", isError: true);
            KeepRelayCodeForRetry();
            return;
        }
        if (_client is null || string.IsNullOrEmpty(Token))
        {
            ShowConnectorFeedback("Pair this PC with your TolkienAI service first.", isError: true);
            return;
        }
        try
        {
            _relayRequestRunning = true;
            UpdatePairPhoneButton();
            await _client.PairPhoneRelayAsync(Token, raw);
            ConnectorRelayCode.Clear();
            ShowConnectorFeedback("Code accepted. Finish pairing in the Android app.");
            await LoadConnectorsAsync();
        }
        catch (ApiException ex) when (ex.HttpCode == 404)
        {
            ShowConnectorFeedback("Update TolkienAI on your computer to connect your phone.", isError: true);
        }
        catch (Exception ex)
        {
            LogConnectorProblem("phone pairing", ex);
            ShowConnectorFeedback("That code didn’t work. Check the phone and try again.", isError: true);
            KeepRelayCodeForRetry();
        }
        finally
        {
            _relayRequestRunning = false;
            UpdatePairPhoneButton();
        }
    }

    private async void OnConnectorRevokeRelay(object sender, RoutedEventArgs e)
    {
        if (_client is null || string.IsNullOrEmpty(Token)) return;
        if (!await ConfirmDisconnectAsync("Disconnect your phone?",
                "Your bots will stop being able to use it. You can reconnect any time."))
            return;
        try
        {
            ConnectorRevokeRelayButton.IsEnabled = false;
            await _client.RevokePhoneRelayAsync(Token);
            ShowConnectorFeedback("Phone disconnected.");
            await LoadConnectorsAsync();
        }
        catch (ApiException ex) when (ex.HttpCode == 404)
        {
            ShowConnectorFeedback("Update TolkienAI on your computer to disconnect the phone.", isError: true);
        }
        catch (Exception ex)
        {
            LogConnectorProblem("phone disconnect", ex);
            ShowConnectorFeedback("Couldn’t disconnect the phone. Try again.", isError: true);
        }
        finally
        {
            ConnectorRevokeRelayButton.IsEnabled = true;
        }
    }

    /// <summary>The question has to sit above the Settings overlay it was asked from.</summary>
    private Task<bool> ConfirmDisconnectAsync(string title, string body)
    {
        Panel.SetZIndex(DialogOverlay, 100);
        return AskAsync(title, body, "Disconnect", "Cancel");
    }

    private async void OnConnectorOpenBotPermissions(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ConnectorBotLink link }) return;
        CloseAppSettings();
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
            ShowConnectorFeedback($"Opening {row.Name} sign-in…");
            var start = await _client.StartConnectorSignInAsync(Token, row.Id);
            _activeConnectorSignIn = start;
            _activeConnectorName = row.Name;
            ShowSignInBanner(row.Name, start);

            if (!string.IsNullOrWhiteSpace(start.LaunchUrl))
            {
                if (ConnectorSignInGuard.IsSafeAuthUrl(start.LaunchUrl))
                {
                    LaunchExternalAuthUrl(start.LaunchUrl);
                    ShowConnectorFeedback("Finish in your browser, then choose Check sign-in.");
                }
                else
                {
                    ShowConnectorFeedback("The sign-in link didn’t look safe, so it wasn’t opened.", isError: true);
                }
            }
            else if (start.IsDeviceCode)
            {
                ShowConnectorFeedback($"Enter code {start.UserCode} at {start.VerificationUri}, then choose Check sign-in.");
            }
        }
        catch (ApiException ex) when (ex.HttpCode is 404 or 405 or 501)
        {
            HideSignInBanner();
            LogConnectorProblem($"sign-in start for {row.Id}", ex);
            ShowConnectorFeedback($"Update TolkienAI on your computer to connect {row.Name}.", isError: true);
        }
        catch (Exception ex)
        {
            HideSignInBanner();
            LogConnectorProblem($"sign-in start for {row.Id}", ex);
            ShowConnectorFeedback($"Couldn’t start {row.Name} sign-in. Try again in a moment.", isError: true);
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
            ShowConnectorFeedback("The sign-in link didn’t look safe, so it wasn’t opened.", isError: true);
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
            LogConnectorProblem("sign-in check", ex);
            ShowConnectorFeedback("Couldn’t check the sign-in. Try again.", isError: true);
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
            ShowConnectorFeedback("Enter the code shown on the sign-in page.", isError: true);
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
            LogConnectorProblem("sign-in finish", ex);
            ShowConnectorFeedback("Couldn’t finish the sign-in. Check the code and try again.", isError: true);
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
            ShowConnectorFeedback($"{name} connected{acct}. Each bot's abilities stay off until you turn them on in that bot's settings, under Permissions, and anything that writes still waits for your OK first.");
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
        if (sender is not FrameworkElement { DataContext: ConnectorRow row } button) return;
        if (_client is null || string.IsNullOrEmpty(Token)) return;
        if (!await ConfirmDisconnectAsync($"Disconnect {row.Name}?",
                "Your bots will stop being able to use it. You can reconnect any time."))
            return;
        try
        {
            button.IsEnabled = false;
            await _client.DisconnectConnectorAsync(Token, row.Id);
            _connectorSecrets.Clear(row.Id);
            ShowConnectorFeedback("Disconnected. Sign-in details were removed from this PC.");
            await LoadConnectorsAsync();
        }
        catch (Exception ex)
        {
            LogConnectorProblem($"disconnect {row.Id}", ex);
            ShowConnectorFeedback($"Couldn’t disconnect {row.Name}. Try again.", isError: true);
        }
        finally
        {
            button.IsEnabled = true;
        }
    }
}
