using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TolkienAI.Client;

/// <summary>
/// Plain-words rules and helpers for single-machine First-Run Setup:
///   - Never show raw IP addresses, port numbers, terminal commands, file paths, or HTTP/API error codes.
///   - Curated cloud provider cards and local Ollama model discovery.
/// </summary>
public sealed record FirstRunProviderOption(
    string Id,
    string Name,
    string Subtitle,
    string KeyHint,
    string ConsoleUrl,
    string ConsoleButtonText);

public sealed record OllamaDetectionResult(
    bool IsRunning,
    bool IsInstalledOnPc,
    IReadOnlyList<string> Models,
    string PlainStatus);

public static class FirstRunCatalog
{
    public static readonly IReadOnlyList<FirstRunProviderOption> CloudProviders = new[]
    {
        new FirstRunProviderOption(
            "gemini",
            "Google Gemini",
            "Free starter key available from Google AI Studio.",
            "Paste your Google AI Studio key",
            "https://aistudio.google.com/apikey",
            "Get a free Gemini key"),
        new FirstRunProviderOption(
            "openai",
            "OpenAI (ChatGPT)",
            "Uses an OpenAI platform key.",
            "Paste your OpenAI secret key",
            "https://platform.openai.com/api-keys",
            "Open OpenAI keys page"),
        new FirstRunProviderOption(
            "anthropic",
            "Anthropic (Claude)",
            "Uses an Anthropic Console key.",
            "Paste your Anthropic secret key",
            "https://console.anthropic.com/settings/keys",
            "Open Anthropic keys page"),
        new FirstRunProviderOption(
            "groq",
            "Groq",
            "Fast cloud replies with a developer tier.",
            "Paste your Groq key",
            "https://console.groq.com/keys",
            "Open Groq keys page"),
        new FirstRunProviderOption(
            "openrouter",
            "OpenRouter",
            "One key for many open and frontier models.",
            "Paste your OpenRouter key",
            "https://openrouter.ai/keys",
            "Open OpenRouter keys page"),
        new FirstRunProviderOption(
            "deepseek",
            "DeepSeek",
            "Uses a DeepSeek platform key.",
            "Paste your DeepSeek key",
            "https://platform.deepseek.com/api_keys",
            "Open DeepSeek keys page"),
        new FirstRunProviderOption(
            "grok",
            "xAI (Grok)",
            "Uses an xAI Console key.",
            "Paste your xAI key",
            "https://console.x.ai/",
            "Open xAI Console"),
    };
}

