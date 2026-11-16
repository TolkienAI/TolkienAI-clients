using System.Text;
using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

/// <summary>
/// Templates on the client side. MOCK DATA — for unit/UI testing only: these JSON bodies imitate the shapes in
/// docs/TEMPLATES-API-ASSUMED.md (the service's template API did not exist when this was written). They are not
/// starter templates and are never shipped in the app; the real templates are files in the service repo.
/// </summary>
public static class TemplatesTests
{
    public const string MockList = """
        {"ok":true,"templates":[
          {"id":"mock-bot-a","kind":"bot","name":"Mock Bot A","blurb":"Mock role","category":"Everyday","description":"Mock description.",
           "try":"Mock prompt","notes":["Works with Mock Connector"],"avatar":{"color":"#6fb39f","glyph":"M"},"bots":1,"playbooks":0,"source":"builtin"},
          {"id":"mock-bot-b","kind":"bot","name":"Mock Bot B","blurb":"Another mock role","category":"Writing","description":"Writes mock things.","source":"imported"},
          {"id":"mock-team-a","kind":"team","name":"Mock Team A","blurb":"Mock crew","category":"Work","description":"Mock team.",
           "bots":3,"playbooks":2,"connectors":["GitHub","Mock Sheets"],"source":"builtin","a_new_field":true},
          {"id":"mock-team-b","kind":"team","name":"Mock Team B","blurb":"Second crew","category":"Finance","bots":1,"playbooks":1}]}
        """;
    private const string MockFull = """
        {"ok":true,"template":{"id":"mock-team-a","kind":"team","name":"Mock Team A","blurb":"Mock crew","category":"Work","bots":3,
          "playbooks":[{"title":"Mock playbook","summary":"s","steps":["one","two"]},{"title":"Second","steps":[]}],
          "members":[{"name":"Mock Chief","blurb":"routes"},{"name":"Mock Worker","blurb":"does"},{"name":"Mock Checker"}]}}
        """;

