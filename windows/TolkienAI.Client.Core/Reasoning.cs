using System.Text.Json;

namespace TolkienAI.Client;

/// <summary>
/// Plain-English description of one reasoning level (checklist §0).
/// Every client explains what each level is, when to use it, and when NOT to use it in-app.
/// </summary>
public sealed record ReasoningLevelInfo(
    string Id,
    string Title,
    string ShortLabel,
    string WhatItIs,
    string WhenToUse,
    string WhenNotToUse,
    bool IsDefault = false);

/// <summary>
/// Canonical reasoning-level catalog, normalization, and formatting rules shared by Windows Core
/// and kept in lockstep with Android (<c>ai.tolkien.client.api.ReasoningLevels</c>).
/// </summary>
public static class ReasoningLevels
{
    public const string Off = "off";
    public const string Low = "low";
    public const string Medium = "medium";
    public const string High = "high";
    public const string Max = "max";

    public const string DefaultId = Medium;

    public const string FastModeTitle = "Fast mode";
    public const string FastModeDescription =
        "Priority speed processing where the provider offers it. Separate from reasoning depth.";

    public static readonly IReadOnlyList<ReasoningLevelInfo> All = new[]
    {
        new ReasoningLevelInfo(
            Id: Off,
            Title: "Off / None",
            ShortLabel: "Off",
            WhatItIs: "No extra thinking — answers right away.",
            WhenToUse: "Quick lookups, simple facts, casual chit-chat.",
            WhenNotToUse: "Anything multi-step, coding, or careful reasoning."),
        new ReasoningLevelInfo(
            Id: Low,
            Title: "Low",
            ShortLabel: "Low",
            WhatItIs: "Light thinking — fast, concise reasoning.",
            WhenToUse: "Simple edits, short answers, quick rewrites.",
            WhenNotToUse: "Debugging, complex planning, or subtle tradeoffs."),
        new ReasoningLevelInfo(
            Id: Medium,
            Title: "Medium (default)",
            ShortLabel: "Medium",
            WhatItIs: "Balanced thinking — solid quality without long waits.",
            WhenToUse: "Most everyday work, writing, and ordinary tasks.",
            WhenNotToUse: "Speed/cost-critical bursts or the hardest problems.",
            IsDefault: true),
        new ReasoningLevelInfo(
            Id: High,
            Title: "High",
            ShortLabel: "High",
            WhatItIs: "Deep thinking — thorough step-by-step analysis.",
            WhenToUse: "Code, architecture, detailed analysis, and plans.",
            WhenNotToUse: "Simple chat — slower and costs more tokens."),
        new ReasoningLevelInfo(
            Id: Max,
            Title: "Max",
            ShortLabel: "Max",
            WhatItIs: "Deepest thinking — maximum effort and verification passes.",
            WhenToUse: "Hardest problems, security audits, critical decisions.",
            WhenNotToUse: "Routine work — slowest and priciest."),
    };

    /// <summary>
    /// Normalizes a raw reasoning level string to one of <c>off | low | medium | high | max</c>,
    /// or returns null if blank or unrecognized. Accepts common aliases (<c>none</c> → <c>off</c>,
    /// <c>minimal</c> → <c>low</c>, <c>xhigh</c>/<c>ultra</c> → <c>max</c>).
    /// </summary>
    public static string? Normalize(string? raw)
    {
        var s = (raw ?? "").Trim().ToLowerInvariant();
        return s switch
        {
            "" => null,
            "off" or "none" or "0" => Off,
            "low" or "minimal" => Low,
            "medium" or "med" or "default" => Medium,
            "high" => High,
            "max" or "xhigh" or "ultra" => Max,
            _ => null,
        };
    }

    public static string NormalizeOrDefault(string? raw) => Normalize(raw) ?? DefaultId;

    public static ReasoningLevelInfo Info(string? id)
    {
        var norm = NormalizeOrDefault(id);
        return All.First(l => l.Id == norm);
    }

    /// <summary>
    /// Resolves the active level for a chat: an explicit per-chat override beats the bot's default;
    /// when no override is set, the bot's default (or Medium) applies.
    /// </summary>
    public static (string LevelId, bool IsOverride) Effective(string? chatOverride, string? botDefault)
    {
        var over = Normalize(chatOverride);
        if (over is not null) return (over, true);
        return (NormalizeOrDefault(botDefault), false);
    }

    /// <summary>Compact label for the chat header / strip chip (e.g. "Reasoning: Medium", "Reasoning: High · Fast").</summary>
    public static string FormatChip(string? chatOverride, string? botDefault, bool fastMode)
    {
        var (levelId, isOverride) = Effective(chatOverride, botDefault);
        var info = Info(levelId);
        var parts = new List<string> { "Reasoning: " + info.ShortLabel };
        if (isOverride) parts.Add("chat");
        if (fastMode) parts.Add("Fast");
        return string.Join(" · ", parts);
    }

    /// <summary>Extracts a reasoning level from an arbitrary JSON object (tolerates reasoning_level / reasoning_effort / effort).</summary>
    public static string? FromJson(JsonElement el)
    {
        if (el.ValueKind != JsonValueKind.Object) return null;
        foreach (var key in new[] { "reasoning_level", "reasoning_effort", "effort", "reasoning" })
        {
            if (el.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String)
            {
                var norm = Normalize(v.GetString());
                if (norm is not null) return norm;
            }
        }
        return null;
    }
}
