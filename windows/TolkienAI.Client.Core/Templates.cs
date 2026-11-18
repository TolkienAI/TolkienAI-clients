using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TolkienAI.Client;

// Templates: ready-made bots and team templates. The shapes are the ones docs/TEMPLATES-API-ASSUMED.md writes
// down, confirmed against the service (service docs/API-CONTRACT.md §10.11, merged 2026-11-17); readers are tolerant of the rest.

/// <summary>One template, as the Explore list and the confirm step show it.</summary>
public sealed class TemplateCard
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    /// <summary>"bot" or "team".</summary>
    [JsonPropertyName("kind")] public string Kind { get; set; } = "bot";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("blurb")] public string Blurb { get; set; } = "";
    [JsonPropertyName("category")] public string Category { get; set; } = "";
    [JsonPropertyName("description")] public string Description { get; set; } = "";
    [JsonPropertyName("try")] public string Try { get; set; } = "";
    [JsonPropertyName("notes")] public List<string> Notes { get; set; } = new();
    [JsonPropertyName("avatar")] public Avatar? Avatar { get; set; }
    [JsonPropertyName("bots")] public int Bots { get; set; }
    /// <summary>A count on the list; a list of playbooks on the full template. Read it with <see cref="PlaybookCount"/>.</summary>
    [JsonPropertyName("playbooks")] public JsonElement Playbooks { get; set; }
    [JsonPropertyName("connectors")] public List<string> Connectors { get; set; } = new();
    /// <summary>"builtin" or "imported".</summary>
    [JsonPropertyName("source")] public string Source { get; set; } = "builtin";
    /// <summary>Only on the full template.</summary>
    [JsonPropertyName("members")] public List<TemplateMember> Members { get; set; } = new();

    public bool IsTeam => Kind == "team";
    public bool IsBot => !IsTeam;
    public bool IsImported => Source == "imported";
    /// <summary>A bot template with no count is one bot.</summary>
    public int BotCount => Bots == 0 && IsBot ? 1 : Bots;
    public int PlaybookCount => Playbooks.ValueKind switch
    {
        JsonValueKind.Number => Playbooks.TryGetInt32(out var n) ? n : 0,
        JsonValueKind.Array => Playbooks.GetArrayLength(),
        _ => 0,
    };
    public List<TemplatePlaybook> PlaybookList => Playbooks.ValueKind == JsonValueKind.Array
        ? Playbooks.EnumerateArray().Where(p => p.ValueKind == JsonValueKind.Object)
            .Select(p => JsonSerializer.Deserialize<TemplatePlaybook>(p.GetRawText()) ?? new()).ToList()
        : new();

    /// <summary>The list card with what the full read adds (members, playbooks, a fuller description).</summary>
    public TemplateCard With(TemplateCard full)
    {
        if (full.Id.Length == 0) return this;
        Members = full.Members;
        if (full.Playbooks.ValueKind == JsonValueKind.Array) Playbooks = full.Playbooks;
        if (full.Description.Length > 0) Description = full.Description;
        if (full.Notes.Count > 0) Notes = full.Notes;
        return this;
    }
}

public sealed class TemplateMember
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("blurb")] public string Blurb { get; set; } = "";
}

public sealed class TemplatePlaybook
{
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("summary")] public string Summary { get; set; } = "";
    [JsonPropertyName("steps")] public List<string> Steps { get; set; } = new();
}

/// <summary>What a load made: the bots now on the team.</summary>
public sealed class TemplateLoaded
{
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    [JsonPropertyName("bots")] public List<Bot> Bots { get; set; } = new();
    [JsonPropertyName("created")] public List<string> Created { get; set; } = new();

    public List<string> BotIds
    {
        get
        {
            var ids = Bots.Select(b => b.Id).Where(i => i.Length > 0).ToList();
            return ids.Count > 0 ? ids : Created;
        }
    }
    public List<string> BotNames => Bots.Select(b => b.Name).Where(n => n.Length > 0).ToList();
}

