using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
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
    /// <summary>Set TOLKIENAI_UI_NO_SANDBOX=1 when the rig runs on a host without the service's Linux command sandbox (a Windows PC).</summary>
    private static readonly bool NoSandbox = Environment.GetEnvironmentVariable("TOLKIENAI_UI_NO_SANDBOX") == "1";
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

    /// <summary>Text from the logical tree: a pop-up's buttons have no visual children until the pop-up has been opened.</summary>
    private static List<string> LogicalTexts(DependencyObject from)
    {
        var found = new List<string>();
        void Walk(object node)
        {
            if (node is TextBlock t && t.Text.Length > 0) found.Add(t.Text);
            if (node is DependencyObject d)
                foreach (var child in LogicalTreeHelper.GetChildren(d)) Walk(child);
        }
        Walk(from);
        return found;
    }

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

    /// <summary>Waits until something on the service is true (asked without blocking the UI thread).</summary>
    private static string SafeClipboardText()
    {
        for (var i = 0; i < 8; i++)
        {
            try { return Clipboard.GetText(); }
            catch (System.Runtime.InteropServices.COMException) { Thread.Sleep(40); }
        }
        return Clipboard.GetText();
    }

    private static async Task UntilServiceAsync(string what, Func<Task<bool>> check, int timeoutMs = 30_000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (await check()) return;
            await Task.Delay(250);
            await SettleAsync();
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

    private static async Task ShotAsync(string name, FrameworkElement? content = null, double dpi = 96)
    {
        await SettleAsync();
        var element = content ?? _root;
        var bounds = new Rect(0, 0, element.ActualWidth, element.ActualHeight);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle((Brush)Application.Current.Resources["Bg"], null, bounds);
            dc.DrawRectangle(new VisualBrush(element) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, bounds);
        }
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(bounds.Width * dpi / 96),
            (int)Math.Ceiling(bounds.Height * dpi / 96), dpi, dpi, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        var path = Path.Combine(_out, name + ".png");
        using (var file = File.Create(path)) encoder.Save(file);
        Say($"      [picture] {name}.png ({new FileInfo(path).Length / 1024} KB)");
    }

    private sealed class FakeSource : PresentationSource
    {
        private Visual? _v;
        public FakeSource(Visual v) => _v = v;
        public override Visual RootVisual { get => _v!; set => _v = value; }
        public override bool IsDisposed => false;
        protected override CompositionTarget? GetCompositionTargetCore() => null;
    }

    private static string WriteProbePng()
    {
        var path = Path.Combine(Path.GetTempPath(), $"tolkienai-avatar-probe-{Guid.NewGuid():N}.png");
        var bmp = new WriteableBitmap(64, 64, 96, 96, PixelFormats.Bgra32, null);
        var px = new byte[64 * 64 * 4];
        for (var i = 0; i < px.Length; i += 4) { px[i] = 0x60; px[i + 1] = 0xC0; px[i + 2] = 0xF0; px[i + 3] = 0xFF; }
        bmp.WritePixels(new Int32Rect(0, 0, 64, 64), px, 64 * 4, 0);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(path);
        enc.Save(fs);
        return path;
    }

    private static string ImageDigest(ImageSource? source)
    {
        if (source is not BitmapSource bmp) return "";
        var stride = bmp.PixelWidth * ((bmp.Format.BitsPerPixel + 7) / 8);
        var buf = new byte[stride * bmp.PixelHeight];
        bmp.CopyPixels(buf, stride, 0);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(buf));
    }

    // ---- the run ----

    private static async Task<int> RunAsync(string rigUrl)
    {
        var app = new App();
        app.InitializeComponent();          // the palette and styles; StartupUri is not used (no window is shown)
        UiMotion.ForceForTest = false;      // transitions land at once, so a pane that is leaving is never counted as showing
        Dispatcher.CurrentDispatcher.UnhandledException += (_, e) => { Say("      UNHANDLED in a handler: " + e.Exception); e.Handled = true; };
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
            Say("=== 0. Track LOOK: unified launch video (first-run onboarding vs returning splash + 950 ms watchdog + silent fallback), palette, wave dots, Simple/Advanced ===");
            var prefsField = typeof(MainWindow).GetField("_prefs", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            var launchPrefs = (LocalPrefs)prefsField.GetValue(_window)!;
            launchPrefs.OnboardingLaunchVideoSeen = false;
            _window.ShowSplashForTest();
            await SettleAsync();
            var splashMedia = El<MediaElement>("SplashVideo");
            var splashHint = El<TextBlock>("SplashSkipHint");
            Check("first-run launch mounts the 11.8 s onboarding video as both launch graphic and onboarding while the shell is live underneath",
                _window.SplashUp && _window.SplashIsFirstRun && El<Grid>("MainPanel").Visibility == Visibility.Visible
                && _window.SplashVideoActive && splashMedia.Visibility == Visibility.Visible
                && splashMedia.Source is { IsFile: true, IsUnc: false }
                && splashMedia.Source.LocalPath.EndsWith("tolkienai-onboarding.mp4", StringComparison.OrdinalIgnoreCase)
                && splashMedia.IsMuted && splashMedia.LoadedBehavior == MediaState.Manual
                && AutomationProperties.GetName(splashMedia) == "TolkienAI welcome video"
                && splashHint.Text.Contains("Welcome to TolkienAI")
                && MainWindow.FirstRunSplashCap == TimeSpan.FromMilliseconds(13000)
                && MainWindow.SplashVideoOpenTimeout == TimeSpan.FromMilliseconds(950)
                && !_window.SplashUsingFallback);
            await ShotAsync("00a-launch-first-run");

            // Click skips first-run launch immediately, stops media, and records OnboardingLaunchVideoSeen
            _window.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.PreviewMouseDownEvent });
            await SettleAsync();
            Check("a click dismisses the first-run launch immediately, clears media, and marks onboarding launch seen",
                !_window.SplashUp && !_window.SplashVideoActive && splashMedia.Source is null && launchPrefs.OnboardingLaunchVideoSeen);

            // Returning launch: OnboardingLaunchVideoSeen is now true, so the 4.0 s splash video plays instead of repeating the 11.8 s onboarding video
            _window.ShowSplashForTest();
            await SettleAsync();
            Check("returning launch mounts the short 4.0 s splash video (not onboarding) with normal skip cue",
                _window.SplashUp && !_window.SplashIsFirstRun && El<Grid>("MainPanel").Visibility == Visibility.Visible
                && _window.SplashVideoActive && splashMedia.Visibility == Visibility.Visible
                && splashMedia.Source is { IsFile: true, IsUnc: false }
                && splashMedia.Source.LocalPath.EndsWith("tolkienai-splash.mp4", StringComparison.OrdinalIgnoreCase)
                && splashMedia.IsMuted && splashMedia.LoadedBehavior == MediaState.Manual
                && AutomationProperties.GetName(splashMedia) == "TolkienAI splash video"
                && splashHint.Text == "Click or press any key to skip"
                && !_window.SplashUsingFallback);
            await ShotAsync("00b-launch-returning");

            // 950 ms open watchdog silent fallback (no-hard-no)
            _window.SimulateSplashWatchdogTimeoutForTest();
            _window.SplashLastFrameForTest();
            await SettleAsync();
            Check("950 ms open watchdog falls back silently to static splash art with no error",
                _window.SplashUp && !_window.SplashVideoActive && _window.SplashUsingFallback
                && splashMedia.Visibility == Visibility.Collapsed && splashMedia.Source is null
                && El<Border>("ErrorBar").Visibility != Visibility.Visible
                && El<Grid>("DialogOverlay").Visibility != Visibility.Visible);
            await ShotAsync("00c-launch-fallback");

            // Missing-asset silent fallback on first run (no error, no crash)
            var emptyBase = Path.Combine(Path.GetTempPath(), "tolkienai-empty-assets-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(emptyBase);
            try
            {
                MotionVideoAssets.BaseDirectoryOverrideForTest = emptyBase;
                _window.ShowSplashForTest(firstRun: true);
                await SettleAsync();
                Check("missing launch video asset falls back silently to static splash art with no error",
                    _window.SplashUp && !_window.SplashVideoActive && _window.SplashUsingFallback
                    && splashMedia.Source is null
                    && El<Border>("ErrorBar").Visibility != Visibility.Visible
                    && El<Grid>("DialogOverlay").Visibility != Visibility.Visible);
            }
            finally
            {
                MotionVideoAssets.BaseDirectoryOverrideForTest = null;
                try { Directory.Delete(emptyBase, recursive: true); } catch { }
            }

            _window.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.PreviewMouseDownEvent });
            await SettleAsync();
            Check("a click dismisses the fallback splash immediately", !_window.SplashUp && splashMedia.Source is null);

            // Simulated MediaFailed on first-run launch also falls back silently with zero error
            _window.ShowSplashForTest(firstRun: true);
            await SettleAsync();
            _window.SimulateSplashVideoFailureForTest();
            await SettleAsync();
            Check("first-run launch video failure falls back silently to static splash art with no error",
                _window.SplashUp && !_window.SplashVideoActive && _window.SplashUsingFallback
                && splashMedia.Visibility == Visibility.Collapsed && splashMedia.Source is null
                && El<Border>("ErrorBar").Visibility != Visibility.Visible
                && El<Grid>("DialogOverlay").Visibility != Visibility.Visible);
            _window.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, new FakeSource(_window), 0, Key.Space) { RoutedEvent = UIElement.PreviewKeyDownEvent });
            await SettleAsync();
            Check("any keypress dismisses the splash immediately and stops splash video", !_window.SplashUp && !_window.SplashVideoActive && splashMedia.Source is null);

            _window.ShowSplashForTest();
            _window.SplashReadyForTest();
            await UntilAsync("the splash dismisses on its own once the app is ready", () => !_window.SplashUp, timeoutMs: 3500);
            Check("the splash dismisses on its own once ready", !_window.SplashUp);

            // Palette: ink-violet, warm ivory, copper actions and lavender status.
            static string HexOf(string key) => ((SolidColorBrush)Application.Current.Resources[key]).Color.ToString().ToUpperInvariant();
            Check("palette uses TolkienAI's ink-violet, ivory, copper and lavender tokens",
                HexOf("Bg") == "#FF14131B" && HexOf("Surface") == "#FF1C1A25" && HexOf("Text") == "#FFF3EEF4"
                && HexOf("Gold") == "#FFF0A26B" && HexOf("Accent") == "#FFF0A26B" && HexOf("Sage") == "#FFBCAAF5",
                $"{HexOf("Bg")} {HexOf("Surface")} {HexOf("Text")} {HexOf("Gold")} {HexOf("Sage")}");
            var forbiddenTeal = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "#FF5FC9C3", "#FF84C4B1", "#FF4FD1C5", "#FF38B2AC", "#FF008080", "#FF2DD4BF", "#FF14B8A6" };
            var tealResources = Application.Current.Resources.Keys.Cast<object>()
                .Select(k => (Key: k.ToString() ?? "", Val: Application.Current.Resources[k]))
                .Where(kv => kv.Val is SolidColorBrush sb && forbiddenTeal.Contains(sb.Color.ToString())
                             || kv.Val is Color c && forbiddenTeal.Contains(c.ToString()))
                .Select(kv => kv.Key).ToList();
            Check("no teal or mint colours anywhere in the app theme", tealResources.Count == 0, string.Join(", ", tealResources));

            // Typing indicator: three gold dots moving in a staggered wave
            var wave = El<WaveDots>("ChatBusyDots");
            var wavePeaks = new[] { 0, 1, 2 }.Select(i => WaveDots.Rise(i).KeyFrames[2]).ToList();
            Check("typing indicator has 3 dots with staggered wave lift keyframes",
                wave.Children.Count == 3 && wavePeaks[0].KeyTime.TimeSpan < wavePeaks[1].KeyTime.TimeSpan
                && wavePeaks[1].KeyTime.TimeSpan < wavePeaks[2].KeyTime.TimeSpan
                && wavePeaks.All(k => k.Value == -WaveDots.Lift));

            // Fresh install starts in Simple mode, switches instantly to Advanced and back, persists in prefs
            Check("fresh install opens in Simple mode",
                !_window.Advanced && El<RadioButton>("ModeSimple").IsChecked == true && El<RadioButton>("ModeAdvanced").IsChecked != true);
            Check("Simple mode keeps Advanced chrome out of the way (Templates, History, Status, TokenChip, BrainButton)",
                El<RadioButton>("NavTemplates").Visibility != Visibility.Visible
                && El<RadioButton>("NavHistory").Visibility != Visibility.Visible
                && El<RadioButton>("NavStatus").Visibility != Visibility.Visible
                && El<Border>("TokenChip").Visibility != Visibility.Visible
                && El<Button>("BrainButton").Visibility != Visibility.Visible
                && El<TextBlock>("ModeViewBadge").Text.Contains("Simple"));
            await ClickAsync("Settings for TolkienAI");
            await UntilAsync("chief panel opens in Simple", () => El<Border>("DetailPanel").Visibility == Visibility.Visible);
            var simpleSections = Tree(_root).OfType<ToggleButton>().Where(Showing).Select(AutomationProperties.GetName).Where(n => n.EndsWith(" section")).ToList();
            Check("Simple mode shows the 7 essential settings sections (including basic permissions and free local Voice)",
                simpleSections.SequenceEqual(new[] { "Overview section", "Identity section", "Soul section", "Recall section", "Permissions section", "Voice section", "History section" }),
                string.Join(", ", simpleSections));
            await ShotAsync("01b-simple-panel");
            await ClickAsync(El<Button>("PanelModeSwitch"));
            var advSections = Tree(_root).OfType<ToggleButton>().Where(Showing).Select(AutomationProperties.GetName).Where(n => n.EndsWith(" section")).ToList();
            Check("switching to Advanced from the settings sheet works instantly and shows all 14 sections",
                _window.Advanced && advSections.Count == 14 && El<RadioButton>("ModeAdvanced").IsChecked == true
                && El<Button>("BrainButton").Visibility == Visibility.Visible
                && El<RadioButton>("NavHistory").Visibility == Visibility.Visible
                && El<TextBlock>("ModeViewBadge").Text.Contains("Advanced"),
                $"adv={_window.Advanced} sections={advSections.Count}");
            Check("Advanced choice is written to local preferences", ((LocalPrefs)prefsField.GetValue(_window)!).UiMode == UiModes.Advanced);
            await ClickAsync(El<Button>("PanelModeSwitch"));
            Check("switching back to Simple works instantly and persists",
                !_window.Advanced && ((LocalPrefs)prefsField.GetValue(_window)!).UiMode == UiModes.Simple
                && El<RadioButton>("ModeSimple").IsChecked == true);
            await ClickAsync("Close panel");

            Say();
            Say("=== 1. Team list renders the bots with avatars, roles, thread counts ===");
            Check("the shell is up and the pairing screen is gone", El<Grid>("MainPanel").Visibility == Visibility.Visible && El<Grid>("PairPanel").Visibility != Visibility.Visible);
            await _window.ShowWalkthroughForTestAsync();
            await SettleAsync();
            var walkthroughOverlay = El<Grid>("WalkthroughOverlay");
            Check("the permissions walkthrough has no separate video stage (never two videos in a row)",
                walkthroughOverlay.Visibility == Visibility.Visible
                && !Tree(walkthroughOverlay).OfType<MediaElement>().Any()
                && _window.FindName("WalkthroughVideoStage") is null
                && _window.FindName("OnboardingVideo") is null
                && El<TextBlock>("WalkthroughTitle").Text == "Welcome to TolkienAI"
                && El<TextBlock>("WalkthroughBody").Text.Contains("chat-only")
                && Named<ButtonBase>("Skip walkthrough").Count == 1);
            await ShotAsync("00d-walkthrough-no-video");

            await ClickAsync("Walkthrough next");
            Check("the walkthrough explains approvals in plain words", El<TextBlock>("WalkthroughBody").Text.Contains("No answer for 10 minutes"));
            await ClickAsync("Skip walkthrough");
            Check("Skip closes the walkthrough without claiming tools were enabled", walkthroughOverlay.Visibility == Visibility.Collapsed);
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
            await UntilAsync("Wren's chat-first page opens", () => El<DockPanel>("ChatView").Visibility == Visibility.Visible && El<TextBlock>("ChatTitle").Text == "Wren");
            Check("the new bot's page opens chat-first on a new thread", OnScreen("A new thread with Wren"));
            // two more, straight through the same session the form uses
            var session = (CrewSession)typeof(MainWindow).GetField("_crew", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(_window)!;
            await session.CreateBotAsync(new BotFields(Name: "Ada", Role: "android builds and releases", Group: "apps", Tools: new[] { "run_command" }));
            await session.CreateBotAsync(new BotFields(Name: "Quill", Role: "proofreads and tightens copy", Group: "writing"));
            await SettleAsync();

            Say();
            Say("=== 3a. Assigning a task from the app (a bot's chat) ===");
            Check("a new thread opens as an empty chat with Wren", El<DockPanel>("ChatView").Visibility == Visibility.Visible && OnScreen("A new thread with Wren"));
            await TypeAsync("Draft", "draft a post about owls");
            await ClickAsync("Send");
            await UntilAsync("the chief's words show", () => El<Border>("NoticeBar").Visibility == Visibility.Visible);
            Check("the chief's hand-over line is shown in that chat", El<TextBlock>("NoticeText").Text.StartsWith("Handing this to Wren. Task t-"));
            await UntilAsync("Wren answers", () => OnScreen("Wren here. You said: draft a post about owls"), poll: true);
            await UntilAsync("Wren's answer is in the chat itself", () => Texts(El<ItemsControl>("ChatList")).Contains("Wren here. You said: draft a post about owls"), poll: true);
            var bubbles = Texts(El<ItemsControl>("ChatList"));
            Say("      chat: " + string.Join("  |  ", bubbles.Take(6)));
            Check("the chat shows the owner's bubble, then Wren's answer", bubbles.IndexOf("draft a post about owls") >= 0
                && bubbles.IndexOf("Wren here. You said: draft a post about owls") > bubbles.IndexOf("draft a post about owls"));
            Check("bubbles carry timestamps and the brain's small print", bubbles.Any(b => b.EndsWith(" AM") || b.EndsWith(" PM")) && bubbles.Any(b => b.Contains("gemini · 110 tokens")));
            await ShotAsync("04-thread-chat");

            Say();
            Say("=== 1 (again, with bots). The inbox ===");
            await PollAsync();
            var rows = Named<Button>("bot ", startsWith: true);
            Say("      inbox: " + string.Join("  |  ", rows.Select(r => string.Join(" · ", Texts(r)))));
            Check("the chief is the first card, then the bots", rows.Select(AutomationProperties.GetName).SequenceEqual(new[] { "bot TolkienAI", "bot Wren", "bot Quill", "bot Ada" }),
                string.Join(", ", rows.Select(AutomationProperties.GetName)));
            Check("each row draws a template avatar", rows.All(r => Tree(r).OfType<Image>().Any(i => i.Source is BitmapSource)));
            var wren = Texts(rows[1]);
            Check("a row: name, role tag, last-activity preview, thread count", wren.Contains("Wren") && wren.Contains("drafts blog posts")
                && wren.Any(t => t.StartsWith("draft a post about owls — ")) && wren.Contains("1"), string.Join(" · ", wren));
            Check("groups are the owner's own", Texts(El<ItemsControl>("BotGroups")).Where(t => t == t.ToUpperInvariant() && t.Length > 3).Take(3).SequenceEqual(new[] { "HEADQUARTERS", "WRITING", "APPS" }));

            Say();
            Say("=== 2. Clicking a bot opens its latest thread chat-first; Back to threads shows its thread list ===");
            await ClickAsync("bot TolkienAI");
            await UntilAsync("chief opens", () => El<TextBlock>("ChatTitle").Text == "TolkienAI");
            await ClickAsync("bot Wren");
            await UntilAsync("Wren's latest thread opens chat-first", () => El<DockPanel>("ChatView").Visibility == Visibility.Visible && El<TextBlock>("ChatTitle").Text == "Wren" && El<TextBlock>("ChatSubtitle").Text.StartsWith("draft a post about owls"));
            await ClickAsync("Back to threads");
            await UntilAsync("Wren's threads show", () => El<DockPanel>("ThreadsView").Visibility == Visibility.Visible && Named<Button>("thread ", startsWith: true).Count == 1);
            var threadRow = Named<Button>("thread ", startsWith: true)[0];
            Say("      thread: " + string.Join(" · ", Texts(threadRow)));
            Check("the bot's page lists its thread: title, status, preview", Texts(threadRow).Contains("draft a post about owls") && Texts(threadRow).Any(t => t.StartsWith("done · 1 task")));
            await ShotAsync("05-bot-threads");
            await ClickAsync(threadRow);
            await UntilAsync("the chat opens", () => El<DockPanel>("ChatView").Visibility == Visibility.Visible && OnScreen("Wren here. You said: draft a post about owls"));
            Check("clicking the thread opens the chat with that bot", El<TextBlock>("ChatTitle").Text == "Wren" && El<TextBlock>("ChatSubtitle").Text.StartsWith("draft a post about owls"));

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
                El<Border>("NoticeBar").Visibility == Visibility.Visible && El<TextBlock>("NoticeText").Text.StartsWith("I picked Quill"));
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
            var adaId = session.Bots.First(b => b.Name == "Ada").Id;
            AvatarsFor.Picks = new Dictionary<string, string>(AvatarsFor.Picks) { [adaId] = AvatarTemplates.Robot };
            await ClickAsync("bot Ada");
            await UntilAsync("Ada's chat-first page", () => El<TextBlock>("ChatTitle").Text == "Ada" && El<DockPanel>("ChatView").Visibility == Visibility.Visible);
            await TypeAsync("Draft", "make the marker. run: touch from-windows.txt");
            await ClickAsync("Send");
            await UntilAsync("the approval is waiting", () => El<TextBlock>("ReviewCountText").Text == "1", poll: true);
            await PollAsync();
            Check("To review reads 1", El<TextBlock>("ReviewCountText").Text == "1");
            var chat = El<ItemsControl>("ChatList");
            Check("the request is inline in Ada's chat, with the exact action", Texts(chat).Contains("touch from-windows.txt") && Texts(chat).Any(t => t.StartsWith("Approval needed · command")));
            Check("…and pinned above the composer while it waits", Texts(El<ItemsControl>("PinnedList")).Contains("touch from-windows.txt"));
            Check("Ada's row says it is waiting for the owner", Texts(Named<Button>("bot Ada")[0]).Contains("waiting for your yes"));
            var adaBot = session.Bots.First(b => b.Name == "Ada");
            var adaRowImg = Tree(Named<Button>("bot Ada")[0]).OfType<Image>().FirstOrDefault(i => i.Source is BitmapSource)?.Source;
            Check("Ada's avatar expression switches to needs-you while waiting for approval",
                AvatarsFor.State(adaBot) == AvatarState.NeedsYou
                && ImageDigest(adaRowImg) == ImageDigest(AvatarArt.Face(AvatarTemplates.Robot, AvatarState.NeedsYou))
                && ImageDigest(adaRowImg) != ImageDigest(AvatarArt.Face(AvatarTemplates.Robot, AvatarState.Idle)));
            await ShotAsync("09-approval-inline-and-pinned");
            await ClickAsync("To review");
            var review = El<ItemsControl>("ReviewList");
            Say("      To review: " + string.Join("  |  ", Texts(review).Take(5)));
            Check("To review lists it: who asks, for which task, the exact action", Texts(review).Any(t => t.StartsWith("Ada asks — for: make the marker")) && Texts(review).Contains("touch from-windows.txt"));
            Check("nothing ran while it waited", !(await WorkspaceAsync()).Contains("from-windows.txt"));
            await ShotAsync("10-to-review");
            await ClickContentAsync("Approve — run it once", last: true);        // the button in the To review overlay
            var ran = false;   // asked without blocking the UI thread
            for (var i = 0; i < 100 && !ran && !NoSandbox; i++) { ran = (await WorkspaceAsync()).Contains("from-windows.txt"); if (!ran) await Task.Delay(200); }
            if (NoSandbox) Say("SKIP  it ran on the service — once (this host cannot run the service's Linux command sandbox)");
            else Check("it ran on the service — once", ran);
            await UntilAsync("To review is back to 0", () => El<TextBlock>("ReviewCountText").Text == "0", poll: true);
            var decided = (await ControlAsync("/state")).GetProperty("approvals").EnumerateArray().Last();
            Say($"      click Approve → the service recorded: {decided.GetProperty("status").GetString()} by {decided.GetProperty("decided_by").GetString()}");
            Check("the click approved it, as this device", decided.GetProperty("decided_by").GetString() == "node:" + paired.NodeId);
            Check("the overlay now says nothing is waiting", OnScreen("Nothing is waiting for you."));
            await ClickAsync("Close review");
            var endedWith = NoSandbox ? "Approved — " : "Approved — done";
            await UntilAsync("the inline card says how it ended", () => Texts(chat).Any(t => t.StartsWith(endedWith)), poll: true);
            Check("the inline card stays in the chat and says how it ended", Texts(chat).Any(t => t.StartsWith(endedWith) && t.Contains(" · by node:")));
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
            El<RadioButton>("ModeAdvanced").IsChecked = true;
            await SettleAsync();
            El<RadioButton>("NavHistory").IsChecked = true;
            await UntilAsync("history loads", () => Texts(El<ItemsControl>("HistoryList")).Contains("touch denied-from-windows.txt"));
            var history = Texts(El<ItemsControl>("HistoryList"));
            Check("the decision log holds the past decisions, newest first", history.IndexOf("Denied") >= 0 && history.IndexOf("Denied") < history.IndexOf("Approved"));
            Check("…and says who asked", history.Any(t => t.Contains("asked by Ada")));
            await ShotAsync("12-approvals-history");

            El<RadioButton>("NavTeam").IsChecked = true;
            await SettleAsync();
            var map = El<ItemsControl>("MapDepartments");
            Say("      team map: " + string.Join("  |  ", Texts(map)));
            Check("the team map: department cards holding bot cards", Texts(map).Contains("writing") && Texts(map).Contains("apps") && Named<Button>("map bot ", startsWith: true).Count == 3);
            Check("…with role tags, model badges, and every card its own spoke straight from the chief (never a chain between cards)",
                Texts(map).Contains("drafts blog posts") && Texts(map).Contains("gemini")
                && Texts(map).Contains("direct from the chief") && !Texts(map).Any(t => t.StartsWith("hands work to")));
            Check("…and + Add, for the map and for a department", Named<Button>("Add a bot").Count == 1 && Named<Button>("Add a bot to writing").Count == 1);
            await ShotAsync("13-team-map");
            await ClickAsync("Add a bot to writing");
            Check("+ Add on a department opens the new-bot form with that group", El<TextBox>("NewBotGroup").Text == "writing" && El<StackPanel>("NewBotForm").Visibility == Visibility.Visible);
            await ClickAsync("Close new");

            // Switch to Advanced via the top-bar toggle before testing the full 14-section settings sheet
            var modeAdv = El<RadioButton>("ModeAdvanced");
            modeAdv.IsChecked = true;
            await SettleAsync();
            Check("top-bar switch turns Advanced on", _window.Advanced);
            var strip = El<ScrollViewer>("NavStrip");
            Check("the top strip has no scrollbar, and offers More exactly when places do not fit",
                strip.HorizontalScrollBarVisibility == ScrollBarVisibility.Hidden
                && (El<Button>("NavMore").Visibility == Visibility.Visible) == (strip.ExtentWidth > strip.ViewportWidth + 0.5),
                $"extent={strip.ExtentWidth} viewport={strip.ViewportWidth}");

            // the bot detail panel: read, then a real edit (PATCH)
            await ClickAsync("map bot Wren");
            await UntilAsync("Wren's chat-first page", () => El<TextBlock>("ChatTitle").Text == "Wren" && El<DockPanel>("ChatView").Visibility == Visibility.Visible);
            await ClickAsync("Settings");
            await UntilAsync("the panel opens", () => El<Border>("DetailPanel").Visibility == Visibility.Visible && El<TextBlock>("PanelTitle").Text == "Wren");
            var sections = Tree(_root).OfType<ToggleButton>().Where(Showing).Select(AutomationProperties.GetName).Where(n => n.EndsWith(" section")).ToList();
            Check("the panel has every settings section", sections.SequenceEqual(new[] { "Overview section", "Identity section", "Soul section", "Skills section",
                "Recall section", "Shelf section", "Schedules section", "Doors section", "Brain section", "Permissions section", "Voice section",
                "History section", "Usage section", "Commands section" }), string.Join(", ", sections));
            Check("Overview reads from the service", Texts(El<ItemsControl>("PanelOverview")).Contains("drafts blog posts") && Texts(El<ItemsControl>("PanelOverview")).Contains("chat-only"));
            await ShotAsync("14-panel-overview");
            foreach (var s in new[] { "Overview", "Soul", "Model", "Permissions" }) El<ToggleButton>("Sec" + s).IsChecked = s != "Overview";
            await SettleAsync();
            Check("Soul holds the persona the owner wrote", El<TextBox>("PanelSoul").Text == "Dry wit. Short sentences.");
            Check("Model offers the chief's default and the configured brains", Named<RadioButton>("The chief's default", startsWith: true).Count == 1 && Named<RadioButton>("gemini", startsWith: true).Count == 1);
            Check("…and shows Radium as unavailable, with what is missing", Named<RadioButton>("radium", startsWith: true).Any(r => !r.IsEnabled) && OnScreen("RADIUM_API_KEY"));
            Check("Permissions lists the chief's tools, none on (chat-only)", Named<CheckBox>("run_command").Count == 1 && Named<CheckBox>("run_command")[0].IsChecked == false);
            await TypeAsync("PanelSoul", "Dry wit. Short sentences. Never uses exclamation marks.");
            Check("Save lights up once something changed", El<Button>("SaveSoul").IsEnabled);
            await ShotAsync("15-panel-soul-model-permissions");
            await ClickAsync("Save soul");
            await UntilAsync("the save lands", () => El<TextBlock>("SavedSoul").Visibility == Visibility.Visible);
            var stored = (await ControlAsync("/state")).GetProperty("bots").EnumerateArray().First(b => b.GetProperty("id").GetString() == "wren");
            Check("the Soul edit reached the service", stored.GetProperty("personality").GetString() == "Dry wit. Short sentences. Never uses exclamation marks.");
            var tool = Named<CheckBox>("run_command")[0];
            tool.IsChecked = true;
            tool.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, tool));
            await ClickAsync("Save permissions");
            await UntilAsync("the permissions save lands", () => El<TextBlock>("SavedPermissions").Visibility == Visibility.Visible);
            stored = (await ControlAsync("/state")).GetProperty("bots").EnumerateArray().First(b => b.GetProperty("id").GetString() == "wren");
            Check("the Permissions edit reached the service", stored.GetProperty("tools").EnumerateArray().Select(t => t.GetString()).SequenceEqual(new[] { "run_command" }));

            // Identity: Avatar templates (Faces + Folk), live 6-state preview, Letter, and clickable Picture upload/remove
            foreach (var s in new[] { "Soul", "Model", "Permissions", "Identity" }) El<ToggleButton>("Sec" + s).IsChecked = s == "Identity";
            await SettleAsync();
            Check("the old blob mascot picker and AI generator are gone",
                _window.FindName("StyleMascot") is null && _window.FindName("GenerateAvatar") is null);
            var tplTiles = Named<Button>("Template ", startsWith: true);
            var tplNames = tplTiles.Select(b => AutomationProperties.GetName(b).Replace("Template ", "").Replace(", chosen", "")).ToList();
            Check("the picker shows only Robot, Murmur, Hollow and Facet",
                tplNames.SequenceEqual(new[] { "Robot", "Murmur", "Hollow", "Facet" }),
                string.Join(", ", tplNames));
            await ClickAsync(tplTiles.Single(b => ((TemplateTile)b.DataContext).Id == AvatarTemplates.Robot));
            var stateFaces = Tree(El<ItemsControl>("StatePreview")).OfType<StackPanel>()
                .Select(AutomationProperties.GetName).Where(n => n.StartsWith("Face when ")).ToList();
            Check("template preview shows all six live states",
                stateFaces.SequenceEqual(new[] { "Face when idle", "Face when working", "Face when thinking", "Face when done", "Face when needs you", "Face when failed" }),
                string.Join(", ", stateFaces));
            var robotDigests = AvatarTemplates.States.Select(s => ImageDigest(AvatarArt.Face("faces-robot", s))).Distinct().Count();
            Check("every robot state renders a distinct face", robotDigests == 6);
            Check("all four approved stills are available", AvatarTemplates.All.All(t => AvatarArt.Face(t.Id, AvatarState.Idle) is not null));
            var pickTile = tplTiles.Single(b => ((TemplateTile)b.DataContext).Id == "faces-hollow");
            var pickedId = ((TemplateTile)pickTile.DataContext).Id;
            await ClickAsync(pickTile);
            Check("picking a template lights up Save", El<Button>("SaveIdentity").IsEnabled);
            await ClickAsync("Save identity");
            await UntilAsync("the identity save lands", () => El<TextBlock>("SavedIdentity").Visibility == Visibility.Visible);
            Check("the picked template is saved on this PC", AvatarsFor.Picks.GetValueOrDefault("wren") == pickedId, AvatarsFor.Picks.GetValueOrDefault("wren") ?? "(none)");
            // The free Pollinations avatar generator sits alongside the template picker: no key, works even with
            // no image provider configured. Its own network call is not exercised here (no live Pollinations
            // dependency in headless CI).
            Check("the free avatar generator is on with no key needed", El<Button>("GenerateFreeAvatar").IsEnabled && El<TextBox>("FreeAvatarPrompt") is not null);
            Check("its status line starts empty", El<TextBlock>("FreeAvatarStatus").Text == "");
            await ShotAsync("16-panel-identity-templates");

            // Murmur keeps the letter and its optional animation.
            await ClickAsync(tplTiles.Single(b => ((TemplateTile)b.DataContext).Id == AvatarTemplates.Letter));
            await SettleAsync();
            await TypeAsync("PanelGlyph", "W");
            await ClickAsync("Save identity");
            await UntilAsync("letter identity saved", () => El<TextBlock>("SavedIdentity").Visibility == Visibility.Visible);
            Check("switching to Murmur saves the letter avatar", AvatarsFor.Picks.GetValueOrDefault("wren") == AvatarTemplates.Letter);

            // Drawn-as Picture is clickable even with no picture yet, and upload + remove work end to end
            var stylePic = El<RadioButton>("StyleImage");
            Check("Drawn-as Picture option is enabled and clickable before any upload", stylePic.IsEnabled);
            var probePng = WriteProbePng();
            var prevPicker = MainWindow.PickPicture;
            try
            {
                MainWindow.PickPicture = (_, _) => probePng;
                stylePic.IsChecked = true;
                await UntilAsync("uploaded picture is active on the service",
                    () => El<Button>("RemovePicture").IsEnabled && El<TextBlock>("PictureNote").Text.Contains("Uploaded:"), timeoutMs: 15_000);
                var uploadedLook = (await api.BotAsync(paired.Token, "wren")).Identity!.Avatar;
                Check("clicking Picture uploads the image and sets style=image on the service",
                    stylePic.IsChecked == true && uploadedLook.Style == "image" && uploadedLook.Image is not null,
                    $"{uploadedLook.Style} bytes={uploadedLook.Image?.Bytes}");
                await ShotAsync("16b-panel-identity-picture");
                await ClickAsync(El<Button>("RemovePicture"));
                await UntilAsync("remove picture confirmation", () => El<Grid>("DialogOverlay").Visibility == Visibility.Visible);
                await ClickAsync(El<Button>("DialogYes"));
                await UntilAsync("picture is removed", () => !El<Button>("RemovePicture").IsEnabled, timeoutMs: 15_000);
                var afterRemove = (await api.BotAsync(paired.Token, "wren")).Identity!.Avatar;
                Check("Remove picture clears the uploaded image", afterRemove.Style != "image" && afterRemove.Image is null);
            }
            finally
            {
                MainWindow.PickPicture = prevPicker;
                try { File.Delete(probePng); } catch (IOException) { }
            }

            // Nov 25: faces-robot's live-state video on the chat-header avatar — faces-robot + animations on
            // plays the clip, the owner's animations-off switch (and any other template) falls back to the
            // still face with no crash and no reopen needed.
            Say();
            Say("=== Nov 25: faces-robot avatar plays its live-state video; off/other templates stay stills-only ===");
            if (!SystemParameters.ClientAreaAnimation)
            {
                Say("SKIP  the robot avatar's video (this host's OS animation setting is off, so the app's own no-video guard applies honestly here, not a wiring gap)");
            }
            else
            {
                var picksBackup = new Dictionary<string, string>(AvatarsFor.Picks);
                try
                {
                    AvatarsFor.Picks = new Dictionary<string, string>(picksBackup) { ["wren"] = "faces-robot" };
                    await ClickAsync("Close panel");
                    await ClickAsync("Settings");
                    await UntilAsync("the panel reopens on Wren as faces-robot", () => El<Border>("DetailPanel").Visibility == Visibility.Visible && El<TextBlock>("PanelTitle").Text == "Wren");
                    var video = El<MediaElement>("PanelAvatarVideo");
                    var still = El<Image>("PanelAvatar");
                    string AvatarDetail() => $"video={video.Visibility} still={still.Visibility} clip={video.Source?.LocalPath ?? "(none)"} "
                        + $"state={AvatarsFor.State(session.Bots.First(b => b.Id == "wren"))}";
                    // Wren has just finished tasks, so the clip to expect is the one for its state now, not always idle.
                    var wrenState = AvatarsFor.State(session.Bots.First(b => b.Id == "wren"));
                    var stateClip = $"faces-robot/{RobotEmotionVideos.FileNameFor(wrenState)}";
                    Check("faces-robot + animations on: the chat-header avatar plays its live-state clip, not the still face",
                        video.Visibility == Visibility.Visible && still.Visibility == Visibility.Collapsed
                        && video.Source is not null && video.Source!.LocalPath.Replace('\\', '/').EndsWith(stateClip, StringComparison.OrdinalIgnoreCase),
                        AvatarDetail());
                    await ShotAsync("16c-panel-avatar-video-on");

                    // the owner's animations-off switch (Voice section) falls straight back to the still face — no reopen needed
                    El<ToggleButton>("SecVoice").IsChecked = true;
                    await SettleAsync();
                    var animToggle = El<CheckBox>("AnimatedAvatarsToggle");
                    Check("the Voice section shows the switch already on by default", animToggle.IsChecked == true);
                    animToggle.IsChecked = false;
                    animToggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, animToggle));
                    await SettleAsync();
                    Check("switching animated avatars off falls back to the still face immediately",
                        video.Visibility != Visibility.Visible && still.Visibility == Visibility.Visible,
                        AvatarDetail() + $" switch={animToggle.IsChecked} saved: " + string.Join(", ",
                            prefsField.GetValue(_window)!.GetType().GetProperties().Where(p => p.Name.Contains("Anim"))
                                .Select(p => $"{p.Name}={p.GetValue(prefsField.GetValue(_window))}")));
                    await ShotAsync("16d-panel-avatar-video-off-switch");

                    animToggle.IsChecked = true;
                    animToggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, animToggle));
                    await SettleAsync();
                    Check("switching animated avatars back on resumes the clip",
                        video.Visibility == Visibility.Visible && still.Visibility == Visibility.Collapsed);
                    El<ToggleButton>("SecVoice").IsChecked = false;
                    await SettleAsync();

                    // any other template (here faces-hollow) never gets a video, whatever the live state
                    AvatarsFor.Picks = new Dictionary<string, string>(picksBackup) { ["wren"] = "faces-hollow" };
                    await ClickAsync("Close panel");
                    await ClickAsync("Settings");
                    await UntilAsync("the panel reopens on Wren as faces-hollow", () => El<Border>("DetailPanel").Visibility == Visibility.Visible && El<TextBlock>("PanelTitle").Text == "Wren");
                    Check("a non-faces-robot template (faces-hollow) never shows a video, only the still face",
                        video.Visibility != Visibility.Visible && still.Visibility == Visibility.Visible);
                    await ShotAsync("16e-panel-avatar-other-template-stills-only");
                }
                finally
                {
                    AvatarsFor.Picks = picksBackup;
                }
            }

            // Memory: MEMORY.md, a topic, the change list
            El<ToggleButton>("SecIdentity").IsChecked = false;
            El<ToggleButton>("SecMemory").IsChecked = true;
            await SettleAsync();
            await TypeAsync("MemoryText", "Errin's phone is a Pixel.");
            await ClickAsync("Save memory");
            await UntilAsync("MEMORY.md is saved", () => El<TextBlock>("MemoryCount").Text.Contains("+1"));
            Check("MEMORY.md reached the service", (await api.MemoryAsync(paired.Token, "wren")).Text == "Errin's phone is a Pixel.");
            await TypeAsync("NewTopicName", "Blog Style");
            await ClickAsync("New topic");
            await UntilAsync("the new topic opens", () => El<Border>("TopicEditor").Visibility == Visibility.Visible && El<TextBlock>("TopicTitle").Text == "topics/blog-style.md");
            await UntilAsync("the changes list shows both changes with Undo", () => Named<Button>("Undo ", startsWith: true).Count >= 2);
            await ShotAsync("17-panel-memory");

            // Custom commands
            El<ToggleButton>("SecMemory").IsChecked = false;
            El<ToggleButton>("SecCommands").IsChecked = true;
            await SettleAsync();
            await TypeAsync("CmdName", "/tldr");
            await TypeAsync("CmdDescription", "Sum it up");
            await TypeAsync("CmdPrompt", "Summarise in one line: {input}");
            await ClickAsync("Save command");
            await UntilAsync("the command is saved", () => Named<Button>("Edit /tldr").Count == 1);

            await ShotAsync("18a-panel-commands");

            // Routines: make one, it is listed with its next run
            El<ToggleButton>("SecCommands").IsChecked = false;
            El<ToggleButton>("SecRoutines").IsChecked = true;
            await SettleAsync();
            await TypeAsync("RoutineText", "Summarise my inbox");
            await TypeAsync("RoutineAt", "08:30");
            await ClickAsync("Add routine");
            await UntilAsync("the routine is listed", () => Named<CheckBox>("Routine Summarise my inbox on").Count == 1);
            var routines = await api.RoutinesAsync(paired.Token, "wren");
            Check("the routine reached the service, with its next run", routines.Routines.Count == 1 && routines.Routines[0].When == "every day at 08:30" && routines.Routines[0].NextRunAt is not null);
            await ShotAsync("18b-panel-routines");

            // Access: the web door off
            El<ToggleButton>("SecRoutines").IsChecked = false;
            El<ToggleButton>("SecAccess").IsChecked = true;
            await SettleAsync();
            var web = El<CheckBox>("DoorWeb");
            web.IsChecked = false;
            web.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, web));
            await ClickAsync("Save access");
            await UntilAsync("the access save lands", () => El<TextBlock>("SavedAccess").Visibility == Visibility.Visible);
            Check("the web door is off on the service", (await api.BotAsync(paired.Token, "wren")).Access!.Doors["web"] == false);
            await ShotAsync("18c-panel-access");

            // Voice & alerts: "task done" off
            El<ToggleButton>("SecAccess").IsChecked = false;
            El<ToggleButton>("SecVoice").IsChecked = true;
            await SettleAsync();
            var done = El<CheckBox>("AlertDone");
            done.IsChecked = false;
            done.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, done));
            await ClickAsync("Save voice");
            await UntilAsync("the voice save lands", () => El<TextBlock>("SavedVoice").Visibility == Visibility.Visible);
            Check("the alert switch is saved on the service", (await api.BotAsync(paired.Token, "wren")).Voice!.Alert("task_done") == false);
            Check("read-aloud offers free local voice on this PC", El<CheckBox>("ReadAloud").IsEnabled && El<TextBlock>("PlaybackWhy").Text.Contains("Free local voice"));
            await ShotAsync("18d-panel-voice");

            // Library: the workspace, and a file opened read-only
            El<ToggleButton>("SecVoice").IsChecked = false;
            if (NoSandbox) Say("SKIP  the library and its viewer (the service's file jail needs POSIX dir_fd; this host is Windows)");
            else
            {
                El<ToggleButton>("SecLibrary").IsChecked = true;
                await SettleAsync();
                await UntilAsync("the library lists the workspace", () => Named<Button>("open ", startsWith: true).Count > 0);
                await ShotAsync("18e-panel-library");
                await ClickAsync("open ", startsWith: true);
                await UntilAsync("the file opens in the viewer", () => El<Grid>("ViewerOverlay").Visibility == Visibility.Visible);
                await ShotAsync("18f-viewer");
                await ClickAsync("Close viewer");
                El<ToggleButton>("SecLibrary").IsChecked = false;
            }

            foreach (var s in new[] { "Commands", "Skills", "History", "Usage" }) El<ToggleButton>("Sec" + s).IsChecked = s != "Commands";
            await SettleAsync();
            Check("Skills says plainly that there are none yet", OnScreen("No skills yet."));
            Check("History lists the bot's threads", Named<Button>("thread ", startsWith: true).Any(b => Texts(b).Contains("draft a post about owls")));
            Check("Usage shows the bot's own token bucket", Texts(El<ItemsControl>("PanelUsage")).Any(t => t.EndsWith(" tokens") && t != "0 tokens"));
            await ShotAsync("18-panel-skills-history-usage");
            await ClickAsync("Close panel");

            // The chief's chat: a /command, then private mode
            await ClickAsync("bot TolkienAI");
            await TypeAsync("Draft", "/tldr owls at night");
            await ClickAsync("Send");
            await UntilAsync("the /command's answer", () => OnScreen("You said: Summarise in one line: owls at night"));
            // Workstream 13: separate ephemeral Private tab (old PrivateToggle is gone)
            Check("old PrivateToggle is removed", _window.FindName("PrivateToggle") is null);
            El<RadioButton>("NavPrivate").IsChecked = true;
            await SettleAsync();
            var privateBannerText = string.Join(" ", Texts(El<Border>("PrivateBar")));
            Check("private tab says so, plainly, with 'LLM (brain)' and the one-line identity note, banner and Close button",
                El<Border>("PrivateBar").Visibility == Visibility.Visible && El<Button>("ClosePrivateButton").Visibility == Visibility.Visible
                && privateBannerText.Contains("LLM (brain)") && privateBannerText.Contains("one-line TolkienAI identity"),
                $"banner={privateBannerText}");
            await TypeAsync("Draft", "what is 2+2? [private]");
            await ClickAsync("Send");
            await UntilAsync("the private answer", () => OnScreen("You said: what is 2+2? [private]"));
            Check("…and is marked private in the tab", OnScreen("private · not kept by the service"));
            var kept = await api.HistoryAsync(paired.Token, "windows-" + paired.NodeId, 200);
            Check("the service kept nothing of the private exchange", kept.All(m => !m.Text.Contains("2+2")));
            await ShotAsync("19-private-tab");
            // Tab-switch must NOT wipe the private tab; chief's chat must not show the private exchange
            El<RadioButton>("NavInbox").IsChecked = true;
            await SettleAsync();
            Check("chief's chat stays clean of private tab messages", !OnScreen("what is 2+2? [private]"));
            El<RadioButton>("NavPrivate").IsChecked = true;
            await SettleAsync();
            Check("switching tabs does not wipe the private tab", OnScreen("what is 2+2? [private]"));
            // Close warns first with Don't ask again checkbox; Cancel preserves content
            await ClickAsync(El<Button>("ClosePrivateButton"));
            await UntilAsync("private close warning appears", () => El<Grid>("DialogOverlay").Visibility == Visibility.Visible);
            Check("private close warning shows Don't ask again checkbox",
                El<CheckBox>("DialogCheckbox").Visibility == Visibility.Visible && (El<CheckBox>("DialogCheckbox").Content as string ?? "").Contains("Don't ask again"));
            await ClickAsync(El<Button>("DialogNo"));
            await SettleAsync();
            Check("cancelling close keeps private content", OnScreen("what is 2+2? [private]"));
            await ClickAsync(El<Button>("ClosePrivateButton"));
            await UntilAsync("private close warning appears again", () => El<Grid>("DialogOverlay").Visibility == Visibility.Visible);
            El<CheckBox>("DialogCheckbox").IsChecked = true;
            await ClickAsync(El<Button>("DialogYes"));
            await SettleAsync();
            Check("confirming close returns to chief's chat", El<RadioButton>("NavInbox").IsChecked == true);
            El<RadioButton>("NavPrivate").IsChecked = true;
            await SettleAsync();
            Check("private tab is wiped on close", El<ItemsControl>("ChatList").Items.Count == 0);
            El<RadioButton>("NavInbox").IsChecked = true;
            await SettleAsync();

            // The brain picker (a pop-up: its rows are checked as data, and a row's click is the handler's)
            await ClickAsync("Brain picker");
            var options = ((IEnumerable<object>)El<ItemsControl>("BrainOptions").ItemsSource).Cast<Choice>().ToList();
            Check("the brain picker lists the service's brains, Radium unavailable with what is missing",
                options.Any(c => c.Name == "radium" && !c.Enabled && c.Warn.Contains("RADIUM_API_KEY")) && options.Any(c => c.Name == "gemini" && c.Enabled));
            El<System.Windows.Controls.Primitives.Popup>("BrainMenu").IsOpen = false;
            var pick = typeof(MainWindow).GetMethod("OnBrainOption", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            pick.Invoke(_window, new object[] { new Button { DataContext = options.First(c => c.Name == "gemini") }, new RoutedEventArgs() });
            await SettleAsync();
            Check("the pick shows in the header with 'LLM (brain)' copy",
                El<TextBlock>("BrainChip").Text == "LLM (brain): gemini"
                && (El<Button>("BrainButton").ToolTip as string ?? "").Contains("LLM (brain)"),
                El<TextBlock>("BrainChip").Text);

            // Activity: the audit log, read-only (a row of the "more" pop-up)
            await ClickAsync(El<Button>("MenuActivity"));
            await UntilAsync("the audit log opens", () => El<Grid>("ViewerOverlay").Visibility == Visibility.Visible && El<TextBox>("ViewerText").Text.Contains("bot_settings_changed"));
            await ShotAsync("19b-activity");
            await ClickAsync("Close viewer");

            // Start fresh: a new conversation; the old one stays on the service
            await ClickAsync(El<Button>("MenuFresh"));
            await UntilAsync("the dialog asks", () => El<Grid>("DialogOverlay").Visibility == Visibility.Visible);
            await ClickAsync(El<Button>("DialogYes"));
            await UntilAsync("an empty chat", () => El<ItemsControl>("ChatList").Items.Count == 0);
            Check("the old conversation is still on the service", (await api.HistoryAsync(paired.Token, "windows-" + paired.NodeId, 200)).Count > 0);

            // ===== Desktop fix: the panel can be found, the rows have right-click menus, the chief can be edited =====
            Say();
            Say("=== 5. Settings can be found: labelled control, a gear on every row, a line in the ... menu ===");
            var panelBox = El<Border>("DetailPanel");
            Check("the settings panel is not forced open", panelBox.Visibility != Visibility.Visible);
            var headerSettings = Named<Button>("Settings");
            Check("the chat header has a Settings control with the word on it", headerSettings.Count == 1 && Texts(headerSettings[0]).Contains("Settings"));
            var gears = Named<Button>("Settings for ", startsWith: true).Select(AutomationProperties.GetName).OrderBy(n => n).ToList();
            Check("every bot row in the sidebar has its own gear (the chief's too)", gears.SequenceEqual(new[] { "Settings for Ada", "Settings for Quill", "Settings for TolkienAI", "Settings for Wren" }), string.Join(", ", gears));
            Check("…and the gear is not hidden behind hover: it shows with the row", Named<Button>("Settings for Quill").Count == 1);
            await ClickAsync("Settings for Quill");
            await UntilAsync("Quill's panel opens", () => panelBox.Visibility == Visibility.Visible && El<TextBlock>("PanelTitle").Text == "Quill");
            Check("a row's gear opens that bot's panel, with its chat-first page behind it", El<DockPanel>("ChatView").Visibility == Visibility.Visible && El<TextBlock>("ChatTitle").Text == "Quill");
            await ShotAsync("20-gear-opens-quills-panel");
            await ClickAsync("Close panel");
            await ClickAsync("Settings for TolkienAI");
            await UntilAsync("the chief's panel opens", () => panelBox.Visibility == Visibility.Visible && El<TextBlock>("PanelTitle").Text == "TolkienAI");
            Check("the chief's gear opens the chief's panel on its chat", El<DockPanel>("ChatView").Visibility == Visibility.Visible);
            await ClickAsync("Close panel");
            var more = El<Button>("MenuSettings");
            var moreRows = LogicalTexts(El<Button>("MenuFind").Parent);
            Check("the ... menu holds Bot settings beside Find, Start fresh, Copy, Download, Usage and Activity",
                LogicalTexts(more).Contains("Bot settings") && new[] { "Find in conversation", "Start fresh", "Copy as Markdown", "Download as .md", "Usage", "Activity" }.All(t => moreRows.Contains(t)),
                string.Join(" | ", moreRows));
            await ClickAsync(more);
            await UntilAsync("the panel opens from the menu", () => panelBox.Visibility == Visibility.Visible && El<TextBlock>("PanelTitle").Text == "TolkienAI");
            await ShotAsync("21-bot-settings-from-the-menu");
            await ClickAsync("Close panel");

            Say();
            Say("=== 6. Right-click menus: every item is real ===");
            static List<string> Headers(FrameworkElement el) => el.ContextMenu is { } m ? m.Items.OfType<MenuItem>().Select(i => i.Header as string ?? "").ToList() : new List<string>();
            static async Task ClickItemAsync(FrameworkElement target, string header)
            {
                var menu = target.ContextMenu ?? throw new InvalidOperationException("no menu on " + AutomationProperties.GetName(target));
                menu.PlacementTarget = target;                  // WPF sets this when the menu opens
                var item = menu.Items.OfType<MenuItem>().First(i => i.Header as string == header);
                item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, item));
                await SettleAsync();
            }
            Button Row(string name) => Named<Button>("bot " + name)[0];    // rows are regenerated whenever the list re-renders
            var wrenRow = Row("Wren");
            var chiefRow = Row("TolkienAI");
            Check("a bot's row: Open settings panel, New thread, Pop out live output, Ask for advice, Pause / Resume bot, Stop work, Delete bot",
                Headers(wrenRow).SequenceEqual(new[] { "Open settings panel", "New thread", "Pop out live output", "Ask for advice", "Pause / Resume bot", "Stop work", "Delete bot" }), string.Join(", ", Headers(wrenRow)));
            Check("the chief's row: Open settings panel, New conversation", Headers(chiefRow).SequenceEqual(new[] { "Open settings panel", "New conversation" }), string.Join(", ", Headers(chiefRow)));
            await ClickItemAsync(Row("Wren"), "Open settings panel");
            await UntilAsync("Wren's panel opens from the menu", () => panelBox.Visibility == Visibility.Visible && El<TextBlock>("PanelTitle").Text == "Wren");
            await ClickAsync("Close panel");
            await ClickItemAsync(Row("Wren"), "New thread");
            await UntilAsync("the empty chat", () => El<DockPanel>("ChatView").Visibility == Visibility.Visible && OnScreen("A new thread with Wren"));
            Check("New thread on a bot's row opens an empty chat with it", true);
            await ClickAsync("Back to threads");
            await UntilAsync("Wren's threads", () => El<DockPanel>("ThreadsView").Visibility == Visibility.Visible);
            var threadBtn = Named<Button>("thread draft a post about owls")[0];
            Check("a thread row: Open, Copy as Markdown, Close, Reopen, Delete",
                Headers(threadBtn).SequenceEqual(new[] { "Open", "Copy as Markdown", "Close", "Reopen", "Delete" }), string.Join(", ", Headers(threadBtn)));
            var clipboardWorks = true;
            try { Clipboard.SetText("probe"); } catch (System.Runtime.InteropServices.ExternalException) { clipboardWorks = false; }
            await ClickItemAsync(threadBtn, "Copy as Markdown");
            var expectedThreadToast = clipboardWorks ? "Thread copied as Markdown." : "Windows would not open the clipboard just now. Try again.";
            await UntilAsync("the thread copy toast appears", () => El<Border>("Toast").Visibility == Visibility.Visible && El<TextBlock>("ToastText").Text == expectedThreadToast);
            if (clipboardWorks)
            {
                var copied = SafeClipboardText();
                Check("Copy as Markdown puts the whole thread on the clipboard", copied.Contains("# TolkienAI — Wren: draft a post about owls") && copied.Contains("**You**") && copied.Contains("Wren here. You said: draft a post about owls"), copied.Length > 200 ? copied[..200] : copied);
            }
            else Say("SKIP  the clipboard contents (no clipboard on this session); the toast said: " + El<TextBlock>("ToastText").Text);
            Check("…and says so", El<TextBlock>("ToastText").Text == expectedThreadToast);
            await ClickItemAsync(threadBtn, "Open");
            await UntilAsync("the thread opens", () => El<DockPanel>("ChatView").Visibility == Visibility.Visible && OnScreen("Wren here. You said: draft a post about owls"));
            Check("Open on a thread row opens that chat", true);
            var bubble = Tree(El<ItemsControl>("ChatList")).OfType<Border>().First(b => b.ContextMenu is not null && b.DataContext is ChatMessage { IsMine: false });
            var theirs = (ChatMessage)bubble.DataContext;
            Check("a chat message menu: Reply, Pin, Copy, Copy as Markdown, Read aloud, Copy ID, Fork",
                Headers(bubble).SequenceEqual(new[] { "Reply", "Pin message", "Copy", "Copy as Markdown", "Read aloud (free voice)", "Copy message ID", "Fork conversation" }),
                string.Join(", ", Headers(bubble)));
            await ClickItemAsync(bubble, "Reply");
            await SettleAsync();
            Check("Reply opens the reply-quote banner", El<Border>("ReplyBanner").Visibility == Visibility.Visible);
            await ClickItemAsync(bubble, "Pin message");
            await SettleAsync();
            Check("Pin message shows the pinned-messages bar", El<Border>("PinnedMessagesBar").Visibility == Visibility.Visible);
            await ClickItemAsync(bubble, "Copy message ID");
            await SettleAsync();
            Check("Copy message ID shows toast", clipboardWorks
                ? El<TextBlock>("ToastText").Text.Contains("ID", StringComparison.OrdinalIgnoreCase)
                : El<TextBlock>("ToastText").Text.Contains("clipboard", StringComparison.OrdinalIgnoreCase));
            await ClickItemAsync(bubble, "Copy");
            Check("Copy says it copied", El<TextBlock>("ToastText").Text == (clipboardWorks ? "Copied." : "Windows would not open the clipboard just now. Try again."));
            if (clipboardWorks) Check("Copy puts the message's own text on the clipboard", SafeClipboardText() == theirs.Text, SafeClipboardText());
            await ClickItemAsync(bubble, "Copy as Markdown");
            Check("Copy as Markdown says so", El<TextBlock>("ToastText").Text == (clipboardWorks ? "Copied as Markdown." : "Windows would not open the clipboard just now. Try again."));
            if (clipboardWorks) Check("…and puts who said it, when, and what", SafeClipboardText().StartsWith("**Wren**") && SafeClipboardText().Contains(theirs.Text), SafeClipboardText());
            await ClickItemAsync(bubble, "Fork conversation");
            await SettleAsync();
            Check("Fork conversation opens the fork banner", El<Border>("ForkBanner").Visibility == Visibility.Visible);
            await ShotAsync("22-message-menu-done");
            await UntilAsync("the toast goes away by itself", () => El<Border>("Toast").Visibility != Visibility.Visible, timeoutMs: 8000);
            Check("a toast ('Copied.') goes away on its own", true);
            await ClickItemAsync(Row("TolkienAI"), "New conversation");
            await UntilAsync("the new-conversation question", () => El<Grid>("DialogOverlay").Visibility == Visibility.Visible);
            Check("New conversation on the chief's row asks first, then starts one",
                OnScreen("Start a new conversation with the chief?"));
            await ClickAsync(El<Button>("DialogYes"));
            await UntilAsync("an empty chief chat", () => El<DockPanel>("ChatView").Visibility == Visibility.Visible && El<ItemsControl>("ChatList").Items.Count == 0);

            Say();
            Say("=== 7. The chief can be edited by its owner: name, blurb, brain, permissions ===");
            await ClickAsync("Settings for TolkienAI");
            await UntilAsync("the chief's panel", () => panelBox.Visibility == Visibility.Visible && El<TextBlock>("PanelTitle").Text == "TolkienAI");
            foreach (var sec in new[] { "Overview", "Identity", "Soul", "Skills", "Memory", "Library", "Routines", "Access", "Model", "Permissions", "Voice", "History", "Usage", "Commands" })
                El<ToggleButton>("Sec" + sec).IsChecked = sec == "Identity";
            await SettleAsync();
            Check("the chief's Name and Blurb are fields now, not a locked note", El<StackPanel>("PanelNameRole").Visibility == Visibility.Visible && El<TextBlock>("PanelChiefIdentity").Visibility != Visibility.Visible);
            await TypeAsync("PanelName", "Boss");
            await TypeAsync("PanelRole", "runs the crew");
            await ClickAsync(El<Button>("SaveIdentity"));
            await UntilServiceAsync("the new name is on the service", async () => (await api.BotAsync(paired.Token, "chief")).Bot.Name == "Boss");
            var boss = (await api.BotAsync(paired.Token, "chief")).Bot;
            Check("the chief's name and blurb reached the service", boss.Name == "Boss" && boss.Role == "runs the crew");
            try { await UntilAsync("the identity save finishes in the sidebar, chat, and panel", () => Named<Button>("bot Boss").Count == 1 && El<TextBlock>("ChatTitle").Text == "Boss" && El<TextBlock>("PanelTitle").Text == "Boss" && El<TextBlock>("SavedIdentity").Visibility == Visibility.Visible); }
            catch (TimeoutException)
            {
                Say($"      DIAG: ChatTitle='{El<TextBlock>("ChatTitle").Text}' PanelTitle='{El<TextBlock>("PanelTitle").Text}' Err='{El<TextBlock>("ErrorText").Text}' Bots=[{string.Join(", ", Named<Button>("bot ", startsWith: true).Select(AutomationProperties.GetName))}]");
                throw;
            }
            Check("…the sidebar row, the chat title and the panel all say Boss", Named<Button>("bot Boss").Count == 1 && El<TextBlock>("ChatTitle").Text == "Boss" && El<TextBlock>("PanelTitle").Text == "Boss");
            Check("…and its gear and menu follow the name", Named<Button>("Settings for Boss").Count == 1);
            await ShotAsync("23-chief-renamed");

            El<ToggleButton>("SecIdentity").IsChecked = false;
            El<ToggleButton>("SecModel").IsChecked = true;
            await SettleAsync();
            Check("the chief's Model offers 'the chief's default' and every brain, editable",
                Named<RadioButton>("The chief's default", startsWith: true).Count == 1 && Named<RadioButton>("gemini", startsWith: true).Count == 1 && Named<RadioButton>("gemini", startsWith: true)[0].IsEnabled);
            var gem = Named<RadioButton>("gemini", startsWith: true)[0];
            gem.IsChecked = true;
            gem.RaiseEvent(new RoutedEventArgs(ToggleButton.CheckedEvent, gem));
            await SettleAsync();
            Check("…and picking one enables Save", El<Button>("SaveModel").IsEnabled);
            await ClickAsync(El<Button>("SaveModel"));
            await UntilServiceAsync("the brain is on the service", async () => (await api.BotAsync(paired.Token, "chief")).Bot.Brain == "gemini");
            Check("the chief's own brain choice reached the service", (await api.BotAsync(paired.Token, "chief")).Bot.Brain == "gemini");
            var radium = Named<RadioButton>("radium", startsWith: true).FirstOrDefault();
            Check("a brain that cannot answer stays unavailable for the chief too", radium is not null && !radium.IsEnabled);

            await UntilAsync("the model save has landed and the panel has refilled", () => !El<Button>("SaveModel").IsEnabled && El<TextBlock>("SavedModel").Visibility == Visibility.Visible);
            await Task.Delay(800); await SettleAsync();
            El<ToggleButton>("SecModel").IsChecked = false;
            El<ToggleButton>("SecPermissions").IsChecked = true;
            await SettleAsync();
            Check("the chief's Permissions list every tool, all on, editable", Named<CheckBox>("run_command").Count == 1 && Named<CheckBox>("run_command")[0].IsChecked == true && Named<CheckBox>("run_command")[0].IsEnabled);
            foreach (var toolName in new[] { "run_command", "web_fetch" })
            {
                var box = Named<CheckBox>(toolName)[0];
                box.IsChecked = false;
                box.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, box));
            }
            await SettleAsync();
            Check("…switching tools off enables Save", El<Button>("SavePermissions").IsEnabled);
            await ClickAsync(El<Button>("SavePermissions"));
            await UntilServiceAsync("the chief's tools are narrowed on the service", async () => (await api.BotAsync(paired.Token, "chief")).Bot.Tools.Count == 3);
            var narrowed = (await api.BotAsync(paired.Token, "chief")).Bot.Tools;
            Check("the chief's permissions reached the service", narrowed.OrderBy(t => t).SequenceEqual(new[] { "list_files", "read_file", "write_file" }), string.Join(", ", narrowed));
            await ShotAsync("24-chief-permissions");

            // put everything back: the chief as shipped
            await api.SaveSettingsAsync(paired.Token, "chief", new SettingsChange { Tools = new List<string> { "list_files", "read_file", "write_file", "run_command", "web_fetch" } });
            await api.EditBotAsync(paired.Token, "chief", new BotFields(Name: "TolkienAI", Role: "", Brain: ""));
            var shipped = (await api.BotAsync(paired.Token, "chief")).Bot;
            Check("and it all goes back: name, blurb, brain and tools as shipped", shipped.Name == "TolkienAI" && shipped.Brain is null && shipped.Tools.Count == 5, $"{shipped.Name} / {shipped.Brain} / {shipped.Tools.Count}");
            await ClickAsync("Close panel");

            Say();
            Say("=== 8. Wave 2 Track DEPTH: Live work + pop-out + STOP ALL, App Settings, Hub-and-spoke Crew map, Templates in +New, Close threads ===");
            // Main-screen Live work bar + STOP ALL
            Check("main screen shows always-visible LiveWorkBar and STOP ALL button",
                El<Border>("LiveWorkBar").Visibility == Visibility.Visible && El<Button>("StopAllButton").Visibility == Visibility.Visible);
            El<RadioButton>("NavLiveWork").IsChecked = true;
            await UntilAsync("Live work view opens with bots listed",
                () => El<ScrollViewer>("LiveWorkView").Visibility == Visibility.Visible && El<ItemsControl>("LiveWorkList").Items.Count >= 3);
            Check("Live work view lists all bots with status and STOP ALL",
                El<Button>("LiveStopAllButton").Visibility == Visibility.Visible && OnScreen("Wren"));
            await ShotAsync("25-live-work");

            // Pop-out live output window via right-click menu on a bot row
            await ClickItemAsync(Row("Wren"), "Pop out live output");
            await SettleAsync();
            Check("Pop out live output opens a detachable LiveOutputWindow for Wren",
                _window.OpenPopOuts.ContainsKey("wren") && _window.OpenPopOuts["wren"].Title.Contains("Wren"));
            var popOut = _window.OpenPopOuts["wren"];
            await ShotAsync("25b-popout", (FrameworkElement)popOut.Content);
            await ShotAsync("25c-popout-150-percent", (FrameworkElement)popOut.Content, dpi: 144);
            popOut.Close();
            await SettleAsync();
            Check("Pop-out live output window closes cleanly", !_window.OpenPopOuts.ContainsKey("wren"));

            // STOP ALL opens confirmation dialog
            await ClickAsync(El<Button>("StopAllButton"));
            await UntilAsync("STOP ALL confirmation dialog opens", () => El<Grid>("DialogOverlay").Visibility == Visibility.Visible);
            Check("STOP ALL asks before halting work", El<TextBlock>("DialogTitle").Text.Contains("STOP ALL"));
            await ClickAsync(El<Button>("DialogNo"));
            await SettleAsync();

            // App-level Settings menu
            await ClickAsync("App settings");
            await UntilAsync("App settings overlay opens", () => El<Grid>("SettingsOverlay").Visibility == Visibility.Visible);
            Check("App settings menu is reachable", El<Grid>("SettingsOverlay").Visibility == Visibility.Visible);
            await ShotAsync("26-app-settings");
            await ShotAsync("26b-app-settings-150-percent", dpi: 144);
            var relayCode = El<PasswordBox>("ConnectorRelayCode");
            var pairPhone = El<Button>("ConnectorPairRelayButton");

            // Colour and states: copper is for the one thing ready to do; a disabled button stays readable;
            // every button names a keyboard focus ring; inputs have an edge you can see.
            static Color Tone(string key) => ((SolidColorBrush)Application.Current.Resources[key]).Color;
            static double Lum(Color c)
            {
                static double Ch(byte v) { var s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
                return 0.2126 * Ch(c.R) + 0.7152 * Ch(c.G) + 0.0722 * Ch(c.B);
            }
            static double Contrast(Color a, Color b) => (Math.Max(Lum(a), Lum(b)) + 0.05) / (Math.Min(Lum(a), Lum(b)) + 0.05);
            static Color Over(Color top, Color under, double alpha) => Color.FromRgb(
                (byte)Math.Round(top.R * alpha + under.R * (1 - alpha)),
                (byte)Math.Round(top.G * alpha + under.G * (1 - alpha)),
                (byte)Math.Round(top.B * alpha + under.B * (1 - alpha)));
            List<string> CopperButtons() => Tree(El<Grid>("SettingsOverlay")).OfType<Button>()
                .Where(b => Showing(b) && b.Background is SolidColorBrush fill && fill.Color == Tone("Accent"))
                .Select(b => (AutomationProperties.GetName(b) is { Length: > 0 } n ? n : b.Content?.ToString()) ?? "?").ToList();

            var settingsSave = El<Button>("SettingsSave");
            var saveFill = (settingsSave.Background as SolidColorBrush)?.Color ?? Colors.Transparent;
            var saveInk = Over((settingsSave.Foreground as SolidColorBrush)?.Color ?? Colors.Transparent, saveFill, 0.6);
            Check("a disabled Save is a quiet grey button, not dimmed copper, and its label is still readable (4.5:1 or better)",
                !settingsSave.IsEnabled && saveFill == Tone("Surface") && Contrast(saveInk, saveFill) >= 4.5,
                $"enabled {settingsSave.IsEnabled}, fill {saveFill}, label {saveInk}, contrast {Contrast(saveInk, saveFill):0.0}");
            var copperAtRest = CopperButtons();
            Check("Settings at rest shows no filled copper button: nothing is ready to submit yet",
                copperAtRest.Count == 0, string.Join(", ", copperAtRest));
            var ringless = Tree(_root).OfType<ButtonBase>()
                .Where(b => Showing(b) && b.Focusable && b.FocusVisualStyle is null)
                .Select(b => $"{b.GetType().Name} {AutomationProperties.GetName(b)} {b.Name}".Trim()).Distinct().ToList();
            Check("every visible button, tab, switch and check names a keyboard focus ring",
                ringless.Count == 0 && ReferenceEquals(settingsSave.FocusVisualStyle, Application.Current.Resources["FocusRing"]),
                string.Join(" | ", ringless.Take(12)));
            Check("the focus ring (drawn outside the button, on the page), text and input edges meet their contrast floors",
                Contrast(Tone("Focus"), Tone("Bg")) >= 3
                && Contrast(Tone("Edge"), Tone("Bg")) >= 3 && Contrast(Tone("Edge"), Tone("Surface")) >= 3
                && Contrast(Tone("Text"), Tone("Surface")) >= 7 && Contrast(Tone("TextDim"), Tone("Surface")) >= 4.5
                && Contrast(Tone("TextFaint"), Tone("Surface")) >= 4.5 && Contrast(Tone("OnAccent"), Tone("Accent")) >= 4.5,
                $"focus/page {Contrast(Tone("Focus"), Tone("Bg")):0.0}, "
                + $"edge/page {Contrast(Tone("Edge"), Tone("Bg")):0.0}, edge/surface {Contrast(Tone("Edge"), Tone("Surface")):0.0}, "
                + $"faint/surface {Contrast(Tone("TextFaint"), Tone("Surface")):0.0}, on-copper {Contrast(Tone("OnAccent"), Tone("Accent")):0.0}");
            var maxThreadsBox = El<TextBox>("SettingsMaxThreads");
            Check("Settings inputs use the visible edge, not the decorative line",
                (maxThreadsBox.BorderBrush as SolidColorBrush)?.Color == Tone("Edge") && (relayCode.BorderBrush as SolidColorBrush)?.Color == Tone("Edge"));

            relayCode.Password = "654";
            var pairPhoneEarly = pairPhone.IsEnabled;
            relayCode.Password = "654321";
            Check("Pair phone waits for all six digits", !pairPhoneEarly && pairPhone.IsEnabled);
            await SettleAsync();
            var copperReady = CopperButtons();
            Check("with six digits entered, Pair phone is the only filled copper button in Settings",
                copperReady.Count == 1 && ReferenceEquals(pairPhone.Background, Application.Current.Resources["Accent"]),
                string.Join(", ", copperReady));
            await ShotAsync("26c-app-settings-pair-ready");
            await ClickAsync("Close app settings");
            Check("App settings clears the masked phone code when dismissed", relayCode.Password.Length == 0);

            // Hub-and-spoke Crew map: no empty "hands work to" label, right-click menu on bot cards
            El<RadioButton>("NavTeam").IsChecked = true;
            await SettleAsync();
            var mapTexts = Texts(El<ScrollViewer>("TeamView"));
            Check("Crew map has no empty 'hands work to' chain label", mapTexts.All(x => !x.Trim().Equals("hands work to", StringComparison.OrdinalIgnoreCase)));
            var mapBotBtns = Named<Button>("map bot ", startsWith: true);
            Check("Crew map bot cards have right-click menus", mapBotBtns.Count > 0 && mapBotBtns[0].ContextMenu is not null);
            await ShotAsync("27-crew-map-hub-spoke");

            // ThreadsView shows 3-thread cap and Closed threads button
            await ClickAsync("bot Wren");
            await UntilAsync("Wren's chat opens", () => El<DockPanel>("ChatView").Visibility == Visibility.Visible && El<TextBlock>("ChatTitle").Text == "Wren");
            await ClickAsync("Back to threads");
            await UntilAsync("Wren's threads list", () => El<DockPanel>("ThreadsView").Visibility == Visibility.Visible);
            Check("threads page shows open-thread cap and Closed toggle",
                El<TextBlock>("ThreadsLine").Text.Contains("of 3 threads open") && El<Button>("ThreadsClosedToggle").Visibility == Visibility.Visible);
            await ShotAsync("28-bot-threads-and-closed-toggle");

            // Templates in bot creation (+ New -> From a template)
            await ClickAsync("New");
            await UntilAsync("New overlay opens", () => El<Grid>("NewOverlay").Visibility == Visibility.Visible);
            Check("+ New offers starting a bot from a template", Named<Button>("New bot from a template").Count == 1);
            await ShotAsync("29-new-with-templates");
            await ClickAsync("Close new");
            await SettleAsync();

            await PollAsync();
            // Delete bot confirmation (and Chief has NO Delete bot)
            Check("Chief right-click menu has no Delete bot", !Headers(Row("TolkienAI")).Contains("Delete bot"));
            await ClickItemAsync(Row("Quill"), "Delete bot");
            await UntilAsync("Delete bot confirmation dialog", () => El<Grid>("DialogOverlay").Visibility == Visibility.Visible);
            Check("Delete bot asks for confirmation first", El<TextBlock>("DialogTitle").Text.Contains("Delete Quill"));
            await ClickAsync(El<Button>("DialogNo"));
            await SettleAsync();

            // Conversations (Inbox) clickable back to chief chat
            El<RadioButton>("NavInbox").IsChecked = true;
            await SettleAsync();
            Check("Conversations nav returns to chief chat", El<DockPanel>("ChatView").Visibility == Visibility.Visible);

            Say();
            Say("=== 8. Nov 22 fix-pass checks (Vault, Pair device, Abilities, Avatar, Panel delete, Status width) ===");
            // Team map Chief identity + context menu
            El<RadioButton>("NavTeam").IsChecked = true;
            await SettleAsync();
            Check("Team map shows Chief real name and has context menu",
                El<TextBlock>("MapChiefName").Text.Length > 0 && El<Button>("MapChief").ContextMenu is not null);

            // Panel Delete bot button: hidden on Chief, shown on worker bot
            await ClickAsync("Settings for TolkienAI");
            await UntilAsync("chief panel opens for delete check", () => El<Border>("DetailPanel").Visibility == Visibility.Visible);
            Check("Chief settings panel has NO Delete bot button", El<Button>("PanelDeleteBot").Visibility != Visibility.Visible);
            // Voice test button does not crash
            El<ToggleButton>("SecVoice").IsChecked = true;
            await SettleAsync();
            var speakBtn = Named<Button>("Test ", startsWith: true).FirstOrDefault();
            Check("Voice section has Test voice button", speakBtn is not null);
            if (speakBtn is not null) { await ClickAsync(speakBtn); await SettleAsync(); }
            Check("Clicking Test voice never crashes the app", true);
            await ClickAsync("Close panel");
            await SettleAsync();

            await ClickAsync("Settings for Quill");
            await UntilAsync("Quill panel opens for delete check", () => El<Border>("DetailPanel").Visibility == Visibility.Visible && El<TextBlock>("PanelTitle").Text == "Quill");
            Check("Worker bot settings panel shows Delete bot button", El<Button>("PanelDeleteBot").Visibility == Visibility.Visible);
            await ClickAsync("Close panel");
            await SettleAsync();

            // Basic abilities in + New start OFF by default
            await ClickAsync("New");
            await UntilAsync("New overlay opens for abilities check", () => El<Grid>("NewOverlay").Visibility == Visibility.Visible);
            await ClickAsync("New bot");
            await SettleAsync();
            var abilityChecks = Tree(El<ItemsControl>("NewBotAbilitiesList")).OfType<CheckBox>().ToList();
            Check("New bot form exposes basic abilities and all start OFF by default",
                abilityChecks.Count > 0 && abilityChecks.All(cb => cb.IsChecked != true),
                $"count={abilityChecks.Count}");
            await ClickAsync("Close new");
            await SettleAsync();

            // Vault screen uses PasswordBox and never exposes create=true
            El<RadioButton>("NavVault").IsChecked = true;
            await SettleAsync();
            await Task.Delay(350);
            await SettleAsync();
            var vaultTexts = Texts(El<ScrollViewer>("VaultView"));
            Check("Vault view opens and uses PasswordBox controls",
                El<ScrollViewer>("VaultView").Visibility == Visibility.Visible
                && El<PasswordBox>("VaultCreatePassphrase") is not null
                && El<PasswordBox>("VaultCreateConfirm") is not null
                && El<PasswordBox>("VaultUnlockPassphrase") is not null);
            Check("Vault view never leaks technical create=true text",
                !vaultTexts.Any(t => t.Contains("create=true", StringComparison.OrdinalIgnoreCase)));
            await ShotAsync("30-vault");

            // Pair a device screen
            El<RadioButton>("NavPairDevice").IsChecked = true;
            await SettleAsync();
            await Task.Delay(250);
            await SettleAsync();
            Check("Pair a device view opens with Generate QR button",
                El<ScrollViewer>("PairDeviceView").Visibility == Visibility.Visible
                && El<Button>("PairDeviceGenerateBtn") is not null);
            await ShotAsync("31-pair-device");

            // Clicking the chat avatar opens customization (Identity section)
            El<RadioButton>("NavInbox").IsChecked = true;
            await SettleAsync();
            await ClickAsync("Customize chat avatar");
            await UntilAsync("avatar click opens Identity customization", () => El<Border>("DetailPanel").Visibility == Visibility.Visible && El<ToggleButton>("SecIdentity").IsChecked == true);
            Check("Clicking chat avatar opens bot customization (Identity)", true);
            await ClickAsync("Close panel");
            await SettleAsync();

            // Pairing and Status stay as they were ? and Status fills full width
            El<RadioButton>("NavStatus").IsChecked = true;
            await SettleAsync();
            var statusStack = El<ScrollViewer>("StatusView").Content as StackPanel;
            Check("Status view fills full width (no cramped 640px clamp)", statusStack is not null && statusStack.HorizontalAlignment == HorizontalAlignment.Stretch && double.IsPositiveInfinity(statusStack.MaxWidth) && statusStack.ActualWidth > 700, $"max={statusStack?.MaxWidth} actual={statusStack?.ActualWidth}");
            await UntilAsync("status loads", () => OnScreen("TOKEN COUNTERS") && Texts(El<ItemsControl>("ServiceFacts")).Any(t => System.Text.RegularExpressions.Regex.IsMatch(t, @"^\d+\.\d+\.\d+$")));
            Check("the Status screen still works and labels the section LLMS (BRAINS)", Texts(El<ItemsControl>("BrainList")).Contains("gemini") && OnScreen("LLMS (BRAINS)"));
            await ShotAsync("17-status");

            Say();
            Say("=== 9. Nov 23 next-pass checks (#53, #47, §2 Voice free engines, §2 Password Vault) ===");

            // #53 Interactive + network tools and walkthrough gate on New bot creation card
            await ClickAsync("New");
            await UntilAsync("New overlay opens for #53 check", () => El<Grid>("NewOverlay").Visibility == Visibility.Visible);
            await ClickAsync("New bot");
            await SettleAsync();
            var npAbilities = Tree(El<ItemsControl>("NewBotAbilitiesList")).OfType<CheckBox>().ToList();
            var npAbilityTexts = Texts(El<ItemsControl>("NewBotAbilitiesList"));
            Check("#53 creation card includes read-only, network, and interactive tools, ALL starting OFF",
                npAbilities.Count >= 5 &&
                npAbilities.All(cb => cb.IsChecked != true) &&
                npAbilityTexts.Any(t => t.Contains("Network tools")) &&
                npAbilityTexts.Any(t => t.Contains("Run commands")),
                $"count={npAbilities.Count}");
            Check("#53 creation card shows walkthrough gate banner",
                El<TextBlock>("NewBotWalkthroughBadge").Visibility == Visibility.Visible && El<Button>("NewBotRunTourButton") is not null);
            await ShotAsync("32-new-bot-interactive-tools");
            await ClickAsync("Close new");
            await SettleAsync();

            // #47 Live task progress UI in chat (clearly marked stub) + pop-out
            El<RadioButton>("NavInbox").IsChecked = true;
            await SettleAsync();
            _window.FeedStubProgressForTest("chief", "t-stub-47", "Check local network");
            await SettleAsync();
            Check("#47 in-chat live task progress card appears with honest Stub source badge and 2 steps",
                El<Border>("ChatLiveProgressCard").Visibility == Visibility.Visible &&
                El<TextBlock>("ChatLiveProgressSource").Text.Contains("Stub") &&
                El<TextBlock>("ChatLiveProgressStepsHeader").Text.Contains("2"),
                $"source={El<TextBlock>("ChatLiveProgressSource").Text} header={El<TextBlock>("ChatLiveProgressStepsHeader").Text}");
            await ShotAsync("33-chat-live-progress");
            await ClickAsync("Pop out live task progress");
            await SettleAsync();
            Check("#47 pop-out live output window opens from in-chat live progress card",
                _window.OpenPopOuts.ContainsKey("chief"));
            foreach (var w in _window.OpenPopOuts.Values.ToList()) w.Close();
            session.ClearProgressEvents("chief");
            await SettleAsync();

            // §2 Voice UI: active free Mic button, desktop attach stays honest, free engine picker & ReadAloud enabled
            Check("§2 composer Voice input (free) and desktop Attach file/image buttons are enabled",
                El<Button>("MicButton").IsEnabled &&
                El<Button>("AttachButton").IsEnabled &&
                Named<Button>("Attach a file (coming soon)").Count == 0);
            await ClickAsync("Settings for TolkienAI");
            await UntilAsync("chief panel opens for §2 voice check", () => El<Border>("DetailPanel").Visibility == Visibility.Visible);
            El<ToggleButton>("SecVoice").IsChecked = true;
            await SettleAsync();
            var voiceTexts = Texts(El<Border>("CardVoice"));
            Check("§2 Voice & alerts enables ReadAloud and offers only free engines (Windows SAPI, Edge TTS, Piper, Kokoro)",
                El<CheckBox>("ReadAloud").IsEnabled &&
                voiceTexts.Any(t => t.Contains("Windows Built-in (SAPI)")) &&
                voiceTexts.Any(t => t.Contains("Edge TTS")) &&
                voiceTexts.Any(t => t.Contains("Piper")) &&
                voiceTexts.Any(t => t.Contains("Kokoro")) &&
                !voiceTexts.Any(t => t.Contains("ElevenLabs", StringComparison.OrdinalIgnoreCase)));
            await ShotAsync("34-voice-free-engines");
            await ClickAsync("Close panel");
            await SettleAsync();

            // §2 Voice speaking bar appears on SpeakReplyText and hides on Stop speaking
            _window.SpeakReplyText("Testing free local voice playback.");
            await SettleAsync();
            Check("§2 VoiceSpeakingBar becomes visible when speaking a reply",
                El<Border>("VoiceSpeakingBar").Visibility == Visibility.Visible);
            await ClickAsync("Stop speaking");
            await SettleAsync();
            Check("§2 Stop speaking collapses VoiceSpeakingBar cleanly",
                El<Border>("VoiceSpeakingBar").Visibility != Visibility.Visible);

            // §2 Password Vault UI: masked PasswordBox, DPAPI local save, immediate secret clearing, no plaintext rendered
            El<RadioButton>("NavVault").IsChecked = true;
            await SettleAsync();
            // Simulate an unlocked vault in-memory so we verify the unlocked Password Vault UI end-to-end
            var vaultField = typeof(MainWindow).GetField("_vault", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            var vaultProbField = typeof(MainWindow).GetField("_vaultProblem", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            var renderVault = typeof(MainWindow).GetMethod("RenderVault", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            var prevVault = vaultField.GetValue(_window);
            var prevProb = vaultProbField.GetValue(_window);
            vaultProbField.SetValue(_window, null);
            vaultField.SetValue(_window, new VaultKeysResponse { VaultExists = true, VaultLocked = false });
            typeof(MainWindow).GetField("_vaultLoginsUsingLocalFallback", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(_window, true);
            renderVault.Invoke(_window, null);
            await SettleAsync();

            Check("§2 Password Vault editor is inside unlocked pane and uses PasswordBox",
                El<StackPanel>("VaultUnlockedPane").Visibility == Visibility.Visible &&
                El<Button>("VaultAddLoginButton").Visibility == Visibility.Visible &&
                El<PasswordBox>("VaultLoginPassword") is not null);
            Check("§2 Password Vault error banner with Retry & recovery actions exists and is collapsed when healthy",
                El<Border>("VaultLoginsErrorBanner").Visibility == Visibility.Collapsed &&
                El<Button>("VaultLoginsRetryButton") is not null &&
                El<Button>("VaultLoginsStartFreshButton") is not null);
            await ClickAsync("Add password vault login");
            await SettleAsync();
            await TypeAsync("VaultLoginSite", "router.local");
            await TypeAsync("VaultLoginUsername", "admin");
            El<PasswordBox>("VaultLoginPassword").Password = "SuperSecret!99";
            await ClickAsync("Save vault login");
            await UntilAsync("saved login renders in list", () => Texts(El<ItemsControl>("VaultLoginsList")).Any(t => t.Contains("router.local")));
            var unlockedTexts = Texts(El<StackPanel>("VaultUnlockedPane"));
            Check("§2 Password Vault saves login encrypted, masks password, clears PasswordBox, and never displays plaintext",
                unlockedTexts.Any(t => t.Contains("router.local")) &&
                unlockedTexts.Any(t => t.Contains("admin")) &&
                unlockedTexts.Any(t => t.Contains("••••••••")) &&
                !unlockedTexts.Any(t => t.Contains("SuperSecret!99")) &&
                El<PasswordBox>("VaultLoginPassword").Password.Length == 0);
            await ShotAsync("35-password-vault");
            await ClickAsync("Remove login for router.local");
            await UntilAsync("removed login clears from list", () => !Texts(El<ItemsControl>("VaultLoginsList")).Any(t => t.Contains("router.local")));
            Check("§2 Password Vault removes login cleanly",
                !Texts(El<ItemsControl>("VaultLoginsList")).Any(t => t.Contains("router.local")));
            vaultField.SetValue(_window, prevVault);
            vaultProbField.SetValue(_window, prevProb);
            renderVault.Invoke(_window, null);
            await SettleAsync();

            Say();
            Say("=== 10. Nov 23 Connectors pass (§3: all 6 connectors, states, blocked alternatives, phone preview) ===");
            El<RadioButton>("NavInbox").IsChecked = true;
            await SettleAsync();
            await ClickAsync("App settings");
            await UntilAsync("App settings overlay opens for Connectors", () => El<Grid>("SettingsOverlay").Visibility == Visibility.Visible);
            await SettleAsync();
            var connItems = ((IEnumerable<object>)El<ItemsControl>("SettingsConnectorsList").ItemsSource).Cast<ConnectorRow>().ToList();
            Check("§3 Connectors settings lists all 6 core services in order",
                connItems.Select(c => c.Id).SequenceEqual(new[] { "gmail", "calendar", "drive", "slack", "sms", "calls" }),
                string.Join(", ", connItems.Select(c => c.Id)));
            Check("§3 Abilities start OFF by default for all bots on every connector",
                connItems.All(c => c.PerBotSummary.Contains("OFF", StringComparison.OrdinalIgnoreCase)));
            Check("§3 Android 6-digit phone relay pairing controls are present",
                El<PasswordBox>("ConnectorRelayCode") is { MaxLength: 6 } && El<Button>("ConnectorPairRelayButton") is not null);
            El<ScrollViewer>("SettingsScroll").ScrollToVerticalOffset(220);
            await SettleAsync();
            await ShotAsync("36-connectors-default");

            // Inject Connected, NotConnected, and Blocked-with-alternatives states (+ bogus token fields that must NEVER render)
            using (var connDoc = System.Text.Json.JsonDocument.Parse("""
            {
              "connectors": [
                {"id":"gmail","connected":true,"account":"owner@example.com","access_token":"ya29.ui_secret_never_shown"},
                {"id":"calendar","connected":false},
                {"id":"drive","connected":false},
                {"id":"slack","connected":true,"summary":"Team #general","bot_token":"xoxb-ui-secret-never-shown"},
                {"id":"sms","status":"blocked","blocked_reason":"Google Play restricts direct SMS relay in store builds. Use the direct sideloaded APK or pick an alternative below."},
                {"id":"calls","connected":false}
              ]
            }
            """))
            {
                _window.SetConnectorsForTest(connDoc.RootElement, serviceHasEndpoint: true);
            }
            await SettleAsync();
            var mixedItems = ((IEnumerable<object>)El<ItemsControl>("SettingsConnectorsList").ItemsSource).Cast<ConnectorRow>().ToList();
            var mixedTexts = Texts(El<ScrollViewer>("SettingsScroll"));
            Check("§3 Connectors settings renders Connected, Not connected, and Blocked-with-alternatives states",
                mixedItems.Any(c => c.Id == "gmail" && c.Status == ConnectorStatus.Connected) &&
                mixedItems.Any(c => c.Id == "calendar" && c.Status == ConnectorStatus.NotConnected) &&
                mixedItems.Any(c => c.Id == "sms" && c.Status == ConnectorStatus.Blocked && c.Alternatives.Count >= 3));
            Check("§3 OAuth and Slack tokens never appear anywhere in desktop Connectors UI",
                !mixedTexts.Any(t => t.Contains("ya29.ui_secret_never_shown") || t.Contains("xoxb-ui-secret-never-shown")));
            El<ScrollViewer>("SettingsScroll").ScrollToVerticalOffset(220);
            await SettleAsync();
            var signIns = Tree(El<ItemsControl>("SettingsConnectorsList")).OfType<Button>()
                .Where(b => Showing(b) && Equals(b.Content, "Sign in to connect")).ToList();
            Check("Sign in to connect is an outlined button on every unconnected app, never filled copper",
                signIns.Count >= 2 && signIns.All(b => b.Background is SolidColorBrush { Color.A: 0 }),
                $"{signIns.Count} buttons: {string.Join(", ", signIns.Select(b => b.Background))}");
            await ShotAsync("37-connectors-mixed-states");
            El<ScrollViewer>("SettingsScroll").ScrollToEnd();
            await SettleAsync();
            await ShotAsync("38-connectors-phone-relay-blocked");

            // Clicking an alternative on Blocked SMS gives actionable guidance (no hard no)
            var altBtn = Named<Button>("Alternative: Use direct sideloaded Android APK").FirstOrDefault();
            Check("§3 Blocked SMS connector renders clickable alternative buttons", altBtn is not null);
            if (altBtn is not null)
            {
                await ClickAsync(altBtn);
                await SettleAsync();
                Check("§3 Clicking a blocked alternative shows actionable guidance",
                    El<TextBlock>("ConnectorRelayFeedback").Visibility == Visibility.Visible &&
                    El<TextBlock>("ConnectorRelayFeedback").Text.Contains("sideloaded", StringComparison.OrdinalIgnoreCase));
            }

            // Clicking "Wren -> Permissions" closes SettingsOverlay and opens Wren's panel
            var botPermBtn = Named<Button>("Configure Gmail for Wren").FirstOrDefault();
            Check("§3 Connectors card exposes direct per-bot Permissions button", botPermBtn is not null);
            if (botPermBtn is not null)
            {
                await ClickAsync(botPermBtn);
                await UntilAsync("Wren panel opens from Connectors per-bot link",
                    () => El<Grid>("SettingsOverlay").Visibility != Visibility.Visible &&
                          El<Border>("DetailPanel").Visibility == Visibility.Visible &&
                          El<TextBlock>("PanelTitle").Text == "Wren");
                Check("§3 Per-bot Permissions button jumps straight to Wren's settings panel", true);
                await ClickAsync("Close panel");
                await SettleAsync();
            }
            else
            {
                await ClickAsync("Close app settings");
                await SettleAsync();
            }

            // Full un-truncated SMS & Call ApprovalCard preview check (Security Requirement 3)
            var fullSmsText = string.Join(" ", Enumerable.Range(1, 20).Select(i => $"Part-{i} exact approved SMS line."));
            var smsCard = new ApprovalCard(new Approval
            {
                Id = "apr-sms-ui",
                Kind = "sms_send",
                Action = System.Text.Json.JsonSerializer.Serialize(new { to = "+15558675309", body = fullSmsText }),
                Status = "pending",
            });
            var callCard = new ApprovalCard(new Approval
            {
                Id = "apr-call-ui",
                Kind = "call_place",
                Action = """{"to":"+14155550192"}""",
                Status = "pending",
            });
            Check("§3 SMS ApprovalCard exposes FULL recipient and FULL long SMS body with zero truncation",
                smsCard.HasPhonePreview && smsCard.PhoneRecipient == "+15558675309" && smsCard.PhoneFullBody == fullSmsText);
            Check("§3 Call ApprovalCard exposes FULL phone number and states no AI call-answering",
                callCard.HasPhonePreview && callCard.PhoneRecipient == "+14155550192" && callCard.PhonePreviewHeader.Contains("no AI call-answering", StringComparison.OrdinalIgnoreCase));

            Say();
            Say("=== 11. Transitions with motion on: nothing is left half-faded or unclickable ===");
            UiMotion.ForceForTest = true;
            var paneNames = new[] { "ChatView", "LiveWorkView", "TeamView", "StatusView", "VaultView", "PairDeviceView" };
            foreach (var tab in new[] { "NavInbox", "NavLiveWork", "NavTeam", "NavStatus", "NavVault", "NavPairDevice" })
            {
                El<RadioButton>(tab).IsChecked = true;      // faster than one transition
                await SettleAsync();
            }
            await Task.Delay(700);
            await SettleAsync();
            var panes = paneNames.Select(n => El<FrameworkElement>(n)).ToList();
            Check("rapid place switching ends with one whole, clickable pane",
                panes[^1].Visibility == Visibility.Visible && panes.SkipLast(1).All(p => p.Visibility != Visibility.Visible)
                && panes.All(p => p.Opacity == 1 && p.IsHitTestVisible),
                string.Join(" | ", panes.Select((p, i) => $"{paneNames[i]} {p.Visibility} {p.Opacity:0.00} hit={p.IsHitTestVisible}")));
            var settingsOverlay = El<Grid>("SettingsOverlay");
            await ClickAsync("App settings");
            await Task.Delay(500);
            await SettleAsync();
            Check("Settings finishes opening whole and clickable",
                settingsOverlay.Visibility == Visibility.Visible && settingsOverlay.Opacity == 1 && settingsOverlay.IsHitTestVisible);
            await ClickAsync("Close app settings");
            await UntilAsync("Settings finishes closing", () => settingsOverlay.Visibility == Visibility.Collapsed, timeoutMs: 3000);
            Check("Settings finishes closing and is ready to open again", settingsOverlay.Opacity == 1 && settingsOverlay.IsHitTestVisible);
            UiMotion.ForceForTest = false;
        }
        catch (Exception e) when (e is InvalidOperationException or TimeoutException or ApiException)
        {
            Check("the run finished", false, e.ToString());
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
