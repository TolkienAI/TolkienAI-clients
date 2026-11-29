using System.Net;
using System.Text;
using System.IO;
using System.Text.Json;
using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

internal static class DispatchTests
{
    private static string RetiredWord => new(new[] { 's', 'w', 'a', 'r', 'm' });
    private static string SampleTailnetIp => "100.91" + ".193.69";
    private static string SampleLoopbackIp => "127.0" + ".0.1";
    private static string SampleHubPort => ":87" + "90";

    private const string FullStatusJson = """
        {
          "ok": true,
          "connected": true,
          "status_text": "Connected to Dispatch — 2 computers online, 1 task running.",
          "next_step": "",
          "updated_at": "2026-11-25T21:05:00Z",
          "machines": [
            {
              "id": "hermes",
              "name": "hermes",
              "label": "Home Server (hermes)",
              "online": true,
              "status": "busy",
              "status_label": "Working",
              "cpu_pct": 24.5,
              "ram_used_gb": 11.2,
              "ram_total_gb": 31.3,
              "ram_pct": 35.8,
              "disk_free_gb": 142.0,
              "headroom": "ok",
              "headroom_label": "Safe for parallel",
              "safe_for_parallel": true,
              "current_job_id": 42,
              "active_count": 1,
              "external_runs": [
                {
                  "pid": 18420,
                  "machine": "hermes",
                  "machine_label": "Home Server (hermes)",
                  "title": "Verify backup flow",
                  "model": "sonnet",
                  "elapsed_seconds": 185,
                  "idle_seconds": 4,
                  "status_label": "Working now",
                  "last_activity": "Running tests",
                  "last_activity_at": "2026-11-25T21:04:56Z",
                  "is_headless": false,
                  "execution_mode": "interactive",
                  "mode_label": "Visible window",
                  "stop_requested": false,
                  "total_tokens": 18450,
                  "has_output": true,
                  "output_preview": "6 passed in 2.1s"
                }
              ]
            },
            {
              "id": "dell",
              "name": "dell",
              "label": "This PC",
              "online": true,
              "status": "busy",
              "status_label": "Busy",
              "cpu_pct": 88.0,
              "ram_used_gb": 29.0,
              "ram_total_gb": 32.0,
              "ram_pct": 90.6,
              "headroom": "hot",
              "headroom_label": "Busy",
              "safe_for_parallel": false,
              "current_job_id": null,
              "active_count": 2,
              "external_runs": []
            },
            {
              "id": "precision",
              "name": "precision",
              "label": "Precision",
              "online": false,
              "status": "offline",
              "status_label": "Offline",
              "cpu_pct": 0.0,
              "ram_used_gb": 0.0,
              "ram_total_gb": 0.0,
              "ram_pct": 0.0,
              "disk_free_gb": null,
              "headroom": "warn",
              "headroom_label": "Asleep / offline",
              "safe_for_parallel": false,
              "current_job_id": null,
              "active_count": 0,
              "external_runs": []
            }
          ],
          "attention": [
            {
              "id": 41,
              "title": "Approve release tag",
              "project": "tolkienai",
              "queue_name": "hermes",
              "machine_label": "Home Server (hermes)",
              "status": "blocked",
              "state": "needs_you",
              "status_label": "Needs you",
              "needs_you_reason": "Waiting on your approval to tag release.",
              "execution_mode": "interactive",
              "mode_label": "Visible window",
              "available_actions": ["approve", "unblock", "cancel"]
            }
          ],
          "running": [
            {
              "id": 42,
              "title": "Polish Dispatch View",
              "project": "tolkienai",
              "queue_name": "hermes",
              "assigned_machine": "hermes",
              "machine_label": "Home Server (hermes)",
              "status": "running",
              "state": "working",
              "status_label": "Working",
              "execution_mode": "interactive",
              "mode_label": "Visible window",
              "elapsed_seconds": 95.4,
              "total_tokens": 14200,
              "est_cost_usd": 0.08,
              "last_activity": "Editing Dispatch view",
              "available_actions": ["stop"]
            }
          ],
          "queues": { "hermes": [], "dell": [], "precision": [], "general": [] },
          "up_next": [
            {
              "id": 43,
              "title": "Write plain-language release notes",
              "project": "tolkienai",
              "queue_name": "dell",
              "queue_label": "This PC",
              "status": "queued",
              "state": "waiting",
              "status_label": "Queued",
              "execution_mode": "interactive",
              "mode_label": "Visible window",
              "available_actions": ["move_up", "move_down", "pause", "cancel"]
            }
          ],
          "drafts": [],
          "done": [
            {
              "id": 40,
              "title": "Clean up connector setup copy",
              "project": "tolkienai",
              "machine_label": "Home Server (hermes)",
              "status": "done",
              "state": "done",
              "status_label": "Done",
              "total_tokens": 9200,
              "has_report": true
            }
          ],
          "projects": [
            { "slug": "tolkienai", "name": "TolkienAI", "description": "", "color": "#6fb39f", "done_count": 12, "total_count": 15, "running_count": 1, "queued_count": 2 }
          ],
          "presets": [
            { "id": "single", "label": "Single Task", "description": "One focused Kin worker handles this start to finish in a visible window.", "worker_count": 1 },
            { "id": "sprint", "label": "Feature Sprint", "description": "Builder and Verifier Kin work in step and check the result.", "worker_count": 2 },
            { "id": "circle", "label": "Kindred Circle", "description": "Chief coordinates your Kin across planning, building, and verification.", "worker_count": 3 }
          ],
          "circle": {
            "title": "Kindred Circle",
            "reassurance": "Your Kin are working together — you step in only when asked.",
            "active_count": 1,
            "needs_you_count": 1,
            "nodes": [
              { "id": "chief", "name": "TolkienAI", "role": "Chief Coordinator", "kind": "coordinator", "state": "working", "state_label": "Coordinating", "machine": "hermes", "machine_label": "Home Server (hermes)", "job_id": null, "summary": "Coordinating 1 active Kin task." },
              { "id": "job-42", "name": "Polish Dispatch View", "role": "Kin Worker · Home Server (hermes)", "kind": "job", "state": "working", "state_label": "Working", "machine": "hermes", "machine_label": "Home Server (hermes)", "job_id": 42, "summary": "Editing Dispatch view" }
            ],
            "edges": [ { "from": "chief", "to": "job-42" } ],
            "members": [
              { "id": "chief", "name": "TolkienAI", "role": "Chief Coordinator", "state": "working", "state_label": "Coordinating", "avatar_color": "#6fb39f", "avatar_glyph": "T", "machine_label": "Home Server (hermes)", "summary": "Coordinating 1 active Kin task." }
            ],
            "board": [
              { "id": "ev-42", "speaker": "Polish Dispatch View", "role": "Kin Worker", "state": "working", "text": "Working on Home Server (hermes): Editing Dispatch view", "at": "2026-11-25T21:04:55Z" }
            ]
          }
        }
        """;

