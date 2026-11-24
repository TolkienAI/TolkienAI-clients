using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

internal static class CredentialCardTests
{
    public static void Run(T t)
    {
        var msg = "I need your Stripe API key to run the invoice check.\n```tolkien-widget\n" +
                  """{"type":"credential_request","id":"cred-1","title":"Stripe API key","bot_name":"Ada","purpose":"Read invoice status from Stripe","secret_name":"STRIPE_API_KEY","label":"API key","placeholder":"sk_live_...","submit_label":"Save to vault"}""" +
                  "\n```";

        var parsed = ChatWidgetParser.Parse(msg, allowWidgets: true);
        t.Check("cred card: parses credential_request widget from assistant message",
            parsed.Widgets.Count == 1 && parsed.Widgets[0].Kind == ChatWidgetKind.CredentialRequest);
        var w = parsed.Widgets[0];
        t.Check("cred card: preserves asking bot name and purpose",
            w.BotName == "Ada" && w.Purpose.Contains("invoice status", StringComparison.OrdinalIgnoreCase));
        t.Check("cred card: sanitizes secret key name", w.SecretKeyName == "STRIPE_API_KEY");
        t.Check("cred card: owner messages never parse credential_request widgets",
            ChatWidgetParser.Parse(msg, allowWidgets: false).Widgets.Count == 0);

        // Secret must NEVER appear in any reply or ToString
        const string fakeSecret = "sk_test_SUPER_SECRET_99999";
        var savedVault = ChatWidgetParser.FormatCredentialSavedReply(w, storedInVault: true);
        var savedLocal = ChatWidgetParser.FormatCredentialSavedReply(w, storedInVault: false);
        var declined = ChatWidgetParser.FormatCredentialDeclinedReply(w);
        t.Check("cred card: vault confirmation is secret-free and names key",
            savedVault.Contains("STRIPE_API_KEY") && !savedVault.Contains(fakeSecret));
        t.Check("cred card: local secure store confirmation is secret-free",
            savedLocal.Contains("STRIPE_API_KEY") && !savedLocal.Contains(fakeSecret));
        t.Check("cred card: decline reply is secret-free",
            declined.Contains("Declined", StringComparison.OrdinalIgnoreCase) && !declined.Contains(fakeSecret));

        // Verify bad secret key characters are stripped
        var dirtyKey = ChatWidgetParser.SanitizeSecretKeyName("my key; rm -rf /");
        t.Check("cred card: secret key sanitizer strips unsafe characters",
            !dirtyKey.Contains(';') && !dirtyKey.Contains('/') && !dirtyKey.Contains(' '), dirtyKey);
    }
}
