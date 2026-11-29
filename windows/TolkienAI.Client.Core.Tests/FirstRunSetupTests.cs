using System.Net;
using System.Net.Http;
using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

public static class FirstRunSetupTests
{
    public static async Task RunAsync(T t)
    {
        Console.WriteLine("--- single-machine loopback & first-run plain-words setup");

        // 1. BaseUrlGuard allows loopback for single-machine installs while still blocking LAN/public hosts
        var loop1 = BaseUrlGuard.Check("http://localhost:8787/");
        t.Equal("loopback localhost allowed", "http://localhost:8787", loop1.ToString().TrimEnd('/'));
        var loop2 = BaseUrlGuard.Check("http://127.0.0.1:8787");
        t.Equal("loopback IPv4 allowed", "http://127.0.0.1:8787", loop2.ToString().TrimEnd('/'));
        var loop3 = BaseUrlGuard.Check("http://[::1]:8787");
        t.Check("loopback IPv6 allowed", BaseUrlGuard.IsLoopbackHost(loop3.Host));

        var lanBlocked = false;
        try { BaseUrlGuard.Check("http://192.168.1.50:8787"); }
        catch (ArgumentException) { lanBlocked = true; }
        t.Check("LAN address still rejected", lanBlocked);

        var pubBlocked = false;
        try { BaseUrlGuard.Check("https://example.com"); }
        catch (ArgumentException) { pubBlocked = true; }
        t.Check("public internet host still rejected", pubBlocked);

        // 2. PlainWordsSanitizer guarantees zero terminal commands, raw IPs, file paths, or error codes
        var err1 = PlainWordsSanitizer.FriendlyMessage(
            new ApiException(401, "unauthorized", "HTTP 401 unauthorized at http://127.0.0.1:8787: run `tolkienai pair --name PC` in powershell"));
        t.Check("401 message has zero raw IP, HTTP code, or CLI command",
            !PlainWordsSanitizer.ContainsTechnicalJargon(err1) && err1.Length > 10);

        var err2 = PlainWordsSanitizer.CleanText(
            "Add GEMINI_API_KEY=... to C:\\Users\\alice\\.tolkienai\\secrets.env (mode 600) or pass create=true");
        t.Check("secrets.env / create=true / mode 600 stripped to plain words",
            !PlainWordsSanitizer.ContainsTechnicalJargon(err2));

        var err3 = PlainWordsSanitizer.FriendlyMessage(
            new ApiException(403, "wrong_passphrase", "Vault wrong_passphrase (HTTP 403)"));
        t.Check("wrong passphrase gives plain guidance",
            err3.Contains("passphrase", StringComparison.OrdinalIgnoreCase) && !PlainWordsSanitizer.ContainsTechnicalJargon(err3));

        foreach (var copy in new[]
        {
            "TolkienAI is installed on this computer. Let's connect your workspace, pair your phone if you'd like, and choose your AI model — all right here, with no terminal.",
            "Connect to TolkienAI on another computer instead",
            "Pair the TolkienAI phone app so you can chat on the go and approve or deny requests from your pocket.",
            "Scan this QR code from the TolkienAI app on your phone while both devices are signed in to your Tailscale account.",
        })
        {
            t.Check("welcome/setup copy passes plain-words check: " + copy[..24], !PlainWordsSanitizer.ContainsTechnicalJargon(copy) && PlainWordsSanitizer.CleanText(copy, copy) == copy);
        }

        // 3. All cloud provider cards use plain words and HTTPS console links
        t.Check("cloud provider catalog non-empty", FirstRunCatalog.CloudProviders.Count >= 5);
        foreach (var p in FirstRunCatalog.CloudProviders)
        {
            t.Check($"provider {p.Id}: plain words and HTTPS URL",
                !PlainWordsSanitizer.ContainsTechnicalJargon(p.Subtitle)
                && p.ConsoleUrl.StartsWith("https://", StringComparison.Ordinal));
        }

        // 4. OllamaClientProber parses installed local models and gives plain-words status
        var tagsJson = """{"models":[{"name":"qwen3.5:4b"},{"name":"gemma4:12b"}]}""";
        var parsed = OllamaClientProber.ParseModelNames(tagsJson);
        t.Seq("Ollama model list parsed cleanly", new[] { "qwen3.5:4b", "gemma4:12b" }, parsed);

        var okHandler = new StubHttpHandler(HttpStatusCode.OK, tagsJson);
        var detected = await OllamaClientProber.ProbeAsync(installedOnPc: true, okHandler);
        t.Check("Ollama running status is plain words with models",
            detected.IsRunning && detected.Models.Count == 2 && !PlainWordsSanitizer.ContainsTechnicalJargon(detected.PlainStatus));

        var downHandler = new StubHttpHandler(null, "");
        var sleeping = await OllamaClientProber.ProbeAsync(installedOnPc: true, downHandler);
        t.Check("Ollama installed-but-asleep status is plain words",
            !sleeping.IsRunning && sleeping.IsInstalledOnPc && !PlainWordsSanitizer.ContainsTechnicalJargon(sleeping.PlainStatus));
    }

    private sealed class StubHttpHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode? _code;
        private readonly string _body;
        public StubHttpHandler(HttpStatusCode? code, string body) { _code = code; _body = body; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (_code is null) throw new HttpRequestException("Connection refused");
            return Task.FromResult(new HttpResponseMessage(_code.Value) { Content = new StringContent(_body) });
        }
    }
}
