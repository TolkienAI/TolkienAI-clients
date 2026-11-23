using System.Text.Json.Serialization;

namespace TolkienAI.Client;

// Workstream 11's API Keys (Vault) section. Contract from wave2-desktop-rework.md: GET /api/v1/settings/keys
// returns vault_locked plus a per-provider list; PUT adds/edits a key; DELETE (or an empty key) removes one;
// POST .../lock and .../unlock switch the vault's lock. vault-key-store-scope.md (the architecture scoping
// note the brief points to) could not be found anywhere on this machine, so this is built from the brief's
// inline contract alone — flagged in the rework report.

/// <summary>GET /api/v1/settings/keys: whether the vault is locked, and every provider it knows about.</summary>
public sealed class VaultKeysResponse
{
    [JsonPropertyName("vault_locked")] public bool VaultLocked { get; set; }
    [JsonPropertyName("providers")] public List<VaultProviderKey> Providers { get; set; } = new();
}

/// <summary>One provider row: never the real key, only whether one is set and its last 4 characters.</summary>
public sealed class VaultProviderKey
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("label")] public string Label { get; set; } = "";
    [JsonPropertyName("configured")] public bool Configured { get; set; }
    [JsonPropertyName("masked")] public string Masked { get; set; } = "";
}
