using System.Text.Json.Serialization;

namespace TolkienAI.Client;

public sealed class ChatHit
{
    [JsonPropertyName("session_id")] public string SessionId { get; set; } = "";
    [JsonPropertyName("title")] public string? Title { get; set; }
    [JsonPropertyName("snippet")] public string? Snippet { get; set; }
    [JsonPropertyName("bot")] public string? Bot { get; set; }
}

public sealed partial class ApiClient
{
    private sealed class ChatSearchEnvelope
    {
        [JsonPropertyName("hits")] public List<ChatHit> Hits { get; set; } = new();
    }

    public async Task<List<ChatHit>> SearchChatsAsync(string token, string query, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(query)) return new();
        var path = "/api/v1/chat/search?q=" + Uri.EscapeDataString(query.Trim());
        var response = await SendAsync<ChatSearchEnvelope>(HttpMethod.Get, path, token, null, DefaultTimeout, ct);
        return response.Hits.Where(hit => !string.IsNullOrWhiteSpace(hit.SessionId)).ToList();
    }
}
