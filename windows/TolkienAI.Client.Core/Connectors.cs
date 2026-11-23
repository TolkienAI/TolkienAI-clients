using System.Text.Json;
using System.Text.RegularExpressions;

namespace TolkienAI.Client;

/// <summary>Connection state of one connector in Settings (status-only; no OAuth or Slack tokens ever reach the client).</summary>
public enum ConnectorStatus
{
    NotConnected,
    Connected,
    Blocked,
}

/// <summary>Concrete alternative offered whenever a connector is blocked (no-hard-no rule).</summary>
public sealed record ConnectorAlternative(
    string Id,
    string Label,
    string Detail,
    string ActionKind);

/// <summary>
/// Status-only description of one everyday service connector shown in Desktop &amp; Android Settings.
/// Security Requirement 1: OAuth tokens, Slack bot tokens, and relay credentials never enter this model.
/// </summary>
public sealed record ConnectorSummary(
    string Id,
    string Name,
    string Category,
    ConnectorStatus Status,
    string StatusLine,
    string ReadSummary,
    string WriteSummary,
    IReadOnlyList<string> Tools,
    string SetupDoc,
    IReadOnlyList<string> SetupSteps,
    string BlockedReason = "",
    IReadOnlyList<ConnectorAlternative>? Alternatives = null,
    bool IsPhoneRelay = false)
{
    public IReadOnlyList<ConnectorAlternative> EffectiveAlternatives => Alternatives ?? Array.Empty<ConnectorAlternative>();
}

/// <summary>
/// Status-only catalog of the 6 core connectors (Gmail, Google Calendar, Google Drive, Slack,
/// Phone messages (SMS), Phone calls). Abilities start OFF by default per bot; every write is approval-gated.
/// </summary>
public static class ConnectorsCatalog
{
    public static readonly string[] CoreIds = { "gmail", "calendar", "drive", "slack", "sms", "calls" };

    public static IReadOnlyList<ConnectorSummary> Merge(JsonElement? serverJson, bool serviceHasEndpoint = true)
    {
        var byId = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        if (serverJson is { ValueKind: JsonValueKind.Object } root &&
            root.TryGetProperty("connectors", out var arr) &&
            arr.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in arr.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                var id = Str(item, "id");
                if (!string.IsNullOrWhiteSpace(id)) byId[id] = item;
            }
        }

        var offlineNote = serviceHasEndpoint ? "" : " · Service update needed for live status";

        ConnectorSummary BuildCloud(
            string id,
            string name,
            string category,
            string readSummary,
            string writeSummary,
            string[] defaultTools,
            string setupDoc,
            string[] setupSteps)
        {
            var status = ParseStatus(byId, id);
            var line = status switch
            {
                ConnectorStatus.Connected => StatusNote(byId, id, "Connected on service"),
                ConnectorStatus.Blocked => StatusNote(byId, id, "Blocked — choose an alternative below"),
                _ => "Not connected" + offlineNote,
            };
            var blockedReason = status == ConnectorStatus.Blocked
                ? Str(byId, id, "blocked_reason", "This connector is currently blocked by policy or missing setup.")
                : "";
            var alts = status == ConnectorStatus.Blocked
                ? ParseAlternatives(byId, id, new[]
                {
                    new ConnectorAlternative("open_docs", "Follow setup guide", $"Open {setupDoc} to finish setup.", "setup_guide"),
                })
                : Array.Empty<ConnectorAlternative>();

            return new ConnectorSummary(
                Id: id,
                Name: name,
                Category: category,
                Status: status,
                StatusLine: line,
                ReadSummary: readSummary,
                WriteSummary: writeSummary,
                Tools: ToolsFor(byId, id, defaultTools),
                SetupDoc: setupDoc,
                SetupSteps: setupSteps,
                BlockedReason: blockedReason,
                Alternatives: alts,
                IsPhoneRelay: false);
        }

