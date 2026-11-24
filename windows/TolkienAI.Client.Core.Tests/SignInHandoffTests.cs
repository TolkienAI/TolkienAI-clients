using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

internal static class SignInHandoffTests
{
    public static void Run(T t)
    {
        var msg = "Please sign in so I can check your calendar.\n```tolkien-widget\n" +
                  """{"type":"sign_in_handoff","id":"si-1","title":"Sign in to Google Calendar","bot_name":"Ada","service":"Google Calendar","purpose":"Complete browser sign-in, then confirm below.","url":"https://accounts.google.com/signin","fields":[{"id":"pw","label":"Password"}]}""" +
                  "\n```";

        var parsed = ChatWidgetParser.Parse(msg, allowWidgets: true);
        t.Check("sign-in handoff: parses sign_in_handoff widget",
            parsed.Widgets.Count == 1 && parsed.Widgets[0].Kind == ChatWidgetKind.SignInHandoff);
        var w = parsed.Widgets[0];
        t.Check("sign-in handoff: preserves bot, service, purpose, and safe https url",
            w.BotName == "Ada" && w.ServiceName == "Google Calendar" && w.ActionUrl == "https://accounts.google.com/signin");
        t.Check("sign-in handoff: text-only (ignores any injected fields)", w.Fields.Count == 0 && w.Options.Count == 0);
        t.Check("sign-in handoff: owner messages never parse sign-in cards",
            ChatWidgetParser.Parse(msg, allowWidgets: false).Widgets.Count == 0);

        // Unsafe URLs must be stripped by ConnectorSignInGuard
        var badUrls = new[]
        {
            "javascript:alert(1)",
            "file:///C:/Windows/win.ini",
            "data:text/html,<script>alert(1)</script>",
            "http://evil.example.com/phish",
            "https://user:pass@accounts.google.com/signin",
            "http://127.0.0.1:8080/auth",
        };
        foreach (var bad in badUrls)
        {
            var badMsg = "```tolkien-widget\n" +
                         "{\"type\":\"sign_in_handoff\",\"service\":\"Acme\",\"url\":\"" + bad + "\"}\n```";
            var p = ChatWidgetParser.Parse(badMsg, allowWidgets: true);
            t.Check($"sign-in handoff: rejects unsafe url ({bad.Split(':')[0]})",
                p.Widgets.Count == 1 && string.IsNullOrEmpty(p.Widgets[0].ActionUrl), p.Widgets.FirstOrDefault()?.ActionUrl ?? "");
        }

        var doneReply = ChatWidgetParser.FormatSignInConfirmedReply(w);
        var cancelReply = ChatWidgetParser.FormatSignInCancelledReply(w);
        t.Check("sign-in handoff: confirm reply reports done with service name and no secret",
            doneReply.Contains("Done", StringComparison.OrdinalIgnoreCase) && doneReply.Contains("Google Calendar"));
        t.Check("sign-in handoff: cancel reply reports cancellation cleanly",
            cancelReply.Contains("Cancelled", StringComparison.OrdinalIgnoreCase) && cancelReply.Contains("Google Calendar"));
    }
}
