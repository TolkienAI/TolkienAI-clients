import Foundation

// Pure logic (no UI, no network): the rules the Android `Crew.kt` and the Windows `Crew.cs` implement,
// written again in Swift. These are the first things to unit-test on a Mac (Tests/TolkienKitTests).

public struct Department: Equatable {
    public var title: String
    public var group: String
    public var bots: [Bot]
}

public enum Departments {
    public static let headquarters = "Headquarters"
    public static let ungrouped = "No group yet"

    /// Bots sorted into the owner's groups. Chief first (under "Headquarters" unless it has a group),
    /// named groups in first-made order, bots with no group last.
    public static func of(_ bots: [Bot]) -> [Department] {
        var out: [Department] = []
        if let chief = bots.first(where: { $0.isChief }), chief.group.trimmingCharacters(in: .whitespaces).isEmpty {
            out.append(Department(title: headquarters, group: "", bots: [chief]))
        }
        var order: [String] = [], titles: [String: String] = [:], members: [String: [Bot]] = [:]
        for bot in bots {
            let g = bot.group.trimmingCharacters(in: .whitespaces)
            if g.isEmpty { continue }
            let key = g.lowercased()
            if titles[key] == nil { titles[key] = g; order.append(key) }
            members[key, default: []].append(bot)
        }
        for key in order { out.append(Department(title: titles[key] ?? key, group: titles[key] ?? key, bots: members[key] ?? [])) }
        let loose = bots.filter { !$0.isChief && $0.group.trimmingCharacters(in: .whitespaces).isEmpty }
        if !loose.isEmpty { out.append(Department(title: ungrouped, group: "", bots: loose)) }
        return out
    }

    public static func groupNames(_ bots: [Bot]) -> [String] { of(bots).filter { !$0.group.isEmpty }.map(\.group) }

    /// The inbox search: a bot matches on its name, role or group.
    public static func search(_ bots: [Bot], _ query: String) -> [Bot] {
        let q = query.trimmingCharacters(in: .whitespaces).lowercased()
        if q.isEmpty { return bots }
        return bots.filter {
            $0.name.lowercased().contains(q) || $0.role.lowercased().contains(q) || $0.group.lowercased().contains(q)
                || ($0.isChief && "chief".contains(q))
        }
    }
}

public enum Mention: Equatable {
    case none
    case chief
    case one(Bot)
    case group(String, [Bot])
    case everyone([Bot])
    case unknown(String)       // names nobody; the message is not sent
}

public struct Addressed: Equatable { public var mention: Mention; public var body: String }
public struct MentionHint: Equatable, Identifiable { public var tag: String; public var label: String; public var id: String { tag } }

public enum Mentions {
    private static let everyoneWords = ["everyone", "all", "team"]
    private static let chiefWords = ["chief", "tolkienai"]

    private static func dashed(_ s: String) -> String {
        s.trimmingCharacters(in: .whitespaces).lowercased().split(whereSeparator: { $0.isWhitespace }).joined(separator: "-")
    }

    /// Does `rest` start with `name` as a whole word? Returns the text after it, or nil.
    private static func after(_ rest: String, _ name: String) -> String? {
        guard !name.isEmpty, rest.lowercased().hasPrefix(name.lowercased()) else { return nil }
        let tail = rest.dropFirst(name.count)
        if let f = tail.first, !(f.isWhitespace || f == "," || f == ":") { return nil }
        return String(tail).trimmingCharacters(in: CharacterSet(charactersIn: ", :\t\n\r"))
    }