public sealed class ImportedTemplate
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
}

/// <summary>A file the owner handed over from a folder.</summary>
public sealed record TemplateFile(string Path, string Text);

internal sealed class TemplatesEnvelope { [JsonPropertyName("templates")] public List<TemplateCard> Templates { get; set; } = new(); }
internal sealed class TemplateEnvelope { [JsonPropertyName("template")] public TemplateCard? Template { get; set; } }
internal sealed class ImportedEnvelope { [JsonPropertyName("imported")] public List<ImportedTemplate> Imported { get; set; } = new(); }

public sealed partial class ApiClient
{
    private static string TemplatePath(string id) => "/api/v1/templates/" + Uri.EscapeDataString(id);

    public async Task<List<TemplateCard>> TemplatesAsync(string token, CancellationToken ct = default) =>
        (await SendAsync<TemplatesEnvelope>(HttpMethod.Get, "/api/v1/templates", token, null, DefaultTimeout, ct)).Templates;

    public async Task<TemplateCard> TemplateAsync(string token, string id, CancellationToken ct = default) =>
        (await SendAsync<TemplateEnvelope>(HttpMethod.Get, TemplatePath(id), token, null, DefaultTimeout, ct)).Template ?? new TemplateCard();

    /// <summary>Instantiate a bot or a whole team. The body is empty; nothing about the template travels from here.</summary>
    public Task<TemplateLoaded> LoadTemplateAsync(string token, string id, CancellationToken ct = default) =>
        SendAsync<TemplateLoaded>(HttpMethod.Post, TemplatePath(id) + "/load", token, new Dictionary<string, object>(), TimeSpan.FromSeconds(60), ct);

    /// <summary>A GitHub repository (owner/repo or an address) or a folder's files — exactly one.</summary>
    public async Task<List<ImportedTemplate>> ImportTemplatesAsync(string token, string? repo, IReadOnlyList<TemplateFile>? files, CancellationToken ct = default)
    {
        if ((repo is null) == (files is null)) throw new ArgumentException("Import takes a repository or a folder, not both.");
        object body = repo is not null
            ? new Dictionary<string, object> { ["repo"] = repo.Trim() }
            : new Dictionary<string, object> { ["files"] = files!.Select(f => new Dictionary<string, object> { ["path"] = f.Path, ["text"] = f.Text }).ToList() };
        return (await SendAsync<ImportedEnvelope>(HttpMethod.Post, "/api/v1/templates/import", token, body, TimeSpan.FromSeconds(90), ct)).Imported;
    }

    /// <summary>The template file for <paramref name="id"/>; <paramref name="from"/> is "bot" or "team" when sharing something built here.</summary>
    public async Task<byte[]> ExportTemplateAsync(string token, string id, string from = "", CancellationToken ct = default)
    {
        var path = TemplatePath(id) + "/export" + (from.Length > 0 ? "?from=" + Uri.EscapeDataString(from) : "");
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(DefaultTimeout);
        try
        {
            using var response = await _http.SendAsync(request, cts.Token);
            if (!response.IsSuccessStatusCode)
            {
                ErrorEnvelope? err = null;
                try { err = JsonSerializer.Deserialize<ErrorEnvelope>(await response.Content.ReadAsStringAsync(cts.Token), Json); } catch (JsonException) { }
                var http = (int)response.StatusCode;
                throw new ApiException(http, err?.Code ?? $"http_{http}", err?.Error ?? $"The server answered {http}.");
            }
            var bytes = await response.Content.ReadAsByteArrayAsync(cts.Token);
            if (bytes.Length > 2 * 1024 * 1024) throw new ApiException(200, "too_large", "The template file is larger than expected.");
            return bytes;
        }
        catch (HttpRequestException e)
        {
            throw new ApiException(0, "unreachable", $"Cannot reach TolkienAI. Is Tailscale on? ({e.GetType().Name})");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new ApiException(0, "timeout", "TolkienAI did not answer in time.");
        }
    }
}

