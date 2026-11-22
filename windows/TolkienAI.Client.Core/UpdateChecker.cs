using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TolkienAI.Client;

// Workstream 8: an auto-update check with an OFF switch. Checks GitHub releases directly (a
// different host than the paired TolkienAI service, so this does not go through ApiClient).
// The repo is not public yet and has cut no releases, so the full loop (a real release exists
// -> the app sees it -> the user updates) is GATED until the repo goes public and a release
// exists there. This builds the mechanism, the OFF switch, and unit tests now, as instructed;
// it does not fake a release existing.

/// <summary>One GitHub release, as /repos/{owner}/{repo}/releases/latest returns it.</summary>
public sealed class ReleaseInfo
{
    [JsonPropertyName("tag_name")] public string TagName { get; set; } = "";
    [JsonPropertyName("html_url")] public string HtmlUrl { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("body")] public string Body { get; set; } = "";
}

public enum UpdateCheckOutcome { UpToDate, UpdateAvailable, NoReleasesYet, CheckFailed }

public sealed class UpdateCheckResult
{
    public UpdateCheckOutcome Outcome { get; init; }
    public ReleaseInfo? Latest { get; init; }
    public string Message { get; init; } = "";
}

public sealed class UpdateChecker : IDisposable
{
    // Placeholder until the repo is public on GitHub and cutting releases (see workstream 8's
    // own gating note above) — set to the real owner/repo once that happens.
    public const string Owner = "tolkienai";
    public const string Repo = "tolkienai-clients";

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };
    private readonly HttpClient _http;

    public UpdateChecker(HttpMessageHandler? handler = null)
    {
        _http = new HttpClient(handler ?? new HttpClientHandler())
        {
            BaseAddress = new Uri("https://api.github.com/"),
            Timeout = TimeSpan.FromSeconds(10),
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("TolkienAI-Desktop");
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
    }

    /// <summary>Never throws: a check that cannot complete is reported, not raised, since this always runs quietly on launch.</summary>
    public async Task<UpdateCheckResult> CheckAsync(Version current, CancellationToken ct = default)
    {
        try
        {
            using var resp = await _http.GetAsync($"repos/{Owner}/{Repo}/releases/latest", ct);
            if (resp.StatusCode == HttpStatusCode.NotFound)
                return new UpdateCheckResult { Outcome = UpdateCheckOutcome.NoReleasesYet, Message = "You're on the latest — no releases published yet." };
            resp.EnsureSuccessStatusCode();
            var release = await resp.Content.ReadFromJsonAsync<ReleaseInfo>(Json, ct);
            var latest = release is null ? null : ParseVersion(release.TagName);
            if (release is null || latest is null)
                return new UpdateCheckResult { Outcome = UpdateCheckOutcome.NoReleasesYet, Message = "You're on the latest — no releases published yet." };
            return latest > current
                ? new UpdateCheckResult { Outcome = UpdateCheckOutcome.UpdateAvailable, Latest = release, Message = $"Version {latest} is out. You have {current}." }
                : new UpdateCheckResult { Outcome = UpdateCheckOutcome.UpToDate, Latest = release, Message = "You're on the latest version." };
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or NotSupportedException)
        {
            return new UpdateCheckResult { Outcome = UpdateCheckOutcome.CheckFailed, Message = "Couldn't check for updates — offline, or GitHub is unreachable." };
        }
    }

    /// <summary>"v1.4.0" or "1.4.0" -> a comparable Version; anything else (a pre-release tag, say) is not a version this check acts on.</summary>
    public static Version? ParseVersion(string tag) =>
        Version.TryParse(tag.Trim().TrimStart('v', 'V'), out var v) ? v : null;

    public void Dispose() => _http.Dispose();
}