        // SMS connector (Android phone relay, Play vs sideload awareness + no-hard-no alternatives)
        var smsStatus = ParseStatus(byId, "sms");
        var smsBlockedReason = smsStatus == ConnectorStatus.Blocked
            ? Str(byId, "sms", "blocked_reason",
                "Google Play restricts direct SMS relay permissions in store builds. Use the direct sideloaded Android APK for full SMS, or pick an alternative below.")
            : "";
        var smsAlternatives = smsStatus == ConnectorStatus.Blocked
            ? ParseAlternatives(byId, "sms", new[]
            {
                new ConnectorAlternative("sideload_apk", "Use direct sideloaded Android APK", "Install the direct sideloaded APK on your Android phone for full SMS read & approved send.", "sideload_guide"),
                new ConnectorAlternative("sms_composer", "Compose in phone SMS app", "Open approved text prefilled in your Android SMS app without SMS permissions.", "sms_composer"),
                new ConnectorAlternative("use_gmail_slack", "Use Gmail or Slack instead", "Send messages via Gmail or Slack while SMS relay stays off.", "use_gmail_slack"),
            })
            : Array.Empty<ConnectorAlternative>();
        var smsLine = smsStatus switch
        {
            ConnectorStatus.Connected => StatusNote(byId, "sms", "Connected via paired Android phone relay"),
            ConnectorStatus.Blocked => StatusNote(byId, "sms", "Blocked on Play build · alternatives available"),
            _ => "Not connected · Pair your Android phone with a 6-digit code below" + offlineNote,
        };

        // Calls connector (Android phone relay via ACTION_CALL; owner talks, no AI call-answering)
        var callsStatus = ParseStatus(byId, "calls");
        var callsBlockedReason = callsStatus == ConnectorStatus.Blocked
            ? Str(byId, "calls", "blocked_reason",
                "CALL_PHONE permission is not granted on the paired Android phone yet. Grant CALL_PHONE on Android, or use system dialer (ACTION_DIAL) instead.")
            : "";
        var callsAlternatives = callsStatus == ConnectorStatus.Blocked
            ? ParseAlternatives(byId, "calls", new[]
            {
                new ConnectorAlternative("grant_call_android", "Allow CALL_PHONE on Android", "Open Connectors on your Android phone and switch Phone calls relay ON.", "grant_permission"),
                new ConnectorAlternative("open_dialer", "Use system dialer (ACTION_DIAL)", "Prefill the approved number on your phone without granting CALL_PHONE.", "open_dialer"),
            })
            : Array.Empty<ConnectorAlternative>();
        var callsLine = callsStatus switch
        {
            ConnectorStatus.Connected => StatusNote(byId, "calls", "Connected via paired Android phone relay (you talk; no AI call-answering)"),
            ConnectorStatus.Blocked => StatusNote(byId, "calls", "CALL_PHONE needed on phone · dialer alternative ready"),
            _ => "Not connected · Pair your Android phone with a 6-digit code below" + offlineNote,
        };

