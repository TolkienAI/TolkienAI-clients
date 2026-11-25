using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using TolkienAI.Client;

namespace TolkienAI.Windows;

// API Keys (Vault): first-run "Create your vault", lock/unlock, and per-provider setup flow.
// Security invariants:
//   - Passphrases and API keys are NEVER stored in LocalPrefs, logs, chat messages, or plain-text settings.
//   - Create-vault passphrase and confirm box are compared transiently and immediately cleared.
//   - Technical parameter "create=true" never appears in any user-facing string.
public partial class MainWindow
{
    private static readonly (string Id, string Label, string SecretName)[] AlwaysOfferedVoiceProviders =
    {
        ("elevenlabs", "ElevenLabs (voice)", "ELEVENLABS_API_KEY"),
        ("fishaudio", "FishAudio (voice)", "FISHAUDIO_API_KEY"),
    };

    private VaultKeysResponse? _vault;
    private string? _vaultProblem;
    private string? _pendingVaultProviderId;
    private readonly Dictionary<string, string> _transientKeyInputs = new(StringComparer.OrdinalIgnoreCase);
    private List<VaultLoginEntry> _vaultLogins = new();
    private bool _vaultLoginsUsingLocalFallback;
    private string? _vaultLoginsError;
    private bool _vaultLoginsCanStartFresh;
    private string? _editingLoginId;
    private string _transientLoginPassword = "";
    private int _vaultIdleSeconds;
    private const int VaultAutoLockAfterSeconds = 300;

    private async void OnRefreshVault(object sender, RoutedEventArgs e) => await RefreshVaultAsync();

    internal async Task OpenVaultForProviderAsync(string? providerId)
    {
        _pendingVaultProviderId = string.IsNullOrWhiteSpace(providerId) ? null : providerId.Trim();
        BrainMenu.IsOpen = false;
        NavVault.IsChecked = true;
        Go(View.Vault);
        await RefreshVaultAsync();
    }

    private async void OnGoToVaultProvider(object sender, RoutedEventArgs e)
    {
        var pid = (sender as FrameworkElement)?.Tag as string;
        await OpenVaultForProviderAsync(pid);
    }

    private void ClearTransientVaultSecrets()
    {
        _transientKeyInputs.Clear();
        _transientLoginPassword = "";
        _editingLoginId = null;
        if (VaultUnlockPassphrase is not null) VaultUnlockPassphrase.Password = "";
        if (VaultCreatePassphrase is not null) VaultCreatePassphrase.Password = "";
        if (VaultCreateConfirm is not null) VaultCreateConfirm.Password = "";
        if (VaultLoginPassword is not null) VaultLoginPassword.Password = "";
        if (VaultLoginEditor is not null) VaultLoginEditor.Visibility = Visibility.Collapsed;
    }

    private async Task RefreshVaultAsync()
    {
        if (_client is null || _pairing is null) return;
        ClearError();
        _vaultIdleSeconds = 0;
        _transientKeyInputs.Clear();
        try
        {
            _vault = await _client.VaultKeysAsync(Token);
            _vaultProblem = null;
        }
        catch (ApiException ex) when (ex.IsMissingEndpoint())
        {
            _vault = null;
            _vaultProblem = "API keys are not enabled on this service version yet. Update your service to manage keys directly in the vault.";
        }
        catch (ApiException ex)
        {
            var clean = VaultErrorSanitizer.Clean(ex.Message);
            if (clean.Contains("No vault has been set up yet", StringComparison.OrdinalIgnoreCase))
            {
                _vault = new VaultKeysResponse { VaultExists = false, VaultLocked = true };
                _vaultProblem = null;
            }
            else
            {
                _vault = null;
                _vaultProblem = clean;
            }
        }
        await RefreshVaultLoginsAsync();
        RenderVault();
    }

