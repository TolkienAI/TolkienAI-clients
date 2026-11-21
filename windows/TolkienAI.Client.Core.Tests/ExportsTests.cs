using System.Text.Json;
using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

/// <summary>The Markdown a right-click copy produces, and the chief's own blurb in its sidebar row.</summary>
public static class ExportsTests
{
    public static Task RunAsync(T t)
    {
        Console.WriteLine("--- exports: copy as Markdown, and the chief's own blurb");

        t.Equal("one message: who, when, what", "**You** · 5:11 AM\n\nhello\n\n".Replace("\n", Environment.NewLine),
            Exports.MessageMarkdown("You", "5:11 AM", "hello"));
        t.Equal("a message with no time has no dot", "**Wren**\n\nok\n\n".Replace("\n", Environment.NewLine),
            Exports.MessageMarkdown("Wren", "", "ok"));
        t.Equal("small print is quoted underneath, line by line", "**Wren**\n\nok\n\n> gemini\n> 110 tok\n\n".Replace("\n", Environment.NewLine),
            Exports.MessageMarkdown("Wren", "", "ok", "gemini\r\n110 tok"));

        var history = JsonSerializer.Deserialize<List<HistoryMessage>>("""
            [{"role":"user","text":"draft a post about owls","at":"2026-11-21T05:11:00-0800"},
             {"role":"assistant","text":"Wren here. You said: draft a post about owls","at":"2026-11-21T05:11:09-0800","brain":"gemini","status":"complete"},
             {"role":"assistant","text":"","brain":"gemini"},
             {"role":"assistant","text":"Quill is done.","kind":"crew_report","bot":"Quill","brain":"gemini","status":"incomplete"}]
            """)!;
        var md = Exports.ThreadMarkdown("Wren", "draft a post about owls", "crew-wren-t-1", history, new DateTime(2026, 11, 21, 6, 30, 0));
        t.Check("a thread has a title and says when it was exported", md.StartsWith("# TolkienAI — Wren: draft a post about owls") && md.Contains("Exported 2026-11-21 06:30 · thread `crew-wren-t-1`"), md);
        t.Check("your lines are You, the bot's are the bot's name", md.Contains("**You** · ") && md.Contains("**Wren** · "));
        t.Check("a chief's report names the bot it is about", md.Contains("**TolkienAI (report on Quill)**"));
        t.Check("the brain and a not-complete status are in the small print", md.Contains("> gemini") && md.Contains("> gemini · incomplete"));
        t.Check("an empty message is left out", md.Split("**Wren**").Length == 2);

        t.Equal("the chief's row says the shipped line when nothing is set", "Talks with you, hands out the work, reports back.", Team.ChiefBlurb("the chief — talks with you, hands out the work, reports back"));
        t.Equal("…and for the older service's short role", "Talks with you, hands out the work, reports back.", Team.ChiefBlurb("the chief"));
        t.Equal("…and for none", "Talks with you, hands out the work, reports back.", Team.ChiefBlurb(""));
        t.Equal("the owner's own blurb shows instead", "runs the crew", Team.ChiefBlurb("runs the crew"));

        // The chief's settings come back with the lock flags the panel follows.
        var detail = JsonSerializer.Deserialize<BotDetail>("""
            {"ok":true,"bot":{"id":"chief","name":"Boss","role":"runs the crew","is_chief":true,"avatar":{"color":"#6fb39f","glyph":"T"},"tools":["read_file"],"brain":"alt"},
             "tasks":[],"threads":[],
             "identity":{"name":"Boss","blurb":"runs the crew","avatar":{"color":"#6fb39f","glyph":"T"},"editable":["name","blurb","avatar"]},
             "soul":{"text":"","max_chars":20000},
             "model":{"brain":"alt","effective":"alt","editable":true,"note":"","choices":[]},
             "permissions":{"tools":["read_file"],"ask_first":["read_file"],"editable":true,"available":[]},
             "access":{"doors":{"app":true},"editable":false}}
            """)!;
        t.Check("the chief's name, brain and permissions are read as editable, its doors are not",
            detail.Identity!.Editable.Contains("name") && detail.Model!.Editable && detail.Permissions!.Editable && !detail.Access!.Editable);
        t.Equal("the chief's own tools and brain are read from the card", ("alt", 1), (detail.Bot.Brain, detail.Bot.Tools.Count));
        return Task.CompletedTask;
    }
}
