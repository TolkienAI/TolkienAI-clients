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
public sealed partial class ApiClient : IDisposable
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

    /// <summary>
    /// Requests a short-lived one-time pairing code so another device (such as a phone) can pair via QR code.
    /// Against a service that has not exposed POST /api/v1/pair/code yet, throws ApiException (IsMissingEndpoint).
    /// </summary>
    public Task<PairCodeResult> RequestPairCodeAsync(string token, string deviceName, CancellationToken ct = default) =>
        SendAsync<PairCodeResult>(HttpMethod.Post, "/api/v1/pair/code", token,
            new { name = string.IsNullOrWhiteSpace(deviceName) ? "Phone" : deviceName.Trim() }, DefaultTimeout, ct);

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
    /// <paramref name="privateMode"/> is the Q&amp;A-only switch (section 10.10): the brain gets this message
    /// alone — no system prompt, history, notes or tools — and the exchange is not kept.
    /// </summary>
    public Task<ChatReply> ChatAsync(string token, string sessionId, string text, string? brain = null,
        bool confirmWarning = false, bool privateMode = false, string? reasoningLevel = null, bool? fastMode = null,
        IReadOnlyList<ChatAttachment>? attachments = null, CancellationToken ct = default)
    {
        var body = new Dictionary<string, object> { ["session_id"] = sessionId, ["text"] = text };
        if (!string.IsNullOrEmpty(brain)) body["brain"] = brain;
        if (confirmWarning) body["confirm_warning"] = true;
        if (privateMode) body["private"] = true;
        if (ReasoningLevels.Normalize(reasoningLevel) is { } rl) body["reasoning_level"] = rl;
        if (fastMode is not null) body["fast_mode"] = fastMode.Value;
        if (attachments is { Count: > 0 }) body["attachments"] = attachments.Select(a => a.ToWireObject()).ToList();
        return SendAsync<ChatReply>(HttpMethod.Post, "/api/v1/chat", token, body, ChatTimeout, ct);
    }

    /// <summary>
    /// Persists a per-chat reasoning override and/or Fast mode toggle on the service when supported.
    /// Returns false cleanly on 404/405/501 so older services still get per-request fields on POST /api/v1/chat.
    /// </summary>
    public async Task<bool> SetSessionReasoningAsync(string token, string sessionId, string? reasoningLevel, bool? fastMode,
        CancellationToken ct = default)
    {
        var body = new Dictionary<string, object?>
        {
            ["reasoning_level"] = ReasoningLevels.Normalize(reasoningLevel),
        };
        if (fastMode is not null) body["fast_mode"] = fastMode.Value;
        try
        {
            await SendAsync<JsonElement>(HttpMethod.Put, $"/api/v1/sessions/{Uri.EscapeDataString(sessionId)}/reasoning",
                token, body, DefaultTimeout, ct);
            return true;
        }
        catch (ApiException e) when (e.HttpCode is 404 or 405 or 501)
        {
            return false;
        }
    }

    /// <summary>GET /api/v1/chat/history — also how a bot thread's messages are read (session id = thread id).</summary>
    public async Task<List<HistoryMessage>> HistoryAsync(string token, string sessionId, int limit = 100, CancellationToken ct = default)
    {
        var path = $"/api/v1/chat/history?session_id={Uri.EscapeDataString(sessionId)}&limit={limit}";
        return (await SendAsync<HistoryEnvelope>(HttpMethod.Get, path, token, null, DefaultTimeout, ct)).Messages;
    }

    // ---- The crew (section 7 of the served contract; service 0.5.0) ----

    /// <summary>
    /// Every bot, the chief first, plus how many approvals are waiting. A service older than 0.5.0 has no
    /// such endpoint (404): the answer is then the chief alone, with CrewAvailable false.
    /// </summary>
    public async Task<BotList> BotsAsync(string token, CancellationToken ct = default)
    {
        try
        {
            return await SendAsync<BotList>(HttpMethod.Get, "/api/v1/bots", token, null, DefaultTimeout, ct);
        }
        catch (ApiException e) when (e.HttpCode == 404)
        {
            return new BotList { Bots = { Bot.ChiefOnly() }, CrewAvailable = false };
        }
    }

    public Task<BotDetail> BotAsync(string token, string id, CancellationToken ct = default) =>
        SendAsync<BotDetail>(HttpMethod.Get, $"/api/v1/bots/{Uri.EscapeDataString(id)}", token, null, DefaultTimeout, ct);

    /// <summary>Create a bot. Only the name is required; the rest take the server's defaults.</summary>
    public async Task<Bot> CreateBotAsync(string token, BotFields fields, CancellationToken ct = default) =>
        (await SendAsync<BotEnvelope>(HttpMethod.Post, "/api/v1/bots", token, fields.ToBody(), DefaultTimeout, ct)).Bot;

    /// <summary>Change some of a bot's fields; only the non-null ones are sent. Returns the bot as it is now.</summary>
    public async Task<Bot> EditBotAsync(string token, string id, BotFields changes, CancellationToken ct = default) =>
        (await SendAsync<BotEnvelope>(HttpMethod.Patch, $"/api/v1/bots/{Uri.EscapeDataString(id)}", token, changes.ToBody(),
            DefaultTimeout, ct)).Bot;

    /// <summary>Delete a bot for good. The caller confirms with the owner first — see MainWindow.Menus.cs.</summary>
    public Task DeleteBotAsync(string token, string id, CancellationToken ct = default) =>
        SendAsync<JsonElement>(HttpMethod.Delete, $"/api/v1/bots/{Uri.EscapeDataString(id)}", token, null, DefaultTimeout, ct);

    /// <summary>
    /// Pause or resume one bot (POST /api/v1/bots/{id}/pause or /resume, with graceful PATCH /api/v1/bots/{id} fallback).
    /// Returns SupportedByService=false on 404/405/501 so clients can apply a local pause guard cleanly.
    /// </summary>
    public async Task<BotPauseResult> SetBotPausedAsync(string token, string botId, bool paused, CancellationToken ct = default)
    {
        var action = paused ? "pause" : "resume";
        try
        {
            var raw = await SendAsync<JsonElement>(HttpMethod.Post, $"/api/v1/bots/{Uri.EscapeDataString(botId)}/{action}",
                token, new Dictionary<string, object>(), DefaultTimeout, ct);
            var msg = raw.ValueKind == JsonValueKind.Object && raw.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(m.GetString())
                ? m.GetString()!
                : (paused ? "Bot paused." : "Bot resumed.");
            return new BotPauseResult(paused, msg, true);
        }
        catch (ApiException e) when (e.HttpCode is 404 or 405 or 501)
        {
            try
            {
                await SendAsync<JsonElement>(HttpMethod.Patch, $"/api/v1/bots/{Uri.EscapeDataString(botId)}",
                    token, new Dictionary<string, object> { ["paused"] = paused }, DefaultTimeout, ct);
                return new BotPauseResult(paused, paused ? "Bot paused." : "Bot resumed.", true);
            }
            catch (ApiException e2) when (e2.HttpCode is 400 or 404 or 405 or 501)
            {
                return new BotPauseResult(
                    paused,
                    paused
                        ? "Paused on this device (service does not persist bot pause yet)."
                        : "Resumed on this device.",
                    false);
            }
        }
    }

    /// <summary>
    /// Give a bot a task. <paramref name="sessionId"/> is the conversation the chief's report is written
    /// into; <paramref name="thread"/> continues one of that bot's threads; <paramref name="delegateToChief"/>
    /// (the chief only) lets the chief pick the bot by role match. The reply comes at once, before any brain is called.
    /// </summary>
    /// <summary>
    /// [STUB CONTRACT — Service #47] Subscribes to live SSE progress events for one task at
    /// GET /api/v1/tasks/{id}/events. Returns UnsupportedEndpoint cleanly on 404/405/501 so callers
    /// fall back to GET /api/v1/bots/{id} polling without errors.
    /// </summary>
    public async Task<TaskProgressStreamOutcome> StreamTaskProgressAsync(
        string token, string taskId, Action<TaskProgressEvent> onEvent, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/tasks/{Uri.EscapeDataString(taskId)}/events");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.Clear();
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        try
        {
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            var code = (int)response.StatusCode;
            if (code is 404 or 405 or 501) return TaskProgressStreamOutcome.UnsupportedEndpoint;
            if (!response.IsSuccessStatusCode) return TaskProgressStreamOutcome.Disconnected;
            var media = response.Content.Headers.ContentType?.MediaType ?? "";
            if (!media.Contains("event-stream", StringComparison.OrdinalIgnoreCase))
                return TaskProgressStreamOutcome.UnsupportedEndpoint;

            using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var reader = new StreamReader(stream);
            var block = new System.Text.StringBuilder();
            while (!ct.IsCancellationRequested)
            {
                var line = await reader.ReadLineAsync(ct);
                if (line is null) break;
                if (line.Length == 0)
                {
                    if (block.Length > 0)
                    {
                        var ev = TaskProgressEventParser.ParseSseBlock(block.ToString());
                        block.Clear();
                        if (ev is not null) onEvent(ev);
                    }
                    continue;
                }
                block.AppendLine(line);
            }
            if (block.Length > 0)
            {
                var ev = TaskProgressEventParser.ParseSseBlock(block.ToString());
                if (ev is not null) onEvent(ev);
            }
            return TaskProgressStreamOutcome.Completed;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { return TaskProgressStreamOutcome.Cancelled; }
        catch (HttpRequestException) { return TaskProgressStreamOutcome.Disconnected; }
    }

    /// <summary>Cancel a queued/active crew task (contract: POST /api/v1/tasks/{id}/cancel).</summary>
    public Task CancelTaskAsync(string token, string taskId, CancellationToken ct = default) =>
        SendAsync<JsonElement>(HttpMethod.Post, $"/api/v1/tasks/{Uri.EscapeDataString(taskId)}/cancel",
            token, new { }, DefaultTimeout, ct);

    /// <summary>
    /// Stop all running background jobs on the service via the live /stop slash command.
    /// Running crew tasks finish their current step; background jobs stop and their approvals are abandoned.
    /// </summary>
    public Task<ChatReply> StopBackgroundAsync(string token, string sessionId, CancellationToken ct = default) =>
        ChatAsync(token, sessionId, "/stop", ct: ct);

    public Task<TaskAssigned> AssignTaskAsync(string token, string botId, string text, string? sessionId = null,
        string? thread = null, bool delegateToChief = false, bool confirmWarning = false,
        string? reasoningLevel = null, bool? fastMode = null,
        IReadOnlyList<ChatAttachment>? attachments = null, CancellationToken ct = default)
    {
        var body = new Dictionary<string, object> { ["text"] = text };
        if (!string.IsNullOrEmpty(sessionId)) body["session_id"] = sessionId;
        if (!string.IsNullOrEmpty(thread)) body["thread"] = thread;
        if (delegateToChief) body["delegate"] = true;
        if (confirmWarning) body["confirm_warning"] = true;
        if (ReasoningLevels.Normalize(reasoningLevel) is { } rl) body["reasoning_level"] = rl;
        if (fastMode is not null) body["fast_mode"] = fastMode.Value;
        if (attachments is { Count: > 0 }) body["attachments"] = attachments.Select(a => a.ToWireObject()).ToList();
        return SendAsync<TaskAssigned>(HttpMethod.Post, $"/api/v1/bots/{Uri.EscapeDataString(botId)}/tasks", token, body,
            DefaultTimeout, ct);
    }

    /// <summary>Every pending approval across the whole crew: what the "To review" pill counts and opens.</summary>
    public async Task<List<Approval>> ReviewAsync(string token, CancellationToken ct = default) =>
        (await SendAsync<ReviewEnvelope>(HttpMethod.Get, "/api/v1/review", token, null, DefaultTimeout, ct)).Review;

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

    /// <summary>GET /api/v1/inbox: the owner's whole crew-wide inbox, already aggregated server-side.</summary>
    public async Task<InboxSnapshot> InboxAsync(string token, CancellationToken ct = default)
    {
        var env = await SendAsync<InboxEnvelope>(HttpMethod.Get, "/api/v1/inbox", token, null, DefaultTimeout, ct);
        return InboxBuilder.Build(env.NeedsYou, env.Working, env.ToReview, env.Routines);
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
