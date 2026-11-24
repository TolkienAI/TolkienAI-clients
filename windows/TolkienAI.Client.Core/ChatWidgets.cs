using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TolkienAI.Client;

public enum ChatWidgetKind
{
    Buttons,
    Picker,
    Form,
    CredentialRequest,
    SignInHandoff,
}

public sealed record ChatWidgetOption(
    string Id,
    string Label,
    string Value,
    string Style = "secondary");

public sealed record ChatWidgetField(
    string Id,
    string Label,
    string Kind = "text",
    string Placeholder = "",
    bool Required = false,
    IReadOnlyList<string>? Options = null,
    string DefaultValue = "");

public sealed record ChatWidget(
    string Id,
    ChatWidgetKind Kind,
    string Title,
    string Description,
    IReadOnlyList<ChatWidgetOption> Options,
    bool MultiSelect,
    IReadOnlyList<ChatWidgetField> Fields,
    string SubmitLabel,
    string BotName = "",
    string Purpose = "",
    string SecretKeyName = "",
    string ProviderId = "",
    string FieldLabel = "",
    string Placeholder = "",
    string CancelLabel = "",
    string ServiceName = "",
    string ActionUrl = "");

public sealed record ParsedChatWidgets(
    string DisplayText,
    IReadOnlyList<ChatWidget> Widgets);

/// <summary>
/// Strict, safe parser and reply formatter for native interactive chat widgets.
/// Only native buttons, pickers, forms, and secure credential request cards are accepted;
/// HTML, script, WebView, URLs, or unknown widget types are rejected. No actions ever auto-fire.
/// </summary>
public static class ChatWidgetParser
{
    public const int MaxWidgetsPerMessage = 3;
    public const int MaxOptionsPerWidget = 8;
    public const int MaxFieldsPerForm = 6;
    public const int MaxBlockBytes = 16 * 1024;
    public const int MaxTitleLength = 120;
    public const int MaxDescriptionLength = 240;
    public const int MaxLabelLength = 80;
    public const int MaxValueLength = 200;
    public const int MaxPlaceholderLength = 120;
    public const int MaxSubmitLabelLength = 40;
    public const int MaxUserInputLength = 500;
    public const int MaxSecretKeyLength = 64;