public static class PlainWordsSanitizer
{
    private static readonly Regex Ipv4Regex = new(@"\b(?:\d{1,3}\.){3}\d{1,3}(?::\d{1,5})?\b", RegexOptions.Compiled);
    private static readonly Regex Ipv6LoopbackRegex = new(@"\[?::1\]?(?::\d{1,5})?", RegexOptions.Compiled);
    private static readonly Regex HostPortRegex = new(@"\b(?:https?://)?(?:localhost|[a-z0-9.-]+\.ts\.net)(?::\d{1,5})?/?\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex HttpStatusRegex = new(@"\bHTTP\s+\d{3}\b|\bstatus\s+code\s+\d{3}\b|\berror\s+\d{3}\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex CliCommandRegex = new(@"(?-i:`?tolkienai\s+(?:pair|login|service|serve|brains|status|nodes|unpair|approve|deny|audit|secure-secrets|vault-migrate|connect|test-chat)\b[^\r\n`]*`?)|\b(?:powershell|cmd\.exe|winget|systemctl|pip\s+install|chmod\s+600|mode\s+600)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex SnakeCodeRegex = new(@"\b(?:bad_address|bad_request|bad_response|not_found|rate_limited|internal_error|unauthorized|forbidden|no_vault|wrong_passphrase|needs_confirmation|sign_in_required)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex FileRefRegex = new(@"(?:~|\$env:USERPROFILE|%USERPROFILE%|[A-Za-z]:\\[^\s,.)]+)[^\s,.)]*|\b(?:secrets\.env|config\.json)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>True if the string still contains raw IPs, terminal commands, file paths, or error codes.</summary>
    public static bool ContainsTechnicalJargon(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        return Ipv4Regex.IsMatch(text)
            || Ipv6LoopbackRegex.IsMatch(text)
            || HttpStatusRegex.IsMatch(text)
            || CliCommandRegex.IsMatch(text)
            || SnakeCodeRegex.IsMatch(text)
            || text.Contains("create=true", StringComparison.OrdinalIgnoreCase)
            || text.Contains("secrets.env", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Converts any exception or raw service message into warm, plain words with zero technical codes or IPs.</summary>
    public static string FriendlyMessage(Exception ex)
    {
        if (ex is ApiException api)
        {
            if (api.Code == "wrong_passphrase" || api.Message.Contains("passphrase", StringComparison.OrdinalIgnoreCase))
                return "That passphrase did not unlock your vault. Double-check it and try again.";
            if (api.Code == "rate_limited" || api.HttpCode == 429)
                return "Too many attempts in a short time. Wait a moment and try again.";
            if (api.Code == "unauthorized" || api.HttpCode is 401 or 403)
                return "That key or code was not accepted. Check that you copied the full value and try again.";
            if (api.HttpCode == 0 || api.Code == "unreachable")
                return "TolkienAI is still waking up on this computer. Give it a few seconds and try again.";
            return CleanText(api.Message, "Something did not go through yet. Please try again in a moment.");
        }

        if (ex is HttpRequestException or TaskCanceledException)
            return "TolkienAI is still starting up on this computer. Wait a moment and try again.";

        return CleanText(ex.Message, "Something unexpected happened. Please try again.");
    }

    public static string CleanText(string? raw, string fallback = "Please check your selection and try again.")
    {
        if (string.IsNullOrWhiteSpace(raw)) return fallback;
        var text = VaultErrorSanitizer.Clean(raw);
        text = BrainStatusSanitizer.Sanitize(text);
        if (text.Contains("rejected the key", StringComparison.OrdinalIgnoreCase))
            return "That provider did not accept the key. Make sure you copied the whole key and try again.";
        if (text.Contains("wrong, already used or expired", StringComparison.OrdinalIgnoreCase))
            return "That one-time pairing code has expired or was already used. Generate a fresh code and try again.";
        if (text.Contains("Unexpected error:", StringComparison.OrdinalIgnoreCase))
            return fallback;

        text = CliCommandRegex.Replace(text, "");
        text = Ipv4Regex.Replace(text, "this computer");
        text = Ipv6LoopbackRegex.Replace(text, "this computer");
        text = HostPortRegex.Replace(text, "this computer");
        text = HttpStatusRegex.Replace(text, "");
        text = SnakeCodeRegex.Replace(text, "");
        text = FileRefRegex.Replace(text, "your settings");
        text = Regex.Replace(text, @"\(\s*\)", "");
        text = Regex.Replace(text, @"\s{2,}", " ").Trim(' ', '·', '-', ':', ';', ',');
        return text.Length >= 8 && !ContainsTechnicalJargon(text) ? text : fallback;
    }
}

public static class OllamaClientProber
{
    public static Uri DefaultTagsUri() => new UriBuilder("http", "localhost", 11434, "/api/tags").Uri;

    public static IReadOnlyList<string> ParseModelNames(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return Array.Empty<string>();
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("models", out var arr) || arr.ValueKind != JsonValueKind.Array)
                return Array.Empty<string>();
            var names = new List<string>();
            foreach (var item in arr.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Object
                    && item.TryGetProperty("name", out var n)
                    && n.ValueKind == JsonValueKind.String
                    && !string.IsNullOrWhiteSpace(n.GetString()))
                {
                    var name = n.GetString()!.Trim();
                    if (!names.Contains(name, StringComparer.OrdinalIgnoreCase))
                        names.Add(name);
                }
            }
            return names;
        }
        catch (JsonException)
        {
            return Array.Empty<string>();
        }
    }

    public static async Task<OllamaDetectionResult> ProbeAsync(
        bool installedOnPc,
        HttpMessageHandler? handler = null,
        CancellationToken ct = default)
    {
        using var http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        http.Timeout = TimeSpan.FromSeconds(3);
        try
        {
            using var resp = await http.GetAsync(DefaultTagsUri(), ct);
            if (!resp.IsSuccessStatusCode)
            {
                return new OllamaDetectionResult(
                    false,
                    installedOnPc,
                    Array.Empty<string>(),
                    installedOnPc
                        ? "Ollama is installed on this computer, but it is not ready yet. Start Ollama and click Check again."
                        : "Ollama was not found running on this computer yet.");
            }
            var body = await resp.Content.ReadAsStringAsync(ct);
            var models = ParseModelNames(body);
            if (models.Count == 0)
            {
                return new OllamaDetectionResult(
                    true,
                    true,
                    models,
                    "Ollama is running on this computer, and needs one model downloaded in the Ollama app before it can answer.");
            }
            return new OllamaDetectionResult(
                true,
                true,
                models,
                models.Count == 1
                    ? $"Ollama is running on this computer with 1 local model ready ({models[0]})."
                    : $"Ollama is running on this computer with {models.Count} local models ready.");
        }
        catch (Exception)
        {
            return new OllamaDetectionResult(
                false,
                installedOnPc,
                Array.Empty<string>(),
                installedOnPc
                    ? "Ollama is installed on this computer, and is currently asleep. Click Start Ollama below to wake it up."
                    : "Ollama is not installed on this computer yet. Download it from ollama.com if you want a free local model with no account.");
        }
    }
}
