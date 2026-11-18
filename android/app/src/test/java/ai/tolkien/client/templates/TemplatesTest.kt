package ai.tolkien.client.templates

import ai.tolkien.client.api.ApiClient
import ai.tolkien.client.api.ApiException
import ai.tolkien.client.api.FakeServer
import ai.tolkien.client.api.JvmApiClient
import ai.tolkien.client.api.TemplateFile
import ai.tolkien.client.api.exportTemplate
import ai.tolkien.client.api.importTemplates
import ai.tolkien.client.api.loadTemplate
import ai.tolkien.client.api.template
import ai.tolkien.client.api.templates
import ai.tolkien.client.settings.Load
import kotlinx.coroutines.runBlocking
import kotlin.test.Test
import kotlin.test.assertContentEquals
import kotlin.test.assertEquals
import kotlin.test.assertFailsWith
import kotlin.test.assertNull
import kotlin.test.assertTrue

/**
 * MOCK DATA — for UI/unit testing only. These JSON bodies imitate the shapes in docs/TEMPLATES-API-ASSUMED.md
 * (the service's template API did not exist when this was written). They are not starter templates and are
 * never shipped in the app; the real templates are files in the service repo.
 */
private object MockTemplates {
    const val LIST = """{"ok":true,"templates":[
      {"id":"mock-bot-a","kind":"bot","name":"Mock Bot A","blurb":"Mock role","category":"Everyday","description":"Mock description.",
       "try":"Mock prompt","notes":["Works with Mock Connector"],"avatar":{"color":"#6fb39f","glyph":"M"},"bots":1,"playbooks":0,"source":"builtin"},
      {"id":"mock-bot-b","kind":"bot","name":"Mock Bot B","blurb":"Another mock role","category":"Writing","description":"Writes mock things.","source":"imported"},
      {"id":"mock-team-a","kind":"team","name":"Mock Team A","blurb":"Mock crew","category":"Work","description":"Mock team.",
       "bots":3,"playbooks":2,"connectors":["GitHub","Mock Sheets"],"source":"builtin"},
      {"id":"mock-team-b","kind":"team","name":"Mock Team B","blurb":"Second crew","category":"Finance","bots":1,"playbooks":1}]}"""
    const val FULL = """{"ok":true,"template":{"id":"mock-team-a","kind":"team","name":"Mock Team A","blurb":"Mock crew","category":"Work",
       "bots":3,"playbooks":[{"title":"Mock playbook","summary":"s","steps":["one","two"]},{"title":"Second","steps":[]}],
       "members":[{"name":"Mock Chief","blurb":"routes"},{"name":"Mock Worker","blurb":"does"},{"name":"Mock Checker"}]}}"""
}

class TemplatesLogicTest {
    private val cards = runBlocking {
        FakeServer().use { s -> s.on("GET /api/v1/templates", 200, MockTemplates.LIST); JvmApiClient(s.url).templates("T") }
    }

    @Test fun listReadsBothKindsTolerantly() {
        assertEquals(4, cards.size)
        val a = cards[0]
        assertTrue(a.isBot); assertEquals("Mock prompt", a.tryText); assertEquals("#6fb39f", a.color); assertEquals(listOf("Works with Mock Connector"), a.notes)
        assertEquals(1, cards[1].bots, "a bot template with no count is one bot"); assertEquals("imported", cards[1].source)
        assertTrue(cards[2].isTeam); assertEquals(3, cards[2].bots); assertEquals(2, cards[2].playbooks)
    }

    @Test fun categoriesPutTheStandardSixFirstThenTheRest() {
        assertEquals(listOf("All", "Everyday", "Work", "Writing", "Finance"), Templates.categories(cards))
    }

    @Test fun filterSplitsKindsAndMatchesEveryWord() {
        assertEquals(listOf("mock-bot-a", "mock-bot-b"), Templates.filter(cards, team = false).map { it.id })
        assertEquals(listOf("mock-team-a", "mock-team-b"), Templates.filter(cards, team = true).map { it.id })
        assertEquals(listOf("mock-bot-b"), Templates.filter(cards, false, "Writing").map { it.id })
        assertEquals(listOf("mock-bot-b"), Templates.filter(cards, false, query = "writes MOCK").map { it.id })
        assertEquals(listOf("mock-team-a"), Templates.filter(cards, true, query = "github").map { it.id }, "connectors are searched")
        assertTrue(Templates.filter(cards, false, query = "zzz").isEmpty())
    }

    @Test fun teamLineAndFileNameAndImportable() {
        assertEquals("3 bots · 2 playbooks · GitHub, Mock Sheets", Templates.teamLine(cards[2]))
        assertEquals("1 bot · 1 playbook", Templates.teamLine(cards[3]))
        assertEquals("my-team.template.json", Templates.fileName("My Team!"))
        assertEquals("template.template.json", Templates.fileName("!!!"))
        assertEquals(listOf("a.json", "sub/b.yaml", "c.YML"), Templates.importable(listOf("a.json", "sub/b.yaml", "c.YML", "d.txt", ".hidden.json", "e")))
        assertNull(Templates.repoProblem("owner/repo")); assertNull(Templates.repoProblem("https://github.com/o/r"))
        assertTrue(Templates.repoProblem("nonsense") != null); assertTrue(Templates.repoProblem("") != null)
    }
}

class TemplatesApiTest {
    private fun <T> withServer(block: (FakeServer, ApiClient) -> T): T = FakeServer().use { s -> block(s, JvmApiClient(s.url)) }

