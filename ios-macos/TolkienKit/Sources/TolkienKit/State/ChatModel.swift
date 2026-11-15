import SwiftUI

/// One open conversation: the chief's chat, or a bot's thread. The chief's chat goes through POST /chat
/// (@-tags per contract section 6); a bot's thread is drawn from that bot's tasks and a message is a task.
@MainActor
public final class ChatModel: ObservableObject {
    public enum Target: Equatable { case chief; case bot(Bot, thread: String?) }

    @Published public private(set) var items: [ChatItem] = []
    @Published public var draft = ""
    @Published public private(set) var sending = false
    @Published public private(set) var warning: String?        // abliterated-brain handshake text, awaiting the owner's yes
    /// The brain for chief chat turns; nil = the service's default. Set by the brain picker.
    @Published public var brain: String?
    /// Counter for this conversation, from the last reply (token counter in the header).
    @Published public private(set) var usage = Bucket()

    public let target: Target
    private unowned let app: AppModel
    private var pendingConfirm: (() async -> Void)?

    public init(app: AppModel, target: Target) { self.app = app; self.target = target }

    private var botId: String? { if case .bot(let b, _) = target { return b.id } else { return nil } }
    /// The conversation id approvals carry in `session`. A device-stable id for the chief; the thread id for a bot.
    public var sessionId: String {
        switch target {
        case .chief:
            let key = "tolkienai.chiefSession"
            if let s = UserDefaults.standard.string(forKey: key) { return s }
            let s = "\(app.platformName)-\(UUID().uuidString.prefix(8).lowercased())"
            UserDefaults.standard.set(s, forKey: key); return s
        case .bot(_, let thread): return thread ?? ""
        }
    }

    /// Approvals waiting in this chat: pinned above the composer until answered.
    public var pinned: [Approval] { Transcript.pinned(app.approvals, session: sessionId, botId: botId) }

    /// The hint rows under the composer while a "@tag" is being typed (chief chat only).
    public var hints: [MentionHint] {
        if case .chief = target { return Mentions.hints(draft, bots: app.bots) }
        return []
    }

    public func load() async {
        do {
            let api = try app.api()
            switch target {
            case .chief:
                let history = try await api.chatHistory(token: app.token, sessionId: sessionId)
                var out: [ChatItem] = history.map {
                    .message(id: $0.id, fromOwner: $0.fromOwner, text: $0.text, speaker: $0.fromOwner ? "" : app.chief.name,
                             footer: $0.brain, isError: $0.status == "error")
                }
                out += app.approvals.filter { $0.session == sessionId }.map(ChatItem.ask)
                items = out
            case .bot(let bot, _):
                let detail = try await api.bot(token: app.token, id: bot.id)
                items = Transcript.items(tasks: detail.tasks, approvals: app.approvals, botName: bot.name)
            }
        } catch let e as APIError where e.isNotFound && target == .chief { items = [] }   // history is optional for v1
        catch { app.notice = error.localizedDescription }
    }

    public func send() async {
        let text = draft.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !text.isEmpty, !sending else { return }
        draft = ""
        await deliver(text, confirm: false)
    }

    /// The owner said yes to the abliterated-brain warning.
    public func confirmWarning() async { warning = nil; await pendingConfirm?(); pendingConfirm = nil }
    public func cancelWarning() { warning = nil; pendingConfirm = nil }

    private func deliver(_ text: String, confirm: Bool) async {
        sending = true; defer { sending = false }
        do {
            let api = try app.api()
            switch target {
            case .bot(let bot, let thread):
                _ = try await api.assignTask(token: app.token, botId: bot.id, text: text, thread: thread, confirmWarning: confirm)
            case .chief:
                let addressed = Mentions.parse(text, bots: app.bots)
                switch addressed.mention {
                case .unknown(let tag):
                    items.append(.note(id: UUID().uuidString, text: "\(tag) names nobody on the team. Not sent."))
                    draft = text; return
                case .group(_, let bots), .everyone(let bots):
                    for b in bots { _ = try await api.assignTask(token: app.token, botId: b.id, text: addressed.body, sessionId: sessionId) }
                    items.append(.note(id: UUID().uuidString, text: "Sent to \(bots.count) bot(s). Each report comes back here."))
                case .one(let bot):
                    let r = try await api.chat(token: app.token, sessionId: sessionId, text: "@\(bot.id) \(addressed.body)", brain: brain, confirmWarning: confirm)
                    usage = r.turn; app.sessionUsage = r.session
                case .chief, .none:
                    let r = try await api.chat(token: app.token, sessionId: sessionId, text: addressed.body, brain: brain, confirmWarning: confirm)
                    usage = r.turn; app.sessionUsage = r.session
                }
            }
            await app.refresh()
            await load()
        } catch let e as APIError where e.needsConfirmation {
            warning = e.warning.isEmpty ? e.message : e.warning
            pendingConfirm = { [weak self] in await self?.deliver(text, confirm: true) }
        } catch { app.notice = error.localizedDescription; draft = text }
    }
}