    private static readonly Regex FencePattern = new(
        @"```[ \t]*(?:tolkien-widget|widget)[ \t]*\r?\n([\s\S]*?)\r?\n?```",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly HashSet<string> AllowedStyles = new(StringComparer.OrdinalIgnoreCase)
    {
        "primary", "secondary", "danger",
    };

    private static readonly HashSet<string> AllowedFieldKinds = new(StringComparer.OrdinalIgnoreCase)
    {
        "text", "multiline", "choice",
    };

    /// <summary>
    /// Extracts safe native widgets from an assistant message.
    /// Owner messages must pass <paramref name="allowWidgets"/> = false so user prose is never interpreted as widgets.
    /// </summary>
    public static ParsedChatWidgets Parse(string? text, bool allowWidgets = true)
    {
        var raw = text ?? "";
        if (!allowWidgets || raw.Length == 0 || !raw.Contains("```", StringComparison.Ordinal))
            return new ParsedChatWidgets(raw, Array.Empty<ChatWidget>());

        var widgets = new List<ChatWidget>();
        var sb = new StringBuilder(raw.Length);
        var lastIndex = 0;

        foreach (Match match in FencePattern.Matches(raw))
        {
            sb.Append(raw, lastIndex, match.Index - lastIndex);
            var body = match.Groups[1].Value.Trim();
            var parsed = TryParseBlock(body, widgets.Count);
            if (parsed.Count > 0)
            {
                foreach (var w in parsed)
                {
                    if (widgets.Count >= MaxWidgetsPerMessage) break;
                    widgets.Add(w);
                }
            }
            else
            {
                // Keep unrecognized or malformed blocks untouched as harmless plain text.
                sb.Append(match.Value);
            }
            lastIndex = match.Index + match.Length;
        }

        if (widgets.Count == 0)
            return new ParsedChatWidgets(raw, Array.Empty<ChatWidget>());

        sb.Append(raw, lastIndex, raw.Length - lastIndex);
        var cleaned = Regex.Replace(sb.ToString(), @"\n{3,}", "\n\n").Trim();
        return new ParsedChatWidgets(cleaned, widgets);
    }

    private static List<ChatWidget> TryParseBlock(string json, int existingCount)
    {
        var list = new List<ChatWidget>();
        if (string.IsNullOrWhiteSpace(json) || Encoding.UTF8.GetByteCount(json) > MaxBlockBytes)
            return list;

        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                MaxDepth = 12,
                CommentHandling = JsonCommentHandling.Disallow,
                AllowTrailingCommas = true,
            });

            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Array)
            {
                foreach (var el in root.EnumerateArray())
                {
                    if (existingCount + list.Count >= MaxWidgetsPerMessage) break;
                    if (TryParseWidget(el, existingCount + list.Count) is { } w) list.Add(w);
                }
            }
            else if (root.ValueKind == JsonValueKind.Object)
            {
                if (root.TryGetProperty("widgets", out var arr) && arr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var el in arr.EnumerateArray())
                    {
                        if (existingCount + list.Count >= MaxWidgetsPerMessage) break;
                        if (TryParseWidget(el, existingCount + list.Count) is { } w) list.Add(w);
                    }
                }
                else if (TryParseWidget(root, existingCount) is { } single)
                {
                    list.Add(single);
                }
            }
        }
        catch (JsonException)
        {
            return new List<ChatWidget>();
        }
        catch (ArgumentException)
        {
            return new List<ChatWidget>();
        }

        return list;
    }

    private static ChatWidget? TryParseWidget(JsonElement el, int index)
    {
        if (el.ValueKind != JsonValueKind.Object) return null;

        var typeRaw = GetString(el, "type", "kind").ToLowerInvariant();
        ChatWidgetKind kind;
        switch (typeRaw)
        {
            case "buttons":
            case "button":
            case "actions":
                kind = ChatWidgetKind.Buttons;
                break;
            case "picker":
            case "select":
            case "choices":
                kind = ChatWidgetKind.Picker;
                break;
            case "form":
                kind = ChatWidgetKind.Form;
                break;
            case "credential_request":
            case "credential":
            case "secret_request":
                kind = ChatWidgetKind.CredentialRequest;
                break;
            case "sign_in_handoff":
            case "signin_handoff":
            case "sign_in":
            case "request_sign_in":
                kind = ChatWidgetKind.SignInHandoff;
                break;
            default:
                // Reject html, script, webview, iframe, link, exec, and all unknown types.
                return null;
        }

        var id = CleanSingleLine(GetString(el, "id"), 48);
        if (id.Length == 0) id = $"w{index + 1}";
        var title = CleanSingleLine(GetString(el, "title", "label", "prompt"), MaxTitleLength);
        var description = CleanMultiLine(GetString(el, "description", "subtitle", "help"), MaxDescriptionLength);
        var submitLabel = CleanSingleLine(GetString(el, "submit_label", "submitLabel", "confirm_label", "confirmLabel"), MaxSubmitLabelLength);

        if (kind == ChatWidgetKind.Buttons)
        {
            var options = ParseOptions(el, "buttons", "options", "actions", "items");
            if (options.Count == 0) return null;
            return new ChatWidget(id, kind, title, description, options, false, Array.Empty<ChatWidgetField>(), "");
        }

        if (kind == ChatWidgetKind.Picker)
        {
            var options = ParseOptions(el, "options", "choices", "items");
            if (options.Count == 0) return null;
            var multi = GetBool(el, "multi", "multi_select", "multiSelect", "multiple");
            if (submitLabel.Length == 0) submitLabel = multi ? "Send selection" : "Confirm";
            return new ChatWidget(id, kind, title, description, options, multi, Array.Empty<ChatWidgetField>(), submitLabel);
        }

        if (kind == ChatWidgetKind.CredentialRequest)
        {
            var botName = CleanSingleLine(GetString(el, "bot_name", "botName", "bot", "requester"), MaxLabelLength);
            var purpose = CleanMultiLine(GetString(el, "purpose", "reason", "why", "description"), MaxDescriptionLength);
            var secretRaw = GetString(el, "secret_name", "secretName", "key_name", "keyName", "name", "provider", "id");
            var secretKey = SanitizeSecretKeyName(secretRaw);
            if (secretKey.Length == 0) return null;
            var providerId = SanitizeSecretKeyName(GetString(el, "provider_id", "providerId", "provider")).ToLowerInvariant();
            var fieldLabel = CleanSingleLine(GetString(el, "field_label", "fieldLabel", "label"), MaxLabelLength);
            if (fieldLabel.Length == 0) fieldLabel = "Secret or API key";
            var placeholder = CleanSingleLine(GetString(el, "placeholder", "hint"), MaxPlaceholderLength);
            if (placeholder.Length == 0) placeholder = "Enter secret (never shown in chat)";
            var cancelLabel = CleanSingleLine(GetString(el, "cancel_label", "cancelLabel", "decline_label"), MaxSubmitLabelLength);
            if (cancelLabel.Length == 0) cancelLabel = "Decline";
            if (submitLabel.Length == 0) submitLabel = "Save securely";
            if (title.Length == 0) title = $"Save credential ({secretKey})";

            return new ChatWidget(
                id,
                kind,
                title,
                description,
                Array.Empty<ChatWidgetOption>(),
                false,
                Array.Empty<ChatWidgetField>(),
                submitLabel,
                BotName: botName,
                Purpose: purpose,
                SecretKeyName: secretKey,
                ProviderId: providerId,
                FieldLabel: fieldLabel,
                Placeholder: placeholder,
                CancelLabel: cancelLabel);
        }

        if (kind == ChatWidgetKind.SignInHandoff)
        {
            var botName = CleanSingleLine(GetString(el, "bot_name", "botName", "bot", "requester"), MaxLabelLength);
            var service = CleanSingleLine(GetString(el, "service", "service_name", "serviceName", "site", "provider"), MaxLabelLength);
            if (service.Length == 0) service = title;
            if (service.Length == 0) return null;
            var purpose = CleanMultiLine(GetString(el, "purpose", "reason", "why", "instructions", "description"), MaxDescriptionLength);
            var rawUrl = GetString(el, "url", "sign_in_url", "signInUrl", "action_url", "actionUrl").Trim();
            var safeUrl = ConnectorSignInGuard.IsSafeAuthUrl(rawUrl, allowLoopback: false) ? rawUrl : "";
            var cancelLabel = CleanSingleLine(GetString(el, "cancel_label", "cancelLabel"), MaxSubmitLabelLength);
            if (cancelLabel.Length == 0) cancelLabel = "Cancel";
            if (submitLabel.Length == 0) submitLabel = "I signed in";
            if (title.Length == 0) title = $"Sign in to {service}";

            // Text-only handoff card: never parses or renders input/password/code fields.
            return new ChatWidget(
                id,
                kind,
                title,
                description,
                Array.Empty<ChatWidgetOption>(),
                false,
                Array.Empty<ChatWidgetField>(),
                submitLabel,
                BotName: botName,
                Purpose: purpose,
                CancelLabel: cancelLabel,
                ServiceName: service,
                ActionUrl: safeUrl);
        }

        var fields = ParseFields(el);
        if (fields.Count == 0) return null;
        if (submitLabel.Length == 0) submitLabel = "Submit";
        return new ChatWidget(id, kind, title, description, Array.Empty<ChatWidgetOption>(), false, fields, submitLabel);
    }

    /// <summary>
    /// Restricts secret key names to safe ASCII letters, digits, underscores, and hyphens.
    /// </summary>
    public static string SanitizeSecretKeyName(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        var sb = new StringBuilder(Math.Min(raw.Length, MaxSecretKeyLength));
        foreach (var ch in raw.Trim())
        {
            if (char.IsAsciiLetterOrDigit(ch) || ch == '_' || ch == '-')
            {
                sb.Append(ch);
                if (sb.Length >= MaxSecretKeyLength) break;
            }
        }
        return sb.ToString().Trim('_', '-');
    }

    /// <summary>
    /// Secret-free confirmation message sent to chat after saving a credential directly to the vault or OS secure store.
    /// The secret value itself is NEVER passed here and NEVER appears in chat history.
    /// </summary>
    public static string FormatCredentialSavedReply(ChatWidget widget, bool storedInVault)
    {
        var key = SanitizeSecretKeyName(widget.SecretKeyName);
        if (key.Length == 0) key = "credential";
        var where = storedInVault ? "your TolkienAI vault" : "this device's secure store";
        return $"Saved {key} securely in {where}. You can continue.";
    }

    /// <summary>
    /// Secret-free decline reply sent to chat when the owner declines a credential request.
    /// </summary>
    /// <summary>
    /// Plain-text confirmation after the owner signs in on the external site themselves. No secret is ever transmitted.
    /// </summary>
    public static string FormatSignInConfirmedReply(ChatWidget widget)
    {
        var service = CleanSingleLine(widget.ServiceName, MaxLabelLength);
        return service.Length == 0
            ? "Done — sign-in completed. You can continue."
            : $"Done — signed in to {service}. You can continue.";
    }

    public static string FormatSignInCancelledReply(ChatWidget widget)
    {
        var service = CleanSingleLine(widget.ServiceName, MaxLabelLength);
        return service.Length == 0
            ? "Cancelled sign-in."
            : $"Cancelled sign-in for {service}.";
    }

    public static string FormatCredentialDeclinedReply(ChatWidget widget)
    {
        var key = SanitizeSecretKeyName(widget.SecretKeyName);
        return key.Length == 0
            ? "Declined credential request. Nothing was saved."
            : $"Declined credential request for {key}. Nothing was saved.";
    }

    private static List<ChatWidgetOption> ParseOptions(JsonElement obj, params string[] keys)
    {
        var result = new List<ChatWidgetOption>();
        JsonElement arr = default;
        var found = false;
        foreach (var k in keys)
        {
            if (obj.TryGetProperty(k, out var candidate) && candidate.ValueKind == JsonValueKind.Array)
            {
                arr = candidate;
                found = true;
                break;
            }
        }
        if (!found) return result;

        var idx = 0;
        foreach (var item in arr.EnumerateArray())
        {
            if (result.Count >= MaxOptionsPerWidget) break;
            idx++;
            if (item.ValueKind == JsonValueKind.String)
            {
                var label = CleanSingleLine(item.GetString() ?? "", MaxLabelLength);
                if (label.Length == 0) continue;
                result.Add(new ChatWidgetOption($"o{idx}", label, label));
            }
            else if (item.ValueKind == JsonValueKind.Object)
            {
                var label = CleanSingleLine(GetString(item, "label", "title", "text"), MaxLabelLength);
                if (label.Length == 0) continue;
                var value = CleanSingleLine(GetString(item, "value", "reply", "payload"), MaxValueLength);
                if (value.Length == 0) value = label;
                var id = CleanSingleLine(GetString(item, "id"), 48);
                if (id.Length == 0) id = $"o{idx}";
                var styleRaw = CleanSingleLine(GetString(item, "style", "tone", "variant"), 16).ToLowerInvariant();
                var style = AllowedStyles.Contains(styleRaw) ? styleRaw : "secondary";
                result.Add(new ChatWidgetOption(id, label, value, style));
            }
        }
        return result;
    }

    private static List<ChatWidgetField> ParseFields(JsonElement obj)
    {
        var result = new List<ChatWidgetField>();
        if (!obj.TryGetProperty("fields", out var arr) || arr.ValueKind != JsonValueKind.Array)
            return result;

        var idx = 0;
        foreach (var item in arr.EnumerateArray())
        {
            if (result.Count >= MaxFieldsPerForm) break;
            if (item.ValueKind != JsonValueKind.Object) continue;
            idx++;
            var label = CleanSingleLine(GetString(item, "label", "title", "name"), MaxLabelLength);
            if (label.Length == 0) continue;
            var id = CleanSingleLine(GetString(item, "id", "name"), 48);
            if (id.Length == 0) id = $"f{idx}";
            var kindRaw = CleanSingleLine(GetString(item, "type", "kind"), 16).ToLowerInvariant();
            if (kindRaw == "select") kindRaw = "choice";
            if (kindRaw == "textarea") kindRaw = "multiline";
            var kind = AllowedFieldKinds.Contains(kindRaw) ? kindRaw : "text";
            var placeholder = CleanSingleLine(GetString(item, "placeholder", "hint"), MaxPlaceholderLength);
            var required = GetBool(item, "required");
            var def = CleanSingleLine(GetString(item, "default", "default_value", "defaultValue", "value"), MaxValueLength);

            List<string>? options = null;
            if (kind == "choice")
            {
                options = new List<string>();
                if (item.TryGetProperty("options", out var optArr) && optArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var opt in optArr.EnumerateArray())
                    {
                        if (options.Count >= MaxOptionsPerWidget) break;
                        var text = opt.ValueKind == JsonValueKind.String
                            ? CleanSingleLine(opt.GetString() ?? "", MaxLabelLength)
                            : opt.ValueKind == JsonValueKind.Object
                                ? CleanSingleLine(GetString(opt, "label", "value"), MaxLabelLength)
                                : "";
                        if (text.Length > 0 && !options.Contains(text, StringComparer.Ordinal))
                            options.Add(text);
                    }
                }
                if (options.Count == 0) kind = "text";
            }

            result.Add(new ChatWidgetField(id, label, kind, placeholder, required, options, def));
        }
        return result;
    }

    public static string FormatButtonReply(ChatWidget widget, ChatWidgetOption option)
    {
        var value = CleanSingleLine(string.IsNullOrWhiteSpace(option.Value) ? option.Label : option.Value, MaxValueLength);
        return string.IsNullOrWhiteSpace(widget.Title)
            ? value
            : $"{widget.Title}: {value}";
    }

    public static string FormatPickerReply(ChatWidget widget, IReadOnlyList<ChatWidgetOption> selected)
    {
        var values = selected
            .Select(o => CleanSingleLine(string.IsNullOrWhiteSpace(o.Value) ? o.Label : o.Value, MaxValueLength))
            .Where(v => v.Length > 0)
            .ToList();
        if (values.Count == 0) return "";
        var joined = string.Join(", ", values);
        return string.IsNullOrWhiteSpace(widget.Title)
            ? joined
            : $"{widget.Title}: {joined}";
    }

    public static bool TryFormatFormReply(
        ChatWidget widget,
        IReadOnlyDictionary<string, string> values,
        out string reply,
        out string error)
    {
        var lines = new List<string>();
        if (!string.IsNullOrWhiteSpace(widget.Title))
            lines.Add(widget.Title + ":");

        foreach (var field in widget.Fields)
        {
            values.TryGetValue(field.Id, out var raw);
            var cleaned = field.Kind == "multiline"
                ? CleanMultiLine(raw ?? "", MaxUserInputLength)
                : CleanSingleLine(raw ?? "", MaxUserInputLength);
            if (field.Required && cleaned.Length == 0)
            {
                reply = "";
                error = $"Please fill in \"{field.Label}\".";
                return false;
            }
            if (cleaned.Length > 0)
                lines.Add($"- {field.Label}: {cleaned}");
        }

        if (lines.Count == 0 || (lines.Count == 1 && !string.IsNullOrWhiteSpace(widget.Title)))
        {
            reply = "";
            error = "Please enter at least one value before submitting.";
            return false;
        }

        reply = string.Join("\n", lines);
        error = "";
        return true;
    }

    public static string CleanSingleLine(string s, int maxLen)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var sb = new StringBuilder(Math.Min(s.Length, maxLen));
        foreach (var ch in s)
        {
            if (ch == '\r' || ch == '\n' || ch == '\t') sb.Append(' ');
            else if (!char.IsControl(ch)) sb.Append(ch);
            if (sb.Length >= maxLen) break;
        }
        return sb.ToString().Trim();
    }

    public static string CleanMultiLine(string s, int maxLen)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var sb = new StringBuilder(Math.Min(s.Length, maxLen));
        foreach (var ch in s)
        {
            if (ch == '\r') continue;
            if (ch == '\n' || ch == '\t' || !char.IsControl(ch)) sb.Append(ch);
            if (sb.Length >= maxLen) break;
        }
        return sb.ToString().Trim();
    }

    private static string GetString(JsonElement obj, params string[] keys)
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

    private static bool GetBool(JsonElement obj, params string[] keys)
    {
        foreach (var k in keys)
        {
            if (obj.TryGetProperty(k, out var v))
            {
                if (v.ValueKind == JsonValueKind.True) return true;
                if (v.ValueKind == JsonValueKind.False) return false;
            }
        }
        return false;
    }
}
