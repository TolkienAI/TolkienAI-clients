using System.Net.Http;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using TolkienAI.Client;
using TolkienAI.Windows;

// Self-test for CredentialTokenStore (advapi32 CredWriteW / CredReadW / CredDeleteW).
//   SelfTest              round-trip on a throwaway credential "TolkienAI/selftest" (never the real pairing)
//   SelfTest --check      read-only: is the real pairing ("TolkienAI/pairing") present? Prints no secret.
//   SelfTest --ui …       the real window driven headless through the crew acceptance flows (UiTest.cs)
// Exit code 0 = pass.

if (args.Length == 4 && args[0] == "--ui")
{
    // The real window, offscreen: the crew acceptance flows by clicking its own buttons, against the scratch rig.
    //   SelfTest --ui <rig url> <rig control url> <folder for PNGs>
    return TolkienAI.Windows.SelfTest.UiTest.Run(args[1], args[2], args[3]);
}

if (args.Length == 2 && args[0] == "--health")
{
    // No auth, no secret: can this PC reach the service through the same client the app uses?
    var watch = System.Diagnostics.Stopwatch.StartNew();
    try
    {
        using var api = new ApiClient(args[1]);
        var health = await api.HealthAsync();
        Console.WriteLine($"health ok in {watch.ElapsedMilliseconds} ms: {health}");
        return 0;
    }
    catch (ApiException e)
    {
        Console.WriteLine($"health FAILED in {watch.ElapsedMilliseconds} ms: {e.Code} · {e.Message}");
        return 1;
    }
}

if (args.Contains("--check"))
{
    var pairing = new CredentialTokenStore().Load();
    if (pairing is null)
    {
        Console.WriteLine($"{CredentialTokenStore.DefaultTarget}: not present");
        return 1;
    }
    Console.WriteLine($"{CredentialTokenStore.DefaultTarget}: present · node {pairing.NodeId} · {pairing.BaseUrl} · " +
                      $"token stored ({(pairing.Token.Length > 0 ? "non-empty" : "EMPTY")})");
    return pairing.Token.Length > 0 ? 0 : 1;
}

const string target = "TolkienAI/selftest";
var store = new CredentialTokenStore(target);
var failures = 0;

void Check(string name, bool ok)
{
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {name}");
    if (!ok) failures++;
}

// Dummy values only: a long random token with non-ASCII characters, to exercise UTF-8 and the blob size.
var token = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(96)) + "-ÆØÅ-✓-ｔｏｋｅｎ";
var saved = new Pairing("https://example.ts.net:8443", "n-selftest", token);

store.Clear();
Check("Load on empty store returns null", store.Load() is null);

store.Save(saved);
var loaded = store.Load();
Check("Save then Load: pairing found", loaded is not null);
Check("Token round-trips byte for byte", loaded?.Token == token);
Check("Node id round-trips (credential user name)", loaded?.NodeId == saved.NodeId);
Check("Base URL round-trips (credential comment)", loaded?.BaseUrl == saved.BaseUrl);
Check("Pairing.ToString does not contain the token", !(loaded?.ToString() ?? "").Contains(token));

var replaced = saved with { Token = "second-dummy-token", NodeId = "n-selftest2" };
store.Save(replaced);
var loaded2 = store.Load();
Check("Save overwrites the existing credential", loaded2?.Token == replaced.Token && loaded2?.NodeId == "n-selftest2");

// A fresh store instance reads what another wrote (as after an app restart).
Check("A new store instance reads the same credential", new CredentialTokenStore(target).Load()?.Token == replaced.Token);

store.Clear();
Check("Clear removes it", store.Load() is null);
try { store.Clear(); Check("Clear on a missing credential does not throw", true); }
catch (Exception e) { Console.WriteLine(e.GetType().Name); Check("Clear on a missing credential does not throw", false); }

// Request framing: the service reads bodies by Content-Length only (found on the first live pairing:
// a chunked body arrived empty). No network: a recording handler answers.
var recorder = new RecordingHandler();
using (var api = new ApiClient("https://example.ts.net:8443", recorder))
{
    await api.PairAsync("AAAA-0000", "selftest");
    Check("POST /pair carries Content-Length, not chunked",
        recorder.LastContentLength > 0 && recorder.LastChunked != true);
    Check("POST /pair body has code, device_name, platform=windows",
        recorder.LastBody.Contains("\"code\":\"AAAA-0000\"") && recorder.LastBody.Contains("\"device_name\":\"selftest\"")
        && recorder.LastBody.Contains("\"platform\":\"windows\""));
    Check("POST /pair sends no Authorization header", recorder.LastAuth is null);
    await api.ChatAsync("dummy-token", "windows-selftest", "hi", confirmWarning: true);
    Check("POST /chat sends confirm_warning as JSON true",
        recorder.LastBody.Contains("\"confirm_warning\":true") && recorder.LastContentLength > 0);
    Check("POST /chat sends the bearer token in the header only",
        recorder.LastAuth == "Bearer dummy-token" && !recorder.LastBody.Contains("dummy-token")
        && !recorder.LastUri.Contains("dummy-token"));
}

