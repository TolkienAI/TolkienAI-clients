using System.Windows;
using System.Windows.Controls;
using TolkienAI.Client;

namespace TolkienAI.Windows;

// Workstream 11: the API Keys (Vault) section. Contract from wave2-desktop-rework.md: GET/PUT/DELETE
// /api/v1/settings/keys, POST .../lock + /unlock. The vault-key-store-scope.md scoping note the brief
// points to could not be found on this machine, so this is built from the brief's inline contract alone.
// The service-side vault may not be live yet; a missing endpoint shows an honest "not there yet" line,
// never a mock key or pretend encryption.
public partial class MainWindow
{
    // Always offered, even before the service lists them, so workstream 5's ElevenLabs/FishAudio key
    // fields exist from day one without waiting on the service to know these provider ids.
    private static readonly (string Id, string Label)[] AlwaysOfferedProviders =
    {
        ("elevenlabs", "ElevenLabs (voice)"),
        ("fishaudio", "FishAudio (voice)"),
    };

    private VaultKeysResponse? _vault;
    private string? _vaultProblem;          // why the list is not there (an older service, or the service's own words)
    private string _vaultUnlockInput = "";
    private int _vaultIdleSeconds;
    private const int VaultAutoLockAfterSeconds = 300;

    private async void OnRefreshVault(object sender, RoutedEventArgs e) => await RefreshVaultAsync();

    private async Task RefreshVaultAsync()
    {
        if (_client is null || _pairing is null) return;
        ClearError();
        _vaultIdleSeconds = 0;
        try
        {
            _vault = await _client.VaultKeysAsync(Token);
            _vaultProblem = null;
        }
        catch (ApiException ex) when (ex.IsMissingEndpoint())
        {
            _vault = null;
            _vaultProblem = "API keys are not on your TolkienAI service yet — it has no GET /api/v1/settings/keys. Nothing is shown rather than something made up. It fills in once the service's vault slice ships.";
        }
        catch (ApiException ex)
        {
            _vault = null;
            _vaultProblem = ex.Message;
        }
        RenderVault();
    }

    private void RenderVault()
    {
        if (VaultView is null) return;
        VaultEmpty.Text = _vaultProblem ?? "";
        VaultEmpty.Visibility = _vaultProblem is null ? Visibility.Collapsed : Visibility.Visible;
        var locked = _vault?.VaultLocked == true;
        VaultLockedPane.Visibility = locked ? Visibility.Visible : Visibility.Collapsed;
        VaultUnlockedPane.Visibility = !locked && _vault is not null ? Visibility.Visible : Visibility.Collapsed;
        VaultLockNow.Visibility = !locked && _vault is not null ? Visibility.Visible : Visibility.Collapsed;
        if (locked || _vault is null) return;

        var byId = _vault!.Providers.ToDictionary(p => p.Id, p => p);
        var rows = new List<VaultRow>();
        foreach (var p in _vault.Providers)
            rows.Add(new VaultRow { Id = p.Id, Label = p.Label.Length > 0 ? p.Label : p.Id, Configured = p.Configured, Masked = p.Masked });
        foreach (var (id, label) in AlwaysOfferedProviders)
            if (!byId.ContainsKey(id))
                rows.Add(new VaultRow { Id = id, Label = label, Configured = false, Masked = "" });
        VaultList.ItemsSource = rows;
    }

    private void OnVaultAddOrChange(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).Tag is VaultRow row) row.Editing = true;
        _vaultIdleSeconds = 0;
    }

    private void OnVaultCancelEdit(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).Tag is VaultRow row) row.Editing = false;
        _vaultIdleSeconds = 0;
    }

    private async void OnVaultSaveKey(object sender, RoutedEventArgs e)
    {
        if (_client is null || ((FrameworkElement)sender).Tag is not VaultRow row || _working) return;
        _vaultIdleSeconds = 0;
        if (string.IsNullOrWhiteSpace(row.KeyInput)) { row.Editing = false; return; }
        _working = true;
        ClearError();
        try { await _client.SaveVaultKeyAsync(Token, row.Id, row.KeyInput.Trim()); row.Editing = false; await RefreshVaultAsync(); }
        catch (Exception ex) { ShowError(ex); }
        finally { _working = false; }
    }

    private async void OnVaultRemoveKey(object sender, RoutedEventArgs e)
    {
        if (_client is null || ((FrameworkElement)sender).Tag is not VaultRow row || _working) return;
        _vaultIdleSeconds = 0;
        _working = true;
        ClearError();
        try { await _client.DeleteVaultKeyAsync(Token, row.Id); await RefreshVaultAsync(); }
        catch (Exception ex) { ShowError(ex); }
        finally { _working = false; }
    }

    private async void OnVaultLockNow(object sender, RoutedEventArgs e)
    {
        if (_client is null || _working) return;
        _working = true;
        ClearError();
        try { await _client.LockVaultAsync(Token); await RefreshVaultAsync(); }
        catch (Exception ex) { ShowError(ex); }
        finally { _working = false; }
    }

    private async void OnVaultUnlock(object sender, RoutedEventArgs e)
    {
        if (_client is null || _working || string.IsNullOrEmpty(_vaultUnlockInput)) return;
        _working = true;
        ClearError();
        try { await _client.UnlockVaultAsync(Token, _vaultUnlockInput); _vaultUnlockInput = ""; VaultUnlockPassphrase.Password = ""; await RefreshVaultAsync(); }
        catch (Exception ex) { ShowError(ex); }
        finally { _working = false; }
    }

    private void OnVaultUnlockPassphraseChanged(object sender, RoutedEventArgs e) => _vaultUnlockInput = VaultUnlockPassphrase.Password;

    /// <summary>Called once a second while the window is open; locks the vault page after 5 idle minutes.</summary>
    private void VaultIdleTick()
    {
        if (_view != View.Vault || _vault is null || _vault.VaultLocked) { _vaultIdleSeconds = 0; return; }
        if (++_vaultIdleSeconds < VaultAutoLockAfterSeconds) return;
        _vaultIdleSeconds = 0;
        _ = AutoLockVaultAsync();
    }

    private async Task AutoLockVaultAsync()
    {
        if (_client is null) return;
        try { await _client.LockVaultAsync(Token); } catch (ApiException) { /* locks locally regardless, below */ }
        if (_vault is not null) _vault.VaultLocked = true;
        RenderVault();
    }
}
