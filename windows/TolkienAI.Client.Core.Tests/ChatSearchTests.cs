using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

internal static class ChatSearchTests
{
    public static async Task RunAsync(T t)
    {
        var handler = new Canned().On("GET /api/v1/chat/search", 200,
            """{"hits":[{"session_id":"web","snippet":"A & B","bot":null},{"title":"missing id"}]}""");
        using var api = new ApiClient("https://example.ts.net", handler);
        var hits = await api.SearchChatsAsync("TEST", " A & B ");
        t.Equal("search encodes the term", "/api/v1/chat/search?q=A%20%26%20B", handler.Seen.Single().PathAndQuery);
        t.Equal("search authenticates", "Bearer TEST", handler.Seen.Single().Auth);
        t.Check("search retains the real destination with no bot", hits is [{ SessionId: "web", Bot: null }]);
        handler.On("GET /api/v1/chat/search", 200, """{"hits":[]}""");
        t.Equal("empty result list", 0, (await api.SearchChatsAsync("TEST", "missing")).Count);
        await api.SearchChatsAsync("TEST", " ");
        t.Equal("blank query skips request", 2, handler.Seen.Count);
    }
}
