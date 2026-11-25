using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace TolkienAI.Client;

/// <summary>
/// GET /api/v1/settings/keys: whether the vault exists, whether it is locked, and every provider it knows about.
/// Matches tolkienai/web/vault_routes.py ("keys", "other_secrets", "vault_exists", "vault_locked") while still
/// reading legacy/mock "providers" payloads.
/// </summary>
public sealed class VaultKeysResponse
{
    [JsonPropertyName("vault_exists")] public bool? VaultExists { get; set; }
    [JsonPropertyName("exists")] public bool? ExistsProp { get; set; }
    [JsonPropertyName("initialized")] public bool? InitializedProp { get; set; }
    [JsonPropertyName("vault_locked")] public bool VaultLocked { get; set; }
    [JsonPropertyName("locked")] public bool? LockedProp { get; set; }
    [JsonPropertyName("message")] public string? Message { get; set; }
    [JsonPropertyName("keys")] public List<VaultProviderKey> Keys { get; set; } = new();
    [JsonPropertyName("providers")] public List<VaultProviderKey> Providers { get; set; } = new();
    [JsonPropertyName("other_secrets")] public List<VaultOtherSecret> OtherSecrets { get; set; } = new();

    /// <summary>False when the service explicitly reports no vault has been created yet.</summary>
    [JsonIgnore]
    public bool Exists
    {
        get
        {
            if (VaultExists == false || ExistsProp == false || InitializedProp == false) return false;
            if (!string.IsNullOrWhiteSpace(Message) && (Message.Contains("no vault", StringComparison.OrdinalIgnoreCase) || Message.Contains("create=true", StringComparison.OrdinalIgnoreCase)))
                return false;
            return VaultExists ?? ExistsProp ?? InitializedProp ?? true;
        }
    }

    /// <summary>True when the vault is reported locked.</summary>
    [JsonIgnore] public bool IsLocked => LockedProp ?? VaultLocked;

    /// <summary>Unified provider key list from either "keys" (current service) or "providers" (legacy/mock).</summary>
    [JsonIgnore] public IReadOnlyList<VaultProviderKey> EffectiveProviders => Keys.Count > 0 ? Keys : Providers;
}

/// <summary>One provider row: never the real key, only whether one is set and its masked suffix.</summary>
public sealed class VaultProviderKey
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("label")] public string Label { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("configured")] public bool Configured { get; set; }
    [JsonPropertyName("masked")] public string? MaskedRaw { get; set; }
    [JsonPropertyName("source")] public string? Source { get; set; }
    [JsonPropertyName("locked")] public bool Locked { get; set; }

    [JsonIgnore] public string Masked => MaskedRaw ?? "";
}

/// <summary>A non-LLM secret stored in the vault (e.g. ELEVENLABS_API_KEY, FISHAUDIO_API_KEY).</summary>
public sealed class VaultOtherSecret
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("masked")] public string? MaskedRaw { get; set; }
    [JsonIgnore] public string Masked => MaskedRaw ?? "";
}

/// <summary>Plain-English per-provider setup guide for the API Keys (Vault) flow.</summary>
public sealed record ProviderGuide(
    string Id,
    string Label,
    string SecretName,
    string ConsoleUrl,
    string ConsoleLabel,
    string KeyHint,
    IReadOnlyList<string> Steps,
    bool SaveBySecretName = false);

