using System.Net;
using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

/// <summary>Always throws, for the "couldn't check — offline, or GitHub is unreachable" path.</summary>
public sealed class ThrowingHandler : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
        throw new HttpRequestException("simulated: offline");
}

public static class UpdateCheckerTests
{
    private const string Route = $"GET /repos/{UpdateChecker.Owner}/{UpdateChecker.Repo}/releases/latest";

    private static string Release(string tag) =>
        $$"""{"tag_name":"{{tag}}","html_url":"https://github.com/x/y/releases/tag/{{tag}}","name":"{{tag}}","body":"notes"}""";

    public static async Task RunAsync(T t)
    {
        Console.WriteLine("--- the update checker (canned GitHub)");

        t.Equal("\"v1.4.0\" parses", new Version(1, 4, 0), UpdateChecker.ParseVersion("v1.4.0"));
        t.Equal("\"1.4.0\" parses without the v", new Version(1, 4, 0), UpdateChecker.ParseVersion("1.4.0"));
        t.Equal("\"V2.0\" parses, any case", new Version(2, 0), UpdateChecker.ParseVersion("V2.0"));
        t.Check("a tag that isn't a version is not one", UpdateChecker.ParseVersion("banana") is null);

        var current = new Version(0, 3, 0);

        using (var checker = new UpdateChecker(new Canned())) // no route configured: falls through to Canned's default 404
        {
            var result = await checker.CheckAsync(current);
            t.Equal("no releases yet reads as not-an-error, not a nag", UpdateCheckOutcome.NoReleasesYet, result.Outcome);
        }

        using (var checker = new UpdateChecker(new Canned().On(Route, 200, Release("v0.3.0"))))
        {
            var result = await checker.CheckAsync(current);
            t.Equal("the same version is up to date", UpdateCheckOutcome.UpToDate, result.Outcome);
        }

        using (var checker = new UpdateChecker(new Canned().On(Route, 200, Release("v0.2.0"))))
        {
            var result = await checker.CheckAsync(current);
            t.Equal("an older tag is still up to date (never offers a downgrade)", UpdateCheckOutcome.UpToDate, result.Outcome);
        }

        using (var checker = new UpdateChecker(new Canned().On(Route, 200, Release("v0.4.0"))))
        {
            var result = await checker.CheckAsync(current);
            t.Equal("a newer tag is an update", UpdateCheckOutcome.UpdateAvailable, result.Outcome);
            t.Equal("…and carries the release to open", "v0.4.0", result.Latest?.TagName);
        }

        using (var checker = new UpdateChecker(new ThrowingHandler()))
        {
            var result = await checker.CheckAsync(current);
            t.Equal("offline or unreachable is reported, never thrown", UpdateCheckOutcome.CheckFailed, result.Outcome);
        }
    }
}
