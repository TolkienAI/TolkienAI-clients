namespace TolkienAI.Client;

// Workstream 11: the API Keys (Vault) section. Same contract note as Vault.cs.
public sealed partial class ApiClient
{
    private const string VaultPath = "/api/v1/settings/keys";

    public Task<VaultKeysResponse> VaultKeysAsync(string token, CancellationToken ct = default) =>
        SendAsync<VaultKeysResponse>(HttpMethod.Get, VaultPath, token, null, DefaultTimeout, ct);

    /// <summary>Adds or replaces one provider's key. The service returns the key's existence and mask only, never the key back.</summary>
    public Task SaveVaultKeyAsync(string token, string providerId, string key, CancellationToken ct = default) =>
        SendAsync<System.Text.Json.JsonElement>(HttpMethod.Put, VaultPath, token, new { id = providerId, key }, DefaultTimeout, ct);

    public Task DeleteVaultKeyAsync(string token, string providerId, CancellationToken ct = default) =>
        SendAsync<System.Text.Json.JsonElement>(HttpMethod.Delete, VaultPath + "/" + Uri.EscapeDataString(providerId), token, null, DefaultTimeout, ct);

    public Task LockVaultAsync(string token, CancellationToken ct = default) =>
        SendAsync<System.Text.Json.JsonElement>(HttpMethod.Post, VaultPath + "/lock", token, null, DefaultTimeout, ct);

    public Task UnlockVaultAsync(string token, string passphrase, CancellationToken ct = default) =>
        SendAsync<System.Text.Json.JsonElement>(HttpMethod.Post, VaultPath + "/unlock", token, new { passphrase }, DefaultTimeout, ct);
}
