namespace TolkienAI.Client;

public sealed partial class ApiClient
{
    private const string VaultPath = "/api/v1/settings/keys";

    public Task<VaultKeysResponse> VaultKeysAsync(string token, CancellationToken ct = default) =>
        SendAsync<VaultKeysResponse>(HttpMethod.Get, VaultPath, token, null, DefaultTimeout, ct);

    /// <summary>
    /// Adds or replaces one provider's key in the vault. Sends { provider, key } for registered LLM providers,
    /// or { name, key } for named secrets (such as ELEVENLABS_API_KEY / FISHAUDIO_API_KEY).
    /// </summary>
    public Task SaveVaultKeyAsync(string token, string providerId, string key, string? secretName = null, CancellationToken ct = default)
    {
        object body;
        if (!string.IsNullOrWhiteSpace(secretName) && (string.IsNullOrWhiteSpace(providerId) || secretName.StartsWith("ELEVENLABS") || secretName.StartsWith("FISHAUDIO")))
        {
            body = new { name = secretName, key };
        }
        else if (!string.IsNullOrWhiteSpace(secretName) && !string.IsNullOrWhiteSpace(providerId))
        {
            body = new { provider = providerId, name = secretName, secret_name = secretName, key };
        }
        else
        {
            body = new { provider = providerId, key };
        }
        return SendAsync<System.Text.Json.JsonElement>(HttpMethod.Put, VaultPath, token, body, DefaultTimeout, ct);
    }

    /// <summary>Pings the service to re-check and publish newly available provider brains.</summary>
    public Task CheckProvidersAsync(string token, CancellationToken ct = default) =>
        SendAsync<System.Text.Json.JsonElement>(HttpMethod.Post, "/api/v1/providers/check", token, new { }, DefaultTimeout, ct);

    public Task DeleteVaultKeyAsync(string token, string providerId, string? secretName = null, CancellationToken ct = default)
    {
        if (!string.IsNullOrWhiteSpace(secretName))
            return SendAsync<System.Text.Json.JsonElement>(HttpMethod.Delete, VaultPath, token, new { name = secretName }, DefaultTimeout, ct);
        return SendAsync<System.Text.Json.JsonElement>(HttpMethod.Delete, VaultPath + "/" + Uri.EscapeDataString(providerId), token, null, DefaultTimeout, ct);
    }

    public Task LockVaultAsync(string token, CancellationToken ct = default) =>
        SendAsync<System.Text.Json.JsonElement>(HttpMethod.Post, VaultPath + "/lock", token, new { }, DefaultTimeout, ct);

    /// <summary>Unlocks an existing vault, or creates a new vault on first run when <paramref name="create"/> is true.</summary>
    public Task UnlockVaultAsync(string token, string passphrase, bool create = false, CancellationToken ct = default)
    {
        object body = create ? new { passphrase, create = true } : new { passphrase };
        return SendAsync<System.Text.Json.JsonElement>(HttpMethod.Post, VaultPath + "/unlock", token, body, DefaultTimeout, ct);
    }

    // [STUB CONTRACT — §2 Password vault] Username+password login entries layered on top of
    // the existing vault lock/unlock flow. Against a service without /api/v1/settings/logins yet,
    // these throw ApiException with IsMissingEndpoint() == true and the Windows client falls back
    // to DPAPI-encrypted local storage (never plaintext, never sent to bots automatically).
    private const string VaultLoginsPath = "/api/v1/settings/logins";

    public Task<VaultLoginsResponse> VaultLoginsAsync(string token, CancellationToken ct = default) =>
        SendAsync<VaultLoginsResponse>(HttpMethod.Get, VaultLoginsPath, token, null, DefaultTimeout, ct);

    public Task SaveVaultLoginAsync(
        string token, string site, string username, string password, string? notes = null, string? id = null, CancellationToken ct = default)
    {
        object body = string.IsNullOrWhiteSpace(id)
            ? new { site, username, password, notes = notes ?? "" }
            : new { id, site, username, password, notes = notes ?? "" };
        return SendAsync<System.Text.Json.JsonElement>(HttpMethod.Put, VaultLoginsPath, token, body, DefaultTimeout, ct);
    }

    public Task DeleteVaultLoginAsync(string token, string id, CancellationToken ct = default) =>
        SendAsync<System.Text.Json.JsonElement>(HttpMethod.Delete, VaultLoginsPath + "/" + Uri.EscapeDataString(id), token, null, DefaultTimeout, ct);
}
