using System.Text.Json;
using System.Text.Json.Serialization;

namespace TolkienAI.Client;

// Sessions: thread close / reopen / delete. "Session" is the service's word for what this client calls a
// thread (CrewSession.OpenThreadAsync already passes a thread id to a parameter literally named sessionId —
// same id, no translation). Unlike Templates.cs, these shapes are NOT CONFIRMED against a running service —
// see docs/SESSIONS-API-ASSUMED.md. Readers are tolerant of the rest; if the service differs, change it here
// and in that doc only.

/// <summary>One thread, as the Closed view and the close/reopen calls see it.</summary>
public sealed class Session
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("bot_id")] public string BotId { get; set; } = "";
    [JsonPropertyName("bot_name")] public string BotName { get; set; } = "";
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    /// <summary>The thread's own status word (queued/running/waiting-review/done/failed/idle) — independent of <see cref="Closed"/>.</summary>
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("closed")] public bool Closed { get; set; }
    [JsonPropertyName("closed_at")] public string? ClosedAt { get; set; }
    [JsonPropertyName("created_at")] public string? CreatedAt { get; set; }
    [JsonPropertyName("updated_at")] public string? UpdatedAt { get; set; }
    [JsonPropertyName("task_count")] public int TaskCount { get; set; }
    [JsonPropertyName("preview")] public string? Preview { get; set; }
}

internal sealed class SessionsEnvelope { [JsonPropertyName("sessions")] public List<Session> Sessions { get; set; } = new(); }
internal sealed class SessionEnvelope { [JsonPropertyName("session")] public Session? Session { get; set; } }

public sealed partial class ApiClient
{
    private static string SessionPath(string id) => "/api/v1/sessions/" + Uri.EscapeDataString(id);

    /// <summary>Every thread the owner can see, open and (when <paramref name="includeClosed"/>) closed. Not scoped to one bot — callers filter by <see cref="Session.BotId"/>.</summary>
    public async Task<List<Session>> SessionsAsync(string token, bool includeClosed = false, CancellationToken ct = default)
    {
        var path = "/api/v1/sessions?include_closed=" + (includeClosed ? "true" : "false");
        return (await SendAsync<SessionsEnvelope>(HttpMethod.Get, path, token, null, DefaultTimeout, ct)).Sessions;
    }

    /// <summary>Close keeps history and is restorable with <see cref="ReopenSessionAsync"/> — it must never destroy anything.</summary>
    public async Task<Session> CloseSessionAsync(string token, string id, CancellationToken ct = default) =>
        (await SendAsync<SessionEnvelope>(HttpMethod.Post, SessionPath(id) + "/close", token, new Dictionary<string, object>(), DefaultTimeout, ct)).Session ?? new Session();

    public async Task<Session> ReopenSessionAsync(string token, string id, CancellationToken ct = default) =>
        (await SendAsync<SessionEnvelope>(HttpMethod.Post, SessionPath(id) + "/reopen", token, new Dictionary<string, object>(), DefaultTimeout, ct)).Session ?? new Session();

    /// <summary>Destroys the history for good. No body, nothing echoed back — the caller confirms with the owner before this ever runs.</summary>
    public Task DeleteSessionAsync(string token, string id, CancellationToken ct = default) =>
        SendAsync<JsonElement>(HttpMethod.Delete, SessionPath(id), token, null, DefaultTimeout, ct);
}
