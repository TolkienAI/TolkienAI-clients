using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

public static class WalkthroughTests
{
    public static async Task RunAsync(T t)
    {
        Console.WriteLine("--- the first-run walkthrough contract (canned)");
        var canned = new Canned()
            .On("GET /api/v1/settings/walkthrough", 200, """{"completed":false,"tools_enabled":false}""")
            .On("PUT /api/v1/settings/walkthrough", 200, """{"completed":true,"tools_enabled":true}""");
        using var api = new ApiClient("https://example.ts.net:8443", canned);

        var before = await api.WalkthroughAsync("TOK");
        t.Equal("a fresh walkthrough keeps tools off", (false, false), (before.Completed, before.ToolsEnabled));
        t.Equal("the walkthrough state is read from its service setting", ("GET", "/api/v1/settings/walkthrough", "Bearer TOK"),
            (canned.Seen[^1].Method, canned.Seen[^1].PathAndQuery, canned.Seen[^1].Auth));

        var after = await api.CompleteWalkthroughAsync("TOK");
        t.Equal("finishing records completion and turns tools on together", (true, true), (after.Completed, after.ToolsEnabled));
        t.Equal("the completion uses the walkthrough contract", """{"completed":true,"tools_enabled":true}""", canned.Seen[^1].Body);
        t.Check("the service receives a complete JSON body", canned.Seen[^1].Length > 0);
    }
}
