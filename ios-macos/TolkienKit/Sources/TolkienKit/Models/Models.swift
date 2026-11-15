import Foundation

// Shapes of the served contract the Android and Windows clients already use (docs/API-CONTRACT.md,
// sections 1-6): the crew, tasks, approvals, chat, status. Same field names, same defaults.

public struct Bucket: Equatable, Sendable {
    public var turns = 0, inputTokens = 0, outputTokens = 0, totalTokens = 0, turnsUsageUnknown = 0
    public var estCostUsd = 0.0
    public init() {}
    public init(_ o: JSONValue?) {
        guard let o else { return }
        turns = o.int("turns"); inputTokens = o.int("input_tokens"); outputTokens = o.int("output_tokens")
        totalTokens = o.int("total_tokens"); estCostUsd = o.double("est_cost_usd")
        turnsUsageUnknown = o.int("turns_usage_unknown")
    }
}

/// A colour and a glyph the app draws itself. There are no image files (contract section 6).
public struct Avatar: Equatable, Sendable {
    public var color: String
    public var glyph: String
    public init(color: String = "", glyph: String = "") { self.color = color; self.glyph = glyph }
    public init(_ o: JSONValue?) { self.init(color: o?.str("color") ?? "", glyph: o?.str("glyph") ?? "") }
}

public struct TaskCounts: Equatable, Sendable {
    public var queued = 0, running = 0, waitingReview = 0, done = 0, failed = 0
    public init() {}
    public init(_ o: JSONValue?) {
        guard let o else { return }
        queued = o.int("queued"); running = o.int("running"); waitingReview = o.int("waiting-review")
        done = o.int("done"); failed = o.int("failed")
    }
    public var open: Int { queued + running + waitingReview }
}

public struct LastActivity: Equatable, Sendable {
    public var at = "", taskId = "", status = "", preview = ""
    public init(_ o: JSONValue) { at = o.str("at"); taskId = o.str("task_id"); status = o.str("status"); preview = o.str("preview") }
}

/// One bot card. The chief is always first: id "chief", `isChief` true.
/// For the per-bot settings the Android/Windows panels read the same card, so the settings sections map as:
/// Identity = name/role(blurb)/avatar/group, Soul = personality, Model = brain, Permissions+Access = tools/group.
public struct Bot: Identifiable, Equatable, Sendable {
    public var id: String
    public var name: String
    public var role: String          // the "blurb"
    public var isChief: Bool
    public var group: String
    public var avatar: Avatar
    public var status: String        // idle | queued | working | waiting-review
    public var brain: String?        // nil = the chief's default brain
    public var brainEffective: String
    public var brainKind: String
    public var tools: [String]
    public var personality: String   // the Soul; only on the detail reply
    public var lastActivity: LastActivity?
    public var threadCount: Int
    public var tasks: TaskCounts
    public var usageSinceReset: Bucket
    public var usageAllTime: Bucket

    public init(_ o: JSONValue) {
        id = o.str("id"); name = o.str("name"); role = o.str("role"); isChief = o.bool("is_chief")
        group = o.str("group"); avatar = Avatar(o.obj("avatar")); status = o.str("status", "idle")
        let b = o.str("brain"); brain = b.isEmpty ? nil : b
        brainEffective = o.str("brain_effective"); brainKind = o.str("brain_kind")
        tools = o.strList("tools"); personality = o.str("personality")
        lastActivity = o.obj("last_activity").map(LastActivity.init)
        threadCount = o.int("thread_count"); tasks = TaskCounts(o.obj("tasks"))
        usageSinceReset = Bucket(o.obj("usage")?.obj("since_reset"))
        usageAllTime = Bucket(o.obj("usage")?.obj("all_time"))
    }

    /// Shown when the service is older than 0.5.0 (no /api/v1/bots): the chief alone.
    public static let chiefOnly: Bot = Bot(.object([
        "id": .string("chief"), "name": .string("TolkienAI"), "role": .string("the chief"), "is_chief": .bool(true),
        "avatar": .object(["color": .string("#6fb39f"), "glyph": .string("T")]),
    ]))
}

public struct BotList: Sendable {
    public var bots: [Bot]
    public var reviewCount: Int
    public var crewAvailable = true
    public init(bots: [Bot], reviewCount: Int, crewAvailable: Bool = true) {
        self.bots = bots; self.reviewCount = reviewCount; self.crewAvailable = crewAvailable
    }
}

