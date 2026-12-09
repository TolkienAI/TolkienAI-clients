using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using TolkienAI.Client;

namespace TolkienAI.Windows;

// Single-machine First-Run Setup:
//   0. Unpaired single-machine welcome: pairs this PC automatically in the background without a terminal.
//   1. Pair your phone: generates a scannable one-time QR code in memory (no CLI, no raw IPs).
//   2. Add model keys or point at local Ollama: encrypted Vault key setup OR one-click local Ollama model pick.
//   3. Ready summary & safe tools choice.
// Invariant: Plain words only — zero terminal commands, zero raw IPs, zero error codes shown to the user.
public partial class MainWindow
{
    private int _firstRunStep;
    private string _firstRunActivePhoneCode = "";
    private DateTimeOffset? _firstRunPhoneExpiresAt;
    private int _firstRunPairedPhonesCount;
    private bool _firstRunUseOllamaMode;
    private string _firstRunConfiguredBrainSummary = "";
    private OllamaDetectionResult? _firstRunOllamaState;

    internal void RefreshUnpairedWelcomeSurface()
    {
        if (LocalSetupBox is null || RemotePairBox is null) return;
        var hasLocal = LocalServiceBridge.HasInstalledLocalService;
        LocalSetupBox.Visibility = hasLocal ? Visibility.Visible : Visibility.Collapsed;
        RemotePairBox.Visibility = hasLocal ? Visibility.Collapsed : Visibility.Visible;
        LocalSetupError.Visibility = Visibility.Collapsed;
        LocalSetupProgress.Visibility = Visibility.Collapsed;
        if (hasLocal && string.IsNullOrWhiteSpace(LocalOwnerNameBox.Text))
        {
            var user = Environment.UserName;
            if (!string.IsNullOrWhiteSpace(user))
                LocalOwnerNameBox.Text = char.ToUpperInvariant(user[0]) + user[1..];
        }
    }

    private void OnShowRemotePairForm(object sender, RoutedEventArgs e)
    {
        LocalSetupBox.Visibility = Visibility.Collapsed;
        RemotePairBox.Visibility = Visibility.Visible;
        RemoteBackToLocalBtn.Visibility = LocalServiceBridge.HasInstalledLocalService ? Visibility.Visible : Visibility.Collapsed;
        PairUrl.Focus();
    }

    private void OnBackToLocalSetup(object sender, RoutedEventArgs e)
    {
        RemotePairBox.Visibility = Visibility.Collapsed;
        LocalSetupBox.Visibility = Visibility.Visible;
        LocalStartSetupButton.Focus();
    }

    private async void OnStartLocalSetup(object sender, RoutedEventArgs e)
    {
        if (_working) return;
        _working = true;
        LocalStartSetupButton.IsEnabled = false;
        LocalSetupError.Visibility = Visibility.Collapsed;
        LocalSetupProgress.Text = "Starting TolkienAI on this computer and securing your connection…";
        LocalSetupProgress.Visibility = Visibility.Visible;
        try
        {
            var (client, pairing) = await LocalServiceBridge.PairThisPcAsync(_store, LocalOwnerNameBox.Text);
            _client?.Dispose();
            _client = client;
            _pairing = pairing;
            _prefs.FirstRunSetupCompleted = false;
            _prefs.Save();
            _working = false;
            await StartAsync();
        }
        catch (Exception ex)
        {
            LocalSetupError.Text = PlainWordsSanitizer.FriendlyMessage(ex);
            LocalSetupError.Visibility = Visibility.Visible;
        }
        finally
        {
            _working = false;
            LocalSetupProgress.Visibility = Visibility.Collapsed;
            LocalStartSetupButton.IsEnabled = true;
        }
    }

    internal async Task ShowFirstRunSetupAsync()
    {
        _firstRunStep = 0;
        _firstRunConfiguredBrainSummary = "";
        ClearFirstRunPhoneQr();
        ClearFirstRunSecrets();
        FirstRunProviderCombo.ItemsSource = FirstRunCatalog.CloudProviders;
        if (FirstRunProviderCombo.SelectedIndex < 0) FirstRunProviderCombo.SelectedIndex = 0;

        FirstRunSetupOverlay.Visibility = Visibility.Visible;
        RenderFirstRunStep();
        await RefreshFirstRunPairedPhonesAsync();
        await RefreshFirstRunVaultAndOllamaStateAsync();
    }

