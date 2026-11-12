using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace TolkienAI.Client;

public sealed class ApiException : Exception
{
    public int HttpCode { get; }
    public string Code { get; }
    public string OwnerAction { get; }

    public ApiException(int httpCode, string code, string message, string ownerAction = "") : base(message)
    {
        HttpCode = httpCode;
        Code = code;
        OwnerAction = ownerAction;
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

    public Task<JsonElement> HealthAsync(CancellationToken ct = default) =>
        SendAsync<JsonElement>(HttpMethod.Get, "/api/health", null, null, DefaultTimeout, ct);

    public Task<ServiceStatus> StatusAsync(string? token, CancellationToken ct = default) =>
        SendAsync<ServiceStatus>(HttpMethod.Get, "/api/status", token, null, DefaultTimeout, ct);

    public Task<ChatReply> ChatAsync(string token, string sessionId, string text, string? brain = null,
        CancellationToken ct = default)
    {
        var body = new Dictionary<string, string> { ["session_id"] = sessionId, ["text"] = text };
        if (!string.IsNullOrEmpty(brain)) body["brain"] = brain;
        return SendAsync<ChatReply>(HttpMethod.Post, "/api/v1/chat", token, body, ChatTimeout, ct);
    }

    public async Task<List<Approval>> ApprovalsAsync(string token, bool includeClosed = false,
        CancellationToken ct = default)
    {
        var path = "/api/v1/approvals?include_closed=" + (includeClosed ? "true" : "false");
        var env = await SendAsync<ApprovalsEnvelope>(HttpMethod.Get, path, token, null, DefaultTimeout, ct);
        return env.Approvals;
    }

    public async Task<Approval?> DecideAsync(string token, string id, bool approve, string note = "",
        CancellationToken ct = default)
    {
        var path = $"/api/v1/approvals/{Uri.EscapeDataString(id)}/{(approve ? "approve" : "deny")}";
        var env = await SendAsync<ApprovalEnvelope>(HttpMethod.Post, path, token, new { note }, DefaultTimeout, ct);
        return env.Approval;
    }

    private async Task<T> SendAsync<T>(HttpMethod method, string path, string? token, object? body,
        TimeSpan timeout, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, path);
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null) request.Content = JsonContent.Create(body, body.GetType());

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
                    err?.Error ?? $"The server answered {http}.", err?.OwnerAction ?? "");
            }
            try
            {
                return JsonSerializer.Deserialize<T>(text, Json)
                    ?? throw new ApiException(200, "bad_response", "The server sent an empty answer.");
            }
            catch (JsonException)
            {
                throw new ApiException(200, "bad_response", "The server sent an answer this app cannot read.");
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
