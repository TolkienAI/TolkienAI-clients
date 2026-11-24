using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

internal static class BrowserActivityParserTests
{
    private static ToolUse Use(string tool, string status, string action) => new() { Tool = tool, Status = status, Action = action };

    public static void Run(T t)
    {
        t.Seq("browser agent: ignores tool uses from other tools", Array.Empty<BrowserActionKind>(),
            BrowserActivityParser.Parse(new[] { Use("web_fetch", "ok", "web_fetch: https://example.com") }).Select(a => a.Kind));

        var parsed = BrowserActivityParser.Parse(new[]
        {
            Use("browser", "ok", "browser: open https://example.com/pricing"),
            Use("browser", "ok", "browser: click link 3"),
            Use("browser", "ok", "browser: fill form 0"),
            Use("browser", "ok", "browser: submit form 0"),
            Use("browser", "ok", "browser: back"),
            Use("browser", "ok", "browser: read"),
        });
        t.Seq("browser agent: parses each action kind", new[]
        {
            BrowserActionKind.Open, BrowserActionKind.Click, BrowserActionKind.Fill,
            BrowserActionKind.Submit, BrowserActionKind.Back, BrowserActionKind.Read,
        }, parsed.Select(a => a.Kind));
        t.Equal("browser agent: open target is the address", "https://example.com/pricing", parsed[0].Target);
        t.Equal("browser agent: click target is the link", "link 3", parsed[1].Target);
        t.Equal("browser agent: open summary", "Opened https://example.com/pricing", parsed[0].Summary);
        t.Equal("browser agent: click summary", "Clicked link 3", parsed[1].Summary);

        var currentPage = BrowserActivityParser.Parse(new[]
        {
            Use("browser", "ok", "browser: open https://a.example"),
            Use("browser", "ok", "browser: click link 1"),
            Use("browser", "ok", "browser: fill form 0"),
        });
        t.Equal("browser agent: current page follows the last open or click only", "link 1", BrowserActivityParser.CurrentPageUrl(currentPage));

        var noPageYet = BrowserActivityParser.Parse(new[] { Use("browser", "ok", "browser: read") });
        t.Check("browser agent: current page is null with no open or click yet", BrowserActivityParser.CurrentPageUrl(noPageYet) is null);
    }
}
