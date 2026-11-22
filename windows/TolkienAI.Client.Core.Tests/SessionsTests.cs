using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

/// <summary>
/// Sessions on the client side: close / reopen / delete a thread, and the Closed view's filter.
/// MOCK DATA — these JSON bodies imitate the shapes in docs/SESSIONS-API-ASSUMED.md, which is NOT CONFIRMED
/// against a running service.
/// </summary>
public static class SessionsTests
{
    private const string MinimalBot = """
        {"id":"wren","name":"Wren","role":"drafts blog posts","is_chief":false,"group":"",
         "avatar":{"color":"#d98c5f","glyph":"W"},"status":"idle","brain":null,"brain_effective":"gemini","brain_kind":"standard",
         "tools":[],"last_activity":null,"thread_count":1}
        """;
    private const string SessionsList = """
        {"ok":true,"sessions":[
          {"id":"crew-wren-t-1","bot_id":"wren","bot_name":"Wren","title":"draft the post","status":"closed",
           "closed":true,"closed_at":"2026-11-20T09:00:00-0800","updated_at":"2026-11-19T09:00:00-0800","task_count":3,"preview":"Here it is."},
          {"id":"crew-ada-t-1","bot_id":"ada","bot_name":"Ada","title":"fix the build","status":"closed",
           "closed":true,"updated_at":"2026-11-18T09:00:00-0800","task_count":1},
          {"id":"crew-wren-t-2","bot_id":"wren","bot_name":"Wren","title":"still open","status":"queued",
           "closed":false,"updated_at":"2026-11-21T09:00:00-0800","task_count":1}]}
        """;

    public static async Task RunAsync(T t)
    {
        Console.WriteLine("--- sessions: close / reopen / delete a thread (mock replies, canned)");
        var canned = new Canned()
            .On("GET /api/v1/sessions", 200, SessionsList)
            .On("POST /api/v1/sessions/crew-wren-t-1/close", 200,
                """{"ok":true,"session":{"id":"crew-wren-t-1","bot_id":"wren","bot_name":"Wren","title":"draft the post","status":"closed","closed":true,"task_count":3}}""")
            .On("POST /api/v1/sessions/crew-wren-t-1/reopen", 200,
                """{"ok":true,"session":{"id":"crew-wren-t-1","bot_id":"wren","bot_name":"Wren","title":"draft the post","status":"queued","closed":false,"task_count":3}}""")
            .On("DELETE /api/v1/sessions/crew-wren-t-1", 200, """{"ok":true}""")
            .On("DELETE /api/v1/sessions/crew-wren-t-2", 200, """{"ok":true}""")
            .On("GET /api/v1/bots/wren", 200, $$"""{"ok":true,"bot":{{MinimalBot}},"tasks":[],"threads":[]}""");
        using var api = new ApiClient("https://example.ts.net:8443", canned);

        var all = await api.SessionsAsync("T", includeClosed: true);
        t.Equal("GET /sessions sends include_closed and the bearer token", ("/api/v1/sessions?include_closed=true", "Bearer T"), (canned.Seen[^1].PathAndQuery, canned.Seen[^1].Auth));
        t.Equal("the list holds every bot's sessions", 3, all.Count);
        t.Equal("a session: bot, title, closed, task count", ("wren", "draft the post", true, 3), (all[0].BotId, all[0].Title, all[0].Closed, all[0].TaskCount));
        t.Check("closed without closed_at still parses (falls back to updated_at)", all[1].ClosedAt is null && all[1].Closed);
        await api.SessionsAsync("T");
        t.Equal("…and defaults to not including closed ones", "/api/v1/sessions?include_closed=false", canned.Seen[^1].PathAndQuery);

        var closed = await api.CloseSessionAsync("T", "crew-wren-t-1");
        t.Equal("close is a POST with an empty body", ("POST", "{}"), (canned.Seen[^1].Method, canned.Seen[^1].Body));
        t.Equal("…and reads the session back, closed", ("crew-wren-t-1", true), (closed.Id, closed.Closed));

        var reopened = await api.ReopenSessionAsync("T", "crew-wren-t-1");
        t.Equal("reopen is a POST, and reads the session back, open", ("POST", false), (canned.Seen[^1].Method, reopened.Closed));

        await api.DeleteSessionAsync("T", "crew-wren-t-1");
        t.Equal("delete is a DELETE to the session's own path", ("DELETE", "/api/v1/sessions/crew-wren-t-1"), (canned.Seen[^1].Method, canned.Seen[^1].PathAndQuery));

        t.Check("the Closed view's row line leads with the task count", Team.SessionLine(all[0]).StartsWith("3 tasks · closed "));
        t.Check("…singular for one task", Team.SessionLine(all[1]).StartsWith("1 task · closed "));

        var older = new Canned();
        using var oldApi = new ApiClient("https://example.ts.net:8443", older);
        ApiException? missing = null;
        try { await oldApi.SessionsAsync("T"); } catch (ApiException e) { missing = e; }
        t.Check("an older service is said honestly (a missing endpoint, not an error)", missing is not null && missing.IsMissingEndpoint());

        var refused = new Canned().On("POST /api/v1/sessions/crew-wren-t-1/close", 400, """{"ok":false,"error":"That thread is already closed.","code":"already_closed"}""");
        using var refApi = new ApiClient("https://example.ts.net:8443", refused);
        ApiException? refusal = null;
        try { await refApi.CloseSessionAsync("T", "crew-wren-t-1"); } catch (ApiException e) { refusal = e; }
        t.Equal("a refusal keeps the service's words and is not a missing endpoint", ("That thread is already closed.", false), (refusal?.Message, refusal?.IsMissingEndpoint()));

        Console.WriteLine("--- sessions: the CrewSession wrapper (canned server)");
        var session = new CrewSession(api, () => "T", "windows-n-1");
        var changes = 0;
        session.Changed += () => changes++;

        await session.OpenBotAsync("wren");
        await session.OpenThreadAsync("crew-wren-t-1");
        t.Equal("a bot and a thread are open", ("wren", "crew-wren-t-1"), (session.OpenBot?.Bot.Id, session.OpenThreadId));

        await session.RefreshClosedThreadsAsync();
        t.Seq("the Closed view holds only the open bot's closed threads", new[] { "crew-wren-t-1" }, session.ClosedThreads.Select(s => s.Id));

        await session.CloseThreadAsync("crew-wren-t-1");
        t.Equal("closing the open thread leaves none open, and is seen as a change", (null, true), (session.OpenThreadId, changes > 0));

        await session.OpenThreadAsync("crew-wren-t-2");
        var before = changes;
        await session.ReopenThreadAsync("crew-wren-t-1");
        t.Equal("reopening a different thread does not touch what is open", "crew-wren-t-2", session.OpenThreadId);
        t.Check("…but is still seen as a change (the Closed view may need it)", changes > before);

        await session.DeleteThreadAsync("crew-wren-t-2");
        t.Equal("deleting the open thread leaves none open", null, session.OpenThreadId);

        session.CloseBot();
        await session.RefreshClosedThreadsAsync();
        t.Check("with no bot open, the Closed view is empty rather than stale", session.ClosedThreads.Count == 0);
    }
}
