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
        if (VaultUnlockPassphrase is not null) VaultUnlockPassphrase.Password = "";
        if (VaultCreatePassphrase is not null) VaultCreatePassphrase.Password = "";
        if (VaultCreateConfirm is not null) VaultCreateConfirm.Password = "";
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
            _vault = null;
            _vaultProblem = VaultErrorSanitizer.Clean(ex.Message);
        }
        RenderVault();
    }

    private void RenderVault()
    {
        if (VaultView is null) return;
        VaultEmpty.Text = VaultErrorSanitizer.Clean(_vaultProblem);
        VaultEmpty.Visibility = string.IsNullOrEmpty(_vaultProblem) ? Visibility.Collapsed : Visibility.Visible;

        var needsCreate = _vault is not null && !_vault.Exists;
        var locked = _vault is not null && _vault.Exists && _vault.VaultLocked;
        var unlocked = _vault is not null && _vault.Exists && !_vault.VaultLocked;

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
                SecretName = guide.SaveBySecretName ? guide.SecretName : null,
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
        _transientKeyInputs.TryGetValue(row.Id, out var rawKey);
        var key = (rawKey ?? "").Trim();
        _transientKeyInputs.Remove(row.Id);
        if (key.Length == 0) { row.Editing = false; return; }
        _working = true;
        ClearError();
        try
        {
            await _client.SaveVaultKeyAsync(Token, row.Id, key, row.SecretName);
            row.Editing = false;
            await RefreshVaultAsync();
            await RefreshChiefAsync();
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
}