    private async void OnReopenFirstRunSetup(object sender, RoutedEventArgs e)
    {
        SettingsOverlay.Visibility = Visibility.Collapsed;
        await ShowFirstRunSetupAsync();
    }

    private void ClearFirstRunPhoneQr()
    {
        _firstRunActivePhoneCode = "";
        _firstRunPhoneExpiresAt = null;
        if (FirstRunQrImage is not null) FirstRunQrImage.Source = null;
        if (FirstRunQrCodeText is not null) FirstRunQrCodeText.Text = "";
        if (FirstRunQrCountdown is not null) FirstRunQrCountdown.Text = "";
        if (FirstRunQrCard is not null) FirstRunQrCard.Visibility = Visibility.Collapsed;
    }

    private void ClearFirstRunSecrets()
    {
        if (FirstRunApiKeyBox is not null) FirstRunApiKeyBox.Password = "";
        if (FirstRunVaultPassphraseBox is not null) FirstRunVaultPassphraseBox.Password = "";
        if (FirstRunVaultConfirmBox is not null) FirstRunVaultConfirmBox.Password = "";
        if (FirstRunVaultUnlockBoxInput is not null) FirstRunVaultUnlockBoxInput.Password = "";
    }

    private void FirstRunSetupTick()
    {
        if (FirstRunSetupOverlay is null || FirstRunSetupOverlay.Visibility != Visibility.Visible) return;
        if (_firstRunPhoneExpiresAt is not null)
        {
            var left = _firstRunPhoneExpiresAt.Value - DateTimeOffset.UtcNow;
            if (left <= TimeSpan.Zero)
            {
                ClearFirstRunPhoneQr();
                FirstRunPhoneFeedback.Text = "That one-time code expired and was cleared. Click Show QR code whenever you want a fresh one.";
                FirstRunPhoneFeedback.Foreground = (Brush)FindResource("TextDim");
                FirstRunPhoneFeedback.Visibility = Visibility.Visible;
            }
            else
            {
                FirstRunQrCountdown.Text = $"Expires in {(int)left.TotalMinutes}:{left.Seconds:00} · works once · never saved to disk";
            }
        }
    }

    private async Task RefreshFirstRunPairedPhonesAsync()
    {
        if (_client is null || _pairing is null) return;
        try
        {
            var nodes = await _client.NodesAsync(Token);
            var others = nodes.Where(n => n.Id != _pairing.NodeId).ToList();
            _firstRunPairedPhonesCount = others.Count;
            if (others.Count > 0)
            {
                var names = string.Join(", ", others.Select(n => string.IsNullOrWhiteSpace(n.Name) ? "Phone" : n.Name));
                FirstRunPhonePairedBadge.Text = $"✓ Connected: {names}";
                FirstRunPhonePairedBadge.Visibility = Visibility.Visible;
            }
            else
            {
                FirstRunPhonePairedBadge.Visibility = Visibility.Collapsed;
            }
        }
        catch (Exception)
        {
            FirstRunPhonePairedBadge.Visibility = Visibility.Collapsed;
        }
    }

    private async Task RefreshFirstRunVaultAndOllamaStateAsync()
    {
        if (_client is not null && _pairing is not null)
        {
            try
            {
                _vault = await _client.VaultKeysAsync(Token);
            }
            catch (ApiException ex)
            {
                var clean = VaultErrorSanitizer.Clean(ex.Message);
                if (clean.Contains("No vault has been set up yet", StringComparison.OrdinalIgnoreCase))
                    _vault = new VaultKeysResponse { VaultExists = false, VaultLocked = true };
            }
            catch (Exception) { }
        }

        _firstRunOllamaState = await LocalServiceBridge.DetectOllamaAsync();
        RenderFirstRunModelStep();
    }

