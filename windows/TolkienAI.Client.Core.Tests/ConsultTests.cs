using System.Text.Json;
using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

public static class ConsultTests
{
    public static async Task RunAsync(T t)
    {
        // Pure parsing — matches the service's real shape: {"ok":true,"consulted":{"name":...,"answer":...}}
        t.Equal("consult: reads answer field under consulted", "Ask Lin about the schema first.",
            Consult.FromResponse(JsonDocument.Parse("""{"ok":true,"consulted":{"answer":"Ask Lin about the schema first."}}""").RootElement).Advice);
        t.Equal("consult: reads bot name alongside answer", "Lin",
            Consult.FromResponse(JsonDocument.Parse("""{"ok":true,"consulted":{"name":"Lin","answer":"ok"}}""").RootElement).BotName!);
        t.Equal("consult: empty object reads as no advice", "The bot sent no advice.",
            Consult.FromResponse(JsonDocument.Parse("{}").RootElement).Advice);
        t.Equal("consult: blank answer string falls through to no-advice message", "The bot sent no advice.",
            Consult.FromResponse(JsonDocument.Parse("""{"ok":true,"consulted":{"answer":"   "}}""").RootElement).Advice);

        // Wired through the API client against a canned response shaped like the real service
        var canned = new Canned()
            .On("POST /api/v1/bots/lin/consult", 200, """{"ok":true,"consulted":{"name":"Lin","answer":"Keep the field names snake_case."}}""");
        using var api = new ApiClient("http://100.64.0.1:8787", canned);
        var res = await api.ConsultBotAsync("tok", "lin", "What casing for new fields?");
        t.Equal("consult: ConsultBotAsync parses advice", "Keep the field names snake_case.", res.Advice);
        t.Equal("consult: ConsultBotAsync parses bot name", "Lin", res.BotName!);
    }
}
