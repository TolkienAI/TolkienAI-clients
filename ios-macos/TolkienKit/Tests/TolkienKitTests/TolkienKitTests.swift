import XCTest
@testable import TolkienKit

// NEVER RUN. Written on Linux with no Swift toolchain. These mirror the Android unit tests (BaseUrlGuardTest,
// CrewLogicTest) so the first Mac-side verification is `swift test` / Cmd-U in Xcode. The bot names below are
// test inputs only — they are not data the app ships or shows.
final class TolkienKitTests: XCTestCase {
    private func bot(_ id: String, name: String, group: String = "", chief: Bool = false) -> Bot {
        Bot(.object(["id": .string(id), "name": .string(name), "group": .string(group), "is_chief": .bool(chief)]))
    }

    func testGuardAllowsTailnetOnly() throws {
        XCTAssertEqual(try BaseURLGuard.check("https://box.tail1234.ts.net/"), "https://box.tail1234.ts.net")
        XCTAssertNoThrow(try BaseURLGuard.check("http://100.101.102.103:8787"))
        XCTAssertThrowsError(try BaseURLGuard.check("https://example.com"))
        XCTAssertThrowsError(try BaseURLGuard.check("http://box.tail1234.ts.net"))      // http needs an IP, not a name
        XCTAssertThrowsError(try BaseURLGuard.check("http://127.0.0.1:8787"))           // loopback only when allowed
        XCTAssertNoThrow(try BaseURLGuard.check("http://127.0.0.1:8787", allowLoopback: true))
        XCTAssertThrowsError(try BaseURLGuard.check("https://box.tail1234.ts.net/path"))
    }

    func testDepartmentsOrder() {
        let bots = [bot("chief", name: "TolkienAI", chief: true), bot("a", name: "A", group: "Writing"),
                    bot("b", name: "B"), bot("c", name: "C", group: "writing")]
        let d = Departments.of(bots)
        XCTAssertEqual(d.map(\.title), ["Headquarters", "Writing", "No group yet"])
        XCTAssertEqual(d[1].bots.map(\.id), ["a", "c"])      // group names match case-insensitively
    }

    func testMentions() {
        let bots = [bot("chief", name: "TolkienAI", chief: true), bot("w", name: "Wren", group: "Writing")]
        if case .one(let b) = Mentions.parse("@wren draft it", bots: bots).mention { XCTAssertEqual(b.id, "w") } else { XCTFail() }
        if case .group(let g, _) = Mentions.parse("@writing hello", bots: bots).mention { XCTAssertEqual(g, "Writing") } else { XCTFail() }
        if case .everyone = Mentions.parse("@everyone hi", bots: bots).mention {} else { XCTFail() }
        if case .unknown = Mentions.parse("@nobody hi", bots: bots).mention {} else { XCTFail() }
        XCTAssertEqual(Mentions.parse("@wren draft it", bots: bots).body, "draft it")
    }

    func testBotFieldsJSON() {
        let j = BotFields(brain: "", tools: []).json
        XCTAssertEqual(j["brain"], .null)                    // "" → the chief's default → JSON null
        XCTAssertEqual(j["tools"], .array([]))               // [] → chat-only
        XCTAssertTrue(BotFields().isEmpty)
    }

    func testDecodingIsTolerant() throws {
        let data = Data(#"{"id":"x","name":"N","unknown_future_field":{"a":1},"tools":["t"]}"#.utf8)
        let b = Bot(try JSONDecoder().decode(JSONValue.self, from: data))
        XCTAssertEqual(b.name, "N"); XCTAssertEqual(b.tools, ["t"]); XCTAssertNil(b.brain)
    }
}