    @Test fun fullTemplateCarriesMembersAndPlaybooks() = withServer { s, c ->
        s.on("GET /api/v1/templates/mock-team-a", 200, MockTemplates.FULL)
        val t = runBlocking { c.template("T", "mock-team-a") }
        assertEquals(3, t.members.size); assertEquals("Mock Chief", t.members[0].name)
        assertEquals(2, t.playbooks); assertEquals(listOf("one", "two"), t.playbookList[0].steps)
    }

    @Test fun loadPostsAnEmptyBodyAndReadsTheNewBots() = withServer { s, c ->
        s.on("POST /api/v1/templates/mock-bot-a/load", 200, """{"ok":true,"kind":"bot","bots":[{"id":"mock-a","name":"Mock Bot A"}]}""")
        val r = runBlocking { c.loadTemplate("T", "mock-bot-a") }
        assertEquals(listOf("mock-a"), r.botIds); assertEquals(listOf("Mock Bot A"), r.botNames)
        assertEquals("{}", s.seen.last().body); assertEquals("Bearer T", s.seen.last().auth)
        s.on("POST /api/v1/templates/mock-team-a/load", 200, """{"ok":true,"kind":"team","created":["x","y"]}""")
        assertEquals(listOf("x", "y"), runBlocking { c.loadTemplate("T", "mock-team-a") }.botIds)
    }

    @Test fun importSendsARepoOrFilesNeverBoth() = withServer { s, c ->
        s.on("POST /api/v1/templates/import", 200, """{"ok":true,"imported":[{"id":"i1","kind":"team","name":"Imported Mock"}]}""")
        val r = runBlocking { c.importTemplates("T", " owner/repo ", null) }
        assertEquals("Imported Mock", r.single().name)
        assertEquals("""{"repo":"owner/repo"}""", s.seen.last().body)
        runBlocking { c.importTemplates("T", null, listOf(TemplateFile("a/b.json", "{\"x\":1}"))) }
        assertEquals("""{"files":[{"path":"a/b.json","text":"{\"x\":1}"}]}""", s.seen.last().body)
        assertFailsWith<IllegalArgumentException> { runBlocking { c.importTemplates("T", null, null) } }
    }

    @Test fun exportAsksForTheFileAndSaysWhereItCameFrom() = withServer { s, c ->
        s.on("GET /api/v1/templates/mock-bot-a/export", 200, """{"name":"Mock Bot A"}""")
        assertContentEquals("""{"name":"Mock Bot A"}""".toByteArray(), runBlocking { c.exportTemplate("T", "mock-bot-a") })
        s.on("GET /api/v1/templates/bot%201/export", 200, "{}")
        runBlocking { c.exportTemplate("T", "bot 1", "bot") }
        assertEquals("/api/v1/templates/bot%201/export?from=bot", s.seen.last().path)
    }

    @Test fun anOlderServiceIsSaidHonestlyNotFaked() = withServer { s, c ->
        s.on("GET /api/v1/templates", 404, """{"ok":false,"error":"No such page or endpoint.","code":"not_found"}""")
        val ctl = TemplatesController(c, { "T" })
        runBlocking { ctl.refresh() }
        val l = ctl.state.list
        assertTrue(l is Load.Missing, "was $l"); assertEquals("GET /api/v1/templates", (l as Load.Missing).endpoint)
    }

    @Test fun controllerReviewThenConfirmMakesNothingUntilConfirmed() = withServer { s, c ->
        s.on("GET /api/v1/templates", 200, MockTemplates.LIST)
        s.on("GET /api/v1/templates/mock-team-a", 200, MockTemplates.FULL)
        s.on("POST /api/v1/templates/mock-team-a/load", 200, """{"ok":true,"kind":"team","bots":[{"id":"a","name":"A"},{"id":"b","name":"B"}]}""")
        val states = mutableListOf<ai.tolkien.client.templates.TemplatesState>()
        val ctl = TemplatesController(c, { "T" }) { states += it }
        runBlocking {
            ctl.refresh()
            val team = (ctl.state.list as Load.Ready).value.first { it.id == "mock-team-a" }
            ctl.review(team)
            val shown = (ctl.state.confirming as Load.Ready).value
            assertEquals(3, shown.members.size, "the confirm shows what it will make")
            assertTrue(s.seen.none { it.method == "POST" }, "reviewing creates nothing")
            ctl.cancelReview(); assertNull(ctl.state.confirming)
            assertTrue(s.seen.none { it.method == "POST" }, "cancel creates nothing")
            ctl.review(team); val done = ctl.confirm("mock-team-a")
            assertEquals(2, done.botIds.size); assertNull(ctl.state.confirming)
            assertEquals(1, s.seen.count { it.method == "POST" })
        }
    }

    @Test fun controllerRefusesABadRepoAndAnEmptyFolderBeforeSending() = withServer { s, c ->
        val ctl = TemplatesController(c, { "T" })
        assertFailsWith<IllegalArgumentException> { runBlocking { ctl.import("nonsense", null) } }
        assertFailsWith<IllegalArgumentException> { runBlocking { ctl.import(null, emptyList()) } }
        assertTrue(s.seen.isEmpty())
    }

    @Test fun serviceRefusalsKeepTheirWords() = withServer { s, c ->
        s.on("POST /api/v1/templates/import", 400, """{"ok":false,"error":"That repository has no template files.","code":"no_templates"}""")
        val e = assertFailsWith<ApiException> { runBlocking { c.importTemplates("T", "o/r", null) } }
        assertEquals("That repository has no template files.", e.message)
    }
}