public static class ProviderGuides
{
    private static readonly Dictionary<string, ProviderGuide> ById = new(StringComparer.OrdinalIgnoreCase)
    {
        ["anthropic"] = new("anthropic", "Anthropic (Claude)", "ANTHROPIC_API_KEY",
            "https://console.anthropic.com/settings/keys", "Open Anthropic Console", "sk-ant-...",
            new[] { "Sign in at console.anthropic.com and open API Keys.", "Create a new secret key and copy it once.", "Paste it below to store it encrypted in your vault." }),
        ["claude"] = new("claude", "Anthropic (Claude)", "ANTHROPIC_API_KEY",
            "https://console.anthropic.com/settings/keys", "Open Anthropic Console", "sk-ant-...",
            new[] { "Sign in at console.anthropic.com and open API Keys.", "Create a new secret key and copy it once.", "Paste it below to store it encrypted in your vault." }),
        ["openai"] = new("openai", "OpenAI (ChatGPT)", "OPENAI_API_KEY",
            "https://platform.openai.com/api-keys", "Open OpenAI API Keys", "sk-...",
            new[] { "Sign in at platform.openai.com and open API keys.", "Choose Create new secret key and copy it.", "Paste it below to store it encrypted in your vault." }),
        ["chatgpt"] = new("chatgpt", "OpenAI (ChatGPT)", "OPENAI_API_KEY",
            "https://platform.openai.com/api-keys", "Open OpenAI API Keys", "sk-...",
            new[] { "Sign in at platform.openai.com and open API keys.", "Choose Create new secret key and copy it.", "Paste it below to store it encrypted in your vault." }),
        ["gemini"] = new("gemini", "Google Gemini", "GEMINI_API_KEY",
            "https://aistudio.google.com/apikey", "Open Google AI Studio", "AIza...",
            new[] { "Sign in at aistudio.google.com and open Get API key.", "Create an API key in your Google project and copy it.", "Paste it below to store it encrypted in your vault." }),
        ["google"] = new("google", "Google Gemini", "GEMINI_API_KEY",
            "https://aistudio.google.com/apikey", "Open Google AI Studio", "AIza...",
            new[] { "Sign in at aistudio.google.com and open Get API key.", "Create an API key in your Google project and copy it.", "Paste it below to store it encrypted in your vault." }),
        ["openrouter"] = new("openrouter", "OpenRouter", "OPENROUTER_API_KEY",
            "https://openrouter.ai/keys", "Open OpenRouter Keys", "sk-or-...",
            new[] { "Sign in at openrouter.ai and open Keys.", "Create a key (optional credit limit) and copy it.", "Paste it below to store it encrypted in your vault." }),
        ["xai"] = new("xai", "xAI (Grok)", "XAI_API_KEY",
            "https://console.x.ai/", "Open xAI Console", "xai-...",
            new[] { "Sign in at console.x.ai and open API Keys.", "Create an API key and copy it.", "Paste it below to store it encrypted in your vault." }),
        ["grok"] = new("grok", "xAI (Grok)", "XAI_API_KEY",
            "https://console.x.ai/", "Open xAI Console", "xai-...",
            new[] { "Sign in at console.x.ai and open API Keys.", "Create an API key and copy it.", "Paste it below to store it encrypted in your vault." }),
        ["deepseek"] = new("deepseek", "DeepSeek", "DEEPSEEK_API_KEY",
            "https://platform.deepseek.com/api_keys", "Open DeepSeek Platform", "sk-...",
            new[] { "Sign in at platform.deepseek.com and open API keys.", "Create a new API key and copy it.", "Paste it below to store it encrypted in your vault." }),
        ["groq"] = new("groq", "Groq", "GROQ_API_KEY",
            "https://console.groq.com/keys", "Open Groq Console", "gsk_...",
            new[] { "Sign in at console.groq.com and open API Keys.", "Create a new API key and copy it.", "Paste it below to store it encrypted in your vault." }),
        ["cerebras"] = new("cerebras", "Cerebras", "CEREBRAS_API_KEY",
            "https://cloud.cerebras.ai/", "Open Cerebras Cloud", "csk-...",
            new[] { "Sign in at cloud.cerebras.ai and open API Keys.", "Create an API key and copy it.", "Paste it below to store it encrypted in your vault." }),
        ["muse"] = new("muse", "Meta Muse (Meta Model API)", "MODEL_API_KEY",
            "https://llama.meta.com/", "Open Meta Platform", "sk-...",
            new[] { "Sign in at your Meta Model API dashboard and locate your API key.", "Copy your key.", "Paste it below to store it encrypted in your vault." }),
        ["ollama"] = new("ollama", "Ollama (local)", "OLLAMA_API_KEY",
            "http://localhost:11434", "Open Ollama Docs", "ollama-...",
            new[] { "Open your Ollama configuration or environment.", "If an API key is required, copy it.", "Paste it below to store it encrypted in your vault." }),
        ["kimi"] = new("kimi", "Kimi (Moonshot)", "MOONSHOT_API_KEY",
            "https://platform.moonshot.cn/console/api-keys", "Open Moonshot Platform", "sk-...",
            new[] { "Sign in at platform.moonshot.cn and open API Keys.", "Create an API key and copy it.", "Paste it below to store it encrypted in your vault." }),
        ["moonshot"] = new("moonshot", "Kimi (Moonshot)", "MOONSHOT_API_KEY",
            "https://platform.moonshot.cn/console/api-keys", "Open Moonshot Platform", "sk-...",
            new[] { "Sign in at platform.moonshot.cn and open API Keys.", "Create an API key and copy it.", "Paste it below to store it encrypted in your vault." }),
        ["codex_direct"] = new("codex_direct", "Codex (direct API)", "CODEX_DIRECT_API_KEY",
            "", "", "sk-...",
            new[] { "Locate your direct OpenAI/Codex API key.", "Copy your key.", "Paste it below to store it encrypted in your vault." }),
        ["elevenlabs"] = new("elevenlabs", "ElevenLabs (voice)", "ELEVENLABS_API_KEY",
            "https://elevenlabs.io/app/settings/api-keys", "Open ElevenLabs Keys", "sk_...",
            new[] { "Sign in at elevenlabs.io and open Profile -> API Keys.", "Create a key with Text-to-Speech access and copy it.", "Paste it below to enable ElevenLabs voices (Windows local voices remain free without a key)." },
            SaveBySecretName: true),
        ["fishaudio"] = new("fishaudio", "FishAudio (voice)", "FISHAUDIO_API_KEY",
            "https://fish.audio/go-api/", "Open FishAudio API", "fish-...",
            new[] { "Sign in at fish.audio and open API Keys.", "Create an API key and copy it.", "Paste it below to enable FishAudio voices (Windows local voices remain free without a key)." },
            SaveBySecretName: true),
    };

