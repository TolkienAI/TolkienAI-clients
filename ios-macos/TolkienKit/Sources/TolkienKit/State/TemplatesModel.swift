import SwiftUI

/// The Templates page's state: the list, the template being confirmed, a status line. Shared by iOS and macOS.
/// LAYOUT SCAFFOLD — never compiled. Against a service with no templates endpoint (404) it says so
/// (`unavailable`) and shows nothing, rather than something made up.
@MainActor
public final class TemplatesModel: ObservableObject {
    @Published public private(set) var cards: [TemplateCard] = []
    @Published public private(set) var unavailable = false
    @Published public private(set) var loaded = false
    /// Add / Load, step one: what will be made. Nothing is created until `confirm()`.
    @Published public var confirming: TemplateCard?
    /// A short line after an action ("Imported: …", "… is on your team").
    @Published public var line: String?
    @Published public var lineIsError = false
    @Published public var working = false

    private unowned let app: AppModel
    public init(app: AppModel) { self.app = app }

    public func refresh() async {
        do {
            cards = try await app.api().templates(token: app.token)
            unavailable = false
        } catch let e as APIError where e.isNotFound { cards = []; unavailable = true }
        catch { say(error.localizedDescription, error: true) }
        loaded = true
    }

    public func review(_ card: TemplateCard) async {
        confirming = card      // the card is enough to show; the full read adds the members
        if let full = try? await app.api().template(token: app.token, id: card.id), confirming?.id == card.id {
            confirming = card.merged(with: full)
        }
    }

    /// Add / Load, step two. The new bot(s) are on the team list (re-read) before this returns.
    public func confirm() async -> Bool {
        guard let c = confirming, !working else { return false }
        working = true; defer { working = false }
        do {
            let done = try await app.api().loadTemplate(token: app.token, id: c.id)
            confirming = nil
            await app.refresh()
            let names = done.botNames.isEmpty ? [c.name] : done.botNames
            say(c.isTeam ? "\(c.name) is on your team: \(names.joined(separator: ", "))." : "\(names[0]) is on your team — say hello.")
            return true
        } catch { say(error.localizedDescription, error: true); return false }
    }

    public func importTemplates(repo: String?, files: [TemplateFile]?) async {
        guard !working else { return }
        working = true; defer { working = false }
        do {
            let got = try await app.api().importTemplates(token: app.token, repo: repo, files: files)
            await refresh()
            say(got.isEmpty ? "Nothing new there." : "Imported: \(got.map { $0.name.isEmpty ? $0.id : $0.name }.joined(separator: ", ")). Find it under Explore.")
        } catch { say(error.localizedDescription, error: true) }
    }

    /// Share: the template file's bytes for `id` ("bot" / "team" = something built here).
    public func export(id: String, from: String) async -> Data? {
        do { return try await app.api().exportTemplate(token: app.token, id: id, from: from) }
        catch { say(error.localizedDescription, error: true); return nil }
    }

    public func say(_ text: String, error: Bool = false) { line = text; lineIsError = error }
}
