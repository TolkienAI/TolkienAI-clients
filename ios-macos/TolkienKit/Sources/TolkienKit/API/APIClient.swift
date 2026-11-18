import Foundation

/// A non-2xx answer, or a failure to get one. Mirrors the Android `ApiException`.
public struct APIError: Error, LocalizedError, Sendable {
    public let http: Int
    public let code: String
    public let message: String
    public var ownerAction = ""
    /// The abliterated-brain handshake (503 brain_blocked): show `warning`; resend with confirm only on the owner's yes.
    public var needsConfirmation = false
    public var warning = ""
    public var errorDescription: String? { message }
    public var isUnauthorized: Bool { http == 401 && code == "unauthorized" }
    public var isNotFound: Bool { http == 404 }
}

/// Refuse every redirect: one could lead off the tailnet.
private final class NoRedirect: NSObject, URLSessionTaskDelegate {
    func urlSession(_ session: URLSession, task: URLSessionTask, willPerformHTTPRedirection response: HTTPURLResponse,
                    newRequest request: URLRequest, completionHandler: @escaping (URLRequest?) -> Void) {
        completionHandler(nil)
    }
}

/// The one client for /api/v1/. Stateless: the token is passed per call (read from a `TokenStore`).
/// Same endpoints and shapes as the Android/Windows clients; the per-bot settings endpoints are the new
/// ones from the build brief. Nothing here has been compiled or run.
public final class APIClient: @unchecked Sendable {
    public static let defaultTimeout: TimeInterval = 20
    /// A chat turn can wait up to 600 s on an approval (contract section 4).
    public static let chatTimeout: TimeInterval = 660

    private let base: String
    private let session: URLSession
    private let redirectGuard = NoRedirect()

    public init(baseURL: String, allowLoopback: Bool = false, session: URLSession = .shared) throws {
        base = try BaseURLGuard.check(baseURL, allowLoopback: allowLoopback)
        self.session = session
    }

    // MARK: pairing, health, status

    public func pair(code: String, deviceName: String, platform: String) async throws -> PairResult {
        let o = try await call("POST", "/api/v1/pair", token: nil,
                               body: body(["code": .string(code.trimmingCharacters(in: .whitespaces)),
                                           "device_name": .string(deviceName), "platform": .string(platform)]))
        let r = PairResult(o)
        if r.token.isEmpty { throw APIError(http: 200, code: "bad_response", message: "The server did not return a token.") }
        return r
    }
    public func unpair(token: String) async throws { _ = try await call("DELETE", "/api/v1/pair", token: token) }
    public func status(token: String?) async throws -> ServiceStatus { ServiceStatus(try await call("GET", "/api/status", token: token)) }

    // MARK: chat + approvals

    public func chat(token: String, sessionId: String, text: String, brain: String? = nil, confirmWarning: Bool = false) async throws -> ChatReply {
        var f: [String: JSONValue] = ["session_id": .string(sessionId), "text": .string(text)]
        if let brain, !brain.isEmpty { f["brain"] = .string(brain) }
        if confirmWarning { f["confirm_warning"] = .bool(true) }
        return ChatReply(try await call("POST", "/api/v1/chat", token: token, body: .object(f), timeout: Self.chatTimeout))
    }
    public func chatHistory(token: String, sessionId: String, limit: Int = 100) async throws -> [HistoryMessage] {
        try await call("GET", "/api/v1/chat/history?session_id=\(enc(sessionId))&limit=\(limit)", token: token)
            .list("messages").map(HistoryMessage.init)
    }
    public func approvals(token: String, includeClosed: Bool = false) async throws -> [Approval] {
        try await call("GET", "/api/v1/approvals?include_closed=\(includeClosed)", token: token).list("approvals").map(Approval.init)
    }
    public func decide(token: String, id: String, approve: Bool, note: String = "") async throws -> Approval {
        let o = try await call("POST", "/api/v1/approvals/\(enc(id))/\(approve ? "approve" : "deny")", token: token,
                               body: body(["note": .string(note)]))
        return Approval(o.obj("approval") ?? .null)
    }
    public func review(token: String) async throws -> [ReviewItem] {
        try await call("GET", "/api/v1/review", token: token).list("review").map(ReviewItem.init)
    }

    // MARK: bots