        return new[]
        {
            BuildCloud(
                id: "gmail",
                name: "Gmail",
                category: "Google OAuth · service vault",
                readSummary: "Read & search emails (gmail.readonly).",
                writeSummary: "Send email — approval-gated (full recipient, subject, and body shown first).",
                defaultTools: new[] { "gmail_list", "gmail_read", "gmail_send" },
                setupDoc: "docs/GMAIL-SETUP.md",
                setupSteps: new[]
                {
                    "Complete Google OAuth on your TolkienAI service host with minimal Gmail scopes.",
                    "Tokens stay inside the service vault — desktop and phone receive status only.",
                    "Enable Gmail tools per bot under Bot Settings → Permissions (OFF by default).",
                }),
            BuildCloud(
                id: "calendar",
                name: "Google Calendar",
                category: "Google OAuth · service vault",
                readSummary: "List and search upcoming calendar events (calendar.readonly).",
                writeSummary: "Create, update, or delete events — approval-gated (full event details shown first).",
                defaultTools: new[] { "calendar_list", "calendar_search", "calendar_create", "calendar_update", "calendar_delete" },
                setupDoc: "docs/CALENDAR-SETUP.md",
                setupSteps: new[]
                {
                    "Reuse the same Google OAuth client with narrow Calendar scopes.",
                    "Tokens remain in the service vault and never reach client apps.",
                    "Enable Calendar tools per bot under Bot Settings → Permissions (OFF by default).",
                }),
            BuildCloud(
                id: "drive",
                name: "Google Drive",
                category: "Google OAuth · service vault",
                readSummary: "List, search, and read common documents (drive.readonly).",
                writeSummary: "Upload a file — approval-gated (filename and summary shown first).",
                defaultTools: new[] { "drive_list", "drive_search", "drive_read", "drive_upload" },
                setupDoc: "docs/DRIVE-SETUP.md",
                setupSteps: new[]
                {
                    "Reuse the same Google OAuth client with drive.readonly + drive.file scopes.",
                    "Tokens remain in the service vault and never reach client apps.",
                    "Enable Drive tools per bot under Bot Settings → Permissions (OFF by default).",
                }),
            BuildCloud(
                id: "slack",
                name: "Slack",
                category: "Slack Bot OAuth · service vault",
                readSummary: "List channels and read channel messages.",
                writeSummary: "Post a message — approval-gated (full channel and message text shown first).",
                defaultTools: new[] { "slack_channels", "slack_read", "slack_post" },
                setupDoc: "docs/SLACK-SETUP.md",
                setupSteps: new[]
                {
                    "Create a Slack app with minimal scopes and save the bot token in the service vault.",
                    "Slack tokens never leave the service vault.",
                    "Enable Slack tools per bot under Bot Settings → Permissions (OFF by default).",
                }),
            new ConnectorSummary(
                Id: "sms",
                Name: "Phone messages (SMS)",
                Category: "Android phone relay · Keystore-sealed",
                Status: smsStatus,
                StatusLine: smsLine,
                ReadSummary: "Read incoming SMS forwarded from your paired Android phone.",
                WriteSummary: "Send SMS — approval-gated (full recipient number and full SMS body shown before approval).",
                Tools: ToolsFor(byId, "sms", new[] { "sms_list", "sms_send" }),
                SetupDoc: "docs/PHONE-RELAY-SETUP.md",
                SetupSteps: new[]
                {
                    "Generate a 6-digit relay pairing code on your Android phone (Settings → Connectors) and enter it below.",
                    "Direct sideloaded APK supports full SMS read & approved send; Google Play builds stay blocked with alternatives.",
                    "Enable SMS tools per bot under Bot Settings → Permissions (OFF by default).",
                },
                BlockedReason: smsBlockedReason,
                Alternatives: smsAlternatives,
                IsPhoneRelay: true),
            new ConnectorSummary(
                Id: "calls",
                Name: "Phone calls",
                Category: "Android phone relay · ACTION_CALL",
                Status: callsStatus,
                StatusLine: callsLine,
                ReadSummary: "Log relay-placed calls (optional READ_CALL_LOG sync is requested separately on Android).",
                WriteSummary: "Place a call via ACTION_CALL — approval-gated (full number shown first). Your phone dials and you talk; no AI call-answering.",
                Tools: ToolsFor(byId, "calls", new[] { "call_place", "call_log" }),
                SetupDoc: "docs/PHONE-RELAY-SETUP.md",
                SetupSteps: new[]
                {
                    "Pair your Android phone with the 6-digit relay code below (credential sealed in Android Keystore).",
                    "Switch Phone calls relay ON on Android and grant CALL_PHONE (or choose system dialer ACTION_DIAL).",
                    "Enable Call tools per bot under Bot Settings → Permissions (OFF by default).",
                },
                BlockedReason: callsBlockedReason,
                Alternatives: callsAlternatives,
                IsPhoneRelay: true),
        };
    }

    private static ConnectorStatus ParseStatus(Dictionary<string, JsonElement> map, string id)
    {
        if (!map.TryGetValue(id, out var el)) return ConnectorStatus.NotConnected;
        var s = Str(el, "status");
        if (s.Equals("blocked", StringComparison.OrdinalIgnoreCase)) return ConnectorStatus.Blocked;
        if (s.Equals("connected", StringComparison.OrdinalIgnoreCase)) return ConnectorStatus.Connected;
        if (el.TryGetProperty("connected", out var c) && c.ValueKind == JsonValueKind.True) return ConnectorStatus.Connected;
        if (el.TryGetProperty("blocked", out var b) && b.ValueKind == JsonValueKind.True) return ConnectorStatus.Blocked;
        return ConnectorStatus.NotConnected;
    }

    private static string StatusNote(Dictionary<string, JsonElement> map, string id, string fallback)
    {
        if (!map.TryGetValue(id, out var el)) return fallback;
        var account = Str(el, "account");
        var summary = Str(el, "summary");
        var parts = new[] { account, summary }.Where(x => !string.IsNullOrWhiteSpace(x)).ToArray();
        return parts.Length > 0 ? string.Join(" · ", parts) : fallback;
    }

    private static string[] ToolsFor(Dictionary<string, JsonElement> map, string id, string[] defaults)
    {
        if (!map.TryGetValue(id, out var el) ||
            !el.TryGetProperty("tools", out var arr) ||
            arr.ValueKind != JsonValueKind.Array)
            return defaults;
        var list = arr.EnumerateArray()
            .Where(x => x.ValueKind == JsonValueKind.String)
            .Select(x => x.GetString() ?? "")
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .ToArray();
        return list.Length > 0 ? list : defaults;
    }

    private static IReadOnlyList<ConnectorAlternative> ParseAlternatives(
        Dictionary<string, JsonElement> map,
        string id,
        ConnectorAlternative[] defaults)
    {
        if (!map.TryGetValue(id, out var el) ||
            !el.TryGetProperty("alternatives", out var arr) ||
            arr.ValueKind != JsonValueKind.Array)
            return defaults;
        var list = new List<ConnectorAlternative>();
        foreach (var item in arr.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            var label = Str(item, "label");
            if (string.IsNullOrWhiteSpace(label)) continue;
            list.Add(new ConnectorAlternative(
                Id: Str(item, "id", $"alt-{list.Count + 1}"),
                Label: label,
                Detail: Str(item, "detail"),
                ActionKind: Str(item, "action_kind", "setup_guide")));
        }
        return list.Count > 0 ? list : defaults;
    }

    private static string Str(Dictionary<string, JsonElement> map, string id, string prop, string fallback = "") =>
        map.TryGetValue(id, out var el) ? Str(el, prop, fallback) : fallback;

    private static string Str(JsonElement el, string prop, string fallback = "") =>
        el.ValueKind == JsonValueKind.Object &&
        el.TryGetProperty(prop, out var v) &&
        v.ValueKind == JsonValueKind.String
            ? (v.GetString() ?? fallback)
            : fallback;
}

