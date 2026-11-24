using System.Globalization;
using System.Text;

namespace TolkienAI.Client;

/// <summary>
/// A staged image or file attachment for chat (parity with Android Attachments.kt / service #55).
/// Wire shape: { "name", "mime_type", "size_bytes", "data_base64" }.
/// </summary>
public sealed record ChatAttachment(
    string Id,
    string Name,
    string MimeType,
    long SizeBytes,
    string Base64Data,
    string? TextPreview = null)
{
    public bool IsImage => MimeType.StartsWith("image/", StringComparison.OrdinalIgnoreCase);

    /// <summary>Shape-distinct text badge (never rely on color alone).</summary>
    public string KindBadge => IsImage ? "IMG" : "FILE";

    public string SizeLabel => AttachmentRules.FormatSize(SizeBytes);

    /// <summary>Wire contract for the service attachments array.</summary>
    public Dictionary<string, object> ToWireObject() => new()
    {
        ["name"] = Name,
        ["mime_type"] = MimeType,
        ["size_bytes"] = SizeBytes,
        ["data_base64"] = Base64Data,
    };
}

public static class AttachmentRules
{
    public const int MaxCount = 4;
    public const long MaxFileBytes = 10L * 1024 * 1024;
    public const long MaxTotalBytes = 20L * 1024 * 1024;
    public const int MaxInlineTextBytes = 64 * 1024;