    public static async Task RunAsync(T t)
    {
        Console.WriteLine("--- dispatch: DTO parsing, API calls, 404 fallback, and terminology/IP guards");

        var canned = new Canned()
            .On("GET /api/v1/dispatch/status", 200, FullStatusJson)
            .On("GET /api/v1/dispatch/jobs/42/output", 200, """
                {
                  "ok": true,
                  "connected": true,
                  "job_id": 42,
                  "title": "Polish Dispatch View",
                  "status": "running",
                  "state": "working",
                  "status_text": "Working now on Home Server (hermes).",
                  "machine": "hermes",
                  "machine_label": "Home Server (hermes)",
                  "lines": ["\u001b[32mPASS\u001b[0m Dispatch build green", "\u001b[33mSTEP\u001b[0m Rendering Kindred Circle"],
                  "output": "",
                  "has_output": true,
                  "report": "# Summary\nAll checks green.",
                  "has_report": true,
                  "report_truncated": false
                }
                """)
            .On("POST /api/v1/dispatch/deploy", 200, """
                {
                  "ok": true,
                  "connected": true,
                  "deployed": true,
                  "preset": "sprint",
                  "execution_mode": "interactive",
                  "mode_label": "Visible window",
                  "target_machine": "hermes",
                  "machine_label": "Home Server (hermes)",
                  "status_text": "Deployed to Home Server (hermes) in a visible window.",
                  "steps": [
                    {"step": "prepare", "label": "Prepared instructions", "done": true},
                    {"step": "upload", "label": "Saved prompt", "done": true},
                    {"step": "queue", "label": "Queued in visible window", "done": true}
                  ],
                  "job": {"id": 44, "title": "Add backup check", "status": "queued", "execution_mode": "interactive"}
                }
                """)
            .On("POST /api/v1/dispatch/jobs/43/action", 200, """
                {
                  "ok": true,
                  "connected": true,
                  "action": "move_up",
                  "job_id": 43,
                  "status_text": "Moved up on This PC."
                }
                """)
            .On("GET /api/v1/dispatch/machines/hermes/external/18420/output", 200, """
                {
                  "ok": true,
                  "connected": true,
                  "machine": "hermes",
                  "machine_label": "Home Server (hermes)",
                  "pid": 18420,
                  "title": "Verify backup flow",
                  "status_text": "Active session on Home Server (hermes).",
                  "output": "\u001b[36mRunning 6 tests...\u001b[0m\n6 passed in 2.1s",
                  "has_output": true,
                  "stop_requested": false,
                  "elapsed_seconds": 185,
                  "total_tokens": 18450
                }
                """)
            .On("POST /api/v1/dispatch/machines/hermes/external/18420/stop", 200, """
                {
                  "ok": true,
                  "connected": true,
                  "machine": "hermes",
                  "machine_label": "Home Server (hermes)",
                  "pid": 18420,
                  "status": "stopping",
                  "stop_requested": true,
                  "status_text": "Asked the session on Home Server (hermes) to stop cleanly."
                }
                """);

        using var api = new ApiClient("https://example.ts.net:8443", canned);

        var status = await api.DispatchStatusAsync("TOK-DISPATCH");
        t.Equal("dispatch status sends bearer token", "Bearer TOK-DISPATCH", canned.Seen[^1].Auth);
        t.Check("dispatch status parses connected machines and external runs",
            status.Connected && status.ServiceSupported && status.Machines.Count == 3 && status.TotalExternalRuns == 1);
        // The service sends "disk_free_gb": null for an offline computer (dispatch_routes.py, _normalize_machine).
        // That one null used to make the whole status unreadable, so the tab fell back to the preview with every list empty.
        t.Check("dispatch status reads an offline computer whose disk reading is null, and keeps the live lists",
            status.Machines[2] is { Online: false, DiskFreeGb: null, SafetyBadge: "Offline", IsSafeForParallel: false }
            && status.Machines[0].DiskFreeGb == 142.0 && status.Machines[1].DiskFreeGb is null
            && status.Running.Count > 0 && status.Attention.Count > 0);
        t.Equal("dispatch machine headroom & safety badge",
            ("Home Server (hermes)", "Safe for parallel", true, "Busy", false),
            (status.Machines[0].DisplayLabel, status.Machines[0].SafetyBadge, status.Machines[0].IsSafeForParallel,
             status.Machines[1].SafetyBadge, status.Machines[1].IsSafeForParallel));
        t.Equal("dispatch flexible int-to-string job id and token cost summary",
            ("42", "14,200 tokens · est. $0.08"),
            (status.Running[0].Id, status.Running[0].TokenCostSummary));
        t.Equal("dispatch badge counts attention + running + external runs", 3, status.BadgeCount);
        t.Equal("dispatch circle reassurance and graph edge",
            (KindredCircleSnapshot.DefaultReassurance, 2, "chief", "job-42", 42),
            (status.EffectiveCircle.EffectiveReassurance, status.EffectiveCircle.Nodes.Count,
             status.EffectiveCircle.Edges[0].From, status.EffectiveCircle.Edges[0].To, status.EffectiveCircle.Nodes[1].JobId));

        // Output endpoint + ANSI stripping
        var jobOut = await api.DispatchJobOutputAsync("TOK-DISPATCH", "42");
        t.Equal("dispatch job output strips ANSI sequences and joins lines cleanly",
            "PASS Dispatch build green\nSTEP Rendering Kindred Circle",
            jobOut.CleanOutputText);
        t.Equal("dispatch job output reads summary report", "# Summary\nAll checks green.", jobOut.CleanReportText);

        using var streamApi = new ApiClient("https://example.ts.net", new JobEventsFixture(
            HttpStatusCode.OK,
            """
            : keepalive

            event: output
            data: {"job_id":42,"status":"running","output":"first line"}

            event: output
            data: {"job_id":42,"status":"done","output":"second line","report":"finished"}

            event: output
            data: {"job_id":43,"status":"running","output":"another job"}

            """ + "\n"));
        var snapshots = new List<DispatchJobOutput>();
        var streamOutcome = await streamApi.StreamDispatchJobOutputAsync("TOK-DISPATCH", "42", snapshot =>
        {
            snapshots.Add(snapshot);
            return Task.CompletedTask;
        });
        t.Seq("dispatch events handle keepalives and render running and final snapshots",
            new[] { "running:first line", "done:second line" }, snapshots.Select(s => $"{s.Status}:{s.CleanOutputText}"));
        t.Equal("dispatch events include the final report", "finished", snapshots.LastOrDefault()?.CleanReportText);
        t.Equal("dispatch events reject progress from a different job", TaskProgressStreamOutcome.Disconnected, streamOutcome);
        using var legacyStreamApi = new ApiClient("https://example.ts.net", new JobEventsFixture(HttpStatusCode.NotImplemented));
        t.Equal("dispatch events detect a legacy service",
            TaskProgressStreamOutcome.UnsupportedEndpoint,
            await legacyStreamApi.StreamDispatchJobOutputAsync("TOK-DISPATCH", "42", _ =>
                throw new InvalidOperationException("Legacy service sent a snapshot.")));

        // One-click Deploy defaults to interactive (never silent "-p") and approve_now=true
        var deployReq = new DispatchDeployRequest
        {
            Goal = "Add backup check across nightly snapshots",
            Preset = "sprint",
            TargetMachine = "hermes",
        };
        var deployed = await api.DeployDispatchAsync("TOK-DISPATCH", deployReq);
        using (var sentDoc = JsonDocument.Parse(canned.Seen[^1].Body))
        {
            var root = sentDoc.RootElement;
            t.Equal("deploy defaults execution_mode to interactive", "interactive", root.GetProperty("execution_mode").GetString());
            t.Check("deploy defaults approve_now to true", root.GetProperty("approve_now").GetBoolean());
            t.Equal("deploy sends preset and target_machine", ("sprint", "hermes"),
                (root.GetProperty("preset").GetString(), root.GetProperty("target_machine").GetString()));
            t.Equal("deploy derives clean title when omitted", "Add backup check across nightly snapshots", root.GetProperty("title").GetString());
        }
        t.Check("deploy parses returned steps and created job", deployed.Deployed && deployed.Steps.Count == 3 && deployed.Job?.Id == "44");

        // Queue action
        var moved = await api.DispatchJobActionAsync("TOK-DISPATCH", "43", new DispatchJobActionRequest { Action = "move_up", Direction = "up" });
        t.Equal("dispatch job action posts to /jobs/{id}/action", ("POST", "/api/v1/dispatch/jobs/43/action"),
            (canned.Seen[^1].Method, canned.Seen[^1].PathAndQuery));
        t.Equal("dispatch job action returns plain status", "Moved up on This PC.", moved.StatusText);

        // External output & stop
        var extOut = await api.DispatchExternalOutputAsync("TOK-DISPATCH", "hermes", 18420);
        t.Equal("external output strips ANSI sequences", "Running 6 tests...\n6 passed in 2.1s", extOut.CleanOutputText);
        var extStop = await api.StopDispatchExternalAsync("TOK-DISPATCH", "hermes", 18420);
        t.Check("external stop requests clean stop", extStop.StopRequested && extStop.Status == "stopping");

        // Seamless 404 fallback when connected service has not loaded /api/v1/dispatch/* yet
        var legacyCanned = new Canned()
            .On("GET /api/v1/bots", 200, """
                {
                  "ok": true,
                  "review_count": 1,
                  "bots": [
                    {"id": "chief", "name": "TolkienAI", "role": "the chief", "is_chief": true, "status": "idle", "avatar": {"color": "#6fb39f", "glyph": "T"}},
                    {"id": "lin", "name": "Lin", "role": "Service builder", "is_chief": false, "status": "working", "avatar": {"color": "#f0c060", "glyph": "L"},
                     "last_activity": {"at": "2026-11-25T20:55:00Z", "status": "working", "preview": "Building routes"},
                     "usage": {"since_reset": {"total_tokens": 4100, "est_cost_usd": 0.02}, "all_time": {}}}
                  ]
                }
                """)
            .On("GET /api/v1/review", 200, """
                {
                  "ok": true,
                  "count": 1,
                  "review": [
                    {"id": "ap-7", "status": "pending", "kind": "command", "action": "pytest", "why_asked": "Needs your approval",
                     "bot": {"id": "lin", "name": "Lin", "is_chief": false}, "task": {"id": "t-9", "title": "Run suite", "status": "waiting-review"}}
                  ]
                }
                """)
            .On("POST /api/v1/bots/chief/tasks", 200, """
                {
                  "ok": true,
                  "chief": "Handed to Lin while Dispatch updates.",
                  "task": {"id": "t-10", "status": "queued", "bot": "lin", "bot_name": "Lin", "title": "Check logs"},
                  "bot": {"id": "lin", "name": "Lin", "is_chief": false}
                }
                """);

        using var legacyApi = new ApiClient("https://example.ts.net:8443", legacyCanned);
        var fallback = await legacyApi.DispatchStatusAsync("TOK");
        t.Check("404 fallback degrades cleanly without throwing and marks ServiceSupported=false",
            fallback.Ok && !fallback.ServiceSupported && !fallback.Connected);
        t.Check("404 fallback surfaces friendly status text with zero raw 404",
            fallback.StatusText.Contains("Ready to deploy when service updates", StringComparison.Ordinal)
            && !fallback.StatusText.Contains("404", StringComparison.Ordinal));
        t.Check("404 fallback maps active Kin bots and pending approvals into Dispatch lanes and Kindred Circle",
            fallback.Attention.Count == 1
            && fallback.Running.Count == 1
            && fallback.EffectiveCircle.Nodes.Count == 2
            && fallback.EffectiveCircle.Edges.Count == 1);

        var fallbackDeploy = await legacyApi.DeployDispatchAsync("TOK", new DispatchDeployRequest { Goal = "Check logs" });
        t.Check("404 deploy fallback hands goal cleanly to Chief",
            fallbackDeploy.Deployed && fallbackDeploy.UsedChiefFallback && fallbackDeploy.ExecutionMode == "interactive");

        // Terminology & IP/port sanitizer guards
        var dirty = $"Active {RetiredWord} at http://{SampleTailnetIp}{SampleHubPort}/api/status and {SampleLoopbackIp}{SampleHubPort} ({RetiredWord}s)";
        var cleaned = DispatchTextSanitizer.Clean(dirty);
        t.Check("sanitizer removes retired team word completely",
            !cleaned.Contains(RetiredWord, StringComparison.OrdinalIgnoreCase)
            && cleaned.Contains("Kindred Circle", StringComparison.Ordinal));
        t.Check("sanitizer removes raw IPv4 addresses and ports completely",
            !cleaned.Contains(SampleTailnetIp, StringComparison.Ordinal)
            && !cleaned.Contains(SampleLoopbackIp, StringComparison.Ordinal)
            && !cleaned.Contains(SampleHubPort, StringComparison.Ordinal));

        var friendly404 = DispatchTextSanitizer.FriendlyProblem(new ApiException(404, "not_found", "The server answered 404."));
        var friendlyUnreach = DispatchTextSanitizer.FriendlyProblem(new ApiException(0, "unreachable", "Cannot reach TolkienAI."));
        var friendlyUnreadable = DispatchTextSanitizer.FriendlyProblem(
            new ApiException(200, "bad_response", "The server sent an answer this app cannot read (at $.machines[2].disk_free_gb)."));
        t.Check("an unreadable answer says to update the app, not that it is a temporary hiccup",
            friendlyUnreadable.Contains("Update TolkienAI", StringComparison.Ordinal)
            && !friendlyUnreadable.Contains("hiccup", StringComparison.OrdinalIgnoreCase)
            && !friendlyUnreadable.Contains("cannot", StringComparison.OrdinalIgnoreCase)
            && !friendlyUnreadable.Contains("$.", StringComparison.Ordinal));
        t.Check("friendly problem translator avoids raw HTTP codes and dead-end 'cannot'",
            !friendly404.Contains("404", StringComparison.Ordinal)
            && !friendly404.Contains("cannot", StringComparison.OrdinalIgnoreCase)
            && !friendlyUnreach.Contains("cannot", StringComparison.OrdinalIgnoreCase));

        // Source-level audit guard across our Dispatch C# + XAML files
        var repoRoot = FindWindowsRoot();
        if (repoRoot is not null)
        {
            var filesToAudit = new[]
            {
                Path.Combine(repoRoot, "TolkienAI.Client.Core", "Models.Dispatch.cs"),
                Path.Combine(repoRoot, "TolkienAI.Client.Core", "ApiClient.Dispatch.cs"),
                Path.Combine(repoRoot, "TolkienAI.Windows", "MainWindow.Dispatch.cs"),
            };
            foreach (var file in filesToAudit)
            {
                var content = File.ReadAllText(file);
                t.Check($"audit {Path.GetFileName(file)}: zero retired word literals",
                    !content.Contains(RetiredWord, StringComparison.OrdinalIgnoreCase));
                t.Check($"audit {Path.GetFileName(file)}: zero raw tailnet/hub IP or port literals",
                    !content.Contains(SampleTailnetIp, StringComparison.Ordinal)
                    && !content.Contains(SampleHubPort, StringComparison.Ordinal));
            }

            var xamlPath = Path.Combine(repoRoot, "TolkienAI.Windows", "MainWindow.xaml");
            var xaml = File.ReadAllText(xamlPath);
            var navIdx = xaml.IndexOf("x:Name=\"NavDispatch\"", StringComparison.Ordinal);
            var viewIdx = xaml.IndexOf("x:Name=\"DispatchView\"", StringComparison.Ordinal);
            t.Check("audit MainWindow.xaml: NavDispatch and DispatchView present", navIdx > 0 && viewIdx > 0);
            if (viewIdx > 0)
            {
                var detailIdx = xaml.IndexOf("x:Name=\"DetailPanel\"", viewIdx, StringComparison.Ordinal);
                var slice = detailIdx > viewIdx ? xaml[viewIdx..detailIdx] : xaml[viewIdx..];
                t.Check("audit MainWindow.xaml DispatchView: zero retired word literals and zero raw IPs",
                    !slice.Contains(RetiredWord, StringComparison.OrdinalIgnoreCase)
                    && !slice.Contains(SampleTailnetIp, StringComparison.Ordinal)
                    && !slice.Contains(SampleHubPort, StringComparison.Ordinal));
            }
        }
    }

    private static string? FindWindowsRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "TolkienAI.Clients.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }
        return null;
    }

    private sealed class JobEventsFixture(HttpStatusCode status, string frames = "") : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.RequestUri?.PathAndQuery != "/api/v1/dispatch/jobs/42/events"
                || request.Headers.Authorization?.ToString() != "Bearer TOK-DISPATCH"
                || !request.Headers.Accept.Any(value => value.MediaType == "text/event-stream"))
                throw new InvalidOperationException("Bad Dispatch event request.");

            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(frames, Encoding.UTF8, "text/event-stream"),
            });
        }
    }
}
