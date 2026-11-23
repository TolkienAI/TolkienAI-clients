using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace TolkienAI.Client;

/// <summary>
/// Free local or keyless voice engine descriptor (§2 Voice UI — free engines only:
/// zero spending, zero signups, zero API keys).
/// </summary>
public sealed record FreeVoiceEngine(
    string Id,
    string Title,
    string Kind,
    string CostNote,
    string Summary,
    string? CommandName,
    bool BuiltIn);

public static class FreeVoiceCatalog
{
    public const string DefaultTtsId = "windows_sapi";
    public const string DefaultSttId = "windows_dictation";

    public static IReadOnlyList<FreeVoiceEngine> TtsEngines { get; } = new[]
    {
        new FreeVoiceEngine(
            "windows_sapi",
            "Windows Built-in (SAPI)",
            "tts",
            "Free · built into Windows",
            "Works immediately offline with installed Windows voices — no signup or key needed.",
            null,
            BuiltIn: true),
        new FreeVoiceEngine(
            "edge_tts",
            "Edge TTS (free CLI)",
            "tts",
            "Free · no API key",
            "Uses the free edge-tts CLI when installed on PATH; falls back to Windows Built-in if absent.",
            "edge-tts",
            BuiltIn: false),
        new FreeVoiceEngine(
            "piper",
            "Piper (offline neural)",
            "tts",
            "Free · open-source offline",
            "Fast local neural speech via the piper binary on PATH; falls back to Windows Built-in if absent.",
            "piper",
            BuiltIn: false),
        new FreeVoiceEngine(
            "kokoro",
            "Kokoro (offline neural)",
            "tts",
            "Free · open-source offline",
            "Local open-weights Kokoro speech via kokoro-tts on PATH; falls back to Windows Built-in if absent.",
            "kokoro-tts",
            BuiltIn: false),
    };

    public static IReadOnlyList<FreeVoiceEngine> SttEngines { get; } = new[]
    {
        new FreeVoiceEngine(
            "windows_dictation",
            "Windows Dictation (Win+H)",
            "stt",
            "Free · built into Windows",
            "Focuses the message box and opens Windows' built-in voice typing (Win+H).",
            null,
            BuiltIn: true),
        new FreeVoiceEngine(
            "whisper_local",
            "Local Whisper CLI",
            "stt",
            "Free · open-source offline",
            "Uses a local whisper-cli / whisper binary on PATH when installed.",
            "whisper-cli",
            BuiltIn: false),
    };

    public static FreeVoiceEngine ResolveTts(string? id) =>
        TtsEngines.FirstOrDefault(e => string.Equals(e.Id, id, StringComparison.OrdinalIgnoreCase))
        ?? TtsEngines[0];

    public static FreeVoiceEngine ResolveStt(string? id) =>
        SttEngines.FirstOrDefault(e => string.Equals(e.Id, id, StringComparison.OrdinalIgnoreCase))
        ?? SttEngines[0];

    public static bool IsInstalled(FreeVoiceEngine engine, Func<string, bool>? commandProbe = null)
    {
        if (engine.BuiltIn) return true;
        if (string.IsNullOrWhiteSpace(engine.CommandName)) return false;
        return (commandProbe ?? FindExecutableOnPath)(engine.CommandName);
    }

    /// <summary>Shape-distinct availability badge (never color alone).</summary>
    public static string StatusBadge(bool installed) => installed ? "✓ Ready" : "○ Not installed";

    /// <summary>Safe PATH lookup that never spawns any external process.</summary>
    public static bool FindExecutableOnPath(string commandName)
    {
        if (string.IsNullOrWhiteSpace(commandName)) return false;
        var pathVar = Environment.GetEnvironmentVariable("PATH") ?? "";
        var exts = OperatingSystem.IsWindows()
            ? (Environment.GetEnvironmentVariable("PATHEXT") ?? ".EXE;.CMD;.BAT").Split(';', StringSplitOptions.RemoveEmptyEntries)
            : new[] { "" };
        foreach (var rawDir in pathVar.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var dir = rawDir.Trim().Trim('"');
            if (dir.Length == 0) continue;
            try
            {
                if (File.Exists(Path.Combine(dir, commandName))) return true;
                foreach (var ext in exts)
                {
                    if (ext.Length > 0 && File.Exists(Path.Combine(dir, commandName + ext)))
                        return true;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
        }
        return false;
    }

    private static readonly Regex FencedCode = new(@"```[\s\S]*?```", RegexOptions.Compiled);
    private static readonly Regex MarkdownLink = new(@"\[([^\]]+)\]\([^\)]+\)", RegexOptions.Compiled);
    private static readonly Regex InlineMarkup = new(@"[`*_~#>]+", RegexOptions.Compiled);
    private static readonly Regex MultiSpace = new(@"\s+", RegexOptions.Compiled);

    /// <summary>Cleans markdown into natural spoken text and bounds length for SAPI/local TTS.</summary>
    public static string StripForSpeech(string? text, int maxChars = 1200)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var clean = FencedCode.Replace(text, " (code block omitted) ");
        clean = MarkdownLink.Replace(clean, "$1");
        clean = InlineMarkup.Replace(clean, "");
        clean = MultiSpace.Replace(clean, " ").Trim();
        if (clean.Length > maxChars) clean = clean[..maxChars].TrimEnd() + "…";
        return clean;
    }
}