    /// A 404 means the service is older than 0.5.0: the chief alone, `crewAvailable` false.
    public func bots(token: String) async throws -> BotList {
        do {
            let o = try await call("GET", "/api/v1/bots", token: token)
            return BotList(bots: o.list("bots").map(Bot.init), reviewCount: o.int("review_count"))
        } catch let e as APIError where e.isNotFound {
            return BotList(bots: [Bot.chiefOnly], reviewCount: 0, crewAvailable: false)
        }
    }
    public func bot(token: String, id: String) async throws -> BotDetail { BotDetail(try await call("GET", "/api/v1/bots/\(enc(id))", token: token)) }
    public func createBot(token: String, fields: BotFields) async throws -> Bot {
        Bot(try await call("POST", "/api/v1/bots", token: token, body: fields.json).obj("bot") ?? .null)
    }
    /// PUT per the build brief. The Android/Windows clients (contract section 6) send PATCH for the same
    /// call — one of the two is wrong; see LAYOUT.md "Contract questions".
    public func updateBot(token: String, id: String, changes: BotFields) async throws -> Bot {
        Bot(try await call("PUT", "/api/v1/bots/\(enc(id))", token: token, body: changes.json).obj("bot") ?? .null)
    }
    public func assignTask(token: String, botId: String, text: String, sessionId: String? = nil, thread: String? = nil,
                           delegate: Bool = false, confirmWarning: Bool = false) async throws -> CrewTask {
        var f: [String: JSONValue] = ["text": .string(text)]
        if let sessionId, !sessionId.isEmpty { f["session_id"] = .string(sessionId) }
        if let thread, !thread.isEmpty { f["thread"] = .string(thread) }
        if delegate { f["delegate"] = .bool(true) }
        if confirmWarning { f["confirm_warning"] = .bool(true) }
        return CrewTask(try await call("POST", "/api/v1/bots/\(enc(botId))/tasks", token: token, body: .object(f)).obj("task") ?? .null)
    }

    // MARK: skills

    public func skills(token: String, bot: String) async throws -> [Skill] {
        try await call("GET", "/api/v1/bots/\(enc(bot))/skills", token: token).list("skills").map(Skill.init)
    }
    public func setSkill(token: String, bot: String, name: String, enabled: Bool) async throws {
        _ = try await call("PUT", "/api/v1/bots/\(enc(bot))/skills/\(enc(name))", token: token, body: body(["enabled": .bool(enabled)]))
    }
    /// `repo` is "owner/repo" or a github.com URL.
    public func importSkill(token: String, bot: String, repo: String) async throws {
        _ = try await call("POST", "/api/v1/bots/\(enc(bot))/skills/import", token: token, body: body(["repo": .string(repo)]))
    }
    public func deleteSkill(token: String, bot: String, name: String) async throws {
        _ = try await call("DELETE", "/api/v1/bots/\(enc(bot))/skills/\(enc(name))", token: token)
    }


    // MARK: templates (ready-made bots and team templates; shapes in docs/TEMPLATES-API-ASSUMED.md)

    public func templates(token: String) async throws -> [TemplateCard] {
        try await call("GET", "/api/v1/templates", token: token).list("templates").map(TemplateCard.init)
    }
    public func template(token: String, id: String) async throws -> TemplateCard {
        TemplateCard(try await call("GET", "/api/v1/templates/\(enc(id))", token: token).obj("template") ?? .null)
    }
    /// Instantiate a bot or a whole team. The body is empty; nothing about the template travels from here.
    public func loadTemplate(token: String, id: String) async throws -> TemplateLoaded {
        TemplateLoaded(try await call("POST", "/api/v1/templates/\(enc(id))/load", token: token, body: body([:]), timeout: 60))
    }
    /// A GitHub repository ("owner/repo" or an address) or a folder's files — exactly one.
    public func importTemplates(token: String, repo: String?, files: [TemplateFile]?) async throws -> [ImportedTemplate] {
        precondition((repo == nil) != (files == nil), "Import takes a repository or a folder, not both.")
        let payload: JSONValue = repo.map { body(["repo": .string($0.trimmingCharacters(in: .whitespaces))]) }
            ?? body(["files": .array((files ?? []).map { body(["path": .string($0.path), "text": .string($0.text)]) })])
        return try await call("POST", "/api/v1/templates/import", token: token, body: payload, timeout: 90).list("imported").map(ImportedTemplate.init)
    }
    /// The template file for `id`; `from` is "bot" or "team" when sharing something built here, "" for a template.
    public func exportTemplate(token: String, id: String, from: String = "") async throws -> Data {
        let q = from.isEmpty ? "" : "?from=\(enc(from))"
        guard let url = URL(string: base + "/api/v1/templates/\(enc(id))/export" + q) else { throw APIError(http: 0, code: "bad_url", message: "Bad address.") }
        var req = URLRequest(url: url, timeoutInterval: APIClient.defaultTimeout)
        req.setValue("Bearer \(token)", forHTTPHeaderField: "Authorization")
        let data: Data, response: URLResponse
        do { (data, response) = try await session.data(for: req, delegate: redirectGuard) }
        catch { throw APIError(http: 0, code: "unreachable", message: "Cannot reach TolkienAI. Is Tailscale on?") }
        let http = (response as? HTTPURLResponse)?.statusCode ?? 0
        guard (200...299).contains(http) else {
            let json = (try? JSONDecoder().decode(JSONValue.self, from: data)) ?? .null
            throw APIError(http: http, code: json.str("code", "http_\(http)"), message: json.str("error", "The server answered \(http)."))
        }
        guard data.count <= 2 * 1024 * 1024 else { throw APIError(http: 200, code: "too_large", message: "The template file is larger than expected.") }
        return data
    }

    // MARK: memory