public struct BotThread: Identifiable, Equatable, Sendable {
    public var id: String
    public var title: String, updatedAt: String, status: String, preview: String
    public var taskCount: Int
    public init(_ o: JSONValue) {
        id = o.str("id"); title = o.str("title"); updatedAt = o.str("updated_at"); status = o.str("status")
        preview = o.str("preview"); taskCount = o.int("task_count")
    }
}

public struct ToolUse: Equatable, Sendable {
    public var tool: String, status: String, action: String
    public init(_ o: JSONValue) { tool = o.str("tool"); status = o.str("status"); action = o.str("action") }
}

public struct CrewTask: Identifiable, Equatable, Sendable {
    public var id: String
    public var status: String        // queued | running | waiting-review | done | failed
    public var bot: String, botName: String, title: String, text: String
    public var thread: String, originSession: String, createdAt: String
    public var approvalId: String, progressNote: String
    public var result: String, error: String, note: String
    public var brain: String, model: String
    public var toolsUsed: [ToolUse]
    public var totalTokens: Int
    public var report: String

    public var isOpen: Bool { status == "queued" || status == "running" || status == "waiting-review" }

    public init(_ o: JSONValue) {
        id = o.str("id"); status = o.str("status"); bot = o.str("bot"); botName = o.str("bot_name")
        title = o.str("title"); text = o.str("text"); thread = o.str("thread")
        originSession = o.str("origin_session"); createdAt = o.str("created_at")
        approvalId = o.str("approval_id"); progressNote = o.list("progress").last?.str("note") ?? ""
        result = o.str("result"); error = o.str("error"); note = o.str("note")
        brain = o.str("brain"); model = o.str("model"); toolsUsed = o.list("tools_used").map(ToolUse.init)
        totalTokens = o.int("total_tokens"); report = o.str("report")
    }
}

public struct BotDetail: Sendable {
    public var bot: Bot
    public var tasks: [CrewTask]
    public var threads: [BotThread]
    public init(_ o: JSONValue) {
        bot = Bot(o.obj("bot") ?? .null); tasks = o.list("tasks").map(CrewTask.init)
        threads = o.list("threads").map(BotThread.init)
    }
}

public struct Approval: Identifiable, Equatable, Sendable {
    public var id: String
    public var status: String        // pending | approved | running | done | denied | expired | abandoned ...
    public var kind: String, action: String, whyAsked: String, agentReason: String, effects: String
    public var createdAt: String, expiresAt: String, session: String, brain: String
    public var expiresEpoch: Double
    public var decidedBy: String, decidedAt: String, decisionNote: String
    public var botId: String, taskId: String, turnId: String

    public var isPending: Bool { status == "pending" }

    public init(_ o: JSONValue) {
        id = o.str("id"); status = o.str("status"); kind = o.str("kind"); action = o.str("action")
        whyAsked = o.str("why_asked"); agentReason = o.str("agent_reason"); effects = o.str("effects")
        createdAt = o.str("created_at"); expiresAt = o.str("expires_at"); session = o.str("session")
        brain = o.str("brain"); expiresEpoch = o.double("expires_epoch")
        decidedBy = o.str("decided_by"); decidedAt = o.str("decided_at"); decisionNote = o.str("decision_note")
        botId = o.obj("bot")?.str("id") ?? o.str("bot")
        taskId = o.obj("task")?.str("id") ?? o.str("task_id"); turnId = o.str("turn_id")
    }
}

/// One item of GET /api/v1/review: a pending approval, who asked, for which task.
public struct ReviewItem: Identifiable, Equatable, Sendable {
    public var approval: Approval
    public var botName: String, taskTitle: String
    public var botAvatar: Avatar?
    public var id: String { approval.id }
    public init(_ o: JSONValue) {
        approval = Approval(o); botName = o.obj("bot")?.str("name") ?? ""
        botAvatar = o.obj("bot")?.obj("avatar").map { Avatar($0) }; taskTitle = o.obj("task")?.str("title") ?? ""
    }
}

