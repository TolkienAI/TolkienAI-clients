using System.Text.Json;
using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

public static class PauseBotTests
{
    public static async Task RunAsync(T t)
    {
        // Bot.IsPaused parses both paused:true and status:"paused"
        var b1 = JsonSerializer.Deserialize<Bot>("""{"id":"wren","name":"Wren","paused":true,"status":"idle"}""")!;
        var b2 = JsonSerializer.Deserialize<Bot>("""{"id":"sage","name":"Sage","paused":false,"status":"paused"}""")!;
        var b3 = JsonSerializer.Deserialize<Bot>("""{"id":"echo","name":"Echo","paused":false,"status":"idle"}""")!;
        t.Check("pause: Bot.IsPaused true when paused=true", b1.IsPaused);
        t.Check("pause: Bot.IsPaused true when status=paused", b2.IsPaused);
        t.Check("pause: Bot.IsPaused false when active", !b3.IsPaused);

        // SetBotPausedAsync primary endpoint + PATCH fallback + 404 degradation
        var canned = new Canned()
            .On("POST /api/v1/bots/wren/pause", 200, """{"ok":true,"message":"Wren paused"}""")
            .On("POST /api/v1/bots/wren/resume", 200, """{"ok":true,"message":"Wren resumed"}""")
            .On("PATCH /api/v1/bots/sage", 200, """{"bot":{"id":"sage","paused":true}}""")
            .On("GET /api/v1/review", 200, """{"review":[]}""")
            .On("GET /api/v1/approvals", 200, """{"approvals":[]}""")
            .On("GET /api/v1/bots", 200, """{"bots":[{"id":"chief","name":"TolkienAI","is_chief":true,"status":"idle"},{"id":"oldbot","name":"OldBot","is_chief":false,"status":"idle"}],"review_count":0}""");
        using var api = new ApiClient("http://100.64.0.1:8787", canned);

        var p1 = await api.SetBotPausedAsync("tok", "wren", true);
        t.Check("pause: POST /pause succeeds", p1.Paused && p1.SupportedByService && p1.Message == "Wren paused");
        var r1 = await api.SetBotPausedAsync("tok", "wren", false);
        t.Check("pause: POST /resume succeeds", !r1.Paused && r1.SupportedByService && r1.Message == "Wren resumed");

        var p2 = await api.SetBotPausedAsync("tok", "sage", true);
        t.Check("pause: PATCH fallback succeeds when POST /pause 404s", p2.Paused && p2.SupportedByService);

        var p3 = await api.SetBotPausedAsync("tok", "oldbot", true);
        t.Check("pause: degrades cleanly to local pause when both POST and PATCH 404", p3.Paused && !p3.SupportedByService);

        // CrewSession local pause guard blocks task dispatch until resumed
        var session = new CrewSession(api, () => "tok", "win-1");
        await session.RefreshTeamAsync();
        await session.SetBotPausedAsync("oldbot", true);
        t.Check("pause: CrewSession marks oldbot paused locally", session.IsBotPaused("oldbot"));
        var blocked = false;
        try
        {
            await session.NewTaskAsync("oldbot", "do work");
        }
        catch (ApiException ex) when (ex.Code == "bot_paused")
        {
            blocked = true;
        }
        t.Check("pause: CrewSession blocks new task while bot is paused", blocked);

        await session.SetBotPausedAsync("oldbot", false);
        t.Check("pause: CrewSession clears pause on resume", !session.IsBotPaused("oldbot"));
    }
}