Check("DpapiLoginStore encrypts/decrypts round-trip with no plaintext leak", DpapiLoginStore.SelfTestRoundTrip());
Check("DpapiLoginStore distinguishes missing vs unreadable/corrupt file and quarantines without overwriting", DpapiLoginStore.SelfTestUnreadablePreserved());
// Bundled Fable motion videos: copied beside the exe, local file URIs only, exact approved byte sizes.
Check("Bundled splash video exists beside exe as local file URI (227,757 bytes)",
    MotionVideoAssets.TryGetSplashUri(out var splashVideoUri) && splashVideoUri is not null
    && splashVideoUri.IsFile && !splashVideoUri.IsUnc
    && new System.IO.FileInfo(splashVideoUri.LocalPath).Length == 227_757);
Check("Bundled onboarding video exists beside exe as local file URI (424,723 bytes)",
    MotionVideoAssets.TryGetOnboardingUri(out var onboardingVideoUri) && onboardingVideoUri is not null
    && onboardingVideoUri.IsFile && !onboardingVideoUri.IsUnc
    && new System.IO.FileInfo(onboardingVideoUri.LocalPath).Length == 424_723);
// Bundled Murmur letter-avatar videos: one ambient clip per lettered bot (M/E/T only), local file URIs, exact approved byte sizes.
Check("Bundled Murmur 'M' letter video exists beside exe as local file URI (3,010,119 bytes)",
    MurmurLetterVideoAssets.TryGetLetterUri('M', AvatarState.Idle, out var murmurMUri) && murmurMUri is not null
    && murmurMUri.IsFile && !murmurMUri.IsUnc
    && new System.IO.FileInfo(murmurMUri.LocalPath).Length == 3_010_119);
Check("Bundled Murmur 'E' letter video exists beside exe as local file URI (3,099,074 bytes)",
    MurmurLetterVideoAssets.TryGetLetterUri('E', AvatarState.Working, out var murmurEUri) && murmurEUri is not null
    && murmurEUri.IsFile && !murmurEUri.IsUnc
    && new System.IO.FileInfo(murmurEUri.LocalPath).Length == 3_099_074);
Check("Bundled Murmur 'T' letter video exists beside exe as local file URI (1,798,837 bytes)",
    MurmurLetterVideoAssets.TryGetLetterUri('T', AvatarState.Thinking, out var murmurTUri) && murmurTUri is not null
    && murmurTUri.IsFile && !murmurTUri.IsUnc
    && new System.IO.FileInfo(murmurTUri.LocalPath).Length == 1_798_837);
Check("Murmur letter video is never offered for Failed, even on a lettered bot with a real clip",
    !MurmurLetterVideoAssets.TryGetLetterUri('M', AvatarState.Failed, out var murmurFailedUri) && murmurFailedUri is null);
Check("Murmur letter video is never offered for a letter with no burned clip",
    !MurmurLetterVideoAssets.TryGetLetterUri('H', AvatarState.Idle, out var murmurOtherUri) && murmurOtherUri is null);

var cstore = new ConnectorCredentialStore("TolkienAI/selftest-connector/");
cstore.Clear("gmail");
Check("ConnectorCredentialStore empty returns null", cstore.Load("gmail") is null);
cstore.Save(new ConnectorSecret("gmail", "alice@example.com", "dummy-connector-secret-123"));
var cload = cstore.Load("gmail");
Check("ConnectorCredentialStore round-trips via Windows Credential Manager", cload?.Secret == "dummy-connector-secret-123" && cload?.Account == "alice@example.com");
Check("ConnectorSecret.ToString redacts secret", !(cload?.ToString() ?? "").Contains("dummy-connector-secret-123"));
cstore.Clear("gmail");
Check("ConnectorCredentialStore Clear removes credential", cstore.Load("gmail") is null);

