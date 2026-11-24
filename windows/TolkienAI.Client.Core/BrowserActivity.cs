using System.Text.RegularExpressions;

namespace TolkienAI.Client;

/// <summary>What one `browser` tool call did, read from its own action text (the plugin's `action_text`,
/// the same line the owner's audit log carries) — never a new service read.</summary>
public enum BrowserActionKind { Open, Read, Click, Fill, Submit, Back, Other }

public sealed record BrowserActivity(BrowserActionKind Kind, string Target, string Status, string Raw)
{
    /// <summary>A short line for the activity list.</summary>
    public string Summary => Kind switch
    {
        BrowserActionKind.Open => $"Opened {Target}",
        BrowserActionKind.Read => "Read the current page again",
        BrowserActionKind.Click => $"Clicked {(Target.Length == 0 ? "a link" : Target)}",
        BrowserActionKind.Fill => $"Filled in {(Target.Length == 0 ? "a form" : Target)} (nothing sent yet)",
        BrowserActionKind.Submit => $"Submitted {(Target.Length == 0 ? "a form" : Target)}",
        BrowserActionKind.Back => "Went back a page",
        _ => Raw.StartsWith("browser:") ? Raw["browser:".Length..].Trim() : Raw,
    };
}

/// <summary>
/// Parses the chief's tools_used for this turn (already served by POST /api/v1/chat, the same list the
/// message footer builds from in <see cref="CrewSession"/>) into a structured feed for the Browser agent
/// view. No new service read: the plugin logs only the address and the action, never the page title, so
/// "current page" below is the address of the last open/click only.
/// </summary>
public static class BrowserActivityParser
{
    private static readonly Regex OpenRx = new(@"^browser: open (.+)$");
    private static readonly Regex ClickRx = new(@"^browser: click (link \d+)$");
    private static readonly Regex FillRx = new(@"^browser: fill (form \d+)$");
    private static readonly Regex SubmitRx = new(@"^browser: submit (form \d+)");

    public static List<BrowserActivity> Parse(IEnumerable<ToolUse> toolsUsed) =>
        toolsUsed.Where(u => u.Tool == "browser").Select(ToActivity).ToList();

    /// <summary>The address of the page the agent is most likely looking at right now, if any action said so.</summary>
    public static string? CurrentPageUrl(IReadOnlyList<BrowserActivity> activities) =>
        activities.LastOrDefault(a => a.Kind is BrowserActionKind.Open or BrowserActionKind.Click)?.Target;

    private static BrowserActivity ToActivity(ToolUse use)
    {
        var action = use.Action;
        var m = OpenRx.Match(action);
        if (m.Success) return new BrowserActivity(BrowserActionKind.Open, m.Groups[1].Value.Trim(), use.Status, action);
        m = ClickRx.Match(action);
        if (m.Success) return new BrowserActivity(BrowserActionKind.Click, m.Groups[1].Value, use.Status, action);
        m = FillRx.Match(action);
        if (m.Success) return new BrowserActivity(BrowserActionKind.Fill, m.Groups[1].Value, use.Status, action);
        m = SubmitRx.Match(action);
        if (m.Success) return new BrowserActivity(BrowserActionKind.Submit, m.Groups[1].Value, use.Status, action);
        if (action == "browser: back") return new BrowserActivity(BrowserActionKind.Back, "", use.Status, action);
        if (action == "browser: read") return new BrowserActivity(BrowserActionKind.Read, "", use.Status, action);
        return new BrowserActivity(BrowserActionKind.Other, "", use.Status, action);
    }
}