    private void RenderFirstRunStep()
    {
        FirstRunStepIndicator.Text = $"Step {_firstRunStep + 1} of 3";
        FirstRunPhoneStepPanel.Visibility = _firstRunStep == 0 ? Visibility.Visible : Visibility.Collapsed;
        FirstRunModelStepPanel.Visibility = _firstRunStep == 1 ? Visibility.Visible : Visibility.Collapsed;
        FirstRunFinishStepPanel.Visibility = _firstRunStep == 2 ? Visibility.Visible : Visibility.Collapsed;

        FirstRunBackBtn.Visibility = _firstRunStep > 0 ? Visibility.Visible : Visibility.Collapsed;
        FirstRunSkipStepBtn.Visibility = _firstRunStep < 2 ? Visibility.Visible : Visibility.Collapsed;
        FirstRunSkipStepBtn.Content = _firstRunStep == 0 ? "Skip phone for now" : "Skip model for now";
        FirstRunNextBtn.Visibility = _firstRunStep < 2 ? Visibility.Visible : Visibility.Collapsed;
        FirstRunNextBtn.Content = _firstRunStep == 0 ? "Next: Add an AI model" : "Next: Review & finish";

        FirstRunSetupTitle.Text = _firstRunStep switch
        {
            0 => "Connect your phone",
            1 => "Choose how TolkienAI thinks",
            _ => "You're ready to start",
        };
        FirstRunSetupSubtitle.Text = _firstRunStep switch
        {
            0 => "Pair the TolkienAI phone app so you can chat on the go and approve or deny requests from your pocket. You can also skip this and add your phone any time.",
            1 => "Add a cloud AI key (such as a free Google Gemini key) or point TolkienAI at local Ollama running privately on this computer.",
            _ => "Here is your setup summary. Finish below to open your workspace.",
        };

        if (_firstRunStep == 1) RenderFirstRunModelStep();
        if (_firstRunStep == 2) RenderFirstRunSummaryStep();
    }

