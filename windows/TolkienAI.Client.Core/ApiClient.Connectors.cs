using System.Text.Json;

namespace TolkienAI.Client;

public sealed partial class ApiClient
{
    /// <summary>
    /// Reads connector status from the service (GET /api/v1/connectors).
    /// Status-only: OAuth and Slack tokens never leave the service vault.
    /// Returns null if the service has not shipped connectors endpoints yet (HTTP 404).
    /// </summary>
    public async Task<JsonElement?> ConnectorsStatusAsync(string token, CancellationToken ct = default)
    {
        try
        {
            return await SendAsync<JsonElement>(HttpMethod.Get, "/api/v1/connectors", token, null, DefaultTimeout, ct);
        }
        catch (ApiException e) when (e.HttpCode == 404)
        {
            return null;
        }
    }

    /// <summary>
    /// Confirms an Android phone relay's 6-digit pairing code (POST /api/v1/connectors/relay/pair).
    /// </summary>
    public Task<JsonElement> PairPhoneRelayAsync(string token, string code, string deviceName = "Android phone", CancellationToken ct = default)
    {
        var clean = RelayPairingCodeValidator.Normalize(code);
        if (!RelayPairingCodeValidator.IsValid(clean))
            throw new ArgumentException("Enter the 6-digit code shown on your Android phone.", nameof(code));
        return SendAsync<JsonElement>(
            HttpMethod.Post,
            "/api/v1/connectors/relay/pair",
            token,
            new { code = clean, device_name = deviceName, platform = "android" },
            DefaultTimeout,
            ct);
    }

    /// <summary>
    /// Revokes the paired Android phone relay credential on the service (DELETE /api/v1/connectors/relay/pair).
    /// </summary>
    public Task<JsonElement> RevokePhoneRelayAsync(string token, CancellationToken ct = default) =>
        SendAsync<JsonElement>(HttpMethod.Delete, "/api/v1/connectors/relay/pair", token, null, DefaultTimeout, ct);
}