/// <summary>
/// Full, un-truncated preview of SMS recipient + complete body, or full phone number to call,
/// shown before owner approval (Security Requirement 3).
/// </summary>
public sealed record PhoneApprovalPreview(
    bool IsSms,
    bool IsCall,
    string Recipient,
    string FullBody,
    string HeaderNote)
{
    private static readonly Regex ToRx = new(@"(?im)^\s*(?:to|recipient|number|phone)\s*[:=]\s*(.+?)\s*$", RegexOptions.Compiled);
    private static readonly Regex BodyRx = new(@"(?is)\b(?:body|message|text)\s*[:=]\s*(.+)$", RegexOptions.Compiled);

    public static PhoneApprovalPreview? Parse(Approval approval)
    {
        var kind = (approval.Kind ?? "").ToLowerInvariant();
        var isSms = kind.Contains("sms") || kind.Contains("text_message");
        var isCall = kind.Contains("call") || kind.Contains("phone_call");
        if (!isSms && !isCall) return null;

        var action = approval.Action ?? "";
        var trimmed = action.Trim();
        var note = isSms
            ? "Check the full recipient number and complete SMS text before approving."
            : "Your phone will dial this exact number and you talk (no AI call-answering).";

        if (trimmed.StartsWith('{') && trimmed.EndsWith('}'))
        {
            try
            {
                using var doc = JsonDocument.Parse(trimmed);
                if (doc.RootElement.ValueKind == JsonValueKind.Object)
                {
                    var root = doc.RootElement;
                    var recipient = FirstString(root, "to", "number", "phone");
                    var body = FirstString(root, "body", "message", "text");
                    return new PhoneApprovalPreview(
                        IsSms: isSms,
                        IsCall: isCall,
                        Recipient: string.IsNullOrWhiteSpace(recipient) ? trimmed : recipient,
                        FullBody: body,
                        HeaderNote: note);
                }
            }
            catch (JsonException) { }
        }

        var toMatch = ToRx.Match(action);
        var parsedTo = toMatch.Success ? toMatch.Groups[1].Value.Trim() : (isCall ? trimmed : "");
        var bodyMatch = isSms ? BodyRx.Match(action) : Match.Empty;
        var parsedBody = isSms ? (bodyMatch.Success ? bodyMatch.Groups[1].Value.Trim() : action) : "";
        return new PhoneApprovalPreview(
            IsSms: isSms,
            IsCall: isCall,
            Recipient: string.IsNullOrWhiteSpace(parsedTo) ? trimmed : parsedTo,
            FullBody: parsedBody,
            HeaderNote: note);
    }

    private static string FirstString(JsonElement obj, params string[] keys)
    {
        foreach (var k in keys)
        {
            if (obj.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String)
            {
                var s = v.GetString();
                if (!string.IsNullOrWhiteSpace(s)) return s;
            }
        }
        return "";
    }
}

