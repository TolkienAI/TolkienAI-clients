using System.Net;
using System.Text.Json;

namespace TolkienAI.Client;

/// <summary>
/// Server reply to POST /api/v1/connectors/{id}/auth/start.
/// Drives browser OAuth or device-code sign-in without ever asking the user to paste keys in chat.
/// </summary>
public sealed record ConnectorAuthStart(
    string ConnectorId,
    string Flow,
    string AuthUrl,
    string State,
    string UserCode,
    string VerificationUri,
    int ExpiresInSeconds,
    string Note)
{
    public bool IsDeviceCode => string.Equals(Flow, "device_code", StringComparison.OrdinalIgnoreCase)
        || !string.IsNullOrWhiteSpace(UserCode);

    public string LaunchUrl => !string.IsNullOrWhiteSpace(AuthUrl) ? AuthUrl : VerificationUri;

    public static ConnectorAuthStart FromJson(string connectorId, JsonElement root)
    {
        static string S(JsonElement el, string k, string fallback = "") =>
            el.ValueKind == JsonValueKind.Object && el.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String
                ? (v.GetString() ?? fallback)
                : fallback;
        static int I(JsonElement el, string k, int fallback = 0) =>
            el.ValueKind == JsonValueKind.Object && el.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n)
                ? n
                : fallback;

        return new ConnectorAuthStart(
            ConnectorId: S(root, "connector_id", connectorId),
            Flow: S(root, "flow", "browser"),
            AuthUrl: S(root, "auth_url", S(root, "url")),
            State: S(root, "state"),
            UserCode: S(root, "user_code"),
            VerificationUri: S(root, "verification_uri", S(root, "verification_uri_complete")),
            ExpiresInSeconds: I(root, "expires_in", 300),
            Note: S(root, "note"));
    }
}

/// <summary>
/// Server reply to polling or completing connector sign-in.
/// If a client-side token is ever returned by a connector flow, callers MUST seal it only in the OS
/// secure store (<see cref="IConnectorSecretStore"/>) — never plain preferences, files, or logs.
/// </summary>
public sealed record ConnectorAuthResult(
    string ConnectorId,
    string Status,
    string Account,
    IReadOnlyList<string> Scopes,
    string Message,
    string? ClientToken = null)
{
    public bool IsConnected => string.Equals(Status, "connected", StringComparison.OrdinalIgnoreCase);
    public bool IsPending => string.Equals(Status, "pending", StringComparison.OrdinalIgnoreCase);

    /// <summary>Never include any token in ToString().</summary>
    public override string ToString() =>
        $"ConnectorAuthResult(id={ConnectorId}, status={Status}, account={Account}, hasToken={!string.IsNullOrEmpty(ClientToken)})";

    public static ConnectorAuthResult FromJson(string connectorId, JsonElement root)
    {
        static string S(JsonElement el, string k, string fallback = "") =>
            el.ValueKind == JsonValueKind.Object && el.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String
                ? (v.GetString() ?? fallback)
                : fallback;

        var scopes = new List<string>();
        if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("scopes", out var arr) && arr.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in arr.EnumerateArray())
                if (item.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(item.GetString()))
                    scopes.Add(item.GetString()!);
        }

        var token = S(root, "client_token");
        if (string.IsNullOrEmpty(token)) token = S(root, "access_token");

        return new ConnectorAuthResult(
            ConnectorId: S(root, "connector_id", connectorId),
            Status: S(root, "status", "pending"),
            Account: S(root, "account"),
            Scopes: scopes,
            Message: S(root, "message", S(root, "note")),
            ClientToken: string.IsNullOrEmpty(token) ? null : token);
    }
}

/// <summary>
/// Validates external sign-in URLs returned by a service before launching a browser.
/// Rejects javascript:, file:, data:, embedded credentials, and non-tailnet plain HTTP.
/// </summary>
public static class ConnectorSignInGuard
{
    public static bool IsSafeAuthUrl(string? raw, bool allowLoopback = false)
    {
        if (string.IsNullOrWhiteSpace(raw)) return false;
        if (!Uri.TryCreate(raw.Trim(), UriKind.Absolute, out var uri)) return false;
        if (!string.IsNullOrEmpty(uri.UserInfo)) return false;
        if (string.IsNullOrWhiteSpace(uri.Host)) return false;

        if (string.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase))
            return true;

        if (!string.Equals(uri.Scheme, "http", StringComparison.OrdinalIgnoreCase))
            return false;

        if (allowLoopback && (uri.IsLoopback || string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase)))
            return true;

        // Allow plain HTTP only on the Tailscale CGNAT range (100.64.0.0/10) for local service OAuth start pages.
        if (IPAddress.TryParse(uri.Host, out var ip) && ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
        {
            var b = ip.GetAddressBytes();
            return b[0] == 100 && b[1] >= 64 && b[1] <= 127;
        }
        return false;
    }
}

/// <summary>One connector credential sealed in the OS secure store. Never prints the secret.</summary>
public sealed record ConnectorSecret(string ConnectorId, string Account, string Secret)
{
    public override string ToString() => $"ConnectorSecret(id={ConnectorId}, account={Account}, secret=[REDACTED])";
}

/// <summary>
/// Platform secure store contract for connector credentials (Windows Credential Manager / DPAPI,
/// Android Keystore). Plain prefs, files, and logs must never store connector tokens.
/// </summary>
public interface IConnectorSecretStore
{
    ConnectorSecret? Load(string connectorId);
    void Save(ConnectorSecret secret);
    void Clear(string connectorId);
    void ClearAll();
    bool HasSecret(string connectorId);
}

/// <summary>In-memory implementation for unit tests (never logs or prints secrets).</summary>
public sealed class InMemoryConnectorSecretStore : IConnectorSecretStore
{
    private readonly Dictionary<string, ConnectorSecret> _map = new(StringComparer.OrdinalIgnoreCase);

    public ConnectorSecret? Load(string connectorId) =>
        _map.TryGetValue(connectorId, out var s) ? s : null;

    public void Save(ConnectorSecret secret)
    {
        if (string.IsNullOrWhiteSpace(secret.ConnectorId)) throw new ArgumentException("Connector id required.");
        if (string.IsNullOrWhiteSpace(secret.Secret)) throw new ArgumentException("Secret required.");
        _map[secret.ConnectorId] = secret;
    }

    public void Clear(string connectorId) => _map.Remove(connectorId);
    public void ClearAll() => _map.Clear();
    public bool HasSecret(string connectorId) => _map.ContainsKey(connectorId);
}
