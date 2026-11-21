using System.Text;

namespace TolkienAI.Client;

/// <summary>
/// Plain-text exports of what is on screen: one chat message, or a whole thread, as Markdown.
/// Pure text in, text out: the window decides where it goes (the clipboard, a file).
/// </summary>
public static class Exports
{
    /// <summary>One message: who said it (and when), its text, and its small print quoted underneath.</summary>
    public static string MessageMarkdown(string who, string time, string text, string meta = "")
    {
        var md = new StringBuilder();
        md.AppendLine($"**{who}**{(time.Length > 0 ? " · " + time : "")}").AppendLine();
        md.AppendLine(text).AppendLine();
        if (meta.Length > 0)
        {
            foreach (var line in meta.Split('\n')) md.AppendLine("> " + line.TrimEnd('\r'));
            md.AppendLine();
        }
        return md.ToString();
    }

    /// <summary>
    /// A bot's thread as stored on the service: your messages, the bot's answers, the chief's reports.
    /// <paramref name="exported"/> is passed in so the text is the same every time it is asked for.
    /// </summary>
    public static string ThreadMarkdown(string botName, string title, string threadId, IEnumerable<HistoryMessage> history, DateTime exported)
    {
        var md = new StringBuilder();
        md.AppendLine($"# TolkienAI — {botName}: {title}").AppendLine();
        md.AppendLine($"Exported {exported:yyyy-MM-dd HH:mm} · thread `{threadId}`").AppendLine();
        foreach (var m in history)
        {
            if (m.Text.Length == 0) continue;
            var who = m.Role == "user" ? "You"
                : m.Kind == "crew_report" ? $"TolkienAI (report on {(string.IsNullOrEmpty(m.Bot) ? botName : m.Bot)})"
                : botName;
            var meta = m.Role == "user" || string.IsNullOrEmpty(m.Brain) ? "" : $"{m.Brain}{(string.IsNullOrEmpty(m.Status) || m.Status == "complete" ? "" : " · " + m.Status)}";
            md.Append(MessageMarkdown(who, string.IsNullOrEmpty(m.At) ? "" : Times.Short(m.At), m.Text, meta));
        }
        return md.ToString();
    }
}