    public static ProviderGuide For(string id, string? label = null, string? secretName = null)
    {
        if (ById.TryGetValue(id ?? "", out var found))
            return found with
            {
                Id = string.IsNullOrWhiteSpace(id) ? found.Id : id,
                Label = string.IsNullOrWhiteSpace(label) ? found.Label : label,
                SecretName = string.IsNullOrWhiteSpace(secretName) ? found.SecretName : secretName,
            };
        var cleanId = (id ?? "").Trim();
        var display = string.IsNullOrWhiteSpace(label) ? (cleanId.Length > 0 ? cleanId : "Provider") : label!;
        var envName = string.IsNullOrWhiteSpace(secretName)
            ? (cleanId.Equals("muse", StringComparison.OrdinalIgnoreCase) ? "MODEL_API_KEY" :
               cleanId.Equals("kimi", StringComparison.OrdinalIgnoreCase) || cleanId.Equals("moonshot", StringComparison.OrdinalIgnoreCase) ? "MOONSHOT_API_KEY" :
               cleanId.Equals("grok", StringComparison.OrdinalIgnoreCase) || cleanId.Equals("xai", StringComparison.OrdinalIgnoreCase) ? "XAI_API_KEY" :
               cleanId.ToUpperInvariant().Replace('-', '_') + "_API_KEY")
            : secretName!;
        return new ProviderGuide(
            cleanId, display, envName, "", "", "Paste your API key",
            new[]
            {
                $"Open your {display} account dashboard and locate API Keys.",
                "Create a new secret key and copy it once.",
                "Paste it below — it is stored encrypted in your TolkienAI vault.",
            });
    }
}