/// <summary>Redacts phone numbers, SMS message bodies, and bearer secrets from client logs (Security Requirement 4).</summary>
public static class ConnectorRedactor
{
    private static readonly Regex BearerRx = new(@"(?i)\bBearer\s+[A-Za-z0-9._~+/=-]+", RegexOptions.Compiled);
    private static readonly Regex JsonSecretFieldRx = new(
        @"(?i)""(to|from|number|phone|body|message|text|relay_token|token|access_token|refresh_token|bot_token)""\s*:\s*""(?:\\.|[^""\\])*""",
        RegexOptions.Compiled);
    private static readonly Regex PhoneRx = new(@"(?<!\w)(?:\+?\d[\d\s().-]{6,}\d)(?!\w)", RegexOptions.Compiled);
    private static readonly Regex BodyLabelRx = new(@"(?im)\b(body|message|text)\s*[:=]\s*[^\r\n]+", RegexOptions.Compiled);

    public static string Redact(string? input)
    {
        if (string.IsNullOrEmpty(input)) return "";
        var s = BearerRx.Replace(input, "Bearer [REDACTED]");
        s = JsonSecretFieldRx.Replace(s, "\"$1\":\"[REDACTED]\"");
        s = BodyLabelRx.Replace(s, "$1=[REDACTED]");
        s = PhoneRx.Replace(s, "[REDACTED_PHONE]");
        return s;
    }
}

/// <summary>Validates the 6-digit relay pairing code format per connectors-relay-contract.md.</summary>
public static class RelayPairingCodeValidator
{
    public static bool IsValid(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return false;
        var clean = code.Replace(" ", "").Trim();
        return clean.Length == 6 && clean.All(char.IsAsciiDigit);
    }

    public static string Normalize(string code) => code.Replace(" ", "").Trim();
}
