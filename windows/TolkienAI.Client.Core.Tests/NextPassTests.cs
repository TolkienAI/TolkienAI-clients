using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

internal static class NextPassTests
{
    public static async Task RunAsync(T t)
    {
        RunInteractiveToolDefaultsTests(t);
        await RunLiveTaskProgressTestsAsync(t);
        RunFreeVoiceEngineTests(t);
        await RunPasswordVaultTestsAsync(t);
    }

    private static void RunInteractiveToolDefaultsTests(T t)
    {
        var catalog = BasicAbilityCatalog.InteractiveCreationCatalog();
        t.Check("#53 interactive catalog includes read-only, network, and interactive tools",
            catalog.Any(a => a.Id == "web_search" && a.Category == "Read-only") &&
            catalog.Any(a => a.Id == "network_tools" && a.Category == "Network" && a.NeedsApproval) &&
            catalog.Any(a => a.Id == "run_command" && a.Category == "Interactive" && a.NeedsApproval));

        var merged = BasicAbilityCatalog.InteractiveCreationCatalog(new[] { "web_search", "custom_ping" });
        t.Check("#53 catalog deduplicates known abilities and appends server extras",
            merged.Count == catalog.Count + 1 &&
            merged.Count(a => a.Id == "web_search") == 1 &&
            merged.Any(a => a.Id == "custom_ping" && a.Title == "Custom ping" && a.NeedsApproval));

        t.Check("#53 walkthrough gate blocks defaults when state is null",
            BasicAbilityCatalog.WalkthroughDefaultToolIds(null).Count == 0);
        t.Check("#53 walkthrough gate blocks defaults before completion",
            BasicAbilityCatalog.WalkthroughDefaultToolIds(new WalkthroughState { Completed = false, ToolsEnabled = true }).Count == 0);
        t.Check("#53 walkthrough gate blocks defaults when tools are disabled",
            BasicAbilityCatalog.WalkthroughDefaultToolIds(new WalkthroughState { Completed = true, ToolsEnabled = false }).Count == 0);

        var unlocked = BasicAbilityCatalog.WalkthroughDefaultToolIds(new WalkthroughState { Completed = true, ToolsEnabled = true });
        t.Check("#53 walkthrough gate unlocks recommended interactive + network defaults after completion",
            unlocked.Contains("web_search") && unlocked.Contains("network_tools") && unlocked.Contains("run_command") &&
            !unlocked.Contains("write_file"));

        var fromJson = JsonSerializer.Deserialize<WalkthroughState>(
            """{"completed":true,"tools_enabled":true,"default_tools":["network_tools","read_file"]}""");
        var serverDefaults = BasicAbilityCatalog.WalkthroughDefaultToolIds(fromJson);
        t.Seq("#53 walkthrough prefers server-supplied default_tools when present",
            new[] { "network_tools", "read_file" }, serverDefaults);
    }

