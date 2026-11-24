using System.Text.Json;
using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

public static class ConsultTests
{
    public static async Task RunAsync(T t)
    {
        // Pure parsing
        t.Equal("consult: reads advice field", "Ask Lin about the schema first.",
            Consult.FromResponse(JsonDocument.Parse("""{"advice":"Ask Lin about the schema first."}""").RootElement).Advice);
        t.Equal("consult: falls back to reply field", "Try the other branch.",
            Consult.FromResponse(JsonDocument.Parse("""{"reply":"Try the other branch."}""").RootElement).Advice);
        t.Equal("consult: reads bot name alongside advice", "Lin",
            Consult.FromResponse(JsonDocument.Parse("""{"advice":"ok","bot":"Lin"}""").RootElement).BotName!);
        t.Equal("consult: empty object reads as no advice", "The bot sent no advice.",
            Consult.FromResponse(JsonDocument.Parse("{}").RootElement).Advice);
        t.Equal("consult: blank advice string falls through to no-advice message", "The bot sent no advice.",
            Consult.FromResponse(JsonDocument.Parse("""{"advice":"   "}""").RootElement).Advice);

        // Wired through the API client against a canned response
        var canned = new Canned()
            .On("POST /api/v1/bots/lin/consult", 200, """{"advice":"Keep the field names snake_case.","bot":"Lin"}""");
        using var api = new ApiClient("http://100.64.0.1:8787", canned);
        var res = await api.ConsultBotAsync("tok", "lin", "What casing for new fields?");
        t.Equal("consult: ConsultBotAsync parses advice", "Keep the field names snake_case.", res.Advice);
        t.Equal("consult: ConsultBotAsync parses bot name", "Lin", res.BotName!);
    }
}
