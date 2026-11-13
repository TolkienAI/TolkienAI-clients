using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace TolkienAI.Client;

public sealed class ApiException : Exception
{
    public int HttpCode { get; }
    public string Code { get; }
    public string OwnerAction { get; }
    /// <summary>Abliterated-brain handshake: show <see cref="Warning"/>, resend with confirm_warning on a yes.</summary>
    public bool NeedsConfirmation { get; }
    public string Warning { get; }

    public ApiException(int httpCode, string code, string message, string ownerAction = "",
        bool needsConfirmation = false, string warning = "") : base(message)
    {
        HttpCode = httpCode;
        Code = code;
        OwnerAction = ownerAction;
        NeedsConfirmation = needsConfirmation;
        Warning = warning;
    }
}

/// <summary>
/// The one client for docs/API-CONTRACT.md. The token is passed per call,
/// sent only as an Authorization header, and never logged or put in a URL.
/// </summary>
public sealed class ApiClient : IDisposable
{
    /// <summary>A turn can wait up to 600 s on an approval; see the contract.</summary>
    public static readonly TimeSpan ChatTimeout = TimeSpan.FromSeconds(660);
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(20);

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };
    private readonly HttpClient _http;

    public Uri BaseAddress { get; }

    public ApiClient(string baseUrl, HttpMessageHandler? handler = null)
    {
        BaseAddress = BaseUrlGuard.Check(baseUrl);
        // No redirects: one could lead off the tailnet.
        _http = new HttpClient(handler ?? new HttpClientHandler { AllowAutoRedirect = false })
        {
            BaseAddress = BaseAddress,
            Timeout = Timeout.InfiniteTimeSpan, // per-call timeouts below
        };
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    public async Task<PairResult> PairAsync(string code, string deviceName, CancellationToken ct = default)
    {
        var body = new { code = code.Trim(), device_name = deviceName, platform = "windows" };
        var result = await SendAsync<PairResult>(HttpMethod.Post, "/api/v1/pair", null, body, DefaultTimeout, ct);
        if (string.IsNullOrEmpty(result.Token))
            throw new ApiException(200, "bad_response", "The server did not return a token.");
        return result;
    }

    public Task UnpairAsync(string token, CancellationToken ct = default) =>
        SendAsync<JsonElement>(HttpMethod.Delete, "/api/v1/pair", token, null, DefaultTimeout, ct);

    /// <summary>Served-contract addition: this device's own record.</summary>
    public async Task<NodeInfo> MeAsync(string token, CancellationToken ct = default) =>
        (await SendAsync<MeEnvelope>(HttpMethod.Get, "/api/v1/me", token, null, DefaultTimeout, ct)).Node;

    public Task<JsonElement> HealthAsync(CancellationToken ct = default) =>
        SendAsync<JsonElement>(HttpMethod.Get, "/api/health", null, null, DefaultTimeout, ct);

    public Task<ServiceStatus> StatusAsync(string? token, CancellationToken ct = default) =>
        SendAsync<ServiceStatus>(HttpMethod.Get, "/api/status", token, null, DefaultTimeout, ct);

    /// <summary>
    /// <paramref name="confirmWarning"/> is sent only after the owner said yes to a
    /// brain_blocked + needs_confirmation answer; it goes out as JSON true.
    /// </summary>
    public Task<ChatReply> ChatAsync(string token, string sessionId, string text, string? brain = null,
        bool confirmWarning = false, CancellationToken ct = default)
    {
        var body = new Dictionary<string, object> { ["session_id"] = sessionId, ["text"] = text };
        if (!string.IsNullOrEmpty(brain)) body["brain"] = brain;
        if (confirmWarning) body["confirm_warning"] = true;
        return SendAsync<ChatReply>(HttpMethod.Post, "/api/v1/chat", token, body, ChatTimeout, ct);
    }

    public async Task<List<Approval>> ApprovalsAsync(string token, bool includeClosed = false,
        CancellationToken ct = default)
    {
        var path = "/api/v1/approvals?include_closed=" + (includeClosed ? "true" : "false");
        var env = await SendAsync<ApprovalsEnvelope>(HttpMethod.Get, path, token, null, DefaultTimeout, ct);
        return env.Approvals;
    }

    public Task<Decision> DecideAsync(string token, string id, bool approve, string note = "",
        CancellationToken ct = default)
    {
        var path = $"/api/v1/approvals/{Uri.EscapeDataString(id)}/{(approve ? "approve" : "deny")}";
        return SendAsync<Decision>(HttpMethod.Post, path, token, new { note }, DefaultTimeout, ct);
    }

    private async Task<T> SendAsync<T>(HttpMethod method, string path, string? token, object? body,
        TimeSpan timeout, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, path);
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null)
        {
            // Buffered, so the request carries Content-Length. JsonContent streams with
            // Transfer-Encoding: chunked, and the service reads bodies by Content-Length
            // only — it would see an empty body.
            var json = JsonSerializer.Serialize(body, body.GetType());
            request.Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        }

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        try
        {
            using var response = await _http.SendAsync(request, cts.Token);
            var text = await response.Content.ReadAsStringAsync(cts.Token);
            if (!response.IsSuccessStatusCode)
            {
                ErrorEnvelope? err = null;
                try { err = JsonSerializer.Deserialize<ErrorEnvelope>(text, Json); } catch (JsonException) { }
                var http = (int)response.StatusCode;
                throw new ApiException(http, err?.Code ?? $"http_{http}",
                    err?.Error ?? $"The server answered {http}.", err?.OwnerAction ?? "",
                    err?.NeedsConfirmation ?? false, err?.Warning ?? "");
            }
            try
            {
                return JsonSerializer.Deserialize<T>(text, Json)
                    ?? throw new ApiException(200, "bad_response", "The server sent an empty answer.");
            }
            catch (JsonException e)
            {
                // The field path only, never the body (it may hold a token).
                throw new ApiException(200, "bad_response",
                    $"The server sent an answer this app cannot read (at {e.Path ?? "?"}).");
            }
        }
        catch (HttpRequestException e)
        {
            throw new ApiException(0, "unreachable", $"Cannot reach TolkienAI. Is Tailscale on? ({e.GetType().Name})");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new ApiException(0, "timeout", "TolkienAI did not answer in time.");
        }
    }

    public void Dispose() => _http.Dispose();
}
