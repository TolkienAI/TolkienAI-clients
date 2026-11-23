using System.Net;

namespace TolkienAI.Client;

// Workstream 15: "a free image generator built in" so a new user can get a picture with zero API keys.
// Re-verified Nov 22 2026 (web search, single-vendor-sourced — no first-party Pollinations statement
// found promising this stays free long-term): the legacy keyless endpoint below still answers with no
// key and no sign-up. The newer gen.pollinations.ai host requires a key per model and is deliberately
// NOT used here — wiring that in would break "no key required to start". The anonymous tier is rate
// limited (about one new image per 15-45 seconds per IP) and may watermark — fine for a one-off avatar,
// not promised for anything heavier. If Pollinations goes away, this degrades honestly (never fakes a
// picture) and the caller is told why in plain words.
public sealed class PollinationsImageGenerator : IDisposable
{
    private readonly HttpClient _http;

    public PollinationsImageGenerator(HttpMessageHandler? handler = null)
    {
        _http = new HttpClient(handler ?? new HttpClientHandler())
        {
            BaseAddress = new Uri("https://image.pollinations.ai/"),
            Timeout = TimeSpan.FromSeconds(60), // a free, shared, rate-limited service can be slow
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("TolkienAI-Desktop");
    }

    /// <summary>Never throws: a picture that cannot be made is reported, not raised.</summary>
    public async Task<(byte[]? Data, string Why)> GenerateAsync(string prompt, CancellationToken ct = default)
    {
        var trimmed = prompt.Trim();
        if (trimmed.Length == 0) return (null, "Describe a look first.");
        try
        {
            using var resp = await _http.GetAsync("prompt/" + Uri.EscapeDataString(trimmed), ct);
            if (resp.StatusCode == HttpStatusCode.TooManyRequests)
                return (null, "Pollinations is busy — it gives about one free image every 15 to 45 seconds. Try again shortly.");
            if (!resp.IsSuccessStatusCode)
                return (null, $"Pollinations could not make a picture right now ({(int)resp.StatusCode}).");
            var bytes = await resp.Content.ReadAsByteArrayAsync(ct);
            return bytes.Length > 0 ? (bytes, "") : (null, "Pollinations sent back nothing usable.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return (null, "Couldn't reach Pollinations — offline, or it's down right now. No picture was made.");
        }
    }

    public void Dispose() => _http.Dispose();
}
