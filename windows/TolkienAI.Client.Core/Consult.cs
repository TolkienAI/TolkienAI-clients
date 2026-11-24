using System.Text.Json;

namespace TolkienAI.Client;

/// <summary>Consult-only: one question in, one answer back. No task is created and the client never polls.</summary>
public sealed record ConsultResult(string Advice, string? BotName = null);

/// <summary>
/// Pulls the advice text out of POST /api/v1/bots/{id}/consult's response. The service response shape for
/// this new endpoint isn't in docs/API-CONTRACT.md yet (Lin built it in parallel), so this reads whichever
/// of a few likely field names ("advice", "reply", "answer", "message") the service actually used, the same
/// tolerant style RunRoutineAsync already uses for /routines/{id}/run.
/// </summary>
public static class Consult
{
    private static readonly string[] AdviceFields = { "advice", "reply", "answer", "message", "text" };

    public static ConsultResult FromResponse(JsonElement raw)
    {
        if (raw.ValueKind != JsonValueKind.Object)
            return new ConsultResult("The bot sent no advice.");

        foreach (var field in AdviceFields)
        {
            if (raw.TryGetProperty(field, out var v) && v.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString()))
                return new ConsultResult(v.GetString()!.Trim(), BotNameFrom(raw));
        }
        return new ConsultResult("The bot sent no advice.", BotNameFrom(raw));
    }

    private static string? BotNameFrom(JsonElement raw) =>
        raw.TryGetProperty("bot", out var b) && b.ValueKind == JsonValueKind.String ? b.GetString() : null;
}
