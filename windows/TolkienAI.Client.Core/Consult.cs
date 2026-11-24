using System.Text.Json;

namespace TolkienAI.Client;

/// <summary>Consult-only: one question in, one answer back. No task is created and the client never polls.</summary>
public sealed record ConsultResult(string Advice, string? BotName = null);

/// <summary>
/// Pulls the advice text out of POST /api/v1/bots/{id}/consult's response:
/// {"ok":true,"consulted":{"name":"...","answer":"..."}}.
/// </summary>
public static class Consult
{
    private static readonly string[] AdviceFields = { "answer", "advice", "reply", "message", "text" };

    public static ConsultResult FromResponse(JsonElement raw)
    {
        if (raw.ValueKind != JsonValueKind.Object)
            return new ConsultResult("The bot sent no advice.");

        var consulted = raw.TryGetProperty("consulted", out var c) && c.ValueKind == JsonValueKind.Object ? c : raw;

        foreach (var field in AdviceFields)
        {
            if (consulted.TryGetProperty(field, out var v) && v.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString()))
                return new ConsultResult(v.GetString()!.Trim(), BotNameFrom(consulted));
        }
        return new ConsultResult("The bot sent no advice.", BotNameFrom(consulted));
    }

    private static string? BotNameFrom(JsonElement obj) =>
        obj.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() :
        obj.TryGetProperty("bot", out var b) && b.ValueKind == JsonValueKind.String ? b.GetString() : null;
}
