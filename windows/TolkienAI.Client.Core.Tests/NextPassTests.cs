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

    private sealed class StubHttpHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _fn;
        public StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> fn) => _fn = fn;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(_fn(request));
    }
}