    private void RenderFirstRunModelStep()
    {
        if (FirstRunCloudPane is null || FirstRunOllamaPane is null) return;
        FirstRunModeCloudRadio.IsChecked = !_firstRunUseOllamaMode;
        FirstRunModeOllamaRadio.IsChecked = _firstRunUseOllamaMode;
        FirstRunCloudPane.Visibility = _firstRunUseOllamaMode ? Visibility.Collapsed : Visibility.Visible;
        FirstRunOllamaPane.Visibility = _firstRunUseOllamaMode ? Visibility.Visible : Visibility.Collapsed;

        // Cloud pane: selected provider details + vault state
        var provider = FirstRunProviderCombo.SelectedItem as FirstRunProviderOption ?? FirstRunCatalog.CloudProviders[0];
        FirstRunProviderSubtitle.Text = provider.Subtitle;
        FirstRunOpenProviderBtn.Content = provider.ConsoleButtonText;
        FirstRunKeyHintText.Text = provider.KeyHint;

        var needsVaultCreate = _vault is null || !_vault.Exists;
        var vaultLocked = _vault is { Exists: true, IsLocked: true };
        FirstRunVaultCreatePanel.Visibility = needsVaultCreate ? Visibility.Visible : Visibility.Collapsed;
        FirstRunVaultUnlockPanel.Visibility = vaultLocked ? Visibility.Visible : Visibility.Collapsed;

        // Ollama pane: detected status & models
        var ollama = _firstRunOllamaState;
        FirstRunOllamaStatusText.Text = ollama?.PlainStatus ?? "Checking whether Ollama is running on this computer…";
        var hasModels = ollama is { IsRunning: true } && ollama.Models.Count > 0;
        FirstRunOllamaModelsPanel.Visibility = hasModels ? Visibility.Visible : Visibility.Collapsed;
        if (hasModels)
        {
            var prev = FirstRunOllamaModelCombo.SelectedItem as string;
            FirstRunOllamaModelCombo.ItemsSource = ollama!.Models;
            if (!string.IsNullOrWhiteSpace(prev) && ollama.Models.Contains(prev))
                FirstRunOllamaModelCombo.SelectedItem = prev;
            else if (FirstRunOllamaModelCombo.SelectedIndex < 0)
                FirstRunOllamaModelCombo.SelectedIndex = 0;
        }
        FirstRunStartOllamaBtn.Visibility = ollama is { IsRunning: false, IsInstalledOnPc: true } ? Visibility.Visible : Visibility.Collapsed;
        FirstRunGetOllamaBtn.Visibility = ollama is { IsInstalledOnPc: false } ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RenderFirstRunSummaryStep()
    {
        FirstRunSummaryPc.Text = "Connected and secured in Windows Credential Manager";
        FirstRunSummaryPhone.Text = _firstRunPairedPhonesCount > 0
            ? $"{_firstRunPairedPhonesCount} device{(_firstRunPairedPhonesCount == 1 ? "" : "s")} connected"
            : "Skipped for now — you can pair your phone anytime from Pair a device";
        FirstRunSummaryModel.Text = !string.IsNullOrWhiteSpace(_firstRunConfiguredBrainSummary)
            ? _firstRunConfiguredBrainSummary
            : "Not added yet — you can add a key or local Ollama anytime from API keys";
    }

    private async void OnFirstRunGeneratePhoneQr(object sender, RoutedEventArgs e)
    {
        if (_client is null || _pairing is null || _working) return;
        var phoneName = string.IsNullOrWhiteSpace(FirstRunPhoneNameBox.Text) ? "My Phone" : FirstRunPhoneNameBox.Text.Trim();
        _working = true;
        FirstRunGenerateQrBtn.IsEnabled = false;
        FirstRunPhoneFeedback.Visibility = Visibility.Collapsed;
        try
        {
            string code;
            int ttl;
            string qrBase = _pairing.BaseUrl;
            string guidance = "Open TolkienAI on your phone and scan this QR code, or type the 8-character code shown below.";
            try
            {
                var res = await _client.RequestPairCodeAsync(Token, phoneName);
                code = res.Code;
                ttl = res.TtlSeconds > 0 ? Math.Min(res.TtlSeconds, 600) : 600;
            }
            catch (ApiException ex) when (ex.IsMissingEndpoint())
            {
                var local = await LocalServiceBridge.MintPhoneCodeAsync(phoneName, _pairing.BaseUrl);
                code = local.Code;
                ttl = local.TtlSeconds;
                qrBase = local.QrBaseUrl;
                guidance = local.PlainGuidance;
            }

            _firstRunActivePhoneCode = code.Trim().ToUpperInvariant();
            _firstRunPhoneExpiresAt = DateTimeOffset.UtcNow.AddSeconds(ttl);
            var payload = QrCodeEncoder.PairingUrl(qrBase, _firstRunActivePhoneCode, phoneName);
            FirstRunQrImage.Source = BuildQrDrawingImage(QrCodeEncoder.Encode(payload));
            FirstRunQrCodeText.Text = _firstRunActivePhoneCode;
            FirstRunQrCard.Visibility = Visibility.Visible;
            FirstRunPhoneGuidanceText.Text = PlainWordsSanitizer.CleanText(guidance, guidance);
            FirstRunSetupTick();
            await RefreshFirstRunPairedPhonesAsync();
        }
        catch (Exception ex)
        {
            ClearFirstRunPhoneQr();
            FirstRunPhoneFeedback.Text = PlainWordsSanitizer.FriendlyMessage(ex);
            FirstRunPhoneFeedback.Foreground = (Brush)FindResource("Warn");
            FirstRunPhoneFeedback.Visibility = Visibility.Visible;
        }
        finally
        {
            _working = false;
            FirstRunGenerateQrBtn.IsEnabled = true;
        }
    }

    private async void OnFirstRunRefreshPhones(object sender, RoutedEventArgs e) => await RefreshFirstRunPairedPhonesAsync();

    private void OnFirstRunModelModeChanged(object sender, RoutedEventArgs e)
    {
        if (FirstRunModeOllamaRadio is null) return;
        _firstRunUseOllamaMode = FirstRunModeOllamaRadio.IsChecked == true;
        FirstRunModelFeedback.Visibility = Visibility.Collapsed;
        RenderFirstRunModelStep();
    }

    private void OnFirstRunProviderSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (FirstRunModelFeedback is not null) FirstRunModelFeedback.Visibility = Visibility.Collapsed;
        RenderFirstRunModelStep();
    }

    private void OnFirstRunOpenProviderPage(object sender, RoutedEventArgs e)
    {
        var provider = FirstRunProviderCombo.SelectedItem as FirstRunProviderOption ?? FirstRunCatalog.CloudProviders[0];
        if (!Uri.TryCreate(provider.ConsoleUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return;
        try { Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true }); }
        catch (Exception) { ShowFirstRunModelFeedback($"Open {provider.Name} in your web browser to create a key.", isSuccess: false); }
    }