    public func memory(token: String, bot: String) async throws -> MemoryDoc {
        MemoryDoc(try await call("GET", "/api/v1/bots/\(enc(bot))/memory", token: token))
    }
    public func putMemory(token: String, bot: String, text: String) async throws {
        _ = try await call("PUT", "/api/v1/bots/\(enc(bot))/memory", token: token, body: body(["text": .string(text)]))
    }
    public func topic(token: String, bot: String, name: String) async throws -> String {
        try await call("GET", "/api/v1/bots/\(enc(bot))/memory/topics/\(enc(name))", token: token).str("text")
    }
    public func putTopic(token: String, bot: String, name: String, text: String) async throws {
        _ = try await call("PUT", "/api/v1/bots/\(enc(bot))/memory/topics/\(enc(name))", token: token, body: body(["text": .string(text)]))
    }
    public func deleteTopic(token: String, bot: String, name: String) async throws {
        _ = try await call("DELETE", "/api/v1/bots/\(enc(bot))/memory/topics/\(enc(name))", token: token)
    }
    public func memoryLogs(token: String, bot: String) async throws -> [MemoryFile] {
        try await call("GET", "/api/v1/bots/\(enc(bot))/memory/logs", token: token).list("logs").map(MemoryFile.init)
    }
    public func memoryChanges(token: String, bot: String) async throws -> [MemoryChange] {
        try await call("GET", "/api/v1/bots/\(enc(bot))/memory/changes", token: token).list("changes").map(MemoryChange.init)
    }
    public func undoChange(token: String, bot: String, id: String) async throws {
        _ = try await call("POST", "/api/v1/bots/\(enc(bot))/memory/changes/\(enc(id))/undo", token: token)
    }

    // MARK: usage, history

    public func usage(token: String, bot: String) async throws -> BotUsage {
        BotUsage(try await call("GET", "/api/v1/bots/\(enc(bot))/usage", token: token))
    }
    public func botHistory(token: String, bot: String) async throws -> [HistoryEntry] {
        try await call("GET", "/api/v1/bots/\(enc(bot))/history", token: token).list("history").map(HistoryEntry.init)
    }

    // MARK: commands, library, routines (not per-bot in the brief's contract)

    public func commands(token: String) async throws -> [SlashCommand] {
        try await call("GET", "/api/v1/commands", token: token).list("commands").map(SlashCommand.init)
    }
    public func saveCommand(token: String, name: String, summary: String, prompt: String) async throws {
        _ = try await call("POST", "/api/v1/commands", token: token,
                           body: body(["name": .string(name), "description": .string(summary), "prompt": .string(prompt)]))
    }
    public func deleteCommand(token: String, name: String) async throws {
        _ = try await call("DELETE", "/api/v1/commands/\(enc(name))", token: token)
    }
    public func library(token: String) async throws -> [LibraryItem] {
        try await call("GET", "/api/v1/library", token: token).list("items").map(LibraryItem.init)
    }
    public func routines(token: String) async throws -> [Routine] {
        try await call("GET", "/api/v1/routines", token: token).list("routines").map(Routine.init)
    }
    public func saveRoutine(token: String, name: String, schedule: String, prompt: String) async throws {
        _ = try await call("POST", "/api/v1/routines", token: token,
                           body: body(["name": .string(name), "schedule": .string(schedule), "prompt": .string(prompt)]))
    }
    public func deleteRoutine(token: String, id: String) async throws {
        _ = try await call("DELETE", "/api/v1/routines/\(enc(id))", token: token)
    }

    // MARK: transport

    private func enc(_ s: String) -> String {
        s.addingPercentEncoding(withAllowedCharacters: CharacterSet(charactersIn: "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-._~")) ?? s
    }

    private func call(_ method: String, _ path: String, token: String?, body: JSONValue? = nil,
                      timeout: TimeInterval = APIClient.defaultTimeout) async throws -> JSONValue {
        guard let url = URL(string: base + path) else { throw APIError(http: 0, code: "bad_url", message: "Bad address.") }
        var req = URLRequest(url: url, timeoutInterval: timeout)
        req.httpMethod = method
        req.setValue("application/json", forHTTPHeaderField: "Accept")
        if let token { req.setValue("Bearer \(token)", forHTTPHeaderField: "Authorization") }
        if let body {
            req.setValue("application/json", forHTTPHeaderField: "Content-Type")
            req.httpBody = try JSONEncoder().encode(body)
        }
        let data: Data, response: URLResponse
        do { (data, response) = try await session.data(for: req, delegate: redirectGuard) }
        catch { throw APIError(http: 0, code: "unreachable", message: "Cannot reach TolkienAI. Is Tailscale on?") }
        let http = (response as? HTTPURLResponse)?.statusCode ?? 0
        let json = (try? JSONDecoder().decode(JSONValue.self, from: data)) ?? .null
        guard (200...299).contains(http) else {
            var e = APIError(http: http, code: json.str("code", "http_\(http)"), message: json.str("error", "The server answered \(http)."))
            e.ownerAction = json.str("owner_action"); e.needsConfirmation = json.bool("needs_confirmation"); e.warning = json.str("warning")
            throw e
        }
        return json
    }
}