    private static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        "txt", "md", "markdown", "json", "yaml", "yml", "xml", "csv", "tsv", "log",
        "kt", "kts", "java", "cs", "py", "js", "ts", "tsx", "jsx", "html", "css",
        "sql", "sh", "ps1", "bat", "toml", "ini", "cfg", "env", "gradle", "properties",
        "xaml", "csproj", "sln", "c", "cpp", "h", "hpp", "rs", "go", "rb",
    };

    private static readonly Dictionary<string, string> ExtensionMimes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["png"] = "image/png",
        ["jpg"] = "image/jpeg",
        ["jpeg"] = "image/jpeg",
        ["gif"] = "image/gif",
        ["webp"] = "image/webp",
        ["bmp"] = "image/bmp",
        ["svg"] = "image/svg+xml",
        ["pdf"] = "application/pdf",
        ["txt"] = "text/plain",
        ["md"] = "text/markdown",
        ["markdown"] = "text/markdown",
        ["json"] = "application/json",
        ["yaml"] = "application/x-yaml",
        ["yml"] = "application/x-yaml",
        ["xml"] = "application/xml",
        ["csv"] = "text/csv",
        ["tsv"] = "text/tab-separated-values",
        ["log"] = "text/plain",
        ["html"] = "text/html",
        ["css"] = "text/css",
        ["js"] = "text/javascript",
        ["ts"] = "text/typescript",
        ["cs"] = "text/plain",
        ["py"] = "text/x-python",
        ["zip"] = "application/zip",
    };

    public static string GuessMimeType(string fileName)
    {
        var ext = Path.GetExtension(fileName ?? "").TrimStart('.');
        if (ext.Length > 0 && ExtensionMimes.TryGetValue(ext, out var mime)) return mime;
        if (ext.Length > 0 && TextExtensions.Contains(ext)) return "text/plain";
        return "application/octet-stream";
    }

    public static bool IsTextLike(string name, string mimeType)
    {
        var m = (mimeType ?? "").ToLowerInvariant();
        if (m.StartsWith("text/", StringComparison.Ordinal)
            || m == "application/json"
            || m == "application/xml"
            || m == "application/x-yaml")
        {
            return true;
        }
        var ext = Path.GetExtension(name ?? "").TrimStart('.');
        return ext.Length > 0 && TextExtensions.Contains(ext);
    }

    /// <summary>
    /// Validates adding a new attachment. Returns null if allowed, or an actionable message with alternatives.
    /// </summary>
    public static string? ValidateAdd(IReadOnlyList<ChatAttachment> current, string name, string mimeType, long sizeBytes)
    {
        if (current.Count >= MaxCount)
            return $"Up to {MaxCount} attachments fit per message — remove one or send a second message.";
        if (sizeBytes <= 0)
            return $"{name} looks empty — pick another file or paste text directly into chat.";
        if (sizeBytes > MaxFileBytes)
            return $"{name} ({FormatSize(sizeBytes)}) is over the {FormatSize(MaxFileBytes)} per-file limit — resize or compress it, or share a smaller excerpt.";
        long total = 0;
        foreach (var item in current) total += item.SizeBytes;
        if (total + sizeBytes > MaxTotalBytes)
            return $"Total attachments would exceed {FormatSize(MaxTotalBytes)} — send the staged items first, then attach {name}.";
        return null;
    }

    /// <summary>
    /// Reads a file from a path explicitly chosen by the user via an OS file picker dialog.
    /// Checks size limits before loading bytes into memory.
    /// </summary>
    public static (ChatAttachment? Attachment, string? Error) ReadUserPickedFile(string fullPath, IReadOnlyList<ChatAttachment> current)
    {
        if (string.IsNullOrWhiteSpace(fullPath))
            return (null, "No file was selected.");
        FileInfo info;
        try
        {
            info = new FileInfo(fullPath);
            if (!info.Exists) return (null, $"Could not find {Path.GetFileName(fullPath)}.");
        }
        catch (Exception ex)
        {
            return (null, $"Could not access file: {ex.Message}");
        }

        var name = info.Name;
        var mime = GuessMimeType(name);
        var validationError = ValidateAdd(current, name, mime, info.Length);
        if (validationError is not null)
            return (null, validationError);

        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(info.FullName);
        }
        catch (Exception ex)
        {
            return (null, $"Could not read {name}: {ex.Message}");
        }

        if (bytes.Length == 0)
            return (null, $"{name} looks empty — pick another file or paste text directly into chat.");
        if (bytes.Length > MaxFileBytes)
            return (null, $"{name} ({FormatSize(bytes.Length)}) is over the {FormatSize(MaxFileBytes)} per-file limit.");

        string? preview = null;
        if (IsTextLike(name, mime))
        {
            var len = Math.Min(bytes.Length, MaxInlineTextBytes);
            preview = Encoding.UTF8.GetString(bytes, 0, len);
            if (bytes.Length > MaxInlineTextBytes)
                preview += $"\n... (truncated after {FormatSize(MaxInlineTextBytes)})";
        }

        var attachment = new ChatAttachment(
            Id: Guid.NewGuid().ToString("N")[..12],
            Name: name,
            MimeType: mime,
            SizeBytes: bytes.LongLength,
            Base64Data: Convert.ToBase64String(bytes),
            TextPreview: preview);
        return (attachment, null);
    }

    public static string FormatSize(long bytes)
    {
        if (bytes < 1024L) return $"{bytes} B";
        if (bytes < 1024L * 1024L) return string.Format(CultureInfo.InvariantCulture, "{0:0.0} KB", bytes / 1024.0);
        return string.Format(CultureInfo.InvariantCulture, "{0:0.0} MB", bytes / (1024.0 * 1024.0));
    }

    public static string FormatOutgoingSummary(string text, IReadOnlyList<ChatAttachment>? attachments)
    {
        var body = (text ?? "").Trim();
        if (attachments is null || attachments.Count == 0) return body;
        var tags = string.Join("\n", attachments.Select(att =>
            $"[{(att.IsImage ? "Image" : "File")}: {att.Name} · {FormatSize(att.SizeBytes)}]"));
        return body.Length == 0 ? tags : $"{tags}\n\n{body}";
    }

    public static string BuildTextFallback(string text, IReadOnlyList<ChatAttachment> attachments)
    {
        var parts = new List<string>();
        var trimmed = (text ?? "").Trim();
        if (trimmed.Length > 0) parts.Add(trimmed);
        foreach (var att in attachments)
        {
            var preview = att.TextPreview?.Trim();
            if (!string.IsNullOrEmpty(preview))
                parts.Add($"--- Attached file: {att.Name} ---\n{preview}");
            else
                parts.Add($"[Attachment staged ({att.KindBadge}): {att.Name}, {att.MimeType}, {FormatSize(att.SizeBytes)}]");
        }
        return string.Join("\n\n", parts);
    }
}