    private async void OnFirstRunSaveCloudKey(object sender, RoutedEventArgs e)
    {
        if (_client is null || _pairing is null || _working) return;
        var provider = FirstRunProviderCombo.SelectedItem as FirstRunProviderOption ?? FirstRunCatalog.CloudProviders[0];
        var apiKey = (FirstRunApiKeyBox.Password ?? "").Trim();
        if (apiKey.Length == 0)
        {
            ShowFirstRunModelFeedback($"Paste your {provider.Name} key first, then click Save key.", isSuccess: false);
            return;
        }

        var needsCreate = _vault is null || !_vault.Exists;
        var needsUnlock = _vault is { Exists: true, IsLocked: true };
        var createPass = FirstRunVaultPassphraseBox.Password ?? "";
        var confirmPass = FirstRunVaultConfirmBox.Password ?? "";
        var unlockPass = FirstRunVaultUnlockBoxInput.Password ?? "";

        if (needsCreate)
        {
            if (createPass.Length < 8)
            {
                ShowFirstRunModelFeedback("Choose a vault passphrase of at least 8 characters to protect your saved keys.", isSuccess: false);
                return;
            }
            if (!string.Equals(createPass, confirmPass, StringComparison.Ordinal))
            {
                ShowFirstRunModelFeedback("The two vault passphrases do not match. Type the same passphrase in both boxes.", isSuccess: false);
                return;
            }
        }
        else if (needsUnlock && unlockPass.Length == 0)
        {
            ShowFirstRunModelFeedback("Enter your vault passphrase to unlock your key vault first.", isSuccess: false);
            return;
        }

        _working = true;
        FirstRunSaveKeyBtn.IsEnabled = false;
        FirstRunModelFeedback.Visibility = Visibility.Collapsed;
        try
        {
            if (needsCreate)
                await _client.UnlockVaultAsync(Token, createPass, create: true);
            else if (needsUnlock)
                await _client.UnlockVaultAsync(Token, unlockPass, create: false);

            var guide = ProviderGuides.For(provider.Id, provider.Name);
            await _client.SaveVaultKeyAsync(Token, provider.Id, apiKey, guide.SecretName);
            ClearFirstRunSecrets();

            await LocalServiceBridge.SetPreferredCloudBrainAsync(_client, Token, provider.Id);
            _vault = await _client.VaultKeysAsync(Token);
            await RefreshChiefAsync();

            _firstRunConfiguredBrainSummary = $"{provider.Name} key saved and ready";
            RenderFirstRunModelStep();
            ShowFirstRunModelFeedback($"✓ {provider.Name} is saved in your encrypted vault and ready to chat.", isSuccess: true);
        }
        catch (Exception ex)
        {
            ShowFirstRunModelFeedback(PlainWordsSanitizer.FriendlyMessage(ex), isSuccess: false);
        }
        finally
        {
            FirstRunVaultPassphraseBox.Password = "";
            FirstRunVaultConfirmBox.Password = "";
            FirstRunVaultUnlockBoxInput.Password = "";
            _working = false;
            FirstRunSaveKeyBtn.IsEnabled = true;
        }
    }

    private async void OnFirstRunCheckOllama(object sender, RoutedEventArgs e)
    {
        FirstRunCheckOllamaBtn.IsEnabled = false;
        try
        {
            _firstRunOllamaState = await LocalServiceBridge.DetectOllamaAsync();
            RenderFirstRunModelStep();
        }
        finally { FirstRunCheckOllamaBtn.IsEnabled = true; }
    }

    private async void OnFirstRunStartOllama(object sender, RoutedEventArgs e)
    {
        FirstRunStartOllamaBtn.IsEnabled = false;
        FirstRunOllamaStatusText.Text = "Starting Ollama on this computer…";
        try
        {
            _firstRunOllamaState = await LocalServiceBridge.StartOllamaAndDetectAsync();
            RenderFirstRunModelStep();
        }
        finally { FirstRunStartOllamaBtn.IsEnabled = true; }
    }

