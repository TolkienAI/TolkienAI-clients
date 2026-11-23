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
        object body = !string.IsNullOrWhiteSpace(secretName)
            ? new { name = secretName, key }
            : new { provider = providerId, key };
        return SendAsync<System.Text.Json.JsonElement>(HttpMethod.Put, VaultPath, token, body, DefaultTimeout, ct);
    }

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
}