// RoomsWindow regression: ModeManual's IsChecked="True" in XAML fires Checked -> OnFieldChanged
// -> UpdateSaveEnabled() during InitializeComponent, before SaveBtn (declared later in the XAML)
// is wired up. Before the null-guard fix this threw a NullReferenceException and crashed the app
// the instant Rooms was opened.
{
    Exception? ctorError = null;
    var roomsThread = new Thread(() =>
    {
        try
        {
            if (System.Windows.Application.Current is null) new App().InitializeComponent();
            using var client = new ApiClient("https://example.ts.net:8443");
            var window = new RoomsWindow(client, "dummy-token", new List<Bot>());
            Check("RoomsWindow constructs without throwing (ModeManual's default-checked RadioButton no longer null-refs on SaveBtn)", true);
            // SaveBtn exists but is wired up only after ModeManual's init-time Checked event already
            // fired and short-circuited on the null guard, so UpdateSaveEnabled is still correctly
            // reachable once real input happens (the normal, post-construction, usage path).
            var nameBox = (TextBox)window.FindName("NameBox")!;
            nameBox.Text = "Writers";
            nameBox.RaiseEvent(new TextChangedEventArgs(TextBoxBase.TextChangedEvent, UndoAction.None));
            Check("typing a room name still enables Save after construction", window.FindName("SaveBtn") is Button { IsEnabled: true });
            nameBox.Text = "";
            nameBox.RaiseEvent(new TextChangedEventArgs(TextBoxBase.TextChangedEvent, UndoAction.None));
            Check("clearing the room name disables Save again", window.FindName("SaveBtn") is Button { IsEnabled: false });
        }
        catch (Exception e) { ctorError = e; }
    });
    roomsThread.SetApartmentState(ApartmentState.STA);
    roomsThread.Start();
    roomsThread.Join();
    if (ctorError is not null)
    {
        Check("RoomsWindow constructs without throwing (ModeManual's default-checked RadioButton no longer null-refs on SaveBtn)", false);
        Console.WriteLine("      " + ctorError);
    }
}

// RoomHistoryStore: local Rooms message cache (%APPDATA%\TolkienAI\rooms-history.json in real builds).
// Swap in an in-memory backend so this never touches the real file, then restore it.
{
    var realBackend = RoomHistoryStore.Backend;
    RoomHistoryStore.Backend = new InMemoryRoomHistoryBackend();
    try
    {
        Check("ForRoom on an empty store returns empty", RoomHistoryStore.ForRoom("room-1").Count == 0);

        RoomHistoryStore.Append("room-1", new RoomHistoryEntry
        {
            Prompt = "You: what's the status?", Who = "Chief answered — Auto pick", Why = "confidence 92%",
            Text = "All green.", SentAt = DateTimeOffset.Now,
        });
        var afterOne = RoomHistoryStore.ForRoom("room-1");
        Check("Append stores the sent prompt alongside the answer (not just the answer)",
            afterOne.Count == 1 && afterOne[0].Prompt == "You: what's the status?" && afterOne[0].Text == "All green.");

        RoomHistoryStore.Append("room-1", new RoomHistoryEntry { Prompt = "You: again", Text = "Still green.", SentAt = DateTimeOffset.Now });
        Check("Send appends — a fresh read sees both exchanges in order", RoomHistoryStore.ForRoom("room-1") is [{ Prompt: "You: what's the status?" }, { Prompt: "You: again" }]);

        for (var i = 0; i < 60; i++)
            RoomHistoryStore.Append("room-cap", new RoomHistoryEntry { Prompt = $"You: msg {i}", Text = $"reply {i}", SentAt = DateTimeOffset.Now });
        var capped = RoomHistoryStore.ForRoom("room-cap");
        Check("History is capped at 50 entries per room, oldest dropped first",
            capped.Count == 50 && capped[0].Prompt == "You: msg 10" && capped[^1].Prompt == "You: msg 59");

        RoomHistoryStore.Forget("room-1");
        Check("Forget removes that room's history", RoomHistoryStore.ForRoom("room-1").Count == 0);
        Check("Forget leaves other rooms' history alone", RoomHistoryStore.ForRoom("room-cap").Count == 50);

        // Force-stop / relaunch: a fresh static read against the same backend sees what was saved before.
        Check("History survives a fresh read over the same backend (simulates relaunch)",
            RoomHistoryStore.ForRoom("room-cap").Count == 50);
    }
    finally { RoomHistoryStore.Backend = realBackend; }
}

Console.WriteLine(failures == 0 ? "ALL PASS" : $"{failures} FAILED");
return failures == 0 ? 0 : 1;

/// <summary>Answers every request with a canned success and records how it was framed.</summary>
sealed class RecordingHandler : HttpMessageHandler
{
    public long? LastContentLength;
    public bool? LastChunked;
    public string LastBody = "";
    public string? LastAuth;
    public string LastUri = "";

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        LastContentLength = request.Content?.Headers.ContentLength;
        LastChunked = request.Headers.TransferEncodingChunked;
        LastBody = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
        LastAuth = request.Headers.Authorization?.ToString();
        LastUri = request.RequestUri?.ToString() ?? "";
        return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
        {
            Content = new StringContent("{\"ok\":true,\"node_id\":\"n-selftest\",\"token\":\"dummy\",\"text\":\"\"}"),
        };
    }
}
