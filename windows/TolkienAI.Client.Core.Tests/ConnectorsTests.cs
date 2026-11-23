using System.Text.Json;

namespace TolkienAI.Client.Tests;

/// <summary>
/// Unit tests for the Desktop / Client.Core Connectors catalog, status-only token isolation,
/// full un-truncated SMS &amp; Call approval previews, log redaction, and API calls.
/// Maps to Sable's security requirements 1, 3, 4, 5, 6.
/// </summary>
public static class ConnectorsTests
{
    public static async Task RunAsync(T t)
    {
        // 1. All 6 connectors appear with Connected, NotConnected, and Blocked-with-alternatives states;
        //    OAuth & Slack tokens never enter ConnectorSummary models (Requirements 1, 5, 6).
        using var doc = JsonDocument.Parse("""
        {
          "connectors": [
            {"id":"gmail","connected":true,"account":"owner@example.com","access_token":"ya29.never_in_client"},
            {"id":"calendar","connected":false},
            {"id":"drive","connected":false},
            {"id":"slack","connected":true,"summary":"Workspace #ops","bot_token":"xoxb-never-in-client"},
            {"id":"sms","status":"blocked","blocked_reason":"Google Play blocks direct SMS relay in store builds."},
            {"id":"calls","connected":false}
          ]
        }
        """);
        var list = ConnectorsCatalog.Merge(doc.RootElement);
        t.Seq("connectors catalog has all 6 core ids", new[] { "gmail", "calendar", "drive", "slack", "sms", "calls" }, list.Select(c => c.Id));

        var byId = list.ToDictionary(c => c.Id);
        t.Equal("gmail connected", ConnectorStatus.Connected, byId["gmail"].Status);
        t.Equal("slack connected", ConnectorStatus.Connected, byId["slack"].Status);
        t.Equal("calendar not connected", ConnectorStatus.NotConnected, byId["calendar"].Status);
        t.Equal("drive not connected", ConnectorStatus.NotConnected, byId["drive"].Status);
        t.Equal("calls not connected", ConnectorStatus.NotConnected, byId["calls"].Status);
        t.Equal("sms blocked", ConnectorStatus.Blocked, byId["sms"].Status);
        t.Check("sms blocked provides concrete alternatives (no hard no)",
            byId["sms"].EffectiveAlternatives.Count >= 3 &&
            byId["sms"].EffectiveAlternatives.Any(a => a.ActionKind == "sideload_guide") &&
            byId["sms"].EffectiveAlternatives.Any(a => a.ActionKind == "sms_composer") &&
            byId["sms"].EffectiveAlternatives.Any(a => a.ActionKind == "use_gmail_slack"));

        var serialized = string.Join("\n", list.Select(c => c.ToString()));
        t.Check("OAuth access token never enters client connector models", !serialized.Contains("ya29.never_in_client"));
        t.Check("Slack bot token never enters client connector models", !serialized.Contains("xoxb-never-in-client"));
        t.Check("Calls connector states no AI call-answering", byId["calls"].WriteSummary.Contains("no AI call-answering", StringComparison.OrdinalIgnoreCase));

        // 2. Full un-truncated SMS & Call approval previews (Requirement 3).
        var longBody = string.Join(" ", Enumerable.Range(1, 25).Select(i => $"Sentence-{i} complete text for owner approval."));
        var smsApproval = new Approval
        {
            Id = "apr-sms-10",
            Kind = "sms_send",
            Action = JsonSerializer.Serialize(new { to = "+15558675309", body = longBody }),
            Status = "pending",
        };
        var smsPreview = PhoneApprovalPreview.Parse(smsApproval);
        t.Check("sms preview parsed", smsPreview is not null && smsPreview.IsSms && !smsPreview.IsCall);
        t.Equal("sms preview preserves full recipient", "+15558675309", smsPreview!.Recipient);
        t.Equal("sms preview preserves full message body without truncation", longBody, smsPreview.FullBody);

        var callApproval = new Approval
        {
            Id = "apr-call-11",
            Kind = "call_place",
            Action = """{"to":"+14155550192"}""",
            Status = "pending",
        };
        var callPreview = PhoneApprovalPreview.Parse(callApproval);
        t.Check("call preview parsed", callPreview is not null && callPreview.IsCall);
        t.Equal("call preview preserves full phone number", "+14155550192", callPreview!.Recipient);
        t.Check("call preview clarifies owner talks (no AI call-answering)",
            callPreview.HeaderNote.Contains("no AI call-answering", StringComparison.OrdinalIgnoreCase));

        var nonPhone = new Approval { Id = "apr-cmd-1", Kind = "command", Action = "git status", Status = "pending" };
        t.Check("non-phone approval returns null phone preview", PhoneApprovalPreview.Parse(nonPhone) is null);

        // 3. Log redaction removes phone numbers, SMS bodies, and Bearer tokens (Requirement 4).
        var dirty = """Error {"to":"+1 (555) 234-5678","body":"Private SMS body 1234"} Authorization: Bearer secret_token_xyz caller +44 20 7946 0958 message: Secret line""";
        var clean = ConnectorRedactor.Redact(dirty);
        t.Check("redactor strips US phone", !clean.Contains("234-5678") && !clean.Contains("555"));
        t.Check("redactor strips UK phone", !clean.Contains("7946"));
        t.Check("redactor strips SMS body", !clean.Contains("Private SMS body") && !clean.Contains("Secret line"));
        t.Check("redactor strips Bearer token", !clean.Contains("secret_token_xyz"));

        // 4. 6-digit relay pairing code validation.
        t.Check("valid 6-digit code accepted", RelayPairingCodeValidator.IsValid("123456") && RelayPairingCodeValidator.IsValid("123 456"));
        t.Check("invalid relay codes rejected", !RelayPairingCodeValidator.IsValid("12345") && !RelayPairingCodeValidator.IsValid("abcdef"));

        // 5. ApiClient connector status + relay pair/revoke + 404 fallback.
        var canned = new Canned()
            .On("GET /api/v1/connectors", 200, """{"connectors":[{"id":"gmail","connected":true}]}""")
            .On("POST /api/v1/connectors/relay/pair", 200, """{"ok":true}""")
            .On("DELETE /api/v1/connectors/relay/pair", 200, """{"ok":true}""");
        using var client = new ApiClient("https://crew.ts.net", canned);
        var status = await client.ConnectorsStatusAsync("tok-owner");
        t.Check("ConnectorsStatusAsync returns json and sends Bearer header",
            status is not null && canned.Seen.Last().Auth == "Bearer tok-owner");
        await client.PairPhoneRelayAsync("tok-owner", "654 321");
        t.Check("PairPhoneRelayAsync sends normalized 6-digit code",
            canned.Seen.Last().Method == "POST" && canned.Seen.Last().Body.Contains("\"654321\""));
        await client.RevokePhoneRelayAsync("tok-owner");
        t.Check("RevokePhoneRelayAsync sends DELETE", canned.Seen.Last().Method == "DELETE");

        var missing = new Canned();
        using var oldClient = new ApiClient("https://crew.ts.net", missing);
        var missingRes = await oldClient.ConnectorsStatusAsync("tok-owner");
        t.Check("ConnectorsStatusAsync returns null on HTTP 404 (older service)", missingRes is null);
    }
}