    private void RenderVault()
    {
        if (VaultView is null) return;

        var needsCreate = _vault is not null && !_vault.Exists;
        var locked = _vault is not null && _vault.Exists && _vault.VaultLocked;
        var unlocked = _vault is not null && _vault.Exists && !_vault.VaultLocked;

        // When creating a vault on first run, do not show any error/banner above it.
        VaultEmpty.Text = needsCreate ? "" : VaultErrorSanitizer.Clean(_vaultProblem);
        VaultEmpty.Visibility = string.IsNullOrEmpty(VaultEmpty.Text) ? Visibility.Collapsed : Visibility.Visible;

        VaultCreatePane.Visibility = needsCreate ? Visibility.Visible : Visibility.Collapsed;
        VaultLockedPane.Visibility = locked ? Visibility.Visible : Visibility.Collapsed;
        VaultUnlockedPane.Visibility = unlocked ? Visibility.Visible : Visibility.Collapsed;
        VaultLockNow.Visibility = unlocked ? Visibility.Visible : Visibility.Collapsed;

        if (needsCreate && VaultCreateError is not null) { VaultCreateError.Text = ""; VaultCreateError.Visibility = Visibility.Collapsed; }
        if (locked && VaultUnlockError is not null) { VaultUnlockError.Text = ""; VaultUnlockError.Visibility = Visibility.Collapsed; }
        if (!unlocked || _vault is null) return;

        var otherByName = _vault.OtherSecrets.ToDictionary(s => s.Name, s => s.Masked, StringComparer.OrdinalIgnoreCase);
        var byId = new Dictionary<string, VaultProviderKey>(StringComparer.OrdinalIgnoreCase);
        var rows = new List<VaultRow>();
        foreach (var p in _vault.EffectiveProviders)
        {
            byId[p.Id] = p;
            var guide = ProviderGuides.For(p.Id, p.Label, p.Name);
            rows.Add(new VaultRow
            {
                Id = p.Id,
                Label = p.Label.Length > 0 ? p.Label : guide.Label,
                SecretName = guide.SecretName,
                Configured = p.Configured,
                Masked = p.Masked,
                Source = p.Source ?? "",
                ConsoleUrl = guide.ConsoleUrl,
                ConsoleLabel = guide.ConsoleLabel,
                KeyHint = guide.KeyHint,
                Steps = guide.Steps.ToList(),
                Editing = string.Equals(p.Id, _pendingVaultProviderId, StringComparison.OrdinalIgnoreCase),
            });
        }
        foreach (var (id, label, secretName) in AlwaysOfferedVoiceProviders)
        {
            if (byId.ContainsKey(id)) continue;
            var guide = ProviderGuides.For(id, label, secretName);
            var hasOther = otherByName.TryGetValue(secretName, out var maskedOther);
            rows.Add(new VaultRow
            {
                Id = id,
                Label = label,
                SecretName = secretName,
                Configured = hasOther,
                Masked = hasOther ? (maskedOther ?? "") : "",
                Source = hasOther ? "vault" : "",
                ConsoleUrl = guide.ConsoleUrl,
                ConsoleLabel = guide.ConsoleLabel,
                KeyHint = guide.KeyHint,
                Steps = guide.Steps.ToList(),
                Editing = string.Equals(id, _pendingVaultProviderId, StringComparison.OrdinalIgnoreCase),
            });
        }
        if (!string.IsNullOrWhiteSpace(_pendingVaultProviderId)
            && !rows.Any(r => string.Equals(r.Id, _pendingVaultProviderId, StringComparison.OrdinalIgnoreCase)))
        {
            var guide = ProviderGuides.For(_pendingVaultProviderId!);
            var hasOther = otherByName.TryGetValue(guide.SecretName, out var maskedOther);
            rows.Insert(0, new VaultRow
            {
                Id = guide.Id,
                Label = guide.Label,
                SecretName = guide.SecretName,
                Configured = hasOther,
                Masked = hasOther ? (maskedOther ?? "") : "",
                Source = hasOther ? "vault" : "",
                ConsoleUrl = guide.ConsoleUrl,
                ConsoleLabel = guide.ConsoleLabel,
                KeyHint = guide.KeyHint,
                Steps = guide.Steps.ToList(),
                Editing = true,
            });
        }
        _pendingVaultProviderId = null;
        VaultList.ItemsSource = rows;
        RenderVaultLogins();
    }

