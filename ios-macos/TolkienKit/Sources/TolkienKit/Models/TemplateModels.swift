import Foundation

// Templates: ready-made bots and team templates.
//
// LAYOUT SCAFFOLD — never compiled (no Swift toolchain on the Linux machine this was written on).
// ASSUMPTION: the JSON shapes are the ones in docs/TEMPLATES-API-ASSUMED.md; the service's own contract section
// did not exist when this was written. Readers are tolerant (missing → empty, unknown ignored), as in SettingsModels.

/// One template as the Explore list and the confirm step show it.
public struct TemplateCard: Identifiable, Equatable, Sendable {
    public var id: String
    /// "bot" or "team".
    public var kind: String
    public var name: String, blurb: String, category: String, description: String, tryText: String
    public var notes: [String]
    public var color: String, glyph: String
    public var bots: Int, playbooks: Int
    public var connectors: [String]
    /// "builtin" or "imported".
    public var source: String
    /// Only on the full template (GET /templates/{id}).
    public var members: [(name: String, blurb: String)] = []
    public var playbookTitles: [String] = []

    public var isTeam: Bool { kind == "team" }
    public var isBot: Bool { !isTeam }
    public var isImported: Bool { source == "imported" }

    public init(_ o: JSONValue) {
        id = o.str("id"); kind = o.str("kind") == "team" ? "team" : "bot"
        name = o.str("name"); blurb = o.str("blurb"); category = o.str("category")
        description = o.str("description"); tryText = o.str("try"); notes = o.strList("notes")
        color = o.obj("avatar")?.str("color") ?? ""; glyph = o.obj("avatar")?.str("glyph") ?? ""
        let b = o.int("bots"); bots = (b == 0 && kind == "bot") ? 1 : b
        // "playbooks" is a count on the list and a list on the full template.
        let pb = o.list("playbooks")
        playbooks = pb.isEmpty ? o.int("playbooks") : pb.count
        playbookTitles = pb.map { $0.str("title") }
        connectors = o.strList("connectors"); source = o.str("source", "builtin")
        members = o.list("members").map { ($0.str("name"), $0.str("blurb")) }
    }

    public static func == (a: TemplateCard, b: TemplateCard) -> Bool { a.id == b.id && a.name == b.name && a.kind == b.kind }

    /// The list card with what the full read adds (members, playbooks, a fuller description).
    public func merged(with full: TemplateCard) -> TemplateCard {
        guard !full.id.isEmpty else { return self }
        var c = self
        c.members = full.members; c.playbookTitles = full.playbookTitles
        if full.playbooks > 0 { c.playbooks = full.playbooks }
        if !full.description.isEmpty { c.description = full.description }
        if !full.notes.isEmpty { c.notes = full.notes }
        return c
    }
}

/// What a load made: the bots now on the team.
public struct TemplateLoaded: Sendable {
    public var botIds: [String], botNames: [String]
    public init(_ o: JSONValue) {
        let bots = o.list("bots")
        let ids = bots.map { $0.str("id") }.filter { !$0.isEmpty }
        botIds = ids.isEmpty ? o.strList("created") : ids
        botNames = bots.map { $0.str("name") }.filter { !$0.isEmpty }
    }
}

public struct ImportedTemplate: Identifiable, Sendable {
    public var id: String, kind: String, name: String
    public init(_ o: JSONValue) { id = o.str("id"); kind = o.str("kind"); name = o.str("name") }
}

/// A file the owner handed over from a folder.
public struct TemplateFile: Sendable { public var path: String, text: String
    public init(path: String, text: String) { self.path = path; self.text = text } }

/// The pure rules of the Explore list: categories, search, the folder's files. Mirrors Android `Templates` and
/// Windows `TemplateRules`, so the three clients sort and search the same way.
public enum TemplateRules {
    public static let standard = ["Everyday", "Work", "Writing", "Design", "Sales", "Personal"]
    public static let all = "All"
    public static let maxFiles = 40
    public static let maxFileBytes = 256 * 1024

    /// "All", then the standard categories that exist (in order), then any other the list holds (alphabetical).
    public static func categories(_ cards: [TemplateCard]) -> [String] {
        var seen = Set<String>(), have: [String] = []
        for c in cards.map({ $0.category.trimmingCharacters(in: .whitespaces) }) where !c.isEmpty && seen.insert(c.lowercased()).inserted { have.append(c) }
        let std = standard.filter { s in have.contains { $0.lowercased() == s.lowercased() } }
        let rest = have.filter { h in !standard.contains { $0.lowercased() == h.lowercased() } }.sorted { $0.lowercased() < $1.lowercased() }
        return [all] + std + rest
    }

    /// Cards of one kind, in `category`, matching every word of `query` in name, blurb, description, category or connectors.
    public static func filter(_ cards: [TemplateCard], team: Bool, category: String = all, query: String = "") -> [TemplateCard] {
        let words = query.lowercased().split(whereSeparator: { $0.isWhitespace }).map(String.init)
        return cards.filter { $0.isTeam == team }
            .filter { category == all || $0.category.lowercased() == category.lowercased() }
            .filter { c in
                let hay = ([c.name, c.blurb, c.description, c.category] + c.connectors).joined(separator: " ").lowercased()
                return words.allSatisfy { hay.contains($0) }
            }
    }

    /// "3 bots · 2 playbooks · GitHub, Reddit".
    public static func teamLine(_ c: TemplateCard) -> String {
        var parts = [c.bots == 1 ? "1 bot" : "\(c.bots) bots", c.playbooks == 1 ? "1 playbook" : "\(c.playbooks) playbooks"]
        if !c.connectors.isEmpty { parts.append(c.connectors.joined(separator: ", ")) }
        return parts.joined(separator: " · ")
    }

    /// Files of a folder worth sending: .json / .yaml / .yml, nothing hidden.
    public static func importable(_ names: [String]) -> [String] {
        names.filter { n in
            let base = n.split(separator: "/").last.map(String.init) ?? n
            let ext = (base as NSString).pathExtension.lowercased()
            return !base.hasPrefix(".") && ["json", "yaml", "yml"].contains(ext)
        }
    }

    /// Why a repository field cannot be sent, or nil. The service has the last word.
    public static func repoProblem(_ input: String) -> String? {
        var r = input.trimmingCharacters(in: .whitespaces)
        for p in ["https://", "http://", "github.com/"] where r.lowercased().hasPrefix(p) { r = String(r.dropFirst(p.count)) }
        return r.isEmpty || !r.contains("/") ? "Give it as owner/repo, or paste the repository's github.com address." : nil
    }

    /// A safe file name for a shared template: "<name>.template.json".
    public static func fileName(_ name: String) -> String {
        let slug = name.lowercased().map { $0.isLetter || $0.isNumber ? String($0) : "-" }.joined()
            .split(separator: "-").joined(separator: "-")
        return (slug.isEmpty ? "template" : slug) + ".template.json"
    }
}