/// <summary>Ensures technical API parameters like "create=true" never leak into user-facing copy.</summary>
public static class VaultErrorSanitizer
{
    private static readonly Regex CreateParam = new(@"create\s*=\s*true", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex NoVaultRegex = new(@"there\s+is\s+no\s+vault\s+yet|no\s+vault\s+exists|pass\s+create=true", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string Clean(string? message)
    {
        if (string.IsNullOrWhiteSpace(message)) return "";
        if (CreateParam.IsMatch(message) || NoVaultRegex.IsMatch(message))
            return "No vault has been set up yet. Choose a passphrase below to create your vault.";
        return message.Trim();
    }
}

/// <summary>Translates raw internal secrets-file errors into friendly plain-words guidance.</summary>
public static class BrainStatusSanitizer
{
    private static readonly Regex SecretsFileRegex = new(@"(?:is\s+not\s+in\s+the\s+secrets\s+file|not\s+in\s+the\s+secrets\s+file)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Mode600Regex = new(@"(?:Add\s+\S+\s+to\s+\S+\s*\(mode\s+600\)|mode\s+600)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string Sanitize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var t = text.Trim();
        if (SecretsFileRegex.IsMatch(t))
            return "Key not set yet — add in API keys (vault)";
        if (Mode600Regex.IsMatch(t))
            return "Open API keys (vault) to save your key.";
        return t;
    }
}


/// <summary>
/// One saved username+password entry in the password vault (§2).
/// Never carries a plaintext password — only masked display metadata.
/// </summary>
public sealed class VaultLoginEntry
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("site")] public string Site { get; set; } = "";
    [JsonPropertyName("username")] public string Username { get; set; } = "";
    [JsonPropertyName("masked_password")] public string MaskedPassword { get; set; } = "••••••••";
    [JsonPropertyName("notes")] public string Notes { get; set; } = "";
    [JsonPropertyName("updated_at")] public string UpdatedAt { get; set; } = "";
    [JsonPropertyName("source")] public string Source { get; set; } = "vault";
}

public sealed class VaultLoginsResponse
{
    [JsonPropertyName("logins")] public List<VaultLoginEntry> Logins { get; set; } = new();
}

/// <summary>Validates password-vault login entries without ever persisting or echoing the password.</summary>
public static class VaultLoginValidator
{
    public const int MaxSiteLength = 120;
    public const int MaxUsernameLength = 160;
    public const int MaxNotesLength = 300;

    public static string? Validate(string? site, string? username, string? password, bool isEdit = false)
    {
        var s = (site ?? "").Trim();
        var u = (username ?? "").Trim();
        if (s.Length == 0) return "Enter a site or service name (for example, github.com or Router admin).";
        if (s.Length > MaxSiteLength) return $"Site name must be {MaxSiteLength} characters or fewer.";
        if (u.Length == 0) return "Enter a username or email address.";
        if (u.Length > MaxUsernameLength) return $"Username must be {MaxUsernameLength} characters or fewer.";
        if (HasControlChars(site ?? "") || HasControlChars(username ?? "")) return "Site and username cannot contain control characters.";
        if (!isEdit && string.IsNullOrEmpty(password)) return "Enter a password to store encrypted in the vault.";
        return null;
    }

    private static bool HasControlChars(string value)
    {
        foreach (var ch in value)
            if (char.IsControl(ch)) return true;
        return false;
    }
}

public enum VaultLoginFallbackDecision
{
    UseLocalDpapi,
    ShowServiceError,
}

/// <summary>
/// Controls when Password Vault login calls may fall back to local DPAPI storage.
/// Only a genuinely missing endpoint (404 "No such page or endpoint", 405, or 501) may use
/// local DPAPI fallback. Every other service error (401, 403, 423 vault locked, 500, timeout,
/// unreachable, or 404 for a specific login id) must stay on the error path so logins never
/// split across stores or write locally while the service vault is locked.
/// </summary>
public static class VaultLoginPolicy
{
    public static bool CanFallbackToLocalDpapi(ApiException ex) => ex.IsMissingEndpoint();

    public static VaultLoginFallbackDecision Decide(Exception ex) =>
        ex is ApiException api && CanFallbackToLocalDpapi(api)
            ? VaultLoginFallbackDecision.UseLocalDpapi
            : VaultLoginFallbackDecision.ShowServiceError;

    public static string DescribeServiceError(Exception ex, string operation)
    {
        var raw = ex is ApiException api
            ? (string.IsNullOrWhiteSpace(api.OwnerAction) ? api.Message : $"{api.Message} {api.OwnerAction}")
            : ex.Message;
        var clean = VaultErrorSanitizer.Clean(raw);
        if (string.IsNullOrWhiteSpace(clean))
            clean = $"Could not {operation} logins from the service vault.";

        var guidance = ex is ApiException a && a.HttpCode is 401 or 403 or 423
            ? "Unlock or re-authenticate your vault, or choose Retry. Local storage was not changed so your logins stay in sync."
            : "Choose Retry when the service is ready, or open Status to check your service connection. Local storage was not changed so your logins stay in sync.";
        return $"{clean} {guidance}";
    }
}
