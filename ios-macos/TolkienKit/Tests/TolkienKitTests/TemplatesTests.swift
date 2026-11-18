import XCTest
@testable import TolkienKit

// NEVER RUN. Written on Linux with no Swift toolchain; mirrors the Android `TemplatesLogicTest` and the Windows
// `TemplatesTests` so the first Mac-side check is `swift test` / Cmd-U. MOCK DATA — test inputs only, imitating
// docs/TEMPLATES-API-ASSUMED.md; none of it is shipped or shown by the app.
final class TemplatesTests: XCTestCase {
    private func card(_ o: [String: JSONValue]) -> TemplateCard { TemplateCard(.object(o)) }

    private var cards: [TemplateCard] {
        [card(["id": .string("mock-bot-a"), "kind": .string("bot"), "name": .string("Mock Bot A"), "category": .string("Everyday"),
               "description": .string("Mock description."), "try": .string("Mock prompt"), "bots": .number(1)]),
         card(["id": .string("mock-bot-b"), "kind": .string("bot"), "name": .string("Mock Bot B"), "category": .string("Writing"),
               "description": .string("Writes mock things."), "source": .string("imported")]),
         card(["id": .string("mock-team-a"), "kind": .string("team"), "name": .string("Mock Team A"), "category": .string("Work"),
               "bots": .number(3), "playbooks": .number(2), "connectors": .array([.string("GitHub"), .string("Mock Sheets")])]),
         card(["id": .string("mock-team-b"), "kind": .string("team"), "name": .string("Mock Team B"), "category": .string("Finance"),
               "bots": .number(1), "playbooks": .number(1)])]
    }

    func testListReadsBothKindsTolerantly() {
        XCTAssertEqual(cards[0].tryText, "Mock prompt")
        XCTAssertEqual(cards[1].bots, 1)                       // a bot template with no count is one bot
        XCTAssertTrue(cards[1].isImported)
        XCTAssertTrue(cards[2].isTeam); XCTAssertEqual(cards[2].bots, 3); XCTAssertEqual(cards[2].playbooks, 2)
    }

    func testPlaybooksAreACountOnTheListAndAListOnTheFullTemplate() {
        let full = card(["id": .string("mock-team-a"), "kind": .string("team"),
                         "playbooks": .array([.object(["title": .string("One")]), .object(["title": .string("Two")])]),
                         "members": .array([.object(["name": .string("Mock Chief"), "blurb": .string("routes")])])])
        let merged = cards[2].merged(with: full)
        XCTAssertEqual(merged.playbooks, 2); XCTAssertEqual(merged.playbookTitles, ["One", "Two"]); XCTAssertEqual(merged.members.count, 1)
    }

    func testCategoriesPutTheStandardSixFirst() {
        XCTAssertEqual(TemplateRules.categories(cards), ["All", "Everyday", "Work", "Writing", "Finance"])
    }

    func testFilterSplitsKindsAndMatchesEveryWord() {
        XCTAssertEqual(TemplateRules.filter(cards, team: false).map(\.id), ["mock-bot-a", "mock-bot-b"])
        XCTAssertEqual(TemplateRules.filter(cards, team: true).map(\.id), ["mock-team-a", "mock-team-b"])
        XCTAssertEqual(TemplateRules.filter(cards, team: false, category: "Writing").map(\.id), ["mock-bot-b"])
        XCTAssertEqual(TemplateRules.filter(cards, team: false, query: "writes MOCK").map(\.id), ["mock-bot-b"])
        XCTAssertEqual(TemplateRules.filter(cards, team: true, query: "github").map(\.id), ["mock-team-a"])
        XCTAssertTrue(TemplateRules.filter(cards, team: false, query: "zzz").isEmpty)
    }

    func testLinesNamesAndFolders() {
        XCTAssertEqual(TemplateRules.teamLine(cards[2]), "3 bots · 2 playbooks · GitHub, Mock Sheets")
        XCTAssertEqual(TemplateRules.teamLine(cards[3]), "1 bot · 1 playbook")
        XCTAssertEqual(TemplateRules.fileName("My Team!"), "my-team.template.json")
        XCTAssertEqual(TemplateRules.fileName("!!!"), "template.template.json")
        XCTAssertEqual(TemplateRules.importable(["a.json", "sub/b.yaml", "c.YML", "d.txt", ".hidden.json", "e"]), ["a.json", "sub/b.yaml", "c.YML"])
        XCTAssertNil(TemplateRules.repoProblem("owner/repo")); XCTAssertNil(TemplateRules.repoProblem("https://github.com/o/r"))
        XCTAssertNotNil(TemplateRules.repoProblem("nonsense")); XCTAssertNotNil(TemplateRules.repoProblem(""))
    }

    func testALoadReadsTheNewBotsOrTheirIds() {
        let a = TemplateLoaded(.object(["bots": .array([.object(["id": .string("a"), "name": .string("A")])])]))
        XCTAssertEqual(a.botIds, ["a"]); XCTAssertEqual(a.botNames, ["A"])
        let b = TemplateLoaded(.object(["created": .array([.string("x"), .string("y")])]))
        XCTAssertEqual(b.botIds, ["x", "y"])
    }
}
