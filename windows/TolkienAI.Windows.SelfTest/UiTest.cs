using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using TolkienAI.Client;

namespace TolkienAI.Windows.SelfTest;

/// <summary>
/// The crew spec's app acceptance tests, at the window: the real MainWindow is built from its XAML,
/// never shown (nothing appears on any screen), and driven by raising Click on its own buttons and
/// typing into its own text boxes. It talks to the scratch rig (tools/crew_rig.py — the real 0.5.0
/// backend with a stand-in brain) and renders what it would draw into PNG files.
///
/// The rig is reached on loopback (an SSH tunnel when this runs on the Dell), which the app's
/// tailnet-only guard refuses, so the client is given a tailnet-shaped address and a handler that
/// carries each request to the rig. Nothing touches Credential Manager or the real pairing.
/// </summary>
public static class UiTest
{
    private static int _failures, _passed;
    private static MainWindow _window = null!;
    private static FrameworkElement _root = null!;
    private static string _out = "";
    private static string _control = "";
    private static readonly HttpClient Plain = new();

    public static int Run(string rigUrl, string controlUrl, string outDir)
    {
        _out = outDir;
        _control = controlUrl;
        Directory.CreateDirectory(outDir);
        var result = 1;
        var thread = new Thread(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
            dispatcher.InvokeAsync(async () =>
            {
                try { result = await RunAsync(rigUrl); }
                catch (Exception e) { Console.WriteLine($"FAIL  the run stopped: {e.GetType().Name}: {e.Message}\n{e.StackTrace}"); result = 1; }
                finally { dispatcher.InvokeShutdown(); }
            });
            Dispatcher.Run();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return result;
    }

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

    // ---- small tools ----

    private static void Check(string name, bool ok, string detail = "")
    {
        if (ok) { _passed++; Console.WriteLine("PASS  " + name); }
        else { _failures++; Console.WriteLine("FAIL  " + name + (detail.Length > 0 ? "\n      " + detail : "")); }
    }

    private static void Say(string text = "") => Console.WriteLine(text);

    private static async Task<JsonElement> ControlAsync(string path) => JsonDocument.Parse(await Plain.GetStringAsync(_control + path)).RootElement;

    private static async Task<List<string>> WorkspaceAsync() =>
        (await ControlAsync("/state")).GetProperty("workspace").EnumerateArray().Select(e => e.GetString() ?? "").ToList();

    /// <summary>Lay the window's content out at its design size and let bindings and queued work run.</summary>
    private static async Task SettleAsync()
    {
        for (var i = 0; i < 3; i++)
        {
            _root.Measure(new Size(1220, 800));
            _root.Arrange(new Rect(0, 0, 1220, 800));
            _root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        }
    }

    private static IEnumerable<DependencyObject> Tree(DependencyObject from)
    {
        yield return from;
        var n = VisualTreeHelper.GetChildrenCount(from);
        for (var i = 0; i < n; i++)
            foreach (var d in Tree(VisualTreeHelper.GetChild(from, i)))
                yield return d;
    }

    private static bool Showing(DependencyObject d)
    {
        for (var e = d; e is not null; e = VisualTreeHelper.GetParent(e))
            if (e is UIElement { Visibility: not Visibility.Visible }) return false;
        return true;
    }

    /// <summary>Visible elements by their accessible name (AutomationProperties.Name), as a screen reader finds them.</summary>
    private static List<T> Named<T>(string name, bool startsWith = false) where T : FrameworkElement =>
        Tree(_root).OfType<T>().Where(e =>
        {
            var n = AutomationProperties.GetName(e);
            return (startsWith ? n.StartsWith(name, StringComparison.Ordinal) : n == name) && Showing(e);
        }).ToList();

    private static T El<T>(string xName) where T : class => _window.FindName(xName) as T ?? throw new InvalidOperationException("no element named " + xName);

    private static List<string> Texts(DependencyObject from) =>
        Tree(from).Where(Showing).Select(d => d switch { TextBlock t => t.Text, TextBox b => b.Text, _ => "" }).Where(s => s.Length > 0).ToList();

    private static bool OnScreen(string text) => Texts(_root).Any(t => t.Contains(text, StringComparison.Ordinal));

    private static async Task ClickAsync(ButtonBase button)
    {
        if (!button.IsEnabled) throw new InvalidOperationException($"the button is disabled: {AutomationProperties.GetName(button)} {button.Content}");
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, button));
        await SettleAsync();
    }

    private static async Task ClickAsync(string automationName, bool startsWith = false, bool last = false)
    {
        await SettleAsync();
        var hits = Named<ButtonBase>(automationName, startsWith);
        if (hits.Count == 0) throw new InvalidOperationException($"no visible button called \"{automationName}\"");
        await ClickAsync(last ? hits[^1] : hits[0]);
    }

    private static async Task ClickContentAsync(string content, bool last = false)
    {
        await SettleAsync();
        var hits = Tree(_root).OfType<Button>().Where(b => Showing(b) && (b.Content as string)?.StartsWith(content, StringComparison.Ordinal) == true).ToList();
        if (hits.Count == 0) throw new InvalidOperationException($"no visible button reading \"{content}\"");
        await ClickAsync(last ? hits[^1] : hits[0]);
    }

    private static async Task TypeAsync(string xName, string text)
    {
        El<TextBox>(xName).Text = text;
        await SettleAsync();
    }

    /// <summary>Waits for something to show. With <paramref name="poll"/>, each look is preceded by one poll tick (never two at once).</summary>
    private static async Task UntilAsync(string what, Func<bool> check, bool poll = false, int timeoutMs = 30_000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            await SettleAsync();
            if (check()) return;
            await Task.Delay(300);
            if (poll) await PollAsync();
        }
        throw new TimeoutException("did not happen in time: " + what);
    }

    /// <summary>The poll timer is off in the test; this is its tick.</summary>
    private static async Task PollAsync()
    {
        var poll = typeof(MainWindow).GetMethod("PollAsync", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        await (Task)poll.Invoke(_window, null)!;
        await SettleAsync();
    }

    private static async Task ShotAsync(string name)
    {
        await SettleAsync();
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle((Brush)Application.Current.Resources["Bg"], null, new Rect(0, 0, 1220, 800));
            dc.DrawRectangle(new VisualBrush(_root) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, new Rect(0, 0, 1220, 800));
        }
        var bitmap = new RenderTargetBitmap(1220, 800, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        var path = Path.Combine(_out, name + ".png");
        using (var file = File.Create(path)) encoder.Save(file);
        Say($"      [picture] {name}.png ({new FileInfo(path).Length / 1024} KB)");
    }

    // ---- the run ----

    private static async Task<int> RunAsync(string rigUrl)
    {
        var app = new App();
        app.InitializeComponent();          // the palette and styles; StartupUri is not used (no window is shown)
        _window = new MainWindow();
        _root = (FrameworkElement)_window.Content;

        var api = new ApiClient("https://rig.tolkienai-test.ts.net", new ToRig(new Uri(rigUrl)));
        var health = await api.HealthAsync();
        var code = (await ControlAsync("/code?name=ui-selftest")).GetProperty("code").GetString()!;
        var paired = await api.PairAsync(code, "UI self-test (WPF)");
        Say($"service {health.GetProperty("version").GetString()} through {rigUrl} · paired as {paired.NodeId} (code and token not shown) · window built from XAML, not shown");
        await _window.StartForTestAsync(api, new Pairing("https://rig.tolkienai-test.ts.net", paired.NodeId, paired.Token));
        await SettleAsync();

        try
        {
            Say();
            Say("=== 1. Team list renders the bots with avatars, roles, thread counts ===");
            Check("the shell is up and the pairing screen is gone", El<Grid>("MainPanel").Visibility == Visibility.Visible && El<Grid>("PairPanel").Visibility != Visibility.Visible);
            Check("a fresh service: the chief alone, first in the inbox", Named<Button>("bot ", startsWith: true).Select(AutomationProperties.GetName).SequenceEqual(new[] { "bot TolkienAI" }));
            Check("…and the app says there are no built-in bots", OnScreen("ships with none built in"));
            await ShotAsync("01-inbox-chief-only");

            // + New → New bot, filled in and created through the form
            await ClickAsync("New");
            Check("+ New offers a bot or a task", Named<Button>("New bot").Count == 1 && Named<Button>("New task").Count == 1);
            await ShotAsync("02-new-choice");
            await ClickAsync("New bot");
            await TypeAsync("NewBotName", "Wren");
            await TypeAsync("NewBotRole", "drafts blog posts");
            await TypeAsync("NewBotGroup", "writing");
            await TypeAsync("NewBotSoul", "Dry wit. Short sentences.");
            await ShotAsync("03-new-bot-form");
            await ClickContentAsync("Create bot");
            await UntilAsync("Wren's page opens", () => El<DockPanel>("ThreadsView").Visibility == Visibility.Visible && El<TextBlock>("ThreadsTitle").Text == "Wren");
            Check("the new bot's page opens, with no threads yet", OnScreen("No threads yet."));
            // two more, straight through the same session the form uses
            var session = (CrewSession)typeof(MainWindow).GetField("_crew", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(_window)!;
            await session.CreateBotAsync(new BotFields(Name: "Ada", Role: "android builds and releases", Group: "apps", Tools: new[] { "run_command" }));
            await session.CreateBotAsync(new BotFields(Name: "Quill", Role: "proofreads and tightens copy", Group: "writing"));
            await SettleAsync();

            Say();
            Say("=== 3a. Assigning a task from the app (a bot's chat) ===");
            await ClickAsync("New thread");
            Check("a new thread opens as an empty chat with Wren", El<DockPanel>("ChatView").Visibility == Visibility.Visible && OnScreen("A new thread with Wren"));
            await TypeAsync("Draft", "draft a post about owls");
            await ClickAsync("Send");
            await UntilAsync("the chief's words show", () => El<Border>("NoticeBar").Visibility == Visibility.Visible);
            Check("the chief's hand-over line is shown in that chat", El<TextBlock>("NoticeText").Text.StartsWith("Handing this to Wren (drafts blog posts). Task t-"));
            await UntilAsync("Wren answers", () => OnScreen("Wren here. You said: draft a post about owls"), poll: true);
            var bubbles = Texts(El<ItemsControl>("ChatList"));
            Say("      chat: " + string.Join("  |  ", bubbles.Take(6)));
            Check("the chat shows the owner's bubble, then Wren's answer", bubbles.IndexOf("draft a post about owls") >= 0
                && bubbles.IndexOf("Wren here. You said: draft a post about owls") > bubbles.IndexOf("draft a post about owls"));
            Check("bubbles carry timestamps and the brain's small print", bubbles.Any(b => b.EndsWith(" AM") || b.EndsWith(" PM")) && bubbles.Any(b => b.Contains("gemini · 110 tok")));
            await ShotAsync("04-thread-chat");

            Say();
            Say("=== 1 (again, with bots). The inbox ===");
            await PollAsync();
            var rows = Named<Button>("bot ", startsWith: true);
            Say("      inbox: " + string.Join("  |  ", rows.Select(r => string.Join(" · ", Texts(r)))));
            Check("the chief is the first card, then the bots", rows.Select(AutomationProperties.GetName).SequenceEqual(new[] { "bot TolkienAI", "bot Wren", "bot Quill", "bot Ada" }),
                string.Join(", ", rows.Select(AutomationProperties.GetName)));
            Check("each row draws an avatar", rows.All(r => Tree(r).OfType<Image>().Any(i => i.Source is DrawingImage)));
            var wren = Texts(rows[1]);
            Check("a row: name, role tag, last-activity preview, thread count", wren.Contains("Wren") && wren.Contains("drafts blog posts")
                && wren.Any(t => t.StartsWith("draft a post about owls — ")) && wren.Contains("1"), string.Join(" · ", wren));
            Check("groups are the owner's own", Texts(El<ItemsControl>("BotGroups")).Where(t => t == t.ToUpperInvariant() && t.Length > 3).Take(3).SequenceEqual(new[] { "HEADQUARTERS", "WRITING", "APPS" }));

            Say();
            Say("=== 2. Clicking a bot shows its threads; clicking a thread opens chat ===");
            await ClickAsync("bot Wren");
            await UntilAsync("Wren's threads show", () => El<DockPanel>("ThreadsView").Visibility == Visibility.Visible && Named<Button>("thread ", startsWith: true).Count == 1);
            var threadRow = Named<Button>("thread ", startsWith: true)[0];
            Say("      thread: " + string.Join(" · ", Texts(threadRow)));
            Check("the bot's page lists its thread: title, status, preview", Texts(threadRow).Contains("draft a post about owls") && Texts(threadRow).Any(t => t.StartsWith("done · 1 task")));
            await ShotAsync("05-bot-threads");
            await ClickAsync(threadRow);
            await UntilAsync("the chat opens", () => El<DockPanel>("ChatView").Visibility == Visibility.Visible && OnScreen("Wren here. You said: draft a post about owls"));
            Check("clicking the thread opens the chat with that bot", El<TextBlock>("ChatTitle").Text == "Wren" && El<TextBlock>("ChatSubtitle").Text == "draft a post about owls");

            Say();
            Say("=== 3b. + New → task, the chief picks; and the chief's chat with @ ===");
            await ClickAsync("New");
            await ClickAsync("New task");
            await TypeAsync("NewTaskText", "proofreads this page please");
            await ShotAsync("06-new-task-form");
            await ClickContentAsync("Assign task");
            await UntilAsync("the task's thread opens with the chief's words", () => El<DockPanel>("ChatView").Visibility == Visibility.Visible
                && El<TextBlock>("ChatTitle").Text == "Quill" && El<Grid>("NewOverlay").Visibility != Visibility.Visible
                && El<Border>("NoticeBar").Visibility == Visibility.Visible);
            Say("      the chief said: " + El<TextBlock>("NoticeText").Text);
            Check("the chief picked Quill by role match and the app opened Quill's thread, showing the chief's words",
                El<Border>("NoticeBar").Visibility == Visibility.Visible && El<TextBlock>("NoticeText").Text.StartsWith("I picked Quill (proofreads and tightens copy)"));
            await UntilAsync("Quill answers", () => OnScreen("Quill here. You said: proofreads this page please"), poll: true);

            await ClickAsync("bot TolkienAI");
            await TypeAsync("Draft", "@w");
            var hints = Named<Button>("@", startsWith: true).Select(AutomationProperties.GetName).ToList();
            Check("typing @ offers bots and departments", hints.SequenceEqual(new[] { "@wren", "@writing" }), string.Join(", ", hints));
            await ShotAsync("07-chief-mention-hint");
            await ClickAsync("@writing");
            await TypeAsync("Draft", El<TextBox>("Draft").Text + "say hello");
            await ClickAsync("Send");
            await UntilAsync("both reports come back to the chief's chat", () => Texts(El<ItemsControl>("ChatList")).Count(t => t.StartsWith("report on ")) == 2, poll: true);
            var chiefChat = Texts(El<ItemsControl>("ChatList"));
            Check("the chief handed it to the whole department, one task each", chiefChat.Any(t => t.Contains("Handing this to Wren") && t.Contains("Handing this to Quill")));
            Check("each bot's report is tagged with its name", chiefChat.Contains("report on Wren") && chiefChat.Contains("report on Quill"));
            await ShotAsync("08-chief-department-reports");

            Say();
            Say("=== 4. \"To review\" shows a pending approval and the click approves/denies it ===");
            Check("To review reads 0", El<TextBlock>("ReviewCountText").Text == "0");
            await ClickAsync("bot Ada");
            await UntilAsync("Ada's page", () => El<TextBlock>("ThreadsTitle").Text == "Ada" && El<DockPanel>("ThreadsView").Visibility == Visibility.Visible);
            await ClickAsync("New thread");
            await TypeAsync("Draft", "make the marker. run: touch from-windows.txt");
            await ClickAsync("Send");
            await UntilAsync("the approval is waiting", () => El<TextBlock>("ReviewCountText").Text == "1", poll: true);
            await PollAsync();
            Check("To review reads 1", El<TextBlock>("ReviewCountText").Text == "1");
            var chat = El<ItemsControl>("ChatList");
            Check("the request is inline in Ada's chat, with the exact action", Texts(chat).Contains("touch from-windows.txt") && Texts(chat).Any(t => t.StartsWith("Approval needed · command")));
            Check("…and pinned above the composer while it waits", Texts(El<ItemsControl>("PinnedList")).Contains("touch from-windows.txt"));
            Check("Ada's row says it is waiting for the owner", Texts(Named<Button>("bot Ada")[0]).Contains("waiting for your yes"));
            await ShotAsync("09-approval-inline-and-pinned");
            await ClickAsync("To review");
            var review = El<ItemsControl>("ReviewList");
            Say("      To review: " + string.Join("  |  ", Texts(review).Take(5)));
            Check("To review lists it: who asks, for which task, the exact action", Texts(review).Any(t => t.StartsWith("Ada asks — for: make the marker")) && Texts(review).Contains("touch from-windows.txt"));
            Check("nothing ran while it waited", !(await WorkspaceAsync()).Contains("from-windows.txt"));
            await ShotAsync("10-to-review");
            await ClickContentAsync("Approve — run it once", last: true);        // the button in the To review overlay
            var ran = false;   // asked without blocking the UI thread
            for (var i = 0; i < 100 && !ran; i++) { ran = (await WorkspaceAsync()).Contains("from-windows.txt"); if (!ran) await Task.Delay(200); }
            Check("it ran on the service — once", ran);
            await UntilAsync("To review is back to 0", () => El<TextBlock>("ReviewCountText").Text == "0", poll: true);
            var decided = (await ControlAsync("/state")).GetProperty("approvals").EnumerateArray().Last();
            Say($"      click Approve → the service recorded: {decided.GetProperty("status").GetString()} by {decided.GetProperty("decided_by").GetString()}");
            Check("the click approved it, as this device", decided.GetProperty("decided_by").GetString() == "node:" + paired.NodeId);
            Check("the overlay now says nothing is waiting", OnScreen("Nothing is waiting for you."));
            await ClickAsync("Close review");
            await UntilAsync("the inline card says how it ended", () => Texts(chat).Any(t => t.StartsWith("Approved — done")), poll: true);
            Check("the inline card stays in the chat and says how it ended", Texts(chat).Any(t => t.StartsWith("Approved — done · by node:")));
            Check("nothing is pinned any more", Texts(El<ItemsControl>("PinnedList")).Count == 0);

            await TypeAsync("Draft", "and another. run: touch denied-from-windows.txt");
            await ClickAsync("Send");
            await UntilAsync("the second approval is pinned", () => Texts(El<ItemsControl>("PinnedList")).Contains("touch denied-from-windows.txt"), poll: true);
            await ClickContentAsync("Deny — nothing runs", last: true);         // the pinned card's button
            await UntilAsync("the denial lands", () => Texts(chat).Any(t => t.StartsWith("Denied — nothing ran")), poll: true);
            Check("the click denied it and nothing ran", !(await WorkspaceAsync()).Contains("denied-from-windows.txt"));
            await UntilAsync("Ada answers that it was denied", () => OnScreen("Finished. run_command: denied"), poll: true);
            await ShotAsync("11-thread-after-approve-and-deny");

            Say();
            Say("=== The rest of the team view ===");
            El<RadioButton>("NavHistory").IsChecked = true;
            await UntilAsync("history loads", () => Texts(El<ItemsControl>("HistoryList")).Contains("touch denied-from-windows.txt"));
            var history = Texts(El<ItemsControl>("HistoryList"));
            Check("Approvals History holds the past decisions, newest first", history.IndexOf("Denied") >= 0 && history.IndexOf("Denied") < history.IndexOf("Approved"));
            Check("…and says who asked", history.Any(t => t.Contains("asked by Ada")));
            await ShotAsync("12-approvals-history");

            El<RadioButton>("NavTeam").IsChecked = true;
            await SettleAsync();
            var map = El<ItemsControl>("MapDepartments");
            Say("      team map: " + string.Join("  |  ", Texts(map)));
            Check("the team map: department cards holding bot cards", Texts(map).Contains("writing") && Texts(map).Contains("apps") && Named<Button>("map bot ", startsWith: true).Count == 3);
            Check("…with role tags, model badges and the flow from the chief", Texts(map).Contains("drafts blog posts") && Texts(map).Contains("gemini") && Texts(map).Contains("hands work to writing"));
            Check("…and + Add, for the map and for a department", Named<Button>("Add a bot").Count == 1 && Named<Button>("Add a bot to writing").Count == 1);
            await ShotAsync("13-team-map");
            await ClickAsync("Add a bot to writing");
            Check("+ Add on a department opens the new-bot form with that group", El<TextBox>("NewBotGroup").Text == "writing" && El<StackPanel>("NewBotForm").Visibility == Visibility.Visible);
            await ClickAsync("Close new");

            // the bot detail panel: read, then a real edit (PATCH)
            await ClickAsync("map bot Wren");
            await UntilAsync("Wren's page", () => El<TextBlock>("ThreadsTitle").Text == "Wren" && El<DockPanel>("ThreadsView").Visibility == Visibility.Visible);
            await ClickAsync("Bot panel (threads)");
            await UntilAsync("the panel opens", () => El<Border>("DetailPanel").Visibility == Visibility.Visible && El<TextBlock>("PanelTitle").Text == "Wren");
            var sections = Named<ToggleButton>(" section", startsWith: false).Count == 0
                ? Tree(_root).OfType<ToggleButton>().Where(Showing).Select(AutomationProperties.GetName).Where(n => n.EndsWith(" section")).ToList()
                : new List<string>();
            Check("the panel has the eight sections of this slice", sections.SequenceEqual(new[] { "Overview section", "Identity section", "Soul section", "Skills section",
                "Model section", "Access section", "History section", "Usage section" }), string.Join(", ", sections));
            Check("Overview reads from the service", Texts(El<ItemsControl>("PanelOverview")).Contains("drafts blog posts") && Texts(El<ItemsControl>("PanelOverview")).Contains("chat-only"));
            await ShotAsync("14-panel-overview");
            foreach (var s in new[] { "Overview", "Soul", "Model", "Access" }) El<ToggleButton>("Sec" + s).IsChecked = s != "Overview";
            await SettleAsync();
            Check("Soul holds the persona the owner wrote", El<TextBox>("PanelSoul").Text == "Dry wit. Short sentences.");
            Check("Model offers the chief's default and the configured brains", Named<RadioButton>("The chief's default", startsWith: true).Count == 1 && Named<RadioButton>("gemini").Count == 1);
            Check("Access lists the chief's tools, none ticked (chat-only)", Named<CheckBox>("run_command").Count == 1 && Named<CheckBox>("run_command")[0].IsChecked == false);
            await TypeAsync("PanelSoul", "Dry wit. Short sentences. Never uses exclamation marks.");
            Check("Save lights up once something changed", El<Button>("SaveSoul").IsEnabled);
            await ShotAsync("15-panel-soul-model-access");
            await ClickAsync("Save soul");
            await UntilAsync("the save lands", () => El<TextBlock>("SavedSoul").Visibility == Visibility.Visible);
            var stored = (await ControlAsync("/state")).GetProperty("bots").EnumerateArray().First(b => b.GetProperty("id").GetString() == "wren");
            Check("the Soul edit reached the service (PATCH)", stored.GetProperty("personality").GetString() == "Dry wit. Short sentences. Never uses exclamation marks.");
            var tool = Named<CheckBox>("run_command")[0];
            tool.IsChecked = true;
            tool.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, tool));
            await ClickAsync("Save access");
            await UntilAsync("the access save lands", () => El<TextBlock>("SavedAccess").Visibility == Visibility.Visible);
            stored = (await ControlAsync("/state")).GetProperty("bots").EnumerateArray().First(b => b.GetProperty("id").GetString() == "wren");
            Check("the Access edit reached the service", stored.GetProperty("tools").EnumerateArray().Select(t => t.GetString()).SequenceEqual(new[] { "run_command" }));
            foreach (var s in new[] { "Soul", "Model", "Access", "Skills", "History", "Usage" }) El<ToggleButton>("Sec" + s).IsChecked = s is "Skills" or "History" or "Usage";
            await SettleAsync();
            Check("Skills says plainly that the service has none yet", OnScreen("No skills installed.") && OnScreen("not in the service yet"));
            Check("History lists the bot's threads", Named<Button>("thread ", startsWith: true).Any(b => Texts(b).Contains("draft a post about owls")));
            Check("Usage shows the bot's own token bucket", Texts(El<ItemsControl>("PanelUsage")).Any(t => t.EndsWith(" tokens") && t != "0 tokens"));
            await ShotAsync("16-panel-skills-history-usage");
            await ClickAsync("Close panel");

            // Pairing and Status stay as they were
            El<RadioButton>("NavStatus").IsChecked = true;
            await UntilAsync("status loads", () => OnScreen("TOKEN COUNTERS") && Texts(El<ItemsControl>("ServiceFacts")).Contains("0.5.0"));
            Check("the Status screen still works", Texts(El<ItemsControl>("BrainList")).Contains("gemini"));
            await ShotAsync("17-status");
        }
        catch (Exception e) when (e is InvalidOperationException or TimeoutException or ApiException)
        {
            Check("the run finished", false, e.GetType().Name + ": " + e.Message);
            try { await ShotAsync("99-where-it-stopped"); } catch (Exception) { /* the picture is a help, not the test */ }
        }
        finally
        {
            try { await api.UnpairAsync(paired.Token); } catch (ApiException) { }
        }
        Say();
        Say(_failures == 0 ? $"UI SELF-TEST: ALL PASS ({_passed} checks)" : $"UI SELF-TEST: {_failures} FAILED of {_passed + _failures}");
        return _failures == 0 ? 0 : 1;
    }
}
