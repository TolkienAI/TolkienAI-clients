using System.Text.Json;
using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

/// <summary>Tests for Checklist §1: In-app connector sign-in, URL guard, secure store contract, and API endpoints.</summary>
public static class ConnectorAuthTests
{
    public static async Task RunAsync(T t)
    {
        // 1. URL guard rejects unsafe schemes / public HTTP / credentials in URL
        t.Equal("connector auth: accepts https OAuth URL", true, ConnectorSignInGuard.IsSafeAuthUrl("https://accounts.google.com/o/oauth2/v2/auth?client_id=123"));
        t.Equal("connector auth: accepts tailnet http OAuth start", true, ConnectorSignInGuard.IsSafeAuthUrl("http://100.88.1.2:8787/oauth/start"));
        t.Equal("connector auth: rejects javascript URI", false, ConnectorSignInGuard.IsSafeAuthUrl("javascript:alert(1)"));
        t.Equal("connector auth: rejects file URI", false, ConnectorSignInGuard.IsSafeAuthUrl("file:///C:/Windows/win.ini"));
        t.Equal("connector auth: rejects data URI", false, ConnectorSignInGuard.IsSafeAuthUrl("data:text/html,<h1>hi</h1>"));
        t.Equal("connector auth: rejects plain public http", false, ConnectorSignInGuard.IsSafeAuthUrl("http://example.com/auth"));
        t.Equal("connector auth: rejects embedded userinfo", false, ConnectorSignInGuard.IsSafeAuthUrl("https://user:pass@accounts.google.com/auth"));
        t.Equal("connector auth: rejects loopback unless allowed", false, ConnectorSignInGuard.IsSafeAuthUrl("http://127.0.0.1:8787/auth"));
        t.Equal("connector auth: allows loopback when flag true", true, ConnectorSignInGuard.IsSafeAuthUrl("http://127.0.0.1:8787/auth", allowLoopback: true));

        // 2. Secure store contract & redaction
        var secretStore = new InMemoryConnectorSecretStore();
        var sec = new ConnectorSecret("gmail", "alice@example.com", "super-secret-oauth-token-xyz");
        t.Check("connector secret ToString never prints secret", !sec.ToString().Contains("super-secret-oauth-token-xyz"));
        secretStore.Save(sec);
        t.Equal("connector secret HasSecret true", true, secretStore.HasSecret("gmail"));
        t.Equal("connector secret round-trips", "super-secret-oauth-token-xyz", secretStore.Load("gmail")?.Secret);
        secretStore.Clear("gmail");
        t.Equal("connector secret cleared", false, secretStore.HasSecret("gmail"));

        // 3. API wire flow: start -> poll -> complete -> disconnect
        var canned = new Canned()
            .On("POST /api/v1/connectors/gmail/auth/start", 200, """
                {"ok":true,"connector_id":"gmail","flow":"browser","auth_url":"https://accounts.google.com/o/oauth2/auth","state":"st-1","expires_in":300}
                """)
            .On("GET /api/v1/connectors/gmail/auth/poll", 200, """
                {"ok":true,"connector_id":"gmail","status":"pending","message":"Waiting for browser consent."}
                """)
            .On("POST /api/v1/connectors/gmail/auth/complete", 200, """
                {"ok":true,"connector_id":"gmail","status":"connected","account":"alice@example.com","scopes":["gmail.readonly"],"client_token":"tok-sealed-123"}
                """)
            .On("DELETE /api/v1/connectors/gmail/auth", 200, """{"ok":true}""")
            .On("DELETE /api/v1/connectors/slack/auth", 404, """{"ok":false,"error":"No such page or endpoint.","code":"not_found"}""");

        using var api = new ApiClient("http://100.64.0.1:8787", canned);
        var start = await api.StartConnectorSignInAsync("tok", "gmail");
        t.Equal("connector auth: start url", "https://accounts.google.com/o/oauth2/auth", start.LaunchUrl);
        t.Equal("connector auth: start state", "st-1", start.State);

        var poll = await api.PollConnectorSignInAsync("tok", "gmail", "st-1");
        t.Equal("connector auth: poll pending", true, poll.IsPending);

        var done = await api.CompleteConnectorSignInAsync("tok", "gmail", "st-1", "code-999");
        t.Equal("connector auth: complete connected", true, done.IsConnected);
        t.Equal("connector auth: account parsed", "alice@example.com", done.Account);
        t.Check("connector auth result ToString never leaks token", !done.ToString().Contains("tok-sealed-123"));

        var discOk = await api.DisconnectConnectorAsync("tok", "gmail");
        t.Equal("connector auth: disconnect returns true on 200", true, discOk);
        var discOld = await api.DisconnectConnectorAsync("tok", "slack");
        t.Equal("connector auth: disconnect degrades on 404", false, discOld);
    }
}
