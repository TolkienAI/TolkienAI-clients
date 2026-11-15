import SwiftUI

/// The per-bot settings screens' shared state: one bot, loaded lazily per section, saved with PUT.
/// Sections that need a list (skills, memory, …) read it themselves through this model so iOS and macOS
/// use exactly the same code. Errors go to the app notice bar; a missing endpoint (404) becomes
/// `unavailable[section]` so the section says "not on this service yet" instead of failing silently.
@MainActor
public final class BotSettingsModel: ObservableObject {
    @Published public private(set) var bot: Bot
    @Published public private(set) var detail: BotDetail?
    @Published public var skills: [Skill] = []
    @Published public var memory: MemoryDoc?
    @Published public var logs: [MemoryFile] = []
    @Published public var changes: [MemoryChange] = []
    @Published public var usage: BotUsage?
    @Published public var history: [HistoryEntry] = []
    @Published public var commands: [SlashCommand] = []
    @Published public var library: [LibraryItem] = []
    @Published public var routines: [Routine] = []
    @Published public var unavailable: Set<BotSettingsSection> = []
    @Published public var savedFlash = false

    private unowned let app: AppModel
    public init(app: AppModel, bot: Bot) { self.app = app; self.bot = bot }

    public var allTools: [String] { (app.status?.tools ?? []).isEmpty ? bot.tools : (app.status?.tools ?? []) }
    public var brains: [BrainStatus] { app.status?.brains ?? [] }
    public var defaultBrain: String { app.status?.defaultBrain ?? "" }
    public var groupNames: [String] { Departments.groupNames(app.bots) }

    /// Run a read; on 404 mark the section unavailable, on other errors raise the notice.
    private func guarded(_ section: BotSettingsSection, _ work: (APIClient, String) async throws -> Void) async {
        do { try await work(try app.api(), app.token); unavailable.remove(section) }
        catch let e as APIError where e.isNotFound { unavailable.insert(section) }
        catch { app.notice = error.localizedDescription }
    }

    public func load(_ section: BotSettingsSection) async {
        let id = bot.id
        switch section {
        case .identity, .soul, .model, .permissions, .access:
            await guarded(section) { api, t in self.detail = try await api.bot(token: t, id: id); self.bot = self.detail?.bot ?? self.bot }
        case .skills: await guarded(section) { api, t in self.skills = try await api.skills(token: t, bot: id) }
        case .memory:
            await guarded(section) { api, t in
                self.memory = try await api.memory(token: t, bot: id)
                self.logs = try await api.memoryLogs(token: t, bot: id)
                self.changes = try await api.memoryChanges(token: t, bot: id)
            }
        case .library: await guarded(section) { api, t in self.library = try await api.library(token: t) }
        case .routines: await guarded(section) { api, t in self.routines = try await api.routines(token: t) }
        case .usage: await guarded(section) { api, t in self.usage = try await api.usage(token: t, bot: id) }
        case .history: await guarded(section) { api, t in self.history = try await api.botHistory(token: t, bot: id) }
        case .commands: await guarded(section) { api, t in self.commands = try await api.commands(token: t) }
        case .voiceAlerts: break   // layout-only: nothing to load
        }
    }

    /// Save some fields of the bot (PUT /bots/{id}); returns true on success.
    @discardableResult
    public func save(_ fields: BotFields) async -> Bool {
        do {
            bot = try await app.api().updateBot(token: app.token, id: bot.id, changes: fields)
            await app.refresh(); flash(); return true
        } catch { app.notice = error.localizedDescription; return false }
    }

    private func flash() { savedFlash = true; Task { try? await Task.sleep(nanoseconds: 2_000_000_000); savedFlash = false } }

    /// Any mutation that is followed by a re-read of one section.
    public func act(reload section: BotSettingsSection, _ work: @escaping (APIClient, String, String) async throws -> Void) async {
        do { try await work(try app.api(), app.token, bot.id); flash() } catch { app.notice = error.localizedDescription }
        await load(section)
    }
}

/// The settings sections, in the order of the reference screens. `isLayoutOnly` marks the ones whose
/// content is a placeholder because the service contract does not carry the data yet.
public enum BotSettingsSection: String, CaseIterable, Identifiable, Hashable, Sendable {
    case identity, soul, skills, memory, library, routines, access, model, permissions, voiceAlerts, history, usage, commands
    public var id: String { rawValue }

    public var title: String {
        switch self {
        case .identity: return "Identity"
        case .soul: return "Soul"
        case .skills: return "Skills"
        case .memory: return "Memory"
        case .library: return "Library"
        case .routines: return "Routines"
        case .access: return "Access"
        case .model: return "Model"
        case .permissions: return "Permissions"
        case .voiceAlerts: return "Voice & alerts"
        case .history: return "History"
        case .usage: return "Usage"
        case .commands: return "Commands"
        }
    }
    /// SF Symbol name.
    public var symbol: String {
        switch self {
        case .identity: return "person.crop.circle"
        case .soul: return "sparkles"
        case .skills: return "book"
        case .memory: return "brain"
        case .library: return "books.vertical"
        case .routines: return "calendar.badge.clock"
        case .access: return "person.3"
        case .model: return "cpu"
        case .permissions: return "checkmark.shield"
        case .voiceAlerts: return "mic"
        case .history: return "clock.arrow.circlepath"
        case .usage: return "chart.bar"
        case .commands: return "slash.circle"
        }
    }
    /// Sections whose body is (partly) a placeholder, not backed by the contract. Marked in the UI and in the report.
    public var isLayoutOnly: Bool { self == .voiceAlerts }
}