public struct ChatReply: Sendable {
    public var turnId: String, brain: String, model: String, text: String, status: String, note: String
    public var toolsUsed: [ToolUse]
    public var turn: Bucket, session: Bucket
    /// Set when the chief handed the message to a bot instead of answering.
    public var task: CrewTask?
    public init(_ o: JSONValue) {
        turnId = o.str("turn_id"); brain = o.str("brain"); model = o.str("model"); text = o.str("text")
        status = o.str("status"); note = o.str("note"); toolsUsed = o.list("tools_used").map(ToolUse.init)
        turn = Bucket(o.obj("counter")?.obj("turn")); session = Bucket(o.obj("counter")?.obj("session"))
        task = o.obj("task").map { CrewTask($0) }
    }
}

public struct HistoryMessage: Identifiable, Equatable, Sendable {
    public var id: String { turnId.isEmpty ? "\(at)-\(fromOwner)-\(text.hashValue)" : turnId + (fromOwner ? "-u" : "-a") }
    public var fromOwner: Bool
    public var text: String, at: String, brain: String, turnId: String, status: String, kind: String, bot: String
    public init(_ o: JSONValue) {
        fromOwner = o.str("role") == "user"; text = o.str("text"); at = o.str("at"); brain = o.str("brain")
        turnId = o.str("turn_id"); status = o.str("status"); kind = o.str("kind"); bot = o.str("bot")
    }
}

public struct BrainStatus: Identifiable, Equatable, Sendable {
    public var id: String { name }
    public var name: String, label: String, kind: String, model: String, state: String, detail: String, ownerAction: String
    public var isReady: Bool { state == "ready" }
    public init(name: String, _ o: JSONValue) {
        self.name = name; label = o.str("label"); kind = o.str("kind"); model = o.str("model")
        state = o.str("state"); detail = o.str("detail"); ownerAction = o.str("owner_action")
    }
}

public struct ServiceStatus: Sendable {
    public var version: String, defaultBrain: String, commandPolicy: String
    public var brains: [BrainStatus]
    public var tools: [String]
    public var approvalsPending: Int
    public var allTime: Bucket, sinceReset: Bucket
    public init(_ o: JSONValue) {
        version = o.str("version"); defaultBrain = o.str("default_brain")
        commandPolicy = o.obj("policy")?.str("command_policy") ?? ""
        if case .object(let b) = o["brains"] {
            brains = b.keys.sorted().map { BrainStatus(name: $0, b[$0] ?? .null) }
        } else { brains = [] }
        tools = o.strList("tools"); approvalsPending = o.int("approvals_pending")
        allTime = Bucket(o.obj("usage")?.obj("all_time")?.obj("total"))
        sinceReset = Bucket(o.obj("usage")?.obj("since_reset")?.obj("total"))
    }
}

public struct PairResult: Sendable {
    public var nodeId: String, token: String, capabilities: [String]
    public init(_ o: JSONValue) { nodeId = o.str("node_id"); token = o.str("token"); capabilities = o.strList("capabilities") }
}

/// What the owner can set on a bot. nil = leave out of the request. `brain == ""` is sent as JSON null
/// (the chief's default). Same rules as the Android `BotFields`.
public struct BotFields: Equatable, Sendable {
    public var name: String?, role: String?, avatarColor: String?, avatarGlyph: String?
    public var personality: String?, brain: String?, tools: [String]?, group: String?
    public init(name: String? = nil, role: String? = nil, avatarColor: String? = nil, avatarGlyph: String? = nil,
                personality: String? = nil, brain: String? = nil, tools: [String]? = nil, group: String? = nil) {
        self.name = name; self.role = role; self.avatarColor = avatarColor; self.avatarGlyph = avatarGlyph
        self.personality = personality; self.brain = brain; self.tools = tools; self.group = group
    }
    public var isEmpty: Bool { self == BotFields() }

    public var json: JSONValue {
        var o: [String: JSONValue] = [:]
        if let name { o["name"] = .string(name) }
        if let role { o["role"] = .string(role) }
        if avatarColor != nil || avatarGlyph != nil {
            var a: [String: JSONValue] = [:]
            if let avatarColor { a["color"] = .string(avatarColor) }
            if let avatarGlyph { a["glyph"] = .string(avatarGlyph) }
            o["avatar"] = .object(a)
        }
        if let personality { o["personality"] = .string(personality) }
        if let brain { o["brain"] = brain.isEmpty ? .null : .string(brain) }
        if let tools { o["tools"] = .array(tools.map { .string($0) }) }
        if let group { o["group"] = .string(group) }
        return .object(o)
    }
}