public enum VisionState
{
    NotNeeded,
    ActiveReady,
    AutoSwitched,
    MissingVisionModel,
}

public sealed record VisionDecision(
    VisionState State,
    string? EffectiveBrain,
    string EffectiveLabel,
    string? SuggestedBrainKey,
    string Badge,
    string Message)
{
    public bool Needed => State != VisionState.NotNeeded;
}

/// <summary>
/// Ensures a vision-capable LLM (brain) is active whenever image attachments are staged.
/// Mirrors Android's VisionModelResolver.
/// </summary>
public static class VisionModelResolver
{
    private static readonly string[] KnownVisionHints =
    {
        "vision", "claude-3", "claude-4", "claude-sonnet", "claude-opus", "claude-haiku",
        "gpt-4o", "gpt-4.1", "gpt-4-turbo", "gpt-5", "o3", "o4",
        "gemini", "llava", "qwen2-vl", "qwen2.5-vl", "qwen-vl", "pixtral",
        "llama-3.2-vision", "llama-4", "moondream", "minicpm-v", "gemma-3", "grok-2-vision", "grok-4",
    };

    public static bool SupportsVision(string brainKey, BrainStatus brain)
    {
        if (brain.SupportsVision.HasValue) return brain.SupportsVision.Value;
        var hay = $"{brainKey} {brain.Label} {brain.Model}".ToLowerInvariant();
        foreach (var hint in KnownVisionHints)
        {
            if (hay.Contains(hint, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    private static bool IsReady(BrainStatus b) =>
        string.Equals(b.State, "ready", StringComparison.OrdinalIgnoreCase);

    public static VisionDecision Resolve(
        IReadOnlyList<ChatAttachment> attachments,
        string? selectedBrain,
        string? defaultBrain,
        IReadOnlyDictionary<string, BrainStatus>? brains)
    {
        var hasImage = attachments.Any(a => a.IsImage);
        if (!hasImage)
        {
            return new VisionDecision(
                VisionState.NotNeeded,
                string.IsNullOrWhiteSpace(selectedBrain) ? null : selectedBrain,
                "",
                null,
                "",
                "");
        }

        var map = brains ?? new Dictionary<string, BrainStatus>();
        var targetKey = !string.IsNullOrWhiteSpace(selectedBrain) ? selectedBrain! : (defaultBrain ?? "");

        KeyValuePair<string, BrainStatus>? active = null;
        foreach (var kv in map)
        {
            if (string.Equals(kv.Key, targetKey, StringComparison.OrdinalIgnoreCase))
            {
                active = kv;
                break;
            }
        }

        if (active is { } act && IsReady(act.Value) && SupportsVision(act.Key, act.Value))
        {
            var label = string.IsNullOrWhiteSpace(act.Value.Label) ? act.Key : act.Value.Label;
            return new VisionDecision(
                VisionState.ActiveReady,
                act.Key,
                label,
                act.Key,
                "VISION READY",
                $"Vision LLM (brain) active: {label}");
        }

        foreach (var kv in map)
        {
            if (IsReady(kv.Value) && SupportsVision(kv.Key, kv.Value))
            {
                var label = string.IsNullOrWhiteSpace(kv.Value.Label) ? kv.Key : kv.Value.Label;
                var currentLabel = active is { } a
                    ? (string.IsNullOrWhiteSpace(a.Value.Label) ? a.Key : a.Value.Label)
                    : (string.IsNullOrWhiteSpace(targetKey) ? "current brain" : targetKey);
                return new VisionDecision(
                    VisionState.AutoSwitched,
                    kv.Key,
                    label,
                    kv.Key,
                    "VISION AUTO",
                    $"Using vision LLM (brain) {label} for images ({currentLabel} is text-only).");
            }
        }

        return new VisionDecision(
            VisionState.MissingVisionModel,
            string.IsNullOrWhiteSpace(selectedBrain) ? null : selectedBrain,
            "",
            null,
            "VISION NEEDED",
            "Images need a ready vision LLM (brain). Open Settings → Model to add one, or remove images to send text.");
    }
}