    private static async Task RunLiveTaskProgressTestsAsync(T t)
    {
        // SSE block parser
        var sse = "event: step_started\ndata: {\"task_id\":\"t-47\",\"bot_id\":\"wren\",\"step_id\":\"s1\",\"step_name\":\"Inspect repo\",\"tool\":\"read_file\",\"detail\":\"Opening README\"}\n";
        var parsed = TaskProgressEventParser.ParseSseBlock(sse);
        t.Check("#47 SSE block parses event hint and payload fields",
            parsed is not null && parsed.EventType == "step_started" && parsed.BotId == "wren" && parsed.StepName == "Inspect repo" && parsed.State == "running");
        t.Check("#47 SSE [DONE] sentinel returns null cleanly",
            TaskProgressEventParser.ParseSseBlock("data: [DONE]\n") is null);
        t.Check("#47 malformed JSON returns null without throwing",
            TaskProgressEventParser.ParseSseBlock("data: {not-json}\n") is null);

        // Aggregator transitions + delta streaming + clear
        var agg = new TaskProgressAggregator();
        agg.Apply(parsed!, TaskProgressSourceMode.Stream);
        agg.Apply(new TaskProgressEvent("output_delta", "t-47", "wren", "s1", "", "", "", "", "\nFound 3 files.", "2026-11-23T11:00:02Z"), TaskProgressSourceMode.Stream);
        agg.Apply(new TaskProgressEvent("step_started", "t-47", "wren", "s2", "Run check", "network_tools", "running", "Pinging host", "", "2026-11-23T11:00:05Z"), TaskProgressSourceMode.Stream);
        var (steps, mode, taskId) = agg.SnapshotFor("wren");
        t.Check("#47 aggregator marks prior running step done, appends delta, and tracks Stream mode",
            mode == TaskProgressSourceMode.Stream && taskId == "t-47" && steps.Count == 2 &&
            steps[0].State == StepState.Done && steps[0].Detail.Contains("Found 3 files.") &&
            steps[1].State == StepState.Running && steps[1].Name == "Run check");

        // LiveWork merges streamed steps and exposes shape-distinct source badges
        var bot = new Bot { Id = "wren", Name = "Wren", Status = "running" };
        var snap = LiveWork.ForBot(bot, Array.Empty<CrewTask>(), DateTimeOffset.UtcNow, streamedSteps: steps, sourceMode: mode);
        t.Check("#47 LiveWork.ForBot uses streamed steps and reports Stream source badge",
            snap.Steps.Count == 2 && snap.SourceMode == TaskProgressSourceMode.Stream &&
            LiveWork.SourceBadge(TaskProgressSourceMode.Stream) != LiveWork.SourceBadge(TaskProgressSourceMode.Polling) &&
            LiveWork.SourceBadge(TaskProgressSourceMode.Stub).Contains("Stub"));

        agg.Clear("wren");
        t.Check("#47 aggregator Clear resets bot back to Polling fallback",
            agg.SnapshotFor("wren").Mode == TaskProgressSourceMode.Polling && agg.SnapshotFor("wren").Steps.Count == 0);

        // ApiClient.StreamTaskProgressAsync: 404 => UnsupportedEndpoint (polling fallback)
        using var api404 = new ApiClient("https://hermes.tail.ts.net", new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound)));
        var fallback = await api404.StreamTaskProgressAsync("tok", "t-47", _ => { });
        t.Check("#47 StreamTaskProgressAsync returns UnsupportedEndpoint cleanly on 404",
            fallback == TaskProgressStreamOutcome.UnsupportedEndpoint);

        // ApiClient.StreamTaskProgressAsync: 200 text/event-stream => delivers parsed events
        var received = new List<TaskProgressEvent>();
        var sseBody = "event: step_started\ndata: {\"task_id\":\"t-47\",\"bot_id\":\"wren\",\"step_id\":\"s1\",\"step_name\":\"Read\"}\n\n" +
                      "event: step_done\ndata: {\"task_id\":\"t-47\",\"bot_id\":\"wren\",\"step_id\":\"s1\",\"state\":\"done\",\"detail\":\"ok\"}\n\n";
        using var api200 = new ApiClient("https://hermes.tail.ts.net", new StubHttpHandler(_ =>
        {
            var resp = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(sseBody, Encoding.UTF8, "text/event-stream")
            };
            return resp;
        }));
        var streamed = await api200.StreamTaskProgressAsync("tok", "t-47", received.Add);
        t.Check("#47 StreamTaskProgressAsync streams SSE events when endpoint is present",
            streamed == TaskProgressStreamOutcome.Completed && received.Count == 2 && received[1].State == "done");
    }


    private static void RunFreeVoiceEngineTests(T t)
    {
        var tts = FreeVoiceCatalog.TtsEngines;
        t.Check("§2 voice catalog offers only free engines (Windows SAPI, Edge TTS, Piper, Kokoro)",
            tts.Count == 4 &&
            tts.Any(e => e.Id == "windows_sapi" && e.BuiltIn) &&
            tts.Any(e => e.Id == "edge_tts" && !e.BuiltIn) &&
            tts.Any(e => e.Id == "piper" && !e.BuiltIn) &&
            tts.Any(e => e.Id == "kokoro" && !e.BuiltIn) &&
            tts.All(e => e.CostNote.Contains("Free", StringComparison.OrdinalIgnoreCase)));

        t.Check("§2 ResolveTts defaults unknown/null engine to Windows Built-in SAPI",
            FreeVoiceCatalog.ResolveTts(null).Id == "windows_sapi" &&
            FreeVoiceCatalog.ResolveTts("unknown-paid").Id == "windows_sapi" &&
            FreeVoiceCatalog.ResolveTts("piper").Id == "piper");

        t.Check("§2 IsInstalled respects built-in vs command probe and badges differ in shape",
            FreeVoiceCatalog.IsInstalled(FreeVoiceCatalog.ResolveTts("windows_sapi"), _ => false) &&
            !FreeVoiceCatalog.IsInstalled(FreeVoiceCatalog.ResolveTts("piper"), _ => false) &&
            FreeVoiceCatalog.IsInstalled(FreeVoiceCatalog.ResolveTts("piper"), cmd => cmd == "piper") &&
            FreeVoiceCatalog.StatusBadge(true)[0] != FreeVoiceCatalog.StatusBadge(false)[0]);

        var cleaned = FreeVoiceCatalog.StripForSpeech("## Hello **world**! See [docs](https://example.com) and ```cs\nvar x=1;\n```");
        t.Check("§2 StripForSpeech cleans markdown, links, and fenced code blocks cleanly",
            cleaned.Contains("Hello world!") && cleaned.Contains("docs") && !cleaned.Contains("https://") && cleaned.Contains("code block omitted"));
    }

    private static async Task RunPasswordVaultTestsAsync(T t)
    {
        t.Check("§2 VaultLoginValidator rejects missing site, username, or password on new entry",
            VaultLoginValidator.Validate("", "alice", "pw") is not null &&
            VaultLoginValidator.Validate("github.com", "", "pw") is not null &&
            VaultLoginValidator.Validate("github.com", "alice", "") is not null &&
            VaultLoginValidator.Validate("github.com\n", "alice", "pw") is not null);

        t.Check("§2 VaultLoginValidator allows valid new entry and password-unchanged edit",
            VaultLoginValidator.Validate("github.com", "alice", "s3cr3t", isEdit: false) is null &&
            VaultLoginValidator.Validate("github.com", "alice", "", isEdit: true) is null);

        // Stub contract: 404 from /api/v1/settings/logins reports IsMissingEndpoint() == true
        using var api404 = new ApiClient("https://hermes.tail.ts.net", new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound)
        {
            Content = new StringContent("""{"error":"No such page or endpoint."}""", Encoding.UTF8, "application/json")
        }));
        var missingCaught = false;
        try { await api404.VaultLoginsAsync("tok"); }
        catch (ApiException ex) { missingCaught = ex.IsMissingEndpoint(); }
        t.Check("§2 VaultLoginsAsync signals IsMissingEndpoint on 404 so local DPAPI fallback activates", missingCaught);

        // Stub contract: 200 GET / PUT / DELETE round-trip shape
        string? lastMethod = null;
        string? lastPath = null;
        string? lastBody = null;
        using var api200 = new ApiClient("https://hermes.tail.ts.net", new StubHttpHandler(req =>
        {
            lastMethod = req.Method.Method;
            lastPath = req.RequestUri?.AbsolutePath;
            lastBody = req.Content?.ReadAsStringAsync().GetAwaiter().GetResult();
            var json = lastMethod == "GET"
                ? """{"logins":[{"id":"l-1","site":"router.local","username":"admin","masked_password":"••••••••","source":"vault"}]}"""
                : """{"ok":true}""";
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }));
        var listed = await api200.VaultLoginsAsync("tok");
        t.Check("§2 VaultLoginsAsync parses masked login entries without plaintext password",
            listed.Logins.Count == 1 && listed.Logins[0].Site == "router.local" && listed.Logins[0].MaskedPassword == "••••••••");
        await api200.SaveVaultLoginAsync("tok", "router.local", "admin", "pw123", "lan");
        t.Check("§2 SaveVaultLoginAsync sends PUT /api/v1/settings/logins with site/username/password",
            lastMethod == "PUT" && lastPath == "/api/v1/settings/logins" && (lastBody?.Contains("\"site\":\"router.local\"") ?? false));
        await api200.DeleteVaultLoginAsync("tok", "l-1");
        t.Check("§2 DeleteVaultLoginAsync sends DELETE /api/v1/settings/logins/{id}",
            lastMethod == "DELETE" && lastPath == "/api/v1/settings/logins/l-1");

        // Security audit fix #1: ONLY missing-endpoint (404 "No such page or endpoint", 405, 501)
        // may fall back to local DPAPI. 401/403/423/500/503/timeout/unreachable/404-resource-missing
        // MUST stay on the error path so logins never split or write locally while service vault is locked.
        t.Check("§2 VaultLoginPolicy allows local DPAPI fallback ONLY for 404 missing-endpoint, 405, and 501",
            VaultLoginPolicy.Decide(new ApiException(404, "not_found", "No such page or endpoint.")) == VaultLoginFallbackDecision.UseLocalDpapi &&
            VaultLoginPolicy.Decide(new ApiException(405, "method_not_allowed", "Method not allowed")) == VaultLoginFallbackDecision.UseLocalDpapi &&
            VaultLoginPolicy.Decide(new ApiException(501, "not_implemented", "Not implemented")) == VaultLoginFallbackDecision.UseLocalDpapi);

        var nonFallbackErrors = new ApiException[]
        {
            new(401, "unauthorized", "Pair token expired."),
            new(403, "forbidden", "Access denied."),
            new(423, "vault_locked", "Vault is locked."),
            new(500, "internal_error", "Database busy."),
            new(503, "service_unavailable", "Service starting."),
            new(404, "not_found", "Login entry l-99 not found."),
            new(0, "timeout", "TolkienAI did not answer in time."),
            new(0, "unreachable", "Cannot reach TolkienAI."),
        };
        t.Check("§2 VaultLoginPolicy refuses local DPAPI fallback on 401/403/423/500/503/resource-404/timeout/unreachable",
            nonFallbackErrors.All(e => !VaultLoginPolicy.CanFallbackToLocalDpapi(e) &&
                                       VaultLoginPolicy.Decide(e) == VaultLoginFallbackDecision.ShowServiceError));

        // End-to-end check: 423 vault locked and 500 from /api/v1/settings/logins never trigger fallback
        foreach (var status in new[] { HttpStatusCode.Unauthorized, (HttpStatusCode)423, HttpStatusCode.InternalServerError })
        {
            using var errApi = new ApiClient("https://hermes.tail.ts.net", new StubHttpHandler(_ => new HttpResponseMessage(status)
            {
                Content = new StringContent("{\"error\":\"Vault is locked.\"}", Encoding.UTF8, "application/json")
            }));
            var fellBack = true;
            string described = "";
            try { await errApi.VaultLoginsAsync("tok"); }
            catch (ApiException ex)
            {
                fellBack = VaultLoginPolicy.CanFallbackToLocalDpapi(ex);
                described = VaultLoginPolicy.DescribeServiceError(ex, "load");
            }
            t.Check($"§2 VaultLoginsAsync HTTP {(int)status} does not fall back to DPAPI and returns actionable Retry message",
                !fellBack &&
                described.Contains("Retry", StringComparison.Ordinal) &&
                described.Contains("Local storage was not changed", StringComparison.Ordinal));
        }

        // Sanitizer still strips create=true from service error copy
        var sanitized = VaultLoginPolicy.DescribeServiceError(new ApiException(400, "bad_request", "Pass create=true to initialize"), "save");
        t.Check("§2 VaultLoginPolicy.DescribeServiceError sanitizes technical create=true text",
            !sanitized.Contains("create=true", StringComparison.OrdinalIgnoreCase) &&
            sanitized.Contains("Retry", StringComparison.Ordinal));
    }

    private sealed class StubHttpHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _fn;
        public StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> fn) => _fn = fn;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(_fn(request));
    }
}
