using System.Net;
using System.Text.Json;
using TolkienAI.Client;
using TolkienAI.Client.Tests;

// Tests for the client core. Exit code 0 = everything passed.
//   (no arguments)   unit tests: the team-view rules and the crew API calls against a canned handler. No network.
//   --acceptance     the crew spec's app acceptance tests, with this same ApiClient + CrewSession against a REAL
//                    TolkienAI 0.5.0 service: the scratch rig (tools/crew_rig.py). Needs TOLKIENAI_RIG_URL and
//                    TOLKIENAI_RIG_CONTROL; tools/run-acceptance.sh windows sets both.

if (args.Contains("--acceptance")) return await Acceptance.RunAsync();

var t = new T();
await UnitTests.RunAsync(t);
await SettingsTests.RunAsync(t);
await TemplatesTests.RunAsync(t);
await SessionsTests.RunAsync(t);
await ExportsTests.RunAsync(t);
AvatarTests.Run(t);
await LiveWorkTests.RunAsync(t);
await UpdateCheckerTests.RunAsync(t);
await PollinationsImageGeneratorTests.RunAsync(t);
await WalkthroughTests.RunAsync(t);
await FixPassTests.RunAsync(t);
await NextPassTests.RunAsync(t);
await ConnectorsTests.RunAsync(t);
MotionVideosTests.Run(t);
RobotEmotionVideosTests.Run(t);
MurmurLetterVideosTests.Run(t);
await ReasoningTests.RunAsync(t);
await ConnectorAuthTests.RunAsync(t);
await AttachmentsTests.RunAsync(t);
NotificationsTests.Run(t);
await CronTests.RunAsync(t);
await ConsultTests.RunAsync(t);
await RoomsTests.RunAsync(t);
await DeliverablesTests.RunAsync(t);
await NeverRelearnTopicsTests.RunAsync(t);
await PauseBotTests.RunAsync(t);
ChatWidgetsTests.Run(t);
WorkBoardTests.Run(t);
await InboxTests.RunAsync(t);
await ChatSearchTests.RunAsync(t);
BrowserActivityParserTests.Run(t);
VoiceNotesTests.Run(t);
FileReferencesTests.Run(t);

CredentialCardTests.Run(t);

SignInHandoffTests.Run(t);
MascotReactionsTests.Run(t);
await ClusterClientsTests.RunAsync(t);
await DispatchTests.RunAsync(t);
await FirstRunSetupTests.RunAsync(t);
Console.WriteLine(t.Failures == 0 ? $"ALL PASS ({t.Passed} checks)" : $"{t.Failures} FAILED of {t.Passed + t.Failures}");
return t.Failures == 0 ? 0 : 1;

namespace TolkienAI.Client.Tests
{
    /// <summary>A tiny check counter: no test framework, no packages.</summary>
    public sealed class T
    {
        public int Passed, Failures;

        public void Check(string name, bool ok, string detail = "")
        {
            if (ok) { Passed++; Console.WriteLine("PASS  " + name); }
            else { Failures++; Console.WriteLine("FAIL  " + name + (detail.Length > 0 ? "\n      " + detail : "")); }
        }

        public void Equal<TValue>(string name, TValue expected, TValue actual) =>
            Check(name, EqualityComparer<TValue>.Default.Equals(expected, actual), $"expected: {expected}\n      actual:   {actual}");

        public void Seq<TValue>(string name, IEnumerable<TValue> expected, IEnumerable<TValue> actual)
        {
            var (e, a) = (expected.ToList(), actual.ToList());
            Check(name, e.SequenceEqual(a), $"expected: [{string.Join(" | ", e)}]\n      actual:   [{string.Join(" | ", a)}]");
        }
    }

    /// <summary>Answers by "METHOD /path" from canned JSON and records what was sent.</summary>
    public sealed class Canned : HttpMessageHandler
    {
        private readonly Dictionary<string, (int Status, string Json)> _routes = new();
        public readonly List<(string Method, string PathAndQuery, string Body, string? Auth, long? Length)> Seen = new();