    private void OnVaultAddOrChange(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).Tag is VaultRow row) { _transientKeyInputs.Remove(row.Id); row.Editing = true; }
        _vaultIdleSeconds = 0;
    }

    private void OnVaultCancelEdit(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).Tag is VaultRow row) { _transientKeyInputs.Remove(row.Id); row.Editing = false; }
        _vaultIdleSeconds = 0;
    }

    private void OnVaultKeyPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (sender is PasswordBox pb && pb.Tag is VaultRow row) _transientKeyInputs[row.Id] = pb.Password;
        _vaultIdleSeconds = 0;
    }

    private void OnVaultOpenConsole(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).Tag is not VaultRow row || string.IsNullOrWhiteSpace(row.ConsoleUrl)) return;
        if (!Uri.TryCreate(row.ConsoleUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return;
        try { Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true }); }
        catch (Exception) { ShowToast("Could not open your browser. Visit: " + uri.AbsoluteUri); }
    }

    private async void OnVaultSaveKey(object sender, RoutedEventArgs e)
    {
        if (_client is null || ((FrameworkElement)sender).Tag is not VaultRow row || _working) return;
        _vaultIdleSeconds = 0;
        if (_vault is not null && _vault.VaultLocked)
        {
            ShowToast("Your vault is locked. Unlock your vault before saving keys.");
            return;
        }
        _transientKeyInputs.TryGetValue(row.Id, out var rawKey);
        var key = (rawKey ?? "").Trim();
        _transientKeyInputs.Remove(row.Id);
        if (key.Length == 0) { row.Editing = false; return; }
        _working = true;
        ClearError();
        try
        {
            var secretName = !string.IsNullOrWhiteSpace(row.SecretName)
                ? row.SecretName
                : ProviderGuides.For(row.Id, row.Label).SecretName;
            await _client.SaveVaultKeyAsync(Token, row.Id, key, secretName);
            row.Editing = false;
            await RefreshVaultAsync();
            try { await _client.CheckProvidersAsync(Token); } catch (ApiException) { }
            await RefreshChiefAsync();
            if (DetailPanel.Visibility == Visibility.Visible && _panelBotId is not null)
                RenderPanel(refill: true);
            ShowToast($"{row.Label} key saved to your vault.");
        }
        catch (Exception ex) { ShowError(new InvalidOperationException(VaultErrorSanitizer.Clean(Describe(ex)))); }
        finally { _working = false; }
    }

    private async void OnVaultRemoveKey(object sender, RoutedEventArgs e)
    {
        if (_client is null || ((FrameworkElement)sender).Tag is not VaultRow row || _working) return;
        _vaultIdleSeconds = 0;
        _working = true;
        ClearError();
        try
        {
            await _client.DeleteVaultKeyAsync(Token, row.Id, row.SecretName);
            await RefreshVaultAsync();
            await RefreshChiefAsync();
            ShowToast($"{row.Label} key removed from vault.");
        }
        catch (Exception ex) { ShowError(new InvalidOperationException(VaultErrorSanitizer.Clean(Describe(ex)))); }
        finally { _working = false; }
    }

    private async void OnVaultLockNow(object sender, RoutedEventArgs e)
    {
        if (_client is null || _working) return;
        _working = true;
        ClearError();
        ClearTransientVaultSecrets();
        try { await _client.LockVaultAsync(Token); await RefreshVaultAsync(); }
        catch (Exception ex) { ShowError(new InvalidOperationException(VaultErrorSanitizer.Clean(Describe(ex)))); }
        finally { _working = false; }
    }

    private async void OnVaultCreate(object sender, RoutedEventArgs e)
    {
        if (_client is null || _working) return;
        var pass = VaultCreatePassphrase.Password;
        var confirm = VaultCreateConfirm.Password;
        if (string.IsNullOrEmpty(pass))
        {
            VaultCreateError.Text = "Enter a passphrase to protect your API keys.";
            VaultCreateError.Visibility = Visibility.Visible;
            return;
        }
        if (!string.Equals(pass, confirm, StringComparison.Ordinal))
        {
            VaultCreateError.Text = "Passphrases do not match. Re-enter both fields to confirm.";
            VaultCreateError.Visibility = Visibility.Visible;
            VaultCreateConfirm.Password = "";
            VaultCreateConfirm.Focus();
            return;
        }
        VaultCreateError.Text = "";
        VaultCreateError.Visibility = Visibility.Collapsed;
        _working = true;
        ClearError();
        try
        {
            await _client.UnlockVaultAsync(Token, pass, create: true);
            await RefreshVaultAsync();
            ShowToast("Vault created and unlocked.");
        }
        catch (Exception ex)
        {
            VaultCreateError.Text = VaultErrorSanitizer.Clean(Describe(ex));
            VaultCreateError.Visibility = Visibility.Visible;
        }
        finally
        {
            VaultCreatePassphrase.Password = "";
            VaultCreateConfirm.Password = "";
            _working = false;
        }
    }

    private async void OnVaultUnlock(object sender, RoutedEventArgs e)
    {
        if (_client is null || _working) return;
        var pass = VaultUnlockPassphrase.Password;
        if (string.IsNullOrEmpty(pass))
        {
            if (VaultUnlockError is not null) { VaultUnlockError.Text = "Enter your vault passphrase to unlock."; VaultUnlockError.Visibility = Visibility.Visible; }
            return;
        }
        if (VaultUnlockError is not null) VaultUnlockError.Visibility = Visibility.Collapsed;
        _working = true;
        ClearError();
        try { await _client.UnlockVaultAsync(Token, pass, create: false); await RefreshVaultAsync(); }
        catch (Exception ex)
        {
            var msg = VaultErrorSanitizer.Clean(Describe(ex));
            if (VaultUnlockError is not null) { VaultUnlockError.Text = msg; VaultUnlockError.Visibility = Visibility.Visible; }
            else ShowError(new InvalidOperationException(msg));
        }
        finally { VaultUnlockPassphrase.Password = ""; _working = false; }
    }

    private void OnVaultCreatePassphraseChanged(object sender, RoutedEventArgs e)
    {
        var pass = VaultCreatePassphrase?.Password ?? "";
        var confirm = VaultCreateConfirm?.Password ?? "";
        if (VaultCreateError is null) return;
        if (confirm.Length > 0 && !string.Equals(pass, confirm, StringComparison.Ordinal))
        {
            VaultCreateError.Text = "Passphrases do not match yet.";
            VaultCreateError.Visibility = Visibility.Visible;
        }
        else
        {
            VaultCreateError.Text = "";
            VaultCreateError.Visibility = Visibility.Collapsed;
        }
    }

    private void OnVaultUnlockPassphraseChanged(object sender, RoutedEventArgs e) { }

    private void VaultIdleTick()
    {
        if (_view != View.Vault || _vault is null || !_vault.Exists || _vault.VaultLocked) { _vaultIdleSeconds = 0; return; }
        if (++_vaultIdleSeconds < VaultAutoLockAfterSeconds) return;
        _vaultIdleSeconds = 0;
        ClearTransientVaultSecrets();
        _ = AutoLockVaultAsync();
    }

    private async Task AutoLockVaultAsync()
    {
        if (_client is null) return;
        try { await _client.LockVaultAsync(Token); } catch (ApiException) { }
        if (_vault is not null) _vault.VaultLocked = true;
        RenderVault();
    }

    // ----- §2 Password Vault (username + password logins on top of Vault lock/unlock) -----

    private async Task RefreshVaultLoginsAsync()
    {
        if (_client is null || _vault is null || !_vault.Exists || _vault.VaultLocked)
        {
            _vaultLogins = new();
            _vaultLoginsError = null;
            _vaultLoginsCanStartFresh = false;
            _vaultLoginsUsingLocalFallback = false;
            return;
        }
        try
        {
            var resp = await _client.VaultLoginsAsync(Token);
            _vaultLogins = resp.Logins ?? new();
            _vaultLoginsUsingLocalFallback = false;
            _vaultLoginsError = null;
            _vaultLoginsCanStartFresh = false;
        }
        catch (ApiException ex) when (VaultLoginPolicy.CanFallbackToLocalDpapi(ex))
        {
            // Only fall back to local DPAPI when the service explicitly lacks /api/v1/settings/logins (404/405/501).
            _vaultLoginsUsingLocalFallback = true;
            LoadLocalDpapiLogins();
        }
        catch (Exception ex)
        {
            // Never read or write local DPAPI on 401/403/423/500/timeout/unreachable:
            // keeps logins from splitting across stores or writing locally while the service vault is locked.
            _vaultLogins = new();
            _vaultLoginsUsingLocalFallback = false;
            _vaultLoginsCanStartFresh = false;
            _vaultLoginsError = VaultLoginPolicy.DescribeServiceError(ex, "load");
        }
    }

    private void LoadLocalDpapiLogins()
    {
        try
        {
            _vaultLogins = DpapiLoginStore.ListEntries();
            _vaultLoginsError = null;
            _vaultLoginsCanStartFresh = false;
        }
        catch (VaultLoginStoreUnreadableException uex)
        {
            _vaultLogins = new();
            _vaultLoginsError = uex.UserMessage;
            _vaultLoginsCanStartFresh = true;
        }
    }

    private void RenderVaultLogins()
    {
        if (VaultLoginsList is null) return;
        var hasError = !string.IsNullOrWhiteSpace(_vaultLoginsError);
        if (VaultLoginsErrorBanner is not null)
            VaultLoginsErrorBanner.Visibility = hasError ? Visibility.Visible : Visibility.Collapsed;
        if (VaultLoginsErrorText is not null)
            VaultLoginsErrorText.Text = hasError ? "▲ " + _vaultLoginsError : "";
        if (VaultLoginsStartFreshButton is not null)
            VaultLoginsStartFreshButton.Visibility = (hasError && _vaultLoginsCanStartFresh) ? Visibility.Visible : Visibility.Collapsed;
        if (VaultLoginsStatusButton is not null)
            VaultLoginsStatusButton.Visibility = (hasError && !_vaultLoginsCanStartFresh) ? Visibility.Visible : Visibility.Collapsed;
        if (VaultAddLoginButton is not null)
            VaultAddLoginButton.IsEnabled = !(hasError && _vaultLoginsCanStartFresh);

        var rows = _vaultLogins.Select(e => new VaultLoginRow
        {
            Id = e.Id,
            Site = e.Site,
            Username = e.Username,
            MaskedPassword = string.IsNullOrEmpty(e.MaskedPassword) ? "••••••••" : e.MaskedPassword,
            Notes = e.Notes,
            Source = string.IsNullOrEmpty(e.Source) ? (_vaultLoginsUsingLocalFallback ? "local_dpapi" : "vault") : e.Source,
        }).ToList();
        VaultLoginsList.ItemsSource = rows;
        if (VaultLoginsEmpty is not null)
            VaultLoginsEmpty.Visibility = (!hasError && rows.Count == 0) ? Visibility.Visible : Visibility.Collapsed;
        if (VaultLoginsStorageBadge is not null)
            VaultLoginsStorageBadge.Text = hasError
                ? (_vaultLoginsCanStartFresh
                    ? "▲ Local login file could not be read — backup preserved"
                    : "▲ Service login vault unavailable — local storage untouched")
                : (_vaultLoginsUsingLocalFallback
                    ? "◆ Encrypted locally via Windows DPAPI (awaiting service /api/v1/settings/logins)"
                    : "✓ Synced with encrypted service Vault");
    }

    private async void OnVaultRetryLogins(object sender, RoutedEventArgs e)
    {
        if (_working) return;
        _vaultIdleSeconds = 0;
        _working = true;
        try
        {
            await RefreshVaultLoginsAsync();
            RenderVaultLogins();
            if (_vaultLoginsError is null) ShowToast("Password vault refreshed.");
        }
        finally { _working = false; }
    }

    private async void OnVaultLoginsOpenSettings(object sender, RoutedEventArgs e)
    {
        _vaultIdleSeconds = 0;
        if (NavStatus is not null) NavStatus.IsChecked = true;
        Go(View.Status);
        await RefreshStatusAsync();
    }

    private async void OnVaultLoginsStartFresh(object sender, RoutedEventArgs e)
    {
        if (_working) return;
        _vaultIdleSeconds = 0;
        _working = true;
        try
        {
            var backup = DpapiLoginStore.AcknowledgeUnreadableAndStartFresh();
            _vaultLoginsError = null;
            _vaultLoginsCanStartFresh = false;
            await RefreshVaultLoginsAsync();
            RenderVaultLogins();
            var note = string.IsNullOrWhiteSpace(backup)
                ? "Started a fresh local login vault."
                : $"Started a fresh local login vault. Backup kept at {System.IO.Path.GetFileName(backup)}.";
            ShowToast(note);
        }
        finally { _working = false; }
    }

    private void OnVaultAddLogin(object sender, RoutedEventArgs e)
    {
        _vaultIdleSeconds = 0;
        _editingLoginId = null;
        _transientLoginPassword = "";
        if (VaultLoginEditorTitle is not null) VaultLoginEditorTitle.Text = "Add a login to your vault";
        if (VaultLoginSite is not null) VaultLoginSite.Text = "";
        if (VaultLoginUsername is not null) VaultLoginUsername.Text = "";
        if (VaultLoginPassword is not null) VaultLoginPassword.Password = "";
        if (VaultLoginNotes is not null) VaultLoginNotes.Text = "";
        if (VaultLoginError is not null) { VaultLoginError.Text = ""; VaultLoginError.Visibility = Visibility.Collapsed; }
        if (VaultLoginEditor is not null) VaultLoginEditor.Visibility = Visibility.Visible;
        VaultLoginSite?.Focus();
    }

    private void OnVaultEditLogin(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).Tag is not VaultLoginRow row) return;
        _vaultIdleSeconds = 0;
        _editingLoginId = row.Id;
        _transientLoginPassword = "";
        if (VaultLoginEditorTitle is not null) VaultLoginEditorTitle.Text = $"Update login for {row.Site}";
        if (VaultLoginSite is not null) VaultLoginSite.Text = row.Site;
        if (VaultLoginUsername is not null) VaultLoginUsername.Text = row.Username;
        if (VaultLoginPassword is not null) VaultLoginPassword.Password = "";
        if (VaultLoginNotes is not null) VaultLoginNotes.Text = row.Notes;
        if (VaultLoginError is not null) { VaultLoginError.Text = ""; VaultLoginError.Visibility = Visibility.Collapsed; }
        if (VaultLoginEditor is not null) VaultLoginEditor.Visibility = Visibility.Visible;
        VaultLoginPassword?.Focus();
    }

    private void OnVaultLoginPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (sender is PasswordBox pb) _transientLoginPassword = pb.Password;
        _vaultIdleSeconds = 0;
    }

    private void OnVaultCancelLogin(object sender, RoutedEventArgs e)
    {
        _vaultIdleSeconds = 0;
        _editingLoginId = null;
        _transientLoginPassword = "";
        if (VaultLoginPassword is not null) VaultLoginPassword.Password = "";
        if (VaultLoginError is not null) { VaultLoginError.Text = ""; VaultLoginError.Visibility = Visibility.Collapsed; }
        if (VaultLoginEditor is not null) VaultLoginEditor.Visibility = Visibility.Collapsed;
    }

    private async void OnVaultSaveLogin(object sender, RoutedEventArgs e)
    {
        if (_working || _client is null || _vault is null || !_vault.Exists || _vault.VaultLocked) return;
        _vaultIdleSeconds = 0;
        var site = (VaultLoginSite?.Text ?? "").Trim();
        var user = (VaultLoginUsername?.Text ?? "").Trim();
        var notes = (VaultLoginNotes?.Text ?? "").Trim();
        var pass = !string.IsNullOrEmpty(_transientLoginPassword) ? _transientLoginPassword : (VaultLoginPassword?.Password ?? "");
        var isEdit = !string.IsNullOrWhiteSpace(_editingLoginId);

        var err = VaultLoginValidator.Validate(site, user, pass, isEdit);
        if (err is not null)
        {
            if (VaultLoginError is not null) { VaultLoginError.Text = err; VaultLoginError.Visibility = Visibility.Visible; }
            return;
        }
        if (VaultLoginError is not null) { VaultLoginError.Text = ""; VaultLoginError.Visibility = Visibility.Collapsed; }

        _working = true;
        var savedOk = false;
        try
        {
            var savedRemotely = false;
            if (!_vaultLoginsUsingLocalFallback)
            {
                try
                {
                    await _client.SaveVaultLoginAsync(Token, site, user, pass, notes, _editingLoginId);
                    savedRemotely = true;
                }
                catch (ApiException ex) when (VaultLoginPolicy.CanFallbackToLocalDpapi(ex))
                {
                    _vaultLoginsUsingLocalFallback = true;
                }
                catch (Exception ex)
                {
                    // Do NOT write locally on 401/403/423/500/timeout/unreachable.
                    var msg = VaultLoginPolicy.DescribeServiceError(ex, "save");
                    _vaultLoginsError = msg;
                    _vaultLoginsCanStartFresh = false;
                    if (VaultLoginError is not null)
                    {
                        VaultLoginError.Text = msg;
                        VaultLoginError.Visibility = Visibility.Visible;
                    }
                    RenderVaultLogins();
                    return;
                }
            }
            if (!savedRemotely)
                DpapiLoginStore.Save(site, user, pass, notes, _editingLoginId);

            savedOk = true;
            await RefreshVaultLoginsAsync();
            RenderVaultLogins();
            if (VaultLoginEditor is not null) VaultLoginEditor.Visibility = Visibility.Collapsed;
            ShowToast(savedRemotely ? $"Saved login for {site} to your vault." : $"Saved login for {site} encrypted on this PC (DPAPI).");
        }
        catch (VaultLoginStoreUnreadableException uex)
        {
            _vaultLoginsError = uex.UserMessage;
            _vaultLoginsCanStartFresh = true;
            if (VaultLoginError is not null)
            {
                VaultLoginError.Text = uex.UserMessage;
                VaultLoginError.Visibility = Visibility.Visible;
            }
            RenderVaultLogins();
        }
        catch (Exception ex)
        {
            if (VaultLoginError is not null)
            {
                VaultLoginError.Text = VaultErrorSanitizer.Clean(Describe(ex));
                VaultLoginError.Visibility = Visibility.Visible;
            }
        }
        finally
        {
            _transientLoginPassword = "";
            if (savedOk) _editingLoginId = null;
            if (VaultLoginPassword is not null) VaultLoginPassword.Password = "";
            _working = false;
        }
    }

    private void OnVaultCopyLoginUsername(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).Tag is not VaultLoginRow row) return;
        _vaultIdleSeconds = 0;
        CopyText(row.Username, $"Copied username for {row.Site}.");
    }

    private async void OnVaultRemoveLogin(object sender, RoutedEventArgs e)
    {
        if (_working || _client is null || _vault is null || !_vault.Exists || _vault.VaultLocked) return;
        if (((FrameworkElement)sender).Tag is not VaultLoginRow row) return;
        _vaultIdleSeconds = 0;
        _working = true;
        try
        {
            if (!row.IsLocalFallback)
            {
                try
                {
                    await _client.DeleteVaultLoginAsync(Token, row.Id);
                }
                catch (ApiException ex) when (VaultLoginPolicy.CanFallbackToLocalDpapi(ex))
                {
                    _vaultLoginsUsingLocalFallback = true;
                    DpapiLoginStore.Delete(row.Id);
                }
                catch (Exception ex)
                {
                    // Never touch local DPAPI on 401/403/423/500/timeout/unreachable/404-record-missing.
                    _vaultLoginsError = VaultLoginPolicy.DescribeServiceError(ex, "remove");
                    _vaultLoginsCanStartFresh = false;
                    RenderVaultLogins();
                    return;
                }
            }
            else
            {
                DpapiLoginStore.Delete(row.Id);
            }
            await RefreshVaultLoginsAsync();
            RenderVaultLogins();
            ShowToast($"Removed login for {row.Site}.");
        }
        catch (VaultLoginStoreUnreadableException uex)
        {
            _vaultLoginsError = uex.UserMessage;
            _vaultLoginsCanStartFresh = true;
            RenderVaultLogins();
        }
        catch (Exception ex) { ShowError(new InvalidOperationException(VaultErrorSanitizer.Clean(Describe(ex)))); }
        finally { _working = false; }
    }
}