    private void OnFirstRunGetOllama(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo("https://ollama.com/download/windows") { UseShellExecute = true }); }
        catch (Exception) { ShowFirstRunModelFeedback("Open ollama.com in your browser to install Ollama for Windows.", isSuccess: false); }
    }

    private async void OnFirstRunUseOllama(object sender, RoutedEventArgs e)
    {
        if (_client is null || _pairing is null || _working) return;
        var chosenModel = (FirstRunOllamaModelCombo.SelectedItem as string)?.Trim();
        if (string.IsNullOrWhiteSpace(chosenModel))
        {
            ShowFirstRunModelFeedback("Pick an Ollama model from the list first.", isSuccess: false);
            return;
        }

        _working = true;
        FirstRunUseOllamaBtn.IsEnabled = false;
        FirstRunModelFeedback.Visibility = Visibility.Collapsed;
        try
        {
            await LocalServiceBridge.ConfigureLocalOllamaAsync(_client, Token, chosenModel!);
            _prefs.ChiefBrain = "ollama";
            _prefs.Save();
            if (_crew is not null) _crew.ChiefBrain = "ollama";
            await RefreshChiefAsync();

            _firstRunConfiguredBrainSummary = $"Local Ollama ({chosenModel}) ready on this computer";
            ShowFirstRunModelFeedback($"✓ Connected to local Ollama using {chosenModel}. Everything runs privately on this computer.", isSuccess: true);
        }
        catch (Exception ex)
        {
            ShowFirstRunModelFeedback(PlainWordsSanitizer.FriendlyMessage(ex), isSuccess: false);
        }
        finally
        {
            _working = false;
            FirstRunUseOllamaBtn.IsEnabled = true;
        }
    }

    private void ShowFirstRunModelFeedback(string message, bool isSuccess)
    {
        var clean = PlainWordsSanitizer.CleanText(message, message);
        FirstRunModelFeedback.Text = clean;
        FirstRunModelFeedback.Foreground = (Brush)FindResource(isSuccess ? "Ok" : "Warn");
        FirstRunModelFeedback.Visibility = Visibility.Visible;
    }

    private void OnFirstRunBack(object sender, RoutedEventArgs e)
    {
        if (_firstRunStep <= 0) return;
        _firstRunStep--;
        RenderFirstRunStep();
    }

    private async void OnFirstRunNext(object sender, RoutedEventArgs e)
    {
        if (_firstRunStep == 0)
        {
            ClearFirstRunPhoneQr();
            await RefreshFirstRunPairedPhonesAsync();
            _firstRunStep = 1;
            RenderFirstRunStep();
            return;
        }
        if (_firstRunStep == 1)
        {
            ClearFirstRunSecrets();
            _firstRunStep = 2;
            RenderFirstRunStep();
        }
    }

    private void OnFirstRunSkipStep(object sender, RoutedEventArgs e) => OnFirstRunNext(sender, e);

    private async void OnFirstRunFinishWithTools(object sender, RoutedEventArgs e) => await CompleteFirstRunSetupAsync(enableTools: true);

    private async void OnFirstRunFinishChatOnly(object sender, RoutedEventArgs e) => await CompleteFirstRunSetupAsync(enableTools: false);

    private async Task CompleteFirstRunSetupAsync(bool enableTools)
    {
        ClearFirstRunPhoneQr();
        ClearFirstRunSecrets();
        if (enableTools && _client is not null && _pairing is not null)
        {
            FirstRunFinishToolsBtn.IsEnabled = false;
            try
            {
                var state = await _client.CompleteWalkthroughAsync(Token);
                _walkthroughState = state;
                _walkthroughServiceAvailable = true;
                RenderCreationWalkthroughGates();
            }
            catch (ApiException)
            {
                // Older or offline service: finish cleanly without blocking the user.
            }
            finally
            {
                FirstRunFinishToolsBtn.IsEnabled = true;
            }
        }

        _prefs.FirstRunSetupCompleted = true;
        _prefs.WalkthroughDismissed = true;
        _prefs.Save();
        FirstRunSetupOverlay.Visibility = Visibility.Collapsed;
        ShowToast(enableTools
            ? "Setup complete. TolkienAI is ready — ask anything below."
            : "Setup complete in chat-only mode. You can turn tools on anytime in Settings.");
        Draft.Focus();
    }
}