        public Canned On(string route, int status, string json) { _routes[route] = (status, json); return this; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
            Seen.Add((request.Method.Method, request.RequestUri!.PathAndQuery, body, request.Headers.Authorization?.ToString(),
                request.Content?.Headers.ContentLength));
            var key = $"{request.Method.Method} {request.RequestUri.AbsolutePath}";
            var (status, json) = _routes.TryGetValue(key, out var hit) ? hit
                : (404, "{\"ok\":false,\"error\":\"No such page or endpoint.\",\"code\":\"not_found\"}");
            return new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent(json) };
        }
    }

    public static class UnitTests
    {
        private const string Wren = """
            {"id":"wren","name":"Wren","role":"drafts blog posts","is_chief":false,"group":"writing",
             "avatar":{"color":"#d98c5f","glyph":"W"},"status":"waiting-review","brain":null,"brain_effective":"gemini","brain_kind":"standard",
             "tools":["read_file"],"personality":"Dry wit.","last_activity":{"at":"2026-11-14T07:16:39-0800","task_id":"t-1a2b3c4d","status":"done","preview":"draft the post — Here is…"},
             "thread_count":2,"tasks":{"queued":1,"running":0,"waiting-review":1,"done":3,"failed":1},
             "usage":{"since_reset":{"turns":2,"total_tokens":220},"all_time":{"turns":5,"input_tokens":500,"output_tokens":50,"total_tokens":550,"est_cost_usd":0.01}},
             "created_at":"2026-11-13T10:00:00-0800","updated_at":"2026-11-14T07:00:00-0800","a_new_field":1}
            """;
        private const string Chief = """
            {"id":"chief","name":"TolkienAI","role":"the chief","is_chief":true,"group":"","avatar":{"color":"#6fb39f","glyph":"T"},
             "status":"idle","brain":null,"brain_effective":"gemini","brain_kind":"standard","tools":["read_file","run_command"],"last_activity":null,"thread_count":0}
            """;
        private const string Task1 = """
            {"id":"t-1a2b3c4d","status":"queued","bot":"wren","bot_name":"Wren","title":"draft the post","text":"draft the post",
             "owner":"owner","by":"node:n-1","how":"explicit","routing":"you named it","door":"app","origin_session":null,"thread":"crew-wren-t-1a2b3c4d",
             "created_at":"2026-11-14T07:16:39-0800","started_at":null,"finished_at":null,"updated_at":"2026-11-14T07:16:39-0800","approval_id":null,
             "approvals":[],"progress":[{"at":"2026-11-14T07:16:39-0800","note":"queued for Wren"}],"result":null,"error":null,"note":null,"brain":null,
             "model":null,"tools_used":[],"total_tokens":null,"est_cost_usd":null,"report":null,"reported_at":null}
            """;

        private static Bot MakeBot(string id, string? name = null, string role = "", string group = "", bool chief = false,
            string status = "idle", int threads = 0, string? preview = null) => new()
        {
            Id = id, Name = name ?? char.ToUpperInvariant(id[0]) + id[1..], Role = role, GroupRaw = group, IsChief = chief, Status = status,
            AvatarRaw = new Avatar { Color = chief ? "#6fb39f" : "#d98c5f", Glyph = (name ?? id)[..1].ToUpperInvariant() },
            BrainEffective = "gemini", ThreadCount = threads,
            LastActivity = preview is null ? null : new LastActivity { At = "2026-11-14T07:16:39-0800", Preview = preview, Status = "done" },
        };

        private static Approval Ask(string id, string session, string turn = "", string status = "pending", double created = 0) =>
            new() { Id = id, Status = status, Kind = "command", Action = "touch x", Session = session, TurnId = turn, CreatedEpoch = created };

        private static CrewTask MakeTask(string id, string thread, string status, string text = "do it", string? result = null,
            string? error = null, string created = "2026-11-14T07:00:00-0800", string note = "queued") => new()
        {
            Id = id, Status = status, Bot = "wren", BotName = "Wren", Title = text, Text = text, Thread = thread, CreatedAt = created,
            FinishedAt = created, Result = result, Error = error, Brain = status == "done" ? "gemini" : null, TotalTokens = 110,
            Progress = new List<TaskProgress> { new() { At = created, Note = note } },
        };

        private static string Show(ChatItem i) => i.Kind switch
        {
            ChatItemKind.Ask => "ask:" + i.Approval!.Id,
            ChatItemKind.Working => "working:" + i.Status,
            ChatItemKind.Note => "note:" + i.Text,
            _ => "msg:" + i.Text,
        };

        public static async Task RunAsync(T t)
        {
            var chief = MakeBot("chief", "TolkienAI", chief: true);
            var wren = MakeBot("wren", role: "drafts blog posts", group: "writing", threads: 2, preview: "draft a post — Here is…");
            var ada = MakeBot("ada-byte", "Ada Byte", role: "android stuff", group: "apps");
            var quill = MakeBot("quill", role: "proofreads", group: "Writing");
            var loose = MakeBot("pip", role: "odd jobs");
            var team = new List<Bot> { chief, wren, ada, quill, loose };

            Console.WriteLine("--- team list, groups, search");
            var cards = Team.Cards(new[] { wren, chief, ada });
            t.Seq("team cards put the chief first", new[] { "chief", "wren", "ada-byte" }, cards.Select(c => c.Id));
            t.Equal("the chief's card: role tag, colour, glyph", ("chief", "#6fb39f", "T"), (cards[0].RoleTag, cards[0].AvatarColor, cards[0].AvatarGlyph));
            t.Equal("a bot's card: role tag, avatar, preview, thread count", ("drafts blog posts", "#d98c5f", "W", "draft a post — Here is…", 2),
                (cards[1].RoleTag, cards[1].AvatarColor, cards[1].AvatarGlyph, cards[1].Preview, cards[1].ThreadCount));
            t.Equal("a bot with no tasks says so", "No tasks yet.", cards[2].Preview);
            t.Check("a bot waiting for review is flagged", Team.Cards(new[] { chief, MakeBot("x", status: "waiting-review") })[1].NeedsYou);
            var depts = Departments.Of(team);
            t.Seq("departments: chief first, the owner's groups, ungrouped last", new[] { "Headquarters", "writing", "apps", "No group yet" }, depts.Select(d => d.Title));
            t.Seq("group names match whatever their case", new[] { "wren", "quill" }, depts[1].Bots.Select(b => b.Id));
            t.Seq("group names in use", new[] { "writing", "apps" }, Departments.GroupNames(team));
            t.Seq("a group on the chief moves it out of Headquarters", new[] { "writing" },
                Departments.Of(new[] { MakeBot("chief", "TolkienAI", group: "writing", chief: true), wren }).Select(d => d.Title));
            t.Seq("no bots means only the chief", new[] { "Headquarters" }, Departments.Of(new[] { chief }).Select(d => d.Title));
            t.Seq("search matches name, role or group", new[] { "wren", "quill" }, Departments.Search(team, "writ").Select(b => b.Id));
            t.Seq("search is case-blind", new[] { "ada-byte" }, Departments.Search(team, "ANDROID").Select(b => b.Id));

            Console.WriteLine("--- @ mentions");
            t.Equal("a plain message is for whoever the chat is with", (MentionKind.None, "hello there"), (Mentions.Parse("  hello there ", team).Kind, Mentions.Parse("  hello there ", team).Body));
            var one = Mentions.Parse("@Wren, draft it", team);
            t.Equal("one bot by name", (MentionKind.One, "wren", "draft it"), (one.Kind, one.Bots[0].Id, one.Body));
            var dashed = Mentions.Parse("@ada-byte: fix the build", team);
            t.Equal("one bot by id / dashed name", (MentionKind.One, "ada-byte", "fix the build"), (dashed.Kind, dashed.Bots[0].Id, dashed.Body));
            t.Equal("one bot by a name with a space", "ada-byte", Mentions.Parse("@Ada Byte fix the build", team).Bots[0].Id);
            var dept = Mentions.Parse("@writing tighten the intro", team);
            t.Equal("a department tags every bot in it", (MentionKind.Group, "writing", "tighten the intro"), (dept.Kind, dept.Name, dept.Body));
            t.Seq("…those bots", new[] { "wren", "quill" }, dept.Bots.Select(b => b.Id));
            var all = Mentions.Parse("@everyone status please", team);
            t.Seq("@everyone is every bot but not the chief", new[] { "wren", "ada-byte", "quill", "pip" }, all.Bots.Select(b => b.Id));
            t.Equal("@chief is just the chief", (MentionKind.Chief, "hello"), (Mentions.Parse("@chief hello", team).Kind, Mentions.Parse("@TolkienAI hello", team).Body));
            t.Equal("an unknown tag is not sent anywhere", (MentionKind.Unknown, "@nobody"), (Mentions.Parse("@nobody do it", team).Kind, Mentions.Parse("@nobody do it", team).Name));
            t.Equal("a longer word is not the bot", MentionKind.Unknown, Mentions.Parse("@wrenfield do it", team).Kind);
            t.Equal("a bot's name wins over a group of the same name", MentionKind.One, Mentions.Parse("@apps go", team.Append(MakeBot("apps")).ToList()).Kind);
            t.Seq("hints while a tag is typed", new[] { "@wren", "@writing" }, Mentions.Hints("@wr", team).Select(h => h.Tag));
            t.Seq("@everyone is offered", new[] { "@everyone" }, Mentions.Hints("@ev", team).Select(h => h.Tag));
            t.Equal("the hint goes away once the tag is done", 0, Mentions.Hints("@wren draft", team).Count);
            t.Equal("no bots, nothing to tag", 0, Mentions.Hints("@", new[] { chief }).Count);

            Console.WriteLine("--- time");
            t.Equal("service timestamps without a colon in the offset", 1794669399.0, Times.Epoch("2026-11-14T07:16:39-0800"));
            t.Equal("…and with one", 1794669399.0, Times.Epoch("2026-11-14T07:16:39-08:00"));
            t.Equal("unreadable times are zero, not a crash", 0.0, Times.Epoch("yesterday") + Times.Epoch("") + Times.Epoch(null));
            t.Equal("unreadable times are shown as they came", "soon", Times.Short("soon"));

            Console.WriteLine("--- a bot's thread");
            const string th = "crew-wren-t-1";
            var tasks = new[] // the service sends newest first
            {
                MakeTask("t-3", th, "waiting-review", "run it", created: "2026-11-14T07:10:00-0800", note: "waiting for your yes/no (a-9): touch x"),
                MakeTask("t-2", th, "failed", "second", error: "The brain failed.", created: "2026-11-14T07:05:00-0800"),
                MakeTask("t-1", th, "done", "first", result: "Here it is."),
                MakeTask("t-0", "crew-wren-t-0", "done", "another thread", result: "x"),
            };
            var asks = new[] { Ask("a-9", th, "task-t-3"), Ask("a-1", "windows-n-1", "t-77") };
            var thread = Transcript.ForThread(th, "Wren", tasks, Array.Empty<HistoryMessage>(), asks);
            t.Seq("a thread is each task asked, its approval, then how it stands",
                new[] { "msg:first", "msg:Here it is.", "msg:second", "msg:The brain failed.", "msg:run it", "ask:a-9", "working:waiting-review" }, thread.Select(Show));
            t.Check("a failed task reads as an error", thread[3].IsError && !thread[1].IsError);
            t.Seq("the pending approval is pinned in its own chat only", new[] { "a-9" }, Transcript.Pinned(th, asks).Select(a => a.Id));
            var sameSecond = new[] { MakeTask("t-b", th, "done", "second", result: "2"), MakeTask("t-a", th, "done", "first", result: "1") };
            t.Seq("two tasks made in the same second keep their order", new[] { "msg:first", "msg:1", "msg:second", "msg:2" },
                Transcript.ForThread(th, "Wren", sameSecond, Array.Empty<HistoryMessage>(), Array.Empty<Approval>()).Select(Show));
            var old = new[]
            {
                new HistoryMessage { Role = "user", Text = "ancient ask", TurnId = "task-t-old" },
                new HistoryMessage { Role = "assistant", Text = "ancient answer", TurnId = "task-t-old", Brain = "gemini" },
                new HistoryMessage { Role = "user", Text = "first", TurnId = "task-t-1" },
                new HistoryMessage { Role = "assistant", Text = "Here it is.", TurnId = "task-t-1" },
            };
            t.Seq("older turns come from history and are not shown twice", new[] { "msg:ancient ask", "msg:ancient answer", "msg:first", "msg:Here it is." },
                Transcript.ForThread(th, "Wren", new[] { MakeTask("t-1", th, "done", "first", result: "Here it is.") }, old, Array.Empty<Approval>()).Select(Show));

            Console.WriteLine("--- the chief's chat");
            const string s = "windows-n-1";
            var history = new List<HistoryMessage>
            {
                new() { Role = "user", Text = "run the thing", TurnId = "t1" },
                new() { Role = "assistant", Text = "Done.", TurnId = "t1", Brain = "gemini" },
                new() { Role = "assistant", Text = "Wren finished task t-5", Kind = "crew_report", TaskId = "t-5", Bot = "wren" },
            };
            var chiefAsks = new[] { Ask("a-1", s, "t1", "done", 5), Ask("a-2", s, "t2", created: 9), Ask("a-x", "crew-wren-t-1", "task-t-1") };
            var local = new[]
            {
                new LocalLine(new ChatItem(ChatItemKind.Message, "me-0") { FromOwner = true, Text = "old local copy of turn t1" }, 0, "t1"),
                new LocalLine(new ChatItem(ChatItemKind.Message, "me-1") { FromOwner = true, Text = "now run another" }, 3),
                new LocalLine(new ChatItem(ChatItemKind.Ask, "a-a-2") { Approval = Ask("a-2", s, "t2") }, 3, "t2"),
            };
            var chat = Transcript.ForChief(s, history, chiefAsks, local, new Dictionary<string, string> { ["wren"] = "Wren" },
                new Dictionary<string, string> { ["t1"] = "gemini · 12 tok" });
            t.Seq("history, approvals in place, local lines after",
                new[] { "msg:run the thing", "ask:a-1", "msg:Done.", "msg:Wren finished task t-5", "msg:now run another", "ask:a-2" }, chat.Select(Show));
            t.Equal("the small print seen when the reply arrived is kept", "gemini · 12 tok", chat[2].Footer);
            t.Equal("a report names its bot", (true, "TolkienAI · report on Wren"), (chat[3].IsReport, chat[3].Speaker));
            var mid = Transcript.ForChief("s", history, Array.Empty<Approval>(),
                new[] { new LocalLine(new ChatItem(ChatItemKind.Note, "n-0") { Text = "sent to everyone" }, 2) });
            t.Seq("a local line added mid-history stays where it was added",
                new[] { "msg:run the thing", "msg:Done.", "note:sent to everyone", "msg:Wren finished task t-5" }, mid.Select(Show));
            t.Equal("outcomes read in plain words", "Denied — nothing ran · by node:n-1",
                Transcript.Outcome(new Approval { Status = "denied", DecidedBy = "node:n-1" }));

            Console.WriteLine("--- the crew API calls (canned server)");
            var canned = new Canned()
                .On("GET /api/v1/bots", 200, $"{{\"ok\":true,\"bots\":[{Chief},{Wren}],\"review_count\":2}}")
                .On("GET /api/v1/bots/wren", 200, $$"""{"ok":true,"bot":{{Wren}},"tasks":[{{Task1}}],"threads":[{"id":"crew-wren-t-1a2b3c4d","title":"draft the post","created_at":"2026-11-14T07:16:39-0800","task_count":1,"status":"queued","updated_at":"2026-11-14T07:16:40-0800","last_task_id":"t-1a2b3c4d","preview":"queued for Wren"}]}""")
                .On("POST /api/v1/bots", 200, $"{{\"ok\":true,\"bot\":{Wren}}}")
                .On("PATCH /api/v1/bots/wren", 200, $"{{\"ok\":true,\"changed\":[\"brain\"],\"bot\":{Wren}}}")
                .On("POST /api/v1/bots/wren/tasks", 200, $"{{\"ok\":true,\"chief\":\"Handing this to Wren (drafts blog posts). Task t-1a2b3c4d. I will report back when it is done.\",\"task\":{Task1},\"bot\":{Wren}}}")
                .On("POST /api/v1/bots/chief/tasks", 200, $"{{\"ok\":true,\"chief\":\"I picked Wren.\",\"task\":{Task1},\"bot\":{Wren}}}")
                .On("GET /api/v1/review", 200, """
                    {"ok":true,"count":2,"review":[
                     {"id":"a-1cb0e17f","status":"pending","kind":"command","action":"touch probe.txt","why_asked":"not approved","created_epoch":1794669418.8,
                      "expires_epoch":1794670018.8,"session":"crew-ada-t-774a1e24","turn_id":"task-t-774a1e24","door":"crew","decided_at":null,"decided_by":null,
                      "bot":{"id":"ada","name":"Ada","avatar":{"color":"#7aa2d6","glyph":"A"},"is_chief":false},
                      "task":{"id":"t-774a1e24","title":"make the marker","status":"waiting-review"}},
                     {"id":"a-2","status":"pending","kind":"build_merge","action":"merge build-1","session":"windows-n-1","job_id":"build-20261114-x",
                      "bot":{"id":"chief","name":"TolkienAI","avatar":null,"is_chief":true},"task":null}]}
                    """)
                .On("GET /api/v1/approvals", 200, """{"ok":true,"approvals":[{"id":"a-1","status":"denied","kind":"command","action":"rm x","session":"crew-ada-t-1","turn_id":"task-t-1","bot":"ada","task_id":"t-1","decided_by":"node:n-1"}]}""")
                .On("GET /api/v1/chat/history", 200, """{"ok":true,"messages":[{"role":"user","text":"@wren draft","turn_id":"handoff-t-1"},{"role":"assistant","text":"Wren finished","kind":"crew_report","task_id":"t-1","bot":"wren"}]}""")
                .On("POST /api/v1/chat", 200, $"{{\"ok\":true,\"turn_id\":\"handoff-t-1a2b3c4d\",\"brain\":\"chief\",\"model\":\"\",\"text\":\"Handing this to Wren.\",\"status\":\"complete\",\"tools_used\":[],\"counter\":{{\"turn\":{{\"total_tokens\":0}},\"session\":{{\"total_tokens\":40}}}},\"task\":{Task1},\"bot\":{Wren}}}");
            using var api = new ApiClient("https://example.ts.net:8443", canned);

            var list = await api.BotsAsync("TOK");
            t.Equal("GET /bots sends the bearer token", "Bearer TOK", canned.Seen[^1].Auth);
            t.Equal("…and reads the cards, chief first, with the review count", ("chief", "wren", 2, true), (list.Bots[0].Id, list.Bots[1].Id, list.ReviewCount, list.CrewAvailable));
            var w = list.Bots[1];
            t.Equal("a card: avatar, role, group, status", ("#d98c5f", "W", "drafts blog posts", "writing", "waiting-review"), (w.Avatar.Color, w.Avatar.Glyph, w.Role, w.Group, w.Status));
            t.Equal("a card: brain (null = the chief's default), thread count, preview", ((string?)null, "gemini", 2, "draft the post — Here is…"), (w.Brain, w.BrainEffective, w.ThreadCount, w.LastActivity!.Preview));
            t.Equal("a card: task counts with the dashed key", (1, 1, 3, 1, 2), (w.Tasks.Queued, w.Tasks.WaitingReview, w.Tasks.Done, w.Tasks.Failed, w.Tasks.Open));
            t.Equal("a card: its own usage buckets", (220L, 0.01), (w.Usage.SinceReset.TotalTokens, w.Usage.AllTime.EstCostUsd));
            t.Check("a JSON null last_activity reads as none", list.Bots[0].LastActivity is null);

            using (var older = new ApiClient("https://example.ts.net:8443", new Canned()))
            {
                var alone = await older.BotsAsync("T");
                t.Equal("a service older than the crew shows the chief alone", (false, 1, "TolkienAI"), (alone.CrewAvailable, alone.Bots.Count, alone.Bots[0].Name));
            }

            var detail = await api.BotAsync("T", "wren");
            t.Equal("bot detail: personality, task, thread", ("Dry wit.", "queued", "crew-wren-t-1a2b3c4d", "queued for Wren"),
                (detail.Bot.Personality, detail.Tasks[0].Status, detail.Threads[0].Id, detail.Tasks[0].Progress![0].Note));
            t.Check("a task's JSON nulls read as nothing, never the text 'null'", detail.Tasks[0].Result is null && detail.Tasks[0].IsOpen);

            await api.CreateBotAsync("T", new BotFields(Name: "Wren", Role: "drafts blog posts", AvatarGlyph: "W", Group: "writing"));
            t.Equal("create sends only what was given", """{"name":"Wren","role":"drafts blog posts","avatar":{"glyph":"W"},"group":"writing"}""", canned.Seen[^1].Body);
            await api.EditBotAsync("T", "wren", new BotFields(Personality: "Dry wit.", Brain: "", Tools: new[] { "read_file" }, AvatarColor: "#7aa2d6"));
            t.Equal("edit is a PATCH", ("PATCH", "/api/v1/bots/wren"), (canned.Seen[^1].Method, canned.Seen[^1].PathAndQuery));
            t.Equal("…with only the changes, and the default brain as JSON null",
                """{"avatar":{"color":"#7aa2d6"},"personality":"Dry wit.","brain":null,"tools":["read_file"]}""", canned.Seen[^1].Body);
            t.Check("…and a Content-Length (the service reads bodies by length only)", canned.Seen[^1].Length > 0);
            await api.EditBotAsync("T", "wren", new BotFields(Tools: Array.Empty<string>()));
            t.Equal("edit can empty the tools to chat-only", """{"tools":[]}""", canned.Seen[^1].Body);
            t.Check("an empty change is seen as empty", new BotFields().IsEmpty && !new BotFields(Tools: Array.Empty<string>()).IsEmpty);

            var sent = await api.AssignTaskAsync("T", "wren", "draft the post");
            t.Equal("assign sends the text alone by default", """{"text":"draft the post"}""", canned.Seen[^1].Body);
            t.Equal("…and reads the chief's words, the task and the bot", (true, "t-1a2b3c4d", "wren"), (sent.Chief.StartsWith("Handing this to Wren"), sent.Task.Id, sent.Bot.Id));
            await api.AssignTaskAsync("T", "wren", "more", sessionId: "windows-n-1", thread: "crew-wren-t-1a2b3c4d", confirmWarning: true);
            t.Equal("assign with a session, a thread and the confirmation", """{"text":"more","session_id":"windows-n-1","thread":"crew-wren-t-1a2b3c4d","confirm_warning":true}""", canned.Seen[^1].Body);
            await api.AssignTaskAsync("T", "chief", "draft a post", delegateToChief: true);
            t.Equal("delegate goes to the chief as a JSON true", ("/api/v1/bots/chief/tasks", """{"text":"draft a post","delegate":true}"""), (canned.Seen[^1].PathAndQuery, canned.Seen[^1].Body));

            var review = await api.ReviewAsync("T");
            t.Equal("review items are approvals with their bot and task", ("a-1cb0e17f", "touch probe.txt", "ada", "Ada", "#7aa2d6", "t-774a1e24", "waiting-review"),
                (review[0].Id, review[0].Action, review[0].BotId, review[0].BotName, review[0].BotAvatar!.Color, review[0].TaskId, review[0].Task!.Status));
            t.Equal("…their session and turn (where to show them inline)", ("crew-ada-t-774a1e24", "task-t-774a1e24", 1794669418.8), (review[0].Session, review[0].TurnId, review[0].CreatedEpoch));
            t.Equal("the chief's own ask: no avatar, no task", (true, true, ""), (review[1].BotIsChief, review[1].BotAvatar is null, review[1].TaskId));
            var plain = (await api.ApprovalsAsync("T", includeClosed: true))[0];
            t.Equal("plain approvals carry the bot's id as text", ("ada", "t-1", false), (plain.BotId, plain.TaskId, plain.IsPending));
            var hist = await api.HistoryAsync("T", "windows-n-1");
            t.Equal("history carries the crew report fields", (true, "t-1", "wren", "handoff-t-1"), (hist[1].IsCrewReport, hist[1].TaskId, hist[1].Bot, hist[0].TurnId));
            t.Check("history asks by session id", canned.Seen[^1].PathAndQuery == "/api/v1/chat/history?session_id=windows-n-1&limit=100");
            var handoff = await api.ChatAsync("T", "windows-n-1", "@wren draft the post");
            t.Equal("the chief's hand-over reply carries the task and the bot", ("t-1a2b3c4d", "Wren", "chief"), (handoff.Task?.Id, handoff.Bot?.Name, handoff.Brain));

            Console.WriteLine("--- the session (canned server)");
            var session = new CrewSession(api, () => "T", "windows-n-1");
            var changes = 0;
            session.Changed += () => changes++;
            await session.RefreshTeamAsync();
            t.Equal("the session reads bots, review and approvals", (2, 2, 1, true), (session.Bots.Count, session.ReviewCount, session.Approvals.Count, changes > 0));
            await session.SendToChiefAsync("@nobody do it");
            t.Check("an unknown tag is noted, not sent", session.ChiefItems[^1].Kind == ChatItemKind.Note && canned.Seen.All(x => !x.Body.Contains("nobody")));
            await session.SendToChiefAsync("@wren draft the post");
            t.Equal("one bot goes through the chief as \"@<id> …\"", """{"session_id":"windows-n-1","text":"@wren draft the post"}""",
                canned.Seen.Last(x => x.PathAndQuery == "/api/v1/chat").Body);
            await session.OpenBotAsync("wren");
            await session.OpenThreadAsync("crew-wren-t-1a2b3c4d");
            t.Seq("an open thread shows the task and that it is queued", new[] { "msg:draft the post", "working:queued" },
                session.ThreadItems.Where(i => i.Key.StartsWith("t-")).Select(Show));
        }
    }
}
