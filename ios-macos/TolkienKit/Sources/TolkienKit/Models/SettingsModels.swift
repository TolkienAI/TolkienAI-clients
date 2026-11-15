import Foundation

// Models for the per-bot settings endpoints (skills, memory, usage, history, commands, library, routines).
//
// ASSUMPTION — READ THIS: the build brief fixes the endpoint paths and verbs but not the JSON field names
// of these replies. The field names below (e.g. "enabled", "source", "size_bytes", "modified") are the
// author's best guess in the same snake_case style as the crew shapes. Every reader is tolerant (missing
// fields become empty, unknown fields are ignored), so a mismatch shows up as empty rows, not a crash.
// They MUST be reconciled with the served contract (tolkienai/docs/API-CONTRACT.md) on the first Mac day.

public struct Skill: Identifiable, Equatable, Sendable {
    public var id: String { name }
    public var name: String, summary: String, source: String
    public var enabled: Bool
    public init(_ o: JSONValue) {
        name = o.str("name"); summary = o.str("description", o.str("summary")); source = o.str("source")
        enabled = o.bool("enabled", true)
    }
}

/// A file in a bot's memory folder: a topic file or a daily log.
public struct MemoryFile: Identifiable, Equatable, Sendable {
    public var id: String { name }
    public var name: String
    public var sizeBytes: Int
    public var modified: String
    public init(_ o: JSONValue) { name = o.str("name"); sizeBytes = o.int("size_bytes"); modified = o.str("modified") }
}

/// GET /bots/{id}/memory: the MEMORY.md text and the topic-file list.
public struct MemoryDoc: Equatable, Sendable {
    public var text: String
    public var topics: [MemoryFile]
    public init(_ o: JSONValue) { text = o.str("text"); topics = o.list("topics").map(MemoryFile.init) }
}

/// One entry of the memory changes list. Undo puts the file back the way it was before that change.
public struct MemoryChange: Identifiable, Equatable, Sendable {
    public var id: String
    public var summary: String       // e.g. "created the 2026-11-14 log with 1 line"
    public var at: String, source: String
    public var added: Int, removed: Int
    public var diff: String
    public var undone: Bool
    public init(_ o: JSONValue) {
        id = o.str("id"); summary = o.str("summary"); at = o.str("at"); source = o.str("source")
        added = o.int("added"); removed = o.int("removed"); diff = o.str("diff"); undone = o.bool("undone")
    }
}

public struct BotUsage: Equatable, Sendable {
    public var sinceReset: Bucket, allTime: Bucket
    public init(_ o: JSONValue) {
        sinceReset = Bucket(o.obj("since_reset")); allTime = Bucket(o.obj("all_time"))
    }
}

public struct HistoryEntry: Identifiable, Equatable, Sendable {
    public var id: String
    public var title: String, status: String, at: String, preview: String
    public init(_ o: JSONValue) {
        id = o.str("id"); title = o.str("title"); status = o.str("status"); at = o.str("at"); preview = o.str("preview")
    }
}

public struct SlashCommand: Identifiable, Equatable, Sendable {
    public var id: String { name }
    public var name: String, summary: String, prompt: String   // prompt may contain {input}
    public init(_ o: JSONValue) { name = o.str("name"); summary = o.str("description"); prompt = o.str("prompt") }
}

public struct LibraryItem: Identifiable, Equatable, Sendable {
    public var id: String
    public var title: String, kind: String, summary: String
    public init(_ o: JSONValue) {
        id = o.str("id", o.str("name")); title = o.str("title", o.str("name")); kind = o.str("kind"); summary = o.str("description")
    }
}

public struct Routine: Identifiable, Equatable, Sendable {
    public var id: String
    public var name: String, schedule: String, prompt: String, nextRun: String
    public var enabled: Bool
    public init(_ o: JSONValue) {
        id = o.str("id"); name = o.str("name"); schedule = o.str("schedule"); prompt = o.str("prompt")
        nextRun = o.str("next_run"); enabled = o.bool("enabled", true)
    }
}