    /// "@wren draft it" → one bot; "@writing …" → a department; "@everyone …" → every bot. A bot's name wins over
    /// a group of the same name; the longest name wins.
    public static func parse(_ typed: String, bots: [Bot]) -> Addressed {
        let text = typed.trimmingCharacters(in: .whitespacesAndNewlines)
        guard text.hasPrefix("@") else { return Addressed(mention: .none, body: text) }
        let rest = String(text.dropFirst())
        let crew = bots.filter { !$0.isChief }
        for w in everyoneWords { if let b = after(rest, w) { return Addressed(mention: .everyone(crew), body: b) } }
        for w in chiefWords { if let b = after(rest, w) { return Addressed(mention: .chief, body: b) } }
        let botNames = crew.flatMap { b in [b.name, b.id, dashed(b.name)].map { ($0, b) } }.sorted { $0.0.count > $1.0.count }
        for (name, bot) in botNames { if let b = after(rest, name) { return Addressed(mention: .one(bot), body: b) } }
        let groups = Departments.of(bots).filter { !$0.group.isEmpty }
            .flatMap { d in [d.group, dashed(d.group)].map { ($0, d) } }.sorted { $0.0.count > $1.0.count }
        for (name, dept) in groups {
            if let b = after(rest, name) { return Addressed(mention: .group(dept.group, dept.bots.filter { !$0.isChief }), body: b) }
        }
        let tag = "@" + String(rest.prefix(while: { !$0.isWhitespace })).trimmingCharacters(in: CharacterSet(charactersIn: ",:"))
        return Addressed(mention: .unknown(tag), body: text)
    }

    /// What to offer while the owner types a tag (draft is "@" plus a few letters, no space yet).
    public static func hints(_ draft: String, bots: [Bot]) -> [MentionHint] {
        guard draft.hasPrefix("@"), !draft.contains(where: { $0.isWhitespace }) else { return [] }
        let q = String(draft.dropFirst()).lowercased()
        var all: [MentionHint] = []
        for b in bots where !b.isChief { all.append(MentionHint(tag: "@" + dashed(b.name), label: "\(b.name) · \(b.role.isEmpty ? "bot" : b.role)")) }
        for d in Departments.of(bots) where !d.group.isEmpty {
            all.append(MentionHint(tag: "@" + dashed(d.group), label: "department · \(d.bots.filter { !$0.isChief }.count) bot(s)"))
        }
        if bots.contains(where: { !$0.isChief }) { all.append(MentionHint(tag: "@everyone", label: "every bot on the team")) }
        var seen = Set<String>()
        return Array(all.filter { $0.tag.dropFirst().lowercased().hasPrefix(q) && seen.insert($0.tag).inserted }.prefix(6))
    }
}

/// What one line in a chat pane is. Approvals are items in the chat — there is no separate live Approvals screen.
public enum ChatItem: Identifiable, Equatable {
    case message(id: String, fromOwner: Bool, text: String, speaker: String, footer: String, isError: Bool)
    case working(id: String, status: String, note: String)
    case ask(Approval)
    case note(id: String, text: String)

    public var id: String {
        switch self {
        case .message(let id, _, _, _, _, _), .working(let id, _, _), .note(let id, _): return id
        case .ask(let a): return "ask-" + a.id
        }
    }
}

public enum Transcript {
    public static func statusWord(_ s: String) -> String {
        switch s {
        case "queued": return "queued"
        case "running", "working": return "working"
        case "waiting-review": return "waiting for your yes"
        default: return s
        }
    }

    /// Approvals pinned above the composer: pending ones that belong to this chat.
    public static func pinned(_ approvals: [Approval], session: String, botId: String?) -> [Approval] {
        approvals.filter { $0.isPending && ($0.session == session || (botId != nil && $0.botId == botId)) }
    }

    /// A bot's thread, drawn from its tasks (oldest first): the owner's words, then result / error / progress.
    public static func items(tasks: [CrewTask], approvals: [Approval], botName: String) -> [ChatItem] {
        var out: [ChatItem] = []
        for t in tasks.reversed() {   // the service sends newest first
            out.append(.message(id: "t-\(t.id)-q", fromOwner: true, text: t.text, speaker: "", footer: "", isError: false))
            if let a = approvals.first(where: { $0.id == t.approvalId }) { out.append(.ask(a)) }
            switch t.status {
            case "done": out.append(.message(id: "t-\(t.id)-r", fromOwner: false, text: t.result, speaker: botName, footer: t.note, isError: false))
            case "failed": out.append(.message(id: "t-\(t.id)-e", fromOwner: false, text: t.error, speaker: botName, footer: "", isError: true))
            default: out.append(.working(id: "t-\(t.id)-w", status: statusWord(t.status), note: t.progressNote))
            }
        }
        return out
    }
}