    public static async Task RunAsync(T t)
    {
        Console.WriteLine("--- templates: rules + the API calls (mock replies, canned)");
        var canned = new Canned()
            .On("GET /api/v1/templates", 200, MockList)
            .On("GET /api/v1/templates/mock-team-a", 200, MockFull)
            .On("POST /api/v1/templates/mock-bot-a/load", 200, """{"ok":true,"kind":"bot","bots":[{"id":"mock-a","name":"Mock Bot A"}]}""")
            .On("POST /api/v1/templates/mock-team-a/load", 200, """{"ok":true,"kind":"team","created":["x","y"]}""")
            .On("POST /api/v1/templates/import", 200, """{"ok":true,"imported":[{"id":"i1","kind":"team","name":"Imported Mock"}]}""")
            .On("GET /api/v1/templates/mock-bot-a/export", 200, """{"name":"Mock Bot A"}""")
            .On("GET /api/v1/templates/bot%201/export", 200, "{}");
        using var api = new ApiClient("https://example.ts.net:8443", canned);

        var cards = await api.TemplatesAsync("T");
        t.Equal("the list holds both kinds", (4, 2, 2), (cards.Count, cards.Count(c => c.IsBot), cards.Count(c => c.IsTeam)));
        var a = cards[0];
        t.Equal("a bot card: try, look, notes", ("Mock prompt", "#6fb39f", "Works with Mock Connector"), (a.Try, a.Avatar!.Color, a.Notes.Single()));
        t.Equal("a bot with no count is one bot; source is read", (1, "imported"), (cards[1].BotCount, cards[1].Source));
        t.Equal("a team card: counts and connectors (an unknown field is ignored)", (3, 2, 2), (cards[2].BotCount, cards[2].PlaybookCount, cards[2].Connectors.Count));

        t.Seq("categories: the standard ones first, then the rest", new[] { "All", "Everyday", "Work", "Writing", "Finance" }, TemplateRules.Categories(cards));
        t.Seq("filter: bots", new[] { "mock-bot-a", "mock-bot-b" }, TemplateRules.Filter(cards, false).Select(c => c.Id));
        t.Seq("filter: teams", new[] { "mock-team-a", "mock-team-b" }, TemplateRules.Filter(cards, true).Select(c => c.Id));
        t.Seq("filter: by category", new[] { "mock-bot-b" }, TemplateRules.Filter(cards, false, "Writing").Select(c => c.Id));
        t.Seq("filter: every word of the search, any case", new[] { "mock-bot-b" }, TemplateRules.Filter(cards, false, query: "writes MOCK").Select(c => c.Id));
        t.Seq("filter: connectors are searched", new[] { "mock-team-a" }, TemplateRules.Filter(cards, true, query: "github").Select(c => c.Id));
        t.Check("filter: no match is empty", TemplateRules.Filter(cards, false, query: "zzz").Count == 0);
        t.Equal("a team's counts line", ("3 bots · 2 playbooks · GitHub, Mock Sheets", "1 bot · 1 playbook"), (TemplateRules.TeamLine(cards[2]), TemplateRules.TeamLine(cards[3])));
        t.Equal("a shared file's name", ("my-team.template.json", "template.template.json"), (TemplateRules.FileName("My Team!"), TemplateRules.FileName("!!!")));
        t.Seq("a folder: only .json/.yaml/.yml, nothing hidden", new[] { "a.json", "sub/b.yaml", "c.YML" },
            TemplateRules.Importable(new[] { "a.json", "sub/b.yaml", "c.YML", "d.txt", ".hidden.json", "e" }));
        t.Check("a repository: owner/repo and an address pass, nonsense does not",
            TemplateRules.RepoProblem("owner/repo") is null && TemplateRules.RepoProblem("https://github.com/o/r") is null
            && TemplateRules.RepoProblem("nonsense") is not null && TemplateRules.RepoProblem("") is not null);

        var full = await api.TemplateAsync("T", "mock-team-a");
        t.Equal("the full template: members and playbooks", (3, 2, "Mock Chief", "two"), (full.Members.Count, full.PlaybookCount, full.Members[0].Name, full.PlaybookList[0].Steps[1]));
        var merged = cards[2].With(full);
        t.Equal("the list card gains them for the confirm step", (3, 2, 2), (merged.Members.Count, merged.PlaybookCount, merged.PlaybookList.Count));

        var one = await api.LoadTemplateAsync("T", "mock-bot-a");
        t.Equal("a load posts an empty body and reads the new bots", ("POST", "/api/v1/templates/mock-bot-a/load", "{}", "mock-a", "Mock Bot A"),
            (canned.Seen[^1].Method, canned.Seen[^1].PathAndQuery, canned.Seen[^1].Body, one.BotIds.Single(), one.BotNames.Single()));
        t.Check("…with the bearer token and a Content-Length", canned.Seen[^1].Auth == "Bearer T" && canned.Seen[^1].Length > 0);
        t.Seq("a team load may answer with ids only", new[] { "x", "y" }, (await api.LoadTemplateAsync("T", "mock-team-a")).BotIds);

        var imported = await api.ImportTemplatesAsync("T", " owner/repo ", null);
        t.Equal("an import from GitHub sends the repo", ("Imported Mock", """{"repo":"owner/repo"}"""), (imported.Single().Name, canned.Seen[^1].Body));
        await api.ImportTemplatesAsync("T", null, new[] { new TemplateFile("a/b.json", "{\"x\":1}") });
        var sent = System.Text.Json.JsonDocument.Parse(canned.Seen[^1].Body).RootElement.GetProperty("files")[0];
        t.Equal("an import from a folder sends the files (path and text)", ("a/b.json", "{\"x\":1}"), (sent.GetProperty("path").GetString(), sent.GetProperty("text").GetString()));
        var both = false;
        try { await api.ImportTemplatesAsync("T", null, null); } catch (ArgumentException) { both = true; }
        t.Check("an import takes a repository or a folder, never neither", both);

        var bytes = await api.ExportTemplateAsync("T", "mock-bot-a");
        t.Equal("an export reads the file's bytes", """{"name":"Mock Bot A"}""", Encoding.UTF8.GetString(bytes));
        await api.ExportTemplateAsync("T", "bot 1", "bot");
        t.Equal("…and says where a shared thing came from", "/api/v1/templates/bot%201/export?from=bot", canned.Seen[^1].PathAndQuery);

        try { await api.TemplatesAsync("T"); } catch { }
        var older = new Canned();
        using var oldApi = new ApiClient("https://example.ts.net:8443", older);
        ApiException? missing = null;
        try { await oldApi.TemplatesAsync("T"); } catch (ApiException e) { missing = e; }
        t.Check("an older service is said honestly (a missing endpoint, not an error)", missing is not null && missing.IsMissingEndpoint());
        var refused = new Canned().On("POST /api/v1/templates/import", 400, """{"ok":false,"error":"That repository has no template files.","code":"no_templates"}""");
        using var refApi = new ApiClient("https://example.ts.net:8443", refused);
        ApiException? ref2 = null;
        try { await refApi.ImportTemplatesAsync("T", "o/r", null); } catch (ApiException e) { ref2 = e; }
        t.Equal("a refusal keeps the service's words and is not a missing endpoint", ("That repository has no template files.", false), (ref2?.Message, ref2?.IsMissingEndpoint()));
    }
}
