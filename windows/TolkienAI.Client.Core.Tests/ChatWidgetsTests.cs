using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

internal static class ChatWidgetsTests
{
    public static void Run(T t)
    {
        void check(bool ok, string name) => t.Check("widgets: " + name, ok);
        // 1. Buttons widget parses cleanly and strips fence from visible prose
        var msgButtons = "Pick the next step:\n```tolkien-widget\n{\"type\":\"buttons\",\"title\":\"Deploy target\",\"buttons\":[{\"label\":\"Staging\",\"value\":\"deploy staging\",\"style\":\"primary\"},{\"label\":\"Cancel\",\"style\":\"danger\"}]}\n```";
        var parsed = ChatWidgetParser.Parse(msgButtons, allowWidgets: true);
        check(parsed.DisplayText == "Pick the next step:", "buttons widget strips fence from prose");
        check(parsed.Widgets.Count == 1 && parsed.Widgets[0].Kind == ChatWidgetKind.Buttons, "buttons widget parsed");
        check(parsed.Widgets[0].Options.Count == 2 && parsed.Widgets[0].Options[0].Style == "primary" && parsed.Widgets[0].Options[1].Style == "danger", "buttons styles allowlisted");
        check(ChatWidgetParser.FormatButtonReply(parsed.Widgets[0], parsed.Widgets[0].Options[0]) == "Deploy target: deploy staging", "button reply formatted clearly");

        // 2. Owner messages NEVER parse widgets
        var ownerParsed = ChatWidgetParser.Parse(msgButtons, allowWidgets: false);
        check(ownerParsed.Widgets.Count == 0 && ownerParsed.DisplayText == msgButtons, "owner messages never parse widgets");

        // 3. Picker (single & multi)
        var msgPicker = "```widget\n{\"type\":\"picker\",\"title\":\"Environments\",\"multi\":true,\"options\":[\"Dev\",\"Staging\",\"Prod\"]}\n```";
        var pickerParsed = ChatWidgetParser.Parse(msgPicker, allowWidgets: true);
        check(pickerParsed.DisplayText == "", "widget-only message yields empty prose");
        check(pickerParsed.Widgets.Count == 1 && pickerParsed.Widgets[0].Kind == ChatWidgetKind.Picker && pickerParsed.Widgets[0].MultiSelect, "multi picker parsed");
        check(pickerParsed.Widgets[0].Options.Count == 3, "picker string options parsed");
        var pickerReply = ChatWidgetParser.FormatPickerReply(pickerParsed.Widgets[0], new[] { pickerParsed.Widgets[0].Options[0], pickerParsed.Widgets[0].Options[2] });
        check(pickerReply == "Environments: Dev, Prod", "picker reply joins selected options");

        // 4. Form with required validation & choice field
        var msgForm = "Need details:\n```tolkien-widget\n{\"type\":\"form\",\"title\":\"Release notes\",\"submitLabel\":\"Send notes\",\"fields\":[{\"id\":\"ver\",\"label\":\"Version\",\"required\":true,\"placeholder\":\"0.5.3\"},{\"id\":\"env\",\"label\":\"Channel\",\"type\":\"choice\",\"options\":[\"Beta\",\"Stable\"]},{\"id\":\"notes\",\"label\":\"Notes\",\"type\":\"multiline\"}]}\n```";
        var formParsed = ChatWidgetParser.Parse(msgForm, allowWidgets: true);
        check(formParsed.Widgets.Count == 1 && formParsed.Widgets[0].Kind == ChatWidgetKind.Form, "form widget parsed");
        check(formParsed.Widgets[0].Fields.Count == 3 && formParsed.Widgets[0].Fields[1].Kind == "choice", "form fields parsed");
        check(!ChatWidgetParser.TryFormatFormReply(formParsed.Widgets[0], new Dictionary<string, string> { ["ver"] = "   " }, out _, out var err) && err.Contains("Version"), "form enforces required fields");
        var okForm = ChatWidgetParser.TryFormatFormReply(formParsed.Widgets[0], new Dictionary<string, string>
        {
            ["ver"] = "0.5.3",
            ["env"] = "Beta",
            ["notes"] = "Ready to ship",
        }, out var formReply, out var formErr);
        check(okForm && formErr == "" && formReply.Contains("- Version: 0.5.3") && formReply.Contains("- Channel: Beta"), "form formats submitted values");

        // 5. Security: reject html, script, webview, iframe, exec, malformed JSON, oversized blocks
        var dangerous = "Safe text\n```tolkien-widget\n{\"type\":\"html\",\"html\":\"<script>alert(1)</script>\"}\n```\n```widget\n{\"type\":\"webview\",\"url\":\"https://evil.test\"}\n```\n```widget\n{broken json\n```";
        var safeParsed = ChatWidgetParser.Parse(dangerous, allowWidgets: true);
        check(safeParsed.Widgets.Count == 0, "dangerous and malformed widgets rejected silently");

        var huge = "```widget\n{\"type\":\"buttons\",\"buttons\":[{\"label\":\"" + new string('A', 20_000) + "\"}]}\n```";
        check(ChatWidgetParser.Parse(huge, allowWidgets: true).Widgets.Count == 0, "oversized widget block rejected");

        // 6. Security: strict count caps (max 3 widgets, max 8 options, max 6 fields) and control-char stripping
        var manyButtons = string.Join(",", Enumerable.Range(1, 15).Select(i => $"{{\"label\":\"Btn {i}\"}}"));
        var manyWidgets = string.Join(",", Enumerable.Range(1, 5).Select(i => $"{{\"type\":\"buttons\",\"title\":\"W{i}\\u0007\",\"buttons\":[{manyButtons}]}}"));
        var capped = ChatWidgetParser.Parse($"```tolkien-widget\n[{manyWidgets}]\n```", allowWidgets: true);
        check(capped.Widgets.Count == ChatWidgetParser.MaxWidgetsPerMessage, "max 3 widgets per message enforced");
        check(capped.Widgets[0].Options.Count == ChatWidgetParser.MaxOptionsPerWidget, "max 8 options per widget enforced");
        check(!capped.Widgets[0].Title.Contains('\u0007'), "control characters stripped from widget text");

        var manyFields = string.Join(",", Enumerable.Range(1, 10).Select(i => $"{{\"label\":\"Field {i}\"}}"));
        var cappedForm = ChatWidgetParser.Parse($"```widget\n{{\"type\":\"form\",\"fields\":[{manyFields}]}}\n```", allowWidgets: true);
        check(cappedForm.Widgets.Count == 1 && cappedForm.Widgets[0].Fields.Count == ChatWidgetParser.MaxFieldsPerForm, "max 6 fields per form enforced");
    }
}