public static class ApiExceptionExtensions
{
    /// <summary>The service has no such endpoint at all (older than the call): 404 "No such page or endpoint.", 405 or 501.</summary>
    public static bool IsMissingEndpoint(this ApiException e) =>
        e.HttpCode is 405 or 501 || (e.HttpCode == 404 && e.Message.StartsWith("No such page or endpoint", StringComparison.Ordinal));
}

/// <summary>The pure rules of the Explore list: categories, search, the folder's files. No UI, no network.</summary>
public static class TemplateRules
{
    public static readonly string[] Standard = { "Everyday", "Work", "Writing", "Design", "Sales", "Personal" };
    public const string All = "All";
    public const int MaxFiles = 40;
    public const int MaxFileBytes = 256 * 1024;

    /// <summary>"All", then the standard categories that exist (in the spec's order), then any other the list holds (alphabetical).</summary>
    public static List<string> Categories(IEnumerable<TemplateCard> cards)
    {
        var have = cards.Select(c => c.Category.Trim()).Where(c => c.Length > 0)
            .GroupBy(c => c.ToLowerInvariant()).Select(g => g.First()).ToList();
        var std = Standard.Where(s => have.Any(h => h.Equals(s, StringComparison.OrdinalIgnoreCase)));
        var rest = have.Where(h => !Standard.Any(s => s.Equals(h, StringComparison.OrdinalIgnoreCase))).OrderBy(h => h.ToLowerInvariant());
        return new[] { All }.Concat(std).Concat(rest).ToList();
    }

    /// <summary>Cards of one kind, in <paramref name="category"/>, matching every word of <paramref name="query"/> in name, blurb, description, category or connectors.</summary>
    public static List<TemplateCard> Filter(IEnumerable<TemplateCard> cards, bool team, string category = All, string query = "")
    {
        var words = query.ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return cards.Where(c => c.IsTeam == team)
            .Where(c => category == All || c.Category.Equals(category, StringComparison.OrdinalIgnoreCase))
            .Where(c =>
            {
                var hay = string.Join(" ", new[] { c.Name, c.Blurb, c.Description, c.Category }.Concat(c.Connectors)).ToLowerInvariant();
                return words.All(hay.Contains);
            }).ToList();
    }

    /// <summary>"3 bots · 2 playbooks · GitHub, Reddit".</summary>
    public static string TeamLine(TemplateCard c)
    {
        var parts = new List<string>
        {
            c.BotCount == 1 ? "1 bot" : $"{c.BotCount} bots",
            c.PlaybookCount == 1 ? "1 playbook" : $"{c.PlaybookCount} playbooks",
        };
        if (c.Connectors.Count > 0) parts.Add(string.Join(", ", c.Connectors));
        return string.Join(" · ", parts);
    }

    /// <summary>Files of a folder worth sending: .json / .yaml / .yml, not hidden.</summary>
    public static List<string> Importable(IEnumerable<string> names) => names.Where(n =>
    {
        var b = n.Replace('\\', '/').Split('/').Last();
        var ext = Path.GetExtension(b).ToLowerInvariant();
        return !b.StartsWith('.') && ext is ".json" or ".yaml" or ".yml";
    }).ToList();

    /// <summary>Why a repository field cannot be sent, or null. The service has the last word.</summary>
    public static string? RepoProblem(string input)
    {
        var r = input.Trim();
        foreach (var p in new[] { "https://", "http://", "github.com/" }) if (r.StartsWith(p, StringComparison.OrdinalIgnoreCase)) r = r[p.Length..];
        return r.Length == 0 || !r.Contains('/') ? "Give it as owner/repo, or paste the repository's github.com address." : null;
    }

    /// <summary>A safe file name for a shared template: "&lt;name&gt;.template.json".</summary>
    public static string FileName(string name)
    {
        var s = System.Text.RegularExpressions.Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
        return (s.Length == 0 ? "template" : s) + ".template.json";
    }
}
