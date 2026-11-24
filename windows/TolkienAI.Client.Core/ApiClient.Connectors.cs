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

    /// <summary>Starts in-app sign-in (OAuth browser or device code) for a connector. No keys pasted in chat.</summary>
    public async Task<ConnectorAuthStart> StartConnectorSignInAsync(string token, string connectorId, CancellationToken ct = default)
    {
        var json = await SendAsync<JsonElement>(
            HttpMethod.Post,
            $"/api/v1/connectors/{Uri.EscapeDataString(connectorId)}/auth/start",
            token,
            new { platform = "windows" },
            DefaultTimeout,
            ct);
        return ConnectorAuthStart.FromJson(connectorId, json);
    }

    /// <summary>Polls an in-progress connector sign-in flow.</summary>
    public async Task<ConnectorAuthResult> PollConnectorSignInAsync(string token, string connectorId, string state, CancellationToken ct = default)
    {
        var q = string.IsNullOrWhiteSpace(state) ? "" : "?state=" + Uri.EscapeDataString(state);
        var json = await SendAsync<JsonElement>(
            HttpMethod.Get,
            $"/api/v1/connectors/{Uri.EscapeDataString(connectorId)}/auth/poll{q}",
            token,
            null,
            DefaultTimeout,
            ct);
        return ConnectorAuthResult.FromJson(connectorId, json);
    }

    /// <summary>Completes an in-app sign-in flow when the provider returned a one-time authorization code.</summary>
    public async Task<ConnectorAuthResult> CompleteConnectorSignInAsync(string token, string connectorId, string state, string code, CancellationToken ct = default)
    {
        var json = await SendAsync<JsonElement>(
            HttpMethod.Post,
            $"/api/v1/connectors/{Uri.EscapeDataString(connectorId)}/auth/complete",
            token,
            new { state, code = code.Trim() },
            DefaultTimeout,
            ct);
        return ConnectorAuthResult.FromJson(connectorId, json);
    }

    /// <summary>Disconnects a connector on the service (DELETE /api/v1/connectors/{id}/auth).</summary>
    public async Task<bool> DisconnectConnectorAsync(string token, string connectorId, CancellationToken ct = default)
    {
        try
        {
            await SendAsync<JsonElement>(
                HttpMethod.Delete,
                $"/api/v1/connectors/{Uri.EscapeDataString(connectorId)}/auth",
                token,
                null,
                DefaultTimeout,
                ct);
            return true;
        }
        catch (ApiException e) when (e.HttpCode is 404 or 405 or 501)
        {
            return false;
        }
    }
}
