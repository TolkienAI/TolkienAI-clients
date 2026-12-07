using System.Text.Json;
using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

/// <summary>
/// Section 10 of the served contract on the client side: the replies are the real service's own (captured from
/// tests/test_bot_settings.py's rig into fixtures/), and the requests are checked byte for byte.
/// </summary>
public static class SettingsTests
{
    private static string Fixture(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", name + ".json"));

    public static async Task RunAsync(T t)
    {
        Console.WriteLine("--- bot settings: rules (no network)");
        var cmds = new List<CustomCommand>
        {
            new() { Name = "tldr", Description = "Sum it up", Prompt = "Summarise in three lines:\n{input}" },
            new() { Name = "spell", Description = "Check spelling", Prompt = "Check the spelling." },
        };
        t.Equal("a /command expands {input} with the words after it", "Summarise in three lines:\nthe post", SlashCommands.Match("/tldr  the post ", cmds)?.Text);
        t.Equal("…or adds them after a prompt without {input}", "Check the spelling.\n\nmy draft", SlashCommands.Match("/spell my draft", cmds)?.Text);
        t.Equal("…and sends the prompt alone with nothing after it", "Check the spelling.", SlashCommands.Match("/spell", cmds)?.Text);
        t.Check("a name that is not a command does not match", SlashCommands.Match("/nope x", cmds) is null && SlashCommands.Match("tldr x", cmds) is null);
        t.Check("the name must end at a space: /tldrx is not /tldr", SlashCommands.Match("/tldrx", cmds) is null);
        t.Check("the chief's own /task is reserved, never a custom command", SlashCommands.IsReserved("task") && !SlashCommands.IsReserved("tldr"));
        t.Seq("the composer offers commands while /… is typed", new[] { "spell" }, SlashCommands.Hints("/sp", cmds).Select(c => c.Name));
        t.Seq("…and none once a space is typed", Array.Empty<string>(), SlashCommands.Hints("/tldr x", cmds).Select(c => c.Name));
        t.Check("// is how to send text that starts with a slash, and a path is not a command",
            SlashCommands.NameIn("//tldr x") is null && SlashCommands.NameIn("/var/log/syslog shows errors") is null && SlashCommands.NameIn(" /tldr x") == "tldr");
        t.Equal("…\"//text\" goes out as \"/text\"", ("/tldr is a command", "/var/log/x", "plain"),
            (SlashCommands.Literal("//tldr is a command"), SlashCommands.Literal("/var/log/x"), SlashCommands.Literal(" plain ")));
        t.Equal("an unknown command is named; known, reserved, // and paths are not", ("nope", (string?)null, (string?)null, (string?)null, (string?)null),
            (SlashCommands.Unknown("/nope x", cmds), SlashCommands.Unknown("/tldr x", cmds), SlashCommands.Unknown("/task x", cmds),
             SlashCommands.Unknown("//nope", cmds), SlashCommands.Unknown("/etc/hosts", cmds)));
        t.Equal("sizes in plain words", ("389 B", "2.4 KB", "1.3 MB"), (Words.Bytes(389), Words.Bytes(2458), Words.Bytes(1_363_149)));
        var now = DateTimeOffset.Parse("2026-11-14T23:10:00-08:00");
        t.Equal("ago in plain words", ("13 minutes ago", "3 days ago", "just now"),
            (Words.Ago("2026-11-14T22:57:00-0800", now), Words.Ago("2026-11-11T23:00:00-0800", now), Words.Ago("2026-11-14T23:09:50-0800", now)));
        var change = new MemoryChange { By = "node:n-1", ByName = "Errin's PC", Action = "edited", File = "topics/wifi.md", At = "2026-11-14T22:57:00-0800", Added = 1 };
        t.Equal("a change says who, what and when", "Errin's PC edited the wifi topic · 13 minutes ago", Words.Change(change, "Wren", now));
        t.Equal("…and how much", "+1 −0", Words.Counts(change));
        t.Equal("a topic name as the service will store it", ("my-clients", "notes.v2", ""), (TopicNames.Normalize("My Clients.md"), TopicNames.Normalize(" Notes.v2 "), TopicNames.Normalize("!!!")));

        var body = JsonSerializer.Serialize(new SettingsChange
        {
            Name = "Wren", Look = new Look { Style = "mascot", Shape = "rounded", Body = "drop", Expression = "wink", Features = "dark" },
            Soul = "Dry wit.", Brain = "", AskFirst = new[] { "write_file" }, Doors = new Dictionary<string, bool> { ["web"] = false },
            SetDevices = true, Alerts = new Dictionary<string, bool> { ["task_done"] = false },
        }.ToBody());
        t.Equal("a settings change sends only its parts, the default brain as null, devices as null = everyone",
            """{"identity":{"name":"Wren","avatar":{"style":"mascot","shape":"rounded","body":"drop","expression":"wink","features":"dark"}},"soul":{"text":"Dry wit."},"model":{"brain":null},"permissions":{"ask_first":["write_file"]},"access":{"doors":{"web":false},"devices":null},"voice":{"alerts":{"task_done":false}}}""",
            body);
        t.Check("an empty change is seen as empty", new SettingsChange().IsEmpty && !new SettingsChange { Tools = Array.Empty<string>() }.IsEmpty);
        t.Equal("a schedule's body: weekly", """{"kind":"weekly","at":"08:30","days":["mon","fri"]}""",
            JsonSerializer.Serialize(new Schedule { Kind = "weekly", At = "08:30", Days = new() { "mon", "fri" } }.ToBody()));
        t.Equal("a schedule's body: hourly", """{"kind":"hourly","hours":3}""", JsonSerializer.Serialize(new Schedule { Kind = "hourly", Hours = 3 }.ToBody()));
        t.Equal("a schedule's body: once", """{"kind":"once","at":"2026-01-01 08:00"}""",
            JsonSerializer.Serialize(new Schedule { Kind = "once", At = "2026-01-01 08:00" }.ToBody()));
        t.Equal("a schedule's body: limit_reset with a named provider", """{"kind":"limit_reset","brain":"anthropic"}""",
            JsonSerializer.Serialize(new Schedule { Kind = "limit_reset", Brain = "anthropic" }.ToBody()));
        t.Equal("a schedule's body: limit_reset with no provider is the engine's own limit",
            """{"kind":"limit_reset","brain":null}""", JsonSerializer.Serialize(new Schedule { Kind = "limit_reset" }.ToBody()));
        t.Equal("a schedule's body: until", """{"kind":"until","condition":"the deploy finished","minutes":15}""",
            JsonSerializer.Serialize(new Schedule { Kind = "until", Condition = "the deploy finished", Minutes = 15 }.ToBody()));
        t.Equal("…until defaults its check interval to 30 minutes", """{"kind":"until","condition":"it is done","minutes":30}""",
            JsonSerializer.Serialize(new Schedule { Kind = "until", Condition = "it is done" }.ToBody()));

        t.Equal("a one-off that never ran was switched off by hand", "switched off — it will not run",
            Words.NextStatus(new Routine { Schedule = new Schedule { Kind = "once" }, Enabled = false, Runs = 0 }));
        t.Equal("once/limit_reset auto-disable the moment they fire, so runs > 0 means it already ran",
            "done — it already ran", Words.NextStatus(new Routine { Schedule = new Schedule { Kind = "once" }, Enabled = false, Runs = 1 }));
        t.Check("an enabled routine always shows its next run, whatever its kind",
            Words.NextStatus(new Routine { Schedule = new Schedule { Kind = "until", Condition = "the deploy finished" }, Enabled = true, Runs = 3, NextRunAt = "2026-01-01T08:00:00-0800" }).StartsWith("next:"));
        t.Equal("\"until\" disables only when its bot resolves the condition as met", "resolved — the condition was met",
            Words.NextStatus(new Routine { Schedule = new Schedule { Kind = "until", Condition = "the deploy finished" }, Enabled = false, Runs = 3 }));
        t.Equal("an \"until\" switched off before its first check is just switched off", "switched off — it will not run",
            Words.NextStatus(new Routine { Schedule = new Schedule { Kind = "until", Condition = "the deploy finished" }, Enabled = false, Runs = 0 }));

        Console.WriteLine("--- bot settings: the API calls (the real service's replies, canned)");
        var canned = new Canned()
            .On("GET /api/v1/bots", 200, Fixture("bots"))
            .On("GET /api/v1/bots/wren", 200, Fixture("detail"))
            .On("PUT /api/v1/bots/wren", 200, Fixture("detail"))
            .On("PUT /api/v1/bots/wren/avatar", 200, Fixture("detail"))
            .On("PUT /api/v1/bots/wren/memory", 200, Fixture("memory_put"))
            .On("GET /api/v1/bots/wren/memory/topics", 200, Fixture("topics"))
            .On("POST /api/v1/bots/wren/memory/topics", 200, Fixture("topic_post"))
            .On("GET /api/v1/bots/wren/memory/logs", 200, Fixture("logs"))
            .On("GET /api/v1/bots/wren/memory/changes", 200, Fixture("changes"))
            .On("POST /api/v1/bots/wren/memory/changes/c-00000001/undo", 200, Fixture("undo"))
            .On("GET /api/v1/bots/wren/skills", 200, Fixture("skills"))
            .On("GET /api/v1/bots/wren/usage", 200, Fixture("usage"))
            .On("GET /api/v1/bots/chief/history", 200, Fixture("history"))
            .On("GET /api/v1/commands", 200, Fixture("commands"))
            .On("POST /api/v1/commands", 200, Fixture("commands"))
            .On("GET /api/v1/library", 200, Fixture("library"))
            .On("GET /api/v1/library/file", 200, Fixture("library_file"))
            .On("GET /api/v1/routines", 200, Fixture("routines"))
            .On("POST /api/v1/routines", 200, Fixture("routine"))
            .On("POST /api/v1/chat", 200, """{"ok":true,"turn_id":"t9","session_id":"windows-n-1","brain":"gemini","model":"fake-1","text":"4","status":"complete","note":"","tools_used":[],"counter":{"turn":{"total_tokens":110},"session":{"total_tokens":330}},"private":true}""")
            .On("GET /api/v1/chat/history", 200, """{"ok":true,"messages":[]}""");
        using var api = new ApiClient("https://example.ts.net:8443", canned);

        var list = await api.BotsAsync("T");
        var wrenCard = list.Bots.First(b => b.Id == "wren");
        t.Equal("a card carries its look", ("mascot", "drop", "wink", false), (wrenCard.Look.Style, wrenCard.Look.Body, wrenCard.Look.Expression, wrenCard.Look.HasImage));
        var detail = await api.BotAsync("T", "wren");
        t.Check("the detail has every settings section", detail.HasSettings && detail.Model is not null && detail.Permissions is not null && detail.Access is not null && detail.Voice is not null);
        t.Equal("identity: name, blurb, look, what can be edited", ("Wren", "drafts blog posts", "mascot", "drop", 3),
            (detail.Identity!.Name, detail.Identity.Blurb, detail.Identity.Avatar.Style, detail.Identity.Avatar.Body, detail.Identity.Editable.Count));
        t.Equal("identity: the builder's choices come from the service", (10, 10, 4), (detail.Identity.Options.Bodies.Count, detail.Identity.Options.Expressions.Count, detail.Identity.Options.Shapes.Count));
        t.Check("identity: no image provider → generate is off, with why", !detail.Identity.Generate.Available && detail.Identity.Generate.Why.Contains("No image provider"));
        t.Equal("soul", ("Dry wit.", 20000), (detail.Soul!.Text, detail.Soul.MaxChars));
        var radium = detail.Model!.Choices.First(c => c.Name == "radium");
        t.Check("model: Radium is listed, unavailable, with what is missing", !radium.Available && !radium.Configured && radium.Missing.Contains("RADIUM_API_KEY"));
        t.Equal("permissions: tools on, ask first, every tool with its policy", (3, "write_file", 5),
            (detail.Permissions!.Tools.Count, detail.Permissions.AskFirst.Single(), detail.Permissions.Available.Count));
        t.Equal("access: doors and devices", (true, false, true), (detail.Access!.Doors["app"], detail.Access.Doors["web"], detail.Access.Devices is null));
        t.Equal("voice: alerts and playback", (false, true, false), (detail.Voice!.Alert("task_done"), detail.Voice.Alert("approval_needed"), detail.Voice.Playback.Available));

        await api.SaveSettingsAsync("T", "wren", new SettingsChange { Soul = "Plain." });
        t.Equal("a settings save is a PUT with only the soul", ("PUT", "/api/v1/bots/wren", """{"soul":{"text":"Plain."}}"""),
            (canned.Seen[^1].Method, canned.Seen[^1].PathAndQuery, canned.Seen[^1].Body));
        t.Check("…with a Content-Length", canned.Seen[^1].Length > 0);
        await api.UploadAvatarAsync("T", "wren", new byte[] { 0x89, 0x50, 0x4e, 0x47 });
        t.Equal("a picture goes up as base64 JSON", """{"image":"iVBORw=="}""", canned.Seen[^1].Body);

        var saved = await api.SaveMemoryAsync("T", "wren", "one\nthree\n");
        t.Equal("MEMORY.md saves the whole file and reads the change", ("one\nthree\n", "edited", 1, 1),
            (saved.Text, saved.Change!.Action, saved.Change.Added, saved.Change.Removed));
        var topic = await api.CreateTopicAsync("T", "wren", "My Clients", "Acme");
        t.Equal("a new topic: the service's name for it", ("my-clients", "Acme", """{"name":"My Clients","text":"Acme"}"""), (topic.Name, topic.Text, canned.Seen[^1].Body));
        t.Equal("topics are listed with size", ("my-clients", 4L), ((await api.TopicsAsync("T", "wren"))[0].Name, (await api.TopicsAsync("T", "wren"))[0].Bytes));
        var logs = await api.LogsAsync("T", "wren");
        t.Check("a daily log carries its text", logs.Count == 1 && logs[0].Text.Contains("draft it") && logs[0].Lines == 1);
        var changes = await api.ChangesAsync("T", "wren");
        t.Equal("changes: newest first, with their counts", ("created", "edited", "created"), (changes[0].Action, changes[1].Action, changes[2].Action));
        await api.UndoAsync("T", "wren", "c-00000001", force: true);
        t.Equal("an undo that would lose later changes is only sent with force, after the owner said yes", """{"force":true}""", canned.Seen[^1].Body);
        var (undo, after) = await api.UndoAsync("T", "wren", "c-00000001");
        t.Equal("…and a plain undo sends nothing else", "{}", canned.Seen[^1].Body);
        t.Equal("undo is a POST to the change and returns the undo", ("POST", "/api/v1/bots/wren/memory/changes/c-00000001/undo", "undone"),
            (canned.Seen[^1].Method, canned.Seen[^1].PathAndQuery, undo!.Action));
        t.Check("…and the list, with the undone change marked", after.Any(c => c.UndoneBy == undo.Id));
        var skills = await api.SkillsAsync("T", "wren");
        t.Equal("skills: name, description, source, on", ("edl", "Qualcomm EDL work", "github:someone/pack/skills/edl", true),
            (skills[0].Name, skills[0].Description, skills[0].Source, skills[0].Enabled));
        var usage = await api.BotUsageAsync("T", "wren");
        t.Equal("usage: the bot's bucket, by brain, its turns", (110L, 110L, 1), (usage.AllTime.TotalTokens, usage.AllTimeByBrain["gemini"].TotalTokens, usage.Recent.Count));
        var history = await api.BotHistoryAsync("T", "chief");
        t.Check("history reads conversations and tasks", history.Conversations is not null && history.Tasks is not null);
        var listed = await api.SaveCommandAsync("T", "tldr", "Sum it up", "Summarise: {input}");
        t.Equal("a command is saved with its three parts", ("""{"name":"tldr","description":"Sum it up","prompt":"Summarise: {input}"}""", "tldr"), (canned.Seen[^1].Body, listed[0].Name));
        var library = await api.LibraryAsync("T");
        t.Equal("the library lists workspace files", ("notes/todo.md", 7L), (library.Files[0].Path, library.Files[0].Bytes ?? 0));
        var file = await api.LibraryFileAsync("T", "notes/todo.md");
        t.Equal("…and opens one by its path", ("/api/v1/library/file?path=notes%2Ftodo.md", "- milk\n"), (canned.Seen[^1].PathAndQuery, file.Text));
        var routines = await api.RoutinesAsync("T");
        t.Equal("routines: when, next run, and the engine", ("Mon, Fri at 08:30", true, true),
            (routines.Routines[0].When, routines.Routines[0].NextRunAt is not null, routines.Engine.Running));
        await api.AddRoutineAsync("T", "wren", "Summarise my inbox", new Schedule { Kind = "daily", At = "08:30" }, sessionId: "windows-n-1");
        t.Equal("a new routine sends bot, text, schedule and the chat for its reports",
            """{"bot":"wren","text":"Summarise my inbox","title":"","schedule":{"kind":"daily","at":"08:30"},"enabled":true,"session_id":"windows-n-1"}""", canned.Seen[^1].Body);

        Console.WriteLine("--- bot settings: the session (private mode, /commands, the brain picker)");
        var session = new CrewSession(api, () => "T", "windows-n-1");
        await session.RefreshCommandsAsync();
        t.Equal("the session reads the commands", "tldr", session.Commands.Single().Name);
        session.PrivateMode = true;
        session.ChiefBrain = "gemini";
        await session.SendToChiefAsync("/tldr the long post");
        var sent = canned.Seen.Last(x => x.PathAndQuery == "/api/v1/chat").Body;
        t.Equal("a private /command goes out expanded, private, on the picked brain",
            """{"session_id":"windows-n-1","text":"Summarise: the long post","brain":"gemini","private":true}""", sent);
        await session.LoadChiefHistoryAsync();
        var items = session.ChiefItems;
        t.Equal("the private exchange stays in this window (the service kept nothing)", ("/tldr the long post", "4"), (items[^2].Text, items[^1].Text));
        t.Check("…marked private, with the command it ran", items[^1].Footer.Contains("private") && items[^1].Footer.Contains("ran /tldr"));
        t.Equal("the token counter follows the reply", (330L, 110L), (session.SessionTokens, session.LastTurnTokens));
        var before = canned.Seen.Count;
        t.Check("the window can ask first, and keep the draft, when a /command does not exist", session.RejectUnknownCommand("/nothing here") && canned.Seen.Count == before);
        await session.SendToChiefAsync("/nothing here");
        t.Check("an unknown /command is not sent, and says why", canned.Seen.Count == before && session.ChiefItems[^1].Kind == ChatItemKind.Note
            && session.ChiefItems[^1].Text.Contains("no /nothing command") && session.ChiefItems[^1].Text.Contains("/tldr"));
        await session.SendToChiefAsync("//etc is where the config lives");
        t.Equal("\"//\" sends text that starts with a slash", "/etc is where the config lives",
            JsonDocument.Parse(canned.Seen.Last(x => x.PathAndQuery == "/api/v1/chat").Body).RootElement.GetProperty("text").GetString());
        var old = new Canned().On("POST /api/v1/chat", 200, """{"ok":true,"turn_id":"t8","brain":"gemini","text":"4","status":"complete","counter":{"turn":{"total_tokens":110},"session":{"total_tokens":110}}}""")
            .On("GET /api/v1/chat/history", 200, """{"ok":true,"messages":[]}""").On("GET /api/v1/commands", 404, """{"ok":false,"error":"no","code":"not_found"}""");
        using (var oldApi = new ApiClient("https://example.ts.net:8443", old))
        {
            var oldSession = new CrewSession(oldApi, () => "T", "windows-n-2") { PrivateMode = true };
            await oldSession.SendToChiefAsync("what is 2+2?");
            t.Check("a service that ignores private mode is called out, never shown as private",
                oldSession.ChiefItems.Any(i => i.Kind == ChatItemKind.Note && i.Text.StartsWith("Not private"))
                && !oldSession.ChiefItems.Any(i => i.Footer.Contains("not kept")));
        }
        session.PrivateMode = false;
        session.ChiefBrain = null;
        await session.SendToChiefAsync("/task find a bot for this");
        t.Equal("the chief's own /task goes through untouched", """{"session_id":"windows-n-1","text":"/task find a bot for this"}""",
            canned.Seen.Last(x => x.PathAndQuery == "/api/v1/chat").Body);

        Console.WriteLine("--- the private tab: its own place, not a toggle on the chief's chat");
        t.Check("starts empty", session.PrivateItems.Count == 0);
        await session.SendPrivateTabAsync("hello");
        t.Equal("a tab message is always private, with no brain picked", """{"session_id":"windows-n-1","text":"hello","private":true}""",
            canned.Seen.Last(x => x.PathAndQuery == "/api/v1/chat").Body);
        t.Equal("both lines land in the tab, the owner's marked private", ("hello", "private", "4"),
            (session.PrivateItems[^2].Text, session.PrivateItems[^2].Footer, session.PrivateItems[^1].Text));
        t.Check("none of this reaches the chief's own chat", !session.ChiefItems.Any(i => i.Text == "hello"));
        await session.SendPrivateTabAsync("/tldr the long post");
        t.Equal("a /command still expands in the tab (shown as typed, sent expanded)", ("/tldr the long post", """{"session_id":"windows-n-1","text":"Summarise: the long post","private":true}"""),
            (session.PrivateItems[^2].Text, canned.Seen.Last(x => x.PathAndQuery == "/api/v1/chat").Body));
        t.Check("…and the reply says which command ran", session.PrivateItems[^1].Footer.Contains("ran /tldr"));
        session.ClosePrivateTab();
        t.Check("closing wipes it — there was never anything to tell the service", session.PrivateItems.Count == 0);

        var chiefCountBefore = session.ChiefItems.Count;
        var sentBefore = canned.Seen.Count;
        await session.SendPrivateTabAsync("/nothing here");
        t.Check("an unknown /command in the tab is not sent, and says why — in the tab, not the chief's chat",
            canned.Seen.Count == sentBefore && session.PrivateItems[^1].Kind == ChatItemKind.Note
            && session.PrivateItems[^1].Text.Contains("no /nothing command") && session.ChiefItems.Count == chiefCountBefore);

        var dishonest = new Canned().On("POST /api/v1/chat", 200, """{"ok":true,"turn_id":"t10","brain":"gemini","text":"4","status":"complete","counter":{"turn":{"total_tokens":110},"session":{"total_tokens":110}}}""");
        using var dishonestApi = new ApiClient("https://example.ts.net:8443", dishonest);
        var dishonestSession = new CrewSession(dishonestApi, () => "T", "windows-n-3");
        await dishonestSession.SendPrivateTabAsync("what is 2+2?");
        t.Check("a service that ignores private mode is called out here too, never shown as private",
            dishonestSession.PrivateItems.Any(i => i.Kind == ChatItemKind.Note && i.Text.StartsWith("Not private"))
            && dishonestSession.PrivateItems[0].Footer != "private");
    }
}
