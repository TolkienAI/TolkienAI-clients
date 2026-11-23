using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

internal static class NextPassTests
{
    public static async Task RunAsync(T t)
    {
        RunInteractiveToolDefaultsTests(t);
        await Task.CompletedTask;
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

        // Walkthrough gating: no defaults before walkthrough completion or when tools disabled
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

        // Server-supplied default_tools override
        var fromJson = JsonSerializer.Deserialize<WalkthroughState>(
            """{"completed":true,"tools_enabled":true,"default_tools":["network_tools","read_file"]}""");
        var serverDefaults = BasicAbilityCatalog.WalkthroughDefaultToolIds(fromJson);
        t.Seq("#53 walkthrough prefers server-supplied default_tools when present",
            new[] { "network_tools", "read_file" }, serverDefaults);
    }
}
