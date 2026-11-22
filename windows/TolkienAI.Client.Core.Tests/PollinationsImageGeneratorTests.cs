using System.Net;
using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

/// <summary>Answers every request with fixed raw bytes — Canned only ever returns text/JSON, so a binary
/// "image" response needs this small stand-in instead (same pattern as UpdateCheckerTests' ThrowingHandler).</summary>
public sealed class BytesHandler : HttpMessageHandler
{
    private readonly HttpStatusCode _status;
    private readonly byte[] _bytes;
    public BytesHandler(HttpStatusCode status, byte[] bytes) { _status = status; _bytes = bytes; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
        Task.FromResult(new HttpResponseMessage(_status) { Content = new ByteArrayContent(_bytes) });
}

public static class PollinationsImageGeneratorTests
{
    public static async Task RunAsync(T t)
    {
        Console.WriteLine("--- the free Pollinations avatar generator (canned)");

        using (var gen = new PollinationsImageGenerator())
        {
            var (data, why) = await gen.GenerateAsync("   ");
            t.Check("a blank prompt is refused before any request", data is null && why.Contains("Describe a look"));
        }

        var fakeImage = new byte[] { 1, 2, 3, 4, 5 };
        using (var gen = new PollinationsImageGenerator(new BytesHandler(HttpStatusCode.OK, fakeImage)))
        {
            var (data, why) = await gen.GenerateAsync("a friendly fox");
            t.Check("a 200 with bytes is the picture, no error", data is not null && why == "");
            t.Check("…and the exact bytes come through untouched", data!.SequenceEqual(fakeImage));
        }

        using (var gen = new PollinationsImageGenerator(new BytesHandler(HttpStatusCode.TooManyRequests, Array.Empty<byte>())))
        {
            var (data, why) = await gen.GenerateAsync("a friendly fox");
            t.Check("rate-limited reads as busy, not broken", data is null && why.Contains("busy"));
        }

        using (var gen = new PollinationsImageGenerator(new BytesHandler(HttpStatusCode.BadGateway, Array.Empty<byte>())))
        {
            var (data, why) = await gen.GenerateAsync("a friendly fox");
            t.Check("a bad gateway is reported with its status code", data is null && why.Contains("502"));
        }

        using (var gen = new PollinationsImageGenerator(new BytesHandler(HttpStatusCode.OK, Array.Empty<byte>())))
        {
            var (data, why) = await gen.GenerateAsync("a friendly fox");
            t.Check("a 200 with no bytes is reported, not treated as a picture", data is null && why.Contains("nothing usable"));
        }

        using (var gen = new PollinationsImageGenerator(new ThrowingHandler()))
        {
            var (data, why) = await gen.GenerateAsync("a friendly fox");
            t.Check("offline or unreachable is reported, never thrown", data is null && why.Contains("Couldn't reach"));
        }
    }
}
