using System.Text.Json;
using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

/// <summary>Tests for Checklist §0: reasoning levels (5 levels + plain-English descriptions), per-bot defaults, per-chat overrides, and Fast mode.</summary>
public static class ReasoningTests
{
    public static async Task RunAsync(T t)
    {
        // 1. All 5 levels present with plain-English What / WhenToUse / WhenNotToUse
        t.Equal("reasoning: 5 levels defined", 5, ReasoningLevels.All.Count);
        t.Seq("reasoning: canonical order",
            new[] { "off", "low", "medium", "high", "max" },
            ReasoningLevels.All.Select(x => x.Id));
        t.Check("reasoning: every level has plain-English what/when/when-not",
            ReasoningLevels.All.All(x =>
                !string.IsNullOrWhiteSpace(x.Title) &&
                !string.IsNullOrWhiteSpace(x.ShortLabel) &&
                !string.IsNullOrWhiteSpace(x.WhatItIs) &&
                !string.IsNullOrWhiteSpace(x.WhenToUse) &&
                !string.IsNullOrWhiteSpace(x.WhenNotToUse)));
        t.Equal("reasoning: medium is default", "medium", ReasoningLevels.All.Single(x => x.IsDefault).Id);
        t.Check("reasoning: Fast mode described separately",
            !string.IsNullOrWhiteSpace(ReasoningLevels.FastModeTitle) &&
            ReasoningLevels.FastModeDescription.Contains("Separate from reasoning", StringComparison.OrdinalIgnoreCase));

        // 2. Normalization & alias handling
        t.Equal("reasoning: normalize none -> off", "off", ReasoningLevels.Normalize("none"));
        t.Equal("reasoning: normalize OFF -> off", "off", ReasoningLevels.Normalize("OFF"));
        t.Equal("reasoning: normalize minimal -> low", "low", ReasoningLevels.Normalize("minimal"));
        t.Equal("reasoning: normalize med -> medium", "medium", ReasoningLevels.Normalize("med"));
        t.Equal("reasoning: normalize xhigh -> max", "max", ReasoningLevels.Normalize("xhigh"));
        t.Equal("reasoning: normalize unknown -> null", (string?)null, ReasoningLevels.Normalize("bogus"));
        t.Equal("reasoning: normalizeOrDefault fallback -> medium", "medium", ReasoningLevels.NormalizeOrDefault(""));

        // 3. Effective level & chip formatting
        var (lvl1, over1) = ReasoningLevels.Effective(null, "high");
        t.Equal("reasoning: inherits bot default", "high", lvl1);
        t.Equal("reasoning: inherit flag false", false, over1);

        var (lvl2, over2) = ReasoningLevels.Effective("max", "low");
        t.Equal("reasoning: chat override wins", "max", lvl2);
        t.Equal("reasoning: override flag true", true, over2);

        t.Equal("reasoning: chip default", "Reasoning: Medium", ReasoningLevels.FormatChip(null, "medium", false));
        t.Equal("reasoning: chip override + fast", "Reasoning: High · chat · Fast", ReasoningLevels.FormatChip("high", "medium", true));

        // 4. SettingsChange serializes reasoning_level & fast_mode inside model section without clobbering brain
        var canned = new Canned()
            .On("PUT /api/v1/bots/wren", 200, """
                {"ok":true,"bot":{"id":"wren","name":"Wren","role":"writer","is_chief":false,"status":"idle",
                 "brain":"claude","brain_effective":"claude","brain_kind":"standard","reasoning_level":"high","fast_mode":true},
                 "model":{"brain":"claude","effective":"claude","kind":"standard","editable":true,"reasoning_level":"high","fast_mode":true,"choices":[]}}
                """)
            .On("POST /api/v1/chat", 200, """
                {"ok":true,"turn_id":"turn-1","brain":"claude","model":"claude-sonnet","text":"Done.","status":"ok",
                 "reasoning_level":"max","fast_mode":true,"tools_used":[],"counter":{"turn":{"total_tokens":10},"session":{"total_tokens":10}}}
                """)
            .On("POST /api/v1/bots/wren/tasks", 200, """
                {"ok":true,"chief":"Sent to Wren.","bot":{"id":"wren","name":"Wren","role":"writer","is_chief":false,"status":"queued","brain_effective":"claude"},
                 "task":{"id":"t-1","status":"queued","bot":"wren","bot_name":"Wren","title":"hi","text":"hi","thread":"crew-wren-t-1"}}
                """)
            .On("PUT /api/v1/sessions/win-1/reasoning", 200, """{"ok":true}""")
            .On("PUT /api/v1/sessions/win-old/reasoning", 404, """{"ok":false,"error":"No such page or endpoint.","code":"not_found"}""");

        using var api = new ApiClient("http://100.64.0.1:8787", canned);

        var saved = await api.SaveSettingsAsync("tok", "wren", new SettingsChange { ReasoningLevel = "high", FastMode = true });
        var putCall = canned.Seen.Last();
        using (var doc = JsonDocument.Parse(putCall.Body))
        {
            var m = doc.RootElement.GetProperty("model");
            t.Equal("reasoning: PUT sends reasoning_level", "high", m.GetProperty("reasoning_level").GetString());
            t.Equal("reasoning: PUT sends fast_mode", true, m.GetProperty("fast_mode").GetBoolean());
            t.Equal("reasoning: PUT omits brain when unchanged", false, m.TryGetProperty("brain", out _));
        }
        t.Equal("reasoning: parsed from ModelSection", "high", saved.Model?.EffectiveReasoningLevel);
        t.Equal("reasoning: fast_mode parsed from ModelSection", true, saved.Model?.FastMode);

        // 5. ChatAsync sends per-chat reasoning_level & fast_mode and parses reply
        var reply = await api.ChatAsync("tok", "win-1", "Check this", reasoningLevel: "max", fastMode: true);
        var chatCall = canned.Seen.Last();
        using (var doc = JsonDocument.Parse(chatCall.Body))
        {
            t.Equal("reasoning: POST /chat sends reasoning_level", "max", doc.RootElement.GetProperty("reasoning_level").GetString());
            t.Equal("reasoning: POST /chat sends fast_mode", true, doc.RootElement.GetProperty("fast_mode").GetBoolean());
        }
        t.Equal("reasoning: ChatReply parses reasoning_level", "max", reply.ReasoningLevel);
        t.Equal("reasoning: ChatReply parses fast_mode", true, reply.FastMode);

        // 6. AssignTaskAsync sends reasoning_level & fast_mode
        await api.AssignTaskAsync("tok", "wren", "Audit module", thread: "crew-wren-t-1", reasoningLevel: "low", fastMode: false);
        var taskCall = canned.Seen.Last();
        using (var doc = JsonDocument.Parse(taskCall.Body))
        {
            t.Equal("reasoning: POST /tasks sends reasoning_level", "low", doc.RootElement.GetProperty("reasoning_level").GetString());
            t.Equal("reasoning: POST /tasks sends fast_mode", false, doc.RootElement.GetProperty("fast_mode").GetBoolean());
        }

        // 7. SetSessionReasoningAsync works on modern service and degrades gracefully on 404
        var okModern = await api.SetSessionReasoningAsync("tok", "win-1", "high", true);
        t.Equal("reasoning: PUT /sessions/{id}/reasoning returns true on 200", true, okModern);
        var okOld = await api.SetSessionReasoningAsync("tok", "win-old", "high", false);
        t.Equal("reasoning: PUT /sessions/{id}/reasoning returns false on 404", false, okOld);
    }
}
