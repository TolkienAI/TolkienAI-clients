using System.Text.Json;
using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

/// <summary>
/// The app half of the crew spec's acceptance tests, run with the Windows app's own client code
/// (ApiClient + CrewSession — the class behind every team screen) against a REAL TolkienAI 0.5.0
/// service: the scratch rig (tools/crew_rig.py), which runs the live repo's routes, crew loop, tool
/// gate, approval queue and sandbox in a throwaway home. Only the brain is a stand-in.
///
/// The rig listens on loopback, which the app's tailnet-only guard refuses, so the client is given a
/// tailnet-shaped address and a handler that carries each request to the rig. Nothing else differs.
/// </summary>
public static class Acceptance
{
    private static string _control = "";
    private static readonly HttpClient Plain = new();

    private static void Say(string text = "") => Console.WriteLine(text);

    private static async Task<JsonElement> ControlAsync(string path) =>
        JsonDocument.Parse(await Plain.GetStringAsync(_control + path)).RootElement;

    private static async Task<List<string>> WorkspaceAsync() =>
        (await ControlAsync("/state")).GetProperty("workspace").EnumerateArray().Select(e => e.GetString() ?? "").ToList();

    private static async Task UntilAsync(string what, Func<Task<bool>> check, int timeoutMs = 20_000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (await check()) return;
            await Task.Delay(250);
        }
        throw new TimeoutException("did not happen in time: " + what);
    }

    /// <summary>Carries requests made to the tailnet-shaped address over to the rig on loopback.</summary>
    private sealed class ToRig : DelegatingHandler
    {
        private readonly Uri _rig;
        public ToRig(Uri rig) : base(new HttpClientHandler { AllowAutoRedirect = false }) => _rig = rig;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            request.RequestUri = new UriBuilder(request.RequestUri!) { Scheme = _rig.Scheme, Host = _rig.Host, Port = _rig.Port }.Uri;
            return base.SendAsync(request, ct);
        }
    }

    /// <summary>Section 10 of the served contract, through the same ApiClient and CrewSession the panel uses.</summary>
    private static async Task SettingsAsync(T t, ApiClient api, CrewSession crew, string token, string nodeId)
    {
        var detail = await api.BotAsync(token, "wren");
        t.Check("the bot's detail carries every settings section", detail.HasSettings && detail.Model is not null && detail.Access is not null);
        Say($"Wren: blurb \"{detail.Identity!.Blurb}\" · look {detail.Identity.Avatar.Style} · soul {detail.Soul!.Text.Length} chars · "
            + $"brains [{string.Join(", ", detail.Model!.Choices.Select(c => c.Name + (c.Available ? "" : " (unavailable)")))}]");
        t.Check("Radium is listed and unavailable, with what is missing", detail.Model.Choices.Any(c => c.Name == "radium" && !c.Available && c.Missing.Length > 0));

        var saved = await api.SaveSettingsAsync(token, "wren", new SettingsChange
        {
            Blurb = "drafts and edits blog posts", Look = new Look { Style = "mascot", Shape = "rounded", Body = "drop", Expression = "wink", Features = "dark" },
            Soul = "Dry wit. Short sentences.\nSign off with a feather.", Tools = new[] { "read_file", "write_file" }, AskFirst = new[] { "write_file" },
            Doors = new Dictionary<string, bool> { ["web"] = false }, Alerts = new Dictionary<string, bool> { ["task_done"] = false },
        });
        Say("PUT settings → changed: " + string.Join(", ", saved.Changed));
        t.Seq("the save says what changed", new[] { "access", "avatar", "blurb", "permissions", "soul", "tools", "voice" }, saved.Changed);
        await crew.RefreshTeamAsync();
        t.Equal("the team card now draws the mascot", ("mascot", "drop"), (crew.Bot("wren")!.Look.Style, crew.Bot("wren")!.Look.Body));
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
        var pictured = await api.UploadAvatarAsync(token, "wren", png);
        var back = await api.AvatarImageAsync(token, "wren");
        t.Check("a picture goes up and comes back byte for byte", pictured.Identity!.Avatar.Image is not null && back is not null && back.SequenceEqual(png));
        await api.DeleteAvatarAsync(token, "wren");

        var mem = await api.SaveMemoryAsync(token, "wren", "Errin's phone is a Pixel.\n");
        var topic = await api.CreateTopicAsync(token, "wren", "Blog Style", "Short paragraphs.");
        Say($"MEMORY.md saved ({mem.Change!.Action}, +{mem.Change.Added}) · topic created as \"{topic.Name}\"");
        t.Equal("the service names the topic its own way", "blog-style", topic.Name);
        await api.SaveMemoryAsync(token, "wren", "Errin's phone is a Pixel 9.\n");
        var changes = await api.ChangesAsync(token, "wren");
        var (undo, _) = await api.UndoAsync(token, "wren", changes[0].Id);
        var restored = await api.MemoryAsync(token, "wren");
        Say($"changes: {string.Join(" | ", changes.Select(c => Words.Change(c, "Wren")))} → undo {changes[0].Id} → MEMORY.md reads \"{restored.Text.Trim()}\"");
        t.Equal("undo puts MEMORY.md back as it was before that change", ("undone", "Errin's phone is a Pixel.\n"), (undo!.Action, restored.Text));

        await crew.OpenBotAsync("wren");
        crew.StartThread();
        var probe = await crew.SendToBotAsync("what do you know? [prompt]");
        await UntilAsync("the prompt probe finishes", async () => { await crew.RefreshOpenBotAsync(); return crew.OpenBot!.Tasks.First(x => x.Id == probe!.Task.Id).Status == "done"; });
        var seen = crew.OpenBot!.Tasks.First(x => x.Id == probe!.Task.Id).Result ?? "";
        Say("what reached Wren's brain: soul " + (seen.Contains("Sign off with a feather.") ? "yes" : "NO") + " · MEMORY.md "
            + (seen.Contains("Errin's phone is a Pixel.") ? "yes" : "NO") + " · topic list " + (seen.Contains("Topic notes on file: blog-style") ? "yes" : "NO"));
        t.Check("Wren's soul, MEMORY.md and topic list reach its brain", seen.Contains("Sign off with a feather.")
            && seen.Contains("Errin's phone is a Pixel.") && seen.Contains("Topic notes on file: blog-style."));

        var commands = await api.SaveCommandAsync(token, "tldr", "Sum it up", "Summarise in one line: {input}");
        await crew.RefreshCommandsAsync();
        crew.PrivateMode = false;
        crew.StartThread();                                    // a new thread with Wren, as "New thread" does
        var sent = await crew.SendToBotAsync("/tldr the blog style topic");
        await UntilAsync("the /command task finishes", async () => { await crew.RefreshOpenBotAsync(); return crew.OpenBot!.Tasks.First(x => x.Id == sent!.Task.Id).Status == "done"; });
        var done = crew.OpenBot!.Tasks.First(x => x.Id == sent!.Task.Id);
        Say($"/tldr in Wren's chat → task text \"{done.Text}\" → \"{done.Result}\"");
        t.Equal("a /command goes out expanded", "Summarise in one line: the blog style topic", done.Text);
        var logs = await api.LogsAsync(token, "wren");
        t.Check("the answered task is in Wren's daily log", logs.Count > 0 && logs[0].Text.Contains("Summarise in one line"));
        if (logs.Count > 0) Say("Wren's daily log: " + logs[0].Text.Trim().Split('\n')[^1]);
        var usage = await api.BotUsageAsync(token, "wren");
        t.Check("Wren's usage counts its turns", usage.AllTime.TotalTokens > 0 && usage.Recent.Count > 0);
        var history = await api.BotHistoryAsync(token, "wren");
        t.Check("Wren's history lists its tasks", history.Tasks.Any(x => x.Id == done.Id));

        await api.SaveSettingsAsync(token, "wren", new SettingsChange { Doors = new Dictionary<string, bool> { ["app"] = false } });
        try
        {
            await api.AssignTaskAsync(token, "wren", "this should not be queued");
            t.Check("with the app door off, Wren takes no work from this PC", false);
        }
        catch (ApiException e)
        {
            Say($"app door off → {e.HttpCode} {e.Code}: {e.Message}");
            t.Equal("with the app door off, Wren takes no work from this PC", (403, "forbidden"), (e.HttpCode, e.Code));
        }
        await api.SaveSettingsAsync(token, "wren", new SettingsChange { Doors = new Dictionary<string, bool> { ["app"] = true } });
        var skills = await api.SkillsAsync(token, "wren");
        t.Equal("a fresh bot has no skills", 0, skills.Count);
        try { await api.ImportSkillsAsync(token, "wren", "not a repository"); t.Check("a bad repository is refused", false); }
        catch (ApiException e) { t.Equal("a bad repository is refused before anything is fetched", 400, e.HttpCode); }

        var library = await api.LibraryAsync(token);
        Say($"library: {library.Files.Count} file(s) [{string.Join(", ", library.Files.Select(f => f.Path))}]");
        t.Check("the library lists the workspace (the earlier approved command made a file)", library.Files.Any(f => f.Path == "win-approved.txt"));
        var routine = await api.AddRoutineAsync(token, "wren", "Summarise my inbox", new Schedule { Kind = "weekly", At = "08:30", Days = new() { "mon", "fri" } },
            sessionId: crew.ChiefSession);
        var off = await api.SetRoutineAsync(token, routine.Id, false);
        Say($"routine {routine.Id}: {routine.When}, next {routine.NextRunAt} → switched off (next: {off.NextRunAt ?? "none"})");
        t.Equal("a routine is made, then switched off", ("Mon, Fri at 08:30", false), (routine.When, off.Enabled));
        await api.DeleteRoutineAsync(token, routine.Id);
        t.Equal("…and deleted", 0, (await api.RoutinesAsync(token)).Routines.Count);
        await api.DeleteCommandAsync(token, "tldr");
        t.Equal("the command is deleted", 0, (await api.CommandsAsync(token)).Count);

        crew.PrivateMode = true;
        await crew.LoadChiefHistoryAsync();
        var kept = crew.ChiefHistory.Count;
        await crew.SendToChiefAsync("what is 2+2? [private]");
        await crew.LoadChiefHistoryAsync();
        Say($"private: \"{crew.ChiefItems[^1].Text}\" · history kept {crew.ChiefHistory.Count - kept} new message(s)");
        t.Equal("a private exchange is not kept by the service", kept, crew.ChiefHistory.Count);
        t.Check("…but shows here, marked private", crew.ChiefItems[^1].Footer.Contains("private"));
        crew.PrivateMode = false;
        _ = commands;
        _ = nodeId;
    }

    public static async Task<int> RunAsync()
    {
        var url = Environment.GetEnvironmentVariable("TOLKIENAI_RIG_URL");
        _control = Environment.GetEnvironmentVariable("TOLKIENAI_RIG_CONTROL") ?? "";
        if (string.IsNullOrEmpty(url) || _control.Length == 0)
        {
            Say("SKIPPED: no scratch rig configured (run tools/run-acceptance.sh windows)");
            return 2;
        }
        var t = new T();
        using var api = new ApiClient("https://rig.tolkienai-test.ts.net", new ToRig(new Uri(url)));
        var health = await api.HealthAsync();
        var code = (await ControlAsync("/code?name=acceptance-windows")).GetProperty("code").GetString()!;
        var paired = await api.PairAsync(code, "Acceptance (.NET)");
        var token = paired.Token;
        var crew = new CrewSession(api, () => token, "windows-" + paired.NodeId);
        Say($"service {health.GetProperty("version").GetString()} at {url} · paired as {paired.NodeId} [{string.Join(", ", paired.Capabilities)}] (code and token not shown)");

        try
        {
            // ------------------------------------------------------------------ 1
            Say();
            Say("=== 1. Team list renders the bots with avatars, roles, thread counts ===");
            await crew.RefreshTeamAsync();
            t.Seq("a fresh service ships with no built-in bots: the chief alone", new[] { "chief" }, crew.TeamCards.Select(c => c.Id));
            // The owner makes the bots from the app (+ New → bot). A group is created by naming it.
            await crew.CreateBotAsync(new BotFields(Name: "Wren", Role: "drafts blog posts", Group: "writing", Personality: "Dry wit. Short sentences."));
            await crew.CreateBotAsync(new BotFields(Name: "Ada", Role: "android builds", Group: "apps", AvatarGlyph: "A", AvatarColor: "#7aa2d6",
                Tools: new[] { "run_command" }));
            await crew.CreateBotAsync(new BotFields(Name: "Quill", Role: "proofreads copy", Group: "writing"));
            await crew.NewTaskAsync("wren", "draft a post about owls");
            await UntilAsync("Wren's first task is done", async () => { await crew.RefreshTeamAsync(); return crew.Bot("wren")?.Tasks.Done == 1; });
            crew.CloseBot();
            var cards = crew.TeamCards;
            foreach (var c in cards)
                Say($"card  [{c.AvatarGlyph} {c.AvatarColor}]  {c.Name,-10} role tag: {c.RoleTag,-18} threads: {c.ThreadCount}  status: {c.Status,-5} preview: {c.Preview}");
            t.Seq("the chief is the first card", new[] { "TolkienAI", "Wren", "Ada", "Quill" }, cards.Select(c => c.Name));
            t.Equal("the chief's card", (true, "chief", "#6fb39f", "T"), (cards[0].IsChief, cards[0].RoleTag, cards[0].AvatarColor, cards[0].AvatarGlyph));
            t.Seq("role tags", new[] { "drafts blog posts", "android builds", "proofreads copy" }, cards.Skip(1).Select(c => c.RoleTag));
            t.Equal("the avatar the owner chose", ("A", "#7aa2d6"), (cards[2].AvatarGlyph, cards[2].AvatarColor));
            t.Check("every card has a colour and a glyph to draw",
                cards.All(c => System.Text.RegularExpressions.Regex.IsMatch(c.AvatarColor, "^#[0-9a-f]{6}$") && c.AvatarGlyph.Length > 0));
            t.Seq("thread counts", new[] { 0, 1, 0, 0 }, cards.Select(c => c.ThreadCount));
            t.Check("last-activity preview", cards[1].Preview.StartsWith("draft a post about owls — "), cards[1].Preview);
            Say("sidebar groups: " + string.Join(" | ", crew.Departments.Select(d => $"{d.Title}: {string.Join(", ", d.Bots.Select(b => b.Name))}")));
            t.Seq("groups are the owner's, created by naming them", new[] { "Headquarters", "writing", "apps" }, crew.Departments.Select(d => d.Title));
            try { await crew.CreateBotAsync(new BotFields(Name: "wren")); t.Check("a second Wren is refused", false); }
            catch (ApiException e) { Say($"a second Wren is refused: {e.HttpCode} {e.Message}"); t.Equal("a second Wren is refused", 409, e.HttpCode); }

            // ------------------------------------------------------------------ 2
            Say();
            Say("=== 2. Clicking a bot shows its threads; clicking a thread opens chat ===");
            await crew.OpenBotAsync("wren");
            var open = crew.OpenBot!;
            Say($"click Wren → {open.Threads.Count} thread(s), {open.Tasks.Count} task(s); soul: \"{open.Bot.Personality}\"");
            foreach (var th in open.Threads) Say($"thread  {th.Id}  \"{th.Title}\"  {Transcript.StatusWord(th.Status)} · {th.TaskCount} task  preview: {th.Preview}");
            t.Equal("the bot's thread", ("draft a post about owls", "done", 1), (open.Threads[0].Title, open.Threads[0].Status, open.Threads[0].TaskCount));
            t.Equal("its soul comes with the detail", "Dry wit. Short sentences.", open.Bot.Personality);
            await crew.OpenThreadAsync(open.Threads[0].Id);
            foreach (var m in crew.ThreadItems) Say($"chat  {(m.FromOwner ? "you ▸" : m.Speaker + " ▸")} {m.Text}   ({Times.Short(m.At)}{(m.Footer.Length > 0 ? " · " + m.Footer : "")})");
            t.Seq("the chat: the owner's bubble, then the bot's", new[] { "you:draft a post about owls", "Wren:Wren here. You said: draft a post about owls" },
                crew.ThreadItems.Select(m => (m.FromOwner ? "you" : m.Speaker) + ":" + m.Text));
            t.Check("bubbles carry timestamps", crew.ThreadItems.All(m => Times.Epoch(m.At) > 0));
            t.Equal("the same thread read through GET /chat/history", 2, crew.ThreadHistory.Count);

            // ------------------------------------------------------------------ 3
            Say();
            Say("=== 3. Assigning a task from the app works end to end ===");
            var sent = (await crew.SendToBotAsync("now tighten the first paragraph [slow]"))!;
            Say($"composer in Wren's thread → chief: \"{sent.Chief}\"");
            t.Check("the chief names the bot and the task", sent.Chief.StartsWith($"Handing this to Wren (drafts blog posts). Task {sent.Task.Id}."));
            t.Equal("it continued the open thread", crew.OpenThreadId, sent.Task.Thread);
            await UntilAsync("the bot is seen working", async () => { await crew.RefreshOpenBotAsync(); return crew.OpenBot!.Tasks.First(x => x.Id == sent.Task.Id).Status == "running"; });
            var working = crew.ThreadItems[^1];
            Say($"while it runs the chat shows: [{Transcript.StatusWord(working.Status)}] {working.Text}");
            t.Equal("a working indicator while it runs", ChatItemKind.Working, working.Kind);
            await UntilAsync("the task is done", async () => { await crew.RefreshOpenBotAsync(); return crew.OpenBot!.Tasks.First(x => x.Id == sent.Task.Id).Status == "done"; });
            foreach (var m in crew.ThreadItems) Say($"chat  {(m.FromOwner ? "you ▸" : m.Speaker + " ▸")} {m.Text}");
            t.Seq("the thread now holds both exchanges", new[] { "draft a post about owls", "Wren here. You said: draft a post about owls",
                "now tighten the first paragraph [slow]", "Wren here. You said: now tighten the first paragraph [slow]" }, crew.ThreadItems.Select(m => m.Text));
            var done = crew.OpenBot!.Tasks.First(x => x.Id == sent.Task.Id);
            Say($"task {done.Id}: {done.Status} · {done.Brain} · {done.TotalTokens} tokens · report: \"{done.Report!.Split('\n')[0]}\"");
            t.Check("the chief's report is on the task", done.Report!.StartsWith($"Wren (drafts blog posts) finished task {done.Id}"));
            await crew.RefreshTeamAsync();
            Say($"Wren's usage bucket: {crew.Bot("wren")!.Usage.SinceReset.Turns} turns · {crew.Bot("wren")!.Usage.SinceReset.TotalTokens} tokens");
            t.Equal("Wren's own token bucket (Usage section)", 220L, crew.Bot("wren")!.Usage.SinceReset.TotalTokens);

            var picked = await crew.NewTaskAsync(null, "proofreads this page please");
            Say($"+ New → task, chief picks → \"{picked.Chief}\"");
            t.Equal("the chief picked by role match, and the app opens that bot", ("quill", "quill"), (picked.Task.Bot, crew.OpenBot!.Bot.Id));
            await UntilAsync("Quill's task is done", async () => { await crew.RefreshOpenBotAsync(); return crew.OpenBot!.Tasks[0].Status == "done"; });
            t.Equal("Quill answered in its new thread", "Quill here. You said: proofreads this page please", crew.ThreadItems[^1].Text);

            crew.CloseBot();
            await crew.LoadChiefHistoryAsync();
            await crew.SendToChiefAsync("@wren give me a title");
            var handoff = crew.ChiefItems.First(m => m.Kind == ChatItemKind.Message && !m.FromOwner && !m.IsReport);
            Say($"chief chat: \"@wren give me a title\" → \"{handoff.Text}\"  ({handoff.Footer})");
            t.Check("the chief hands it over, no brain called", handoff.Text.StartsWith("Handing this to Wren") && handoff.Footer == "handed to Wren · no brain called");
            await crew.SendToChiefAsync("@writing say hello");
            Say("chief chat: \"@writing say hello\" → " + crew.ChiefItems.Last(m => m.Kind == ChatItemKind.Message && !m.FromOwner && !m.IsReport).Text.Replace("\n", " / "));
            await UntilAsync("three reports arrive in the chief's chat", async () => { await crew.RefreshTeamAsync(); return crew.ChiefItems.Count(m => m.IsReport) == 3; });
            foreach (var m in crew.ChiefItems.Where(m => m.Kind == ChatItemKind.Message))
                Say($"chief chat  {(m.FromOwner ? "you ▸" : m.Speaker + " ▸")} {m.Text.Split('\n')[0]}");
            t.Seq("the owner's two messages", new[] { "@wren give me a title", "@writing say hello" },
                crew.ChiefItems.Where(m => m.FromOwner).Select(m => m.Text.ToLowerInvariant()));
            t.Check("reports name their bots", crew.ChiefItems.Where(m => m.IsReport).Select(m => m.Speaker).ToHashSet()
                .SetEquals(new[] { "TolkienAI · report on Wren", "TolkienAI · report on Quill" }));
            t.Equal("the hand-over line shows once (the local copy gave way to the server's record)", 1,
                crew.ChiefItems.Count(m => m.Text.StartsWith("Handing this to Wren (drafts blog posts). Task") && !m.Text.Contains('\n')));
            await crew.SendToChiefAsync("@nobody do a thing");
            Say("an unknown tag: " + crew.ChiefItems[^1].Text);
            t.Equal("an unknown tag is not sent", ChatItemKind.Note, crew.ChiefItems[^1].Kind);

            // ------------------------------------------------------------------ 4
            Say();
            Say("=== 4. \"To review\" shows a pending approval and the click approves/denies it ===");
            await crew.RefreshTeamAsync();
            Say($"To review pill: {crew.ReviewCount}");
            t.Equal("nothing to review at first", 0, crew.ReviewCount);
            await crew.OpenBotAsync("ada");
            crew.StartThread();
            var ask1 = (await crew.SendToBotAsync("make the marker. run: touch win-approved.txt"))!;
            await UntilAsync("the approval is waiting", async () => { await crew.RefreshTeamAsync(); return crew.ReviewCount == 1; });
            await crew.RefreshOpenBotAsync();
            var item = crew.Review[0];
            Say($"To review pill: {crew.ReviewCount} → {item.BotName} asks [{item.Kind}] \"{item.Action}\" for task \"{item.Task?.Title}\" ({item.Task?.Status})");
            Say($"   why: {item.WhyAsked} · the brain says (unverified): {item.AgentReason}");
            t.Equal("the pill's item: the exact action, who, which task", ("touch win-approved.txt", "Ada", "waiting-review"), (item.Action, item.BotName, item.Task?.Status));
            t.Check("Ada's card says it needs the owner", crew.TeamCards.First(c => c.Id == "ada").NeedsYou);
            t.Seq("pinned above the composer of the chat where it was asked", new[] { item.Id }, crew.Pinned(chief: false).Select(a => a.Id));
            Say("inline in Ada's chat, in order: " + string.Join(" → ", crew.ThreadItems.Select(i => i.Kind)) + $" · pinned: [{string.Join(", ", crew.Pinned(false).Select(a => a.Id))}]");
            t.Seq("inline in the chat, right after the message that led to it", new[] { ChatItemKind.Message, ChatItemKind.Ask, ChatItemKind.Working }, crew.ThreadItems.Select(i => i.Kind));
            t.Check("nothing ran while it waited", !(await WorkspaceAsync()).Contains("win-approved.txt"));
            var yes = await crew.DecideAsync(item.Id, approve: true);
            Say($"click Approve → {yes.Approval!.Status} by {yes.Approval.DecidedBy}");
            t.Equal("approved, by this device", ("approved", "node:" + paired.NodeId), (yes.Approval.Status, yes.Approval.DecidedBy));
            await UntilAsync("Ada's task finishes", async () => { await crew.RefreshOpenBotAsync(); return crew.OpenBot!.Tasks.First(x => x.Id == ask1.Task.Id).Status == "done"; });
            await crew.RefreshTeamAsync(forceApprovals: true);
            t.Check("it ran — once", (await WorkspaceAsync()).Contains("win-approved.txt"));
            t.Equal("the pill is back to zero and nothing is pinned", (0, 0), (crew.ReviewCount, crew.Pinned(false).Count));
            var after = crew.ThreadItems.First(i => i.Kind == ChatItemKind.Ask).Approval!;
            Say($"To review pill: {crew.ReviewCount} · the file exists on the service · the inline card now reads: {Transcript.Outcome(after).Split(" · ")[0]} · by {after.DecidedBy}");
            t.Check("the inline card stays and says how it ended", after.WasApproved);
            try { await crew.DecideAsync(item.Id, approve: true); t.Check("one yes, one action, once", false); }
            catch (ApiException e) { t.Equal("one yes, one action, once (a second click is refused)", 409, e.HttpCode); }

            var ask2 = (await crew.SendToBotAsync("and another. run: touch win-denied.txt"))!;
            await UntilAsync("the second approval is waiting", async () => { await crew.RefreshTeamAsync(); return crew.ReviewCount == 1; });
            Say($"To review pill: {crew.ReviewCount} → {crew.Review[0].BotName} asks \"{crew.Review[0].Action}\"");
            var no = await crew.DecideAsync(crew.Review[0].Id, approve: false);
            Say($"click Deny → {no.Approval!.Status} by {no.Approval.DecidedBy}");
            t.Equal("denied", "denied", no.Approval.Status);
            await UntilAsync("the denied task finishes", async () => { await crew.RefreshOpenBotAsync(); return crew.OpenBot!.Tasks.First(x => x.Id == ask2.Task.Id).Status == "done"; });
            var denied = crew.OpenBot!.Tasks.First(x => x.Id == ask2.Task.Id);
            Say($"the task ends \"{denied.Status}\" with the tool [{string.Join(", ", denied.ToolsUsed!.Select(u => u.Status))}] — the bot was told no: \"{denied.Result}\"");
            t.Seq("the bot was told no", new[] { "denied" }, denied.ToolsUsed!.Select(u => u.Status));
            t.Check("nothing ran", !(await WorkspaceAsync()).Contains("win-denied.txt"));
            await crew.RefreshTeamAsync(forceApprovals: true);
            foreach (var a in crew.History) Say($"Approvals History  {a.Id}  \"{a.Action}\"  {Transcript.Outcome(a).Split(" · ")[0]} · by {a.DecidedBy}");
            t.Seq("past decisions live in Approvals History, newest first", new[] { "touch win-denied.txt", "touch win-approved.txt" }, crew.History.Select(a => a.Action));
            t.Equal("and nothing is left to review", 0, crew.ReviewCount);

            // ------------------------------------------------------------------ 5 (flesh-desktop)
            Say();
            Say("=== 5. A bot's settings and files, /commands, library, routines, private chat (section 10) ===");
            await SettingsAsync(t, api, crew, token, paired.NodeId);
        }
        catch (Exception e) when (e is ApiException or TimeoutException)
        {
            t.Check("the run finished", false, e.GetType().Name + ": " + e.Message);
        }
        finally
        {
            try { await api.UnpairAsync(token); } catch (ApiException) { }
        }
        Say();
        Say(t.Failures == 0 ? $"ACCEPTANCE: ALL PASS ({t.Passed} checks)" : $"ACCEPTANCE: {t.Failures} FAILED of {t.Passed + t.Failures}");
        return t.Failures == 0 ? 0 : 1;
    }
}
