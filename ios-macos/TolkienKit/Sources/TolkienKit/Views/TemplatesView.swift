import SwiftUI
import UniformTypeIdentifiers

/// Templates: ready-made bots and team templates. Explore / Import (GitHub or a folder) / Share.
/// Mirrors Android `TemplatesScreen` and Windows "Templates". `onLoaded` lets the shell go to the team after a load
/// (macOS selects the team map; iOS leaves the tab alone — the Inbox tab is updated by `app.refresh()` already).
///
/// LAYOUT SCAFFOLD — never compiled, never run. Design: TolkienAI's own (dark #15171a / #1e2126, sage #6fb39f).
public struct TemplatesView: View {
    @EnvironmentObject var app: AppModel
    let onLoaded: () -> Void
    public init(onLoaded: @escaping () -> Void = {}) { self.onLoaded = onLoaded }
    public var body: some View { TemplatesContent(app: app, onLoaded: onLoaded) }
}

private enum TemplateTab: String, CaseIterable, Identifiable { case explore = "Explore", importing = "Import", share = "Share"
    var id: String { rawValue } }

private struct TemplatesContent: View {
    @EnvironmentObject var app: AppModel
    @StateObject private var model: TemplatesModel
    @State private var tab: TemplateTab = .explore
    let onLoaded: () -> Void

    init(app: AppModel, onLoaded: @escaping () -> Void) {
        _model = StateObject(wrappedValue: TemplatesModel(app: app)); self.onLoaded = onLoaded
    }

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 14) {
                Text("Start with a ready-made bot or a whole team, or bring your own. You review what it makes before anything is created.")
                    .font(.subheadline).foregroundStyle(Tolkien.textDim)
                Picker("", selection: $tab) { ForEach(TemplateTab.allCases) { Text($0.rawValue).tag($0) } }
                    .pickerStyle(.segmented).labelsHidden()
                if let line = model.line {
                    Text(line).font(.footnote).foregroundStyle(model.lineIsError ? Tolkien.bad : Tolkien.sage)
                }
                switch tab {
                case .explore: ExploreTab(model: model)
                case .importing: ImportTab(model: model)
                case .share: ShareTab(model: model)
                }
            }.padding()
        }
        .navigationTitle("Templates")
        .task { await model.refresh() }
        .refreshable { await model.refresh() }
        // The confirm step: what will be made, then the button that makes it.
        .sheet(item: $model.confirming) { c in
            ConfirmTemplateSheet(card: c, model: model) { onLoaded() }
                .presentationDetents([.medium, .large])
        }
    }
}

// MARK: Explore

private struct ExploreTab: View {
    @ObservedObject var model: TemplatesModel
    @State private var query = ""
    @State private var category = TemplateRules.all

    var body: some View {
        let cats = TemplateRules.categories(model.cards)
        let bots = TemplateRules.filter(model.cards, team: false, category: category, query: query)
        let teams = TemplateRules.filter(model.cards, team: true, category: category, query: query)
        VStack(alignment: .leading, spacing: 14) {
            TextField("Search templates", text: $query).textFieldStyle(.roundedBorder)
            if model.unavailable {
                Card { Text("Templates — not available").font(.headline)
                    Faint("Templates are not on your TolkienAI service yet — it has no GET /api/v1/templates. Nothing is shown rather than something made up.") }
            } else {
                ScrollView(.horizontal, showsIndicators: false) {
                    HStack { ForEach(cats, id: \.self) { c in
                        Button(c) { category = c }.buttonStyle(.plain)
                            .padding(.horizontal, 12).padding(.vertical, 6)
                            .background(category == c ? Tolkien.sageDim : Tolkien.surface, in: Capsule())
                            .overlay(Capsule().stroke(category == c ? Tolkien.sage : .clear))
                            .foregroundStyle(category == c ? Tolkien.sage : Tolkien.textDim)
                    } }
                }
                Text("READY-MADE BOTS").font(.caption.weight(.medium)).foregroundStyle(Tolkien.textDim)
                Faint("Add one and start chatting.")
                if bots.isEmpty { Faint(model.cards.contains { $0.isBot } ? "No bot matches." : "No ready-made bots on the service yet.") }
                LazyVGrid(columns: [GridItem(.adaptive(minimum: 280), spacing: 10)], spacing: 10) {
                    ForEach(bots) { c in BotTemplateCard(card: c) { Task { await model.review(c) } } }
                }
                Text("TEAM TEMPLATES").font(.caption.weight(.medium)).foregroundStyle(Tolkien.textDim).padding(.top, 6)
                Faint("Load a whole crew at once: bots and playbooks together.")
                if teams.isEmpty { Faint(model.cards.contains { $0.isTeam } ? "No team matches." : "No team templates on the service yet.") }
                ForEach(teams) { c in TeamTemplateRow(card: c) { Task { await model.review(c) } } }
            }
        }
    }
}

private struct BotTemplateCard: View {
    let card: TemplateCard
    let add: () -> Void
    var body: some View {
        Card {
            HStack(alignment: .top, spacing: 10) {
                AvatarView(Avatar(color: card.color.isEmpty ? "#6fb39f" : card.color, glyph: card.glyph.isEmpty ? String(card.name.prefix(1)) : card.glyph), size: 40)
                VStack(alignment: .leading, spacing: 2) {
                    Text(card.name).font(.headline).lineLimit(1)
                    Text([card.blurb, card.category].filter { !$0.isEmpty }.joined(separator: " · ")).font(.caption).foregroundStyle(Tolkien.textDim).lineLimit(1)
                }
                Spacer()
                Button("+ Add", action: add).buttonStyle(.borderedProminent).tint(Tolkien.sage)
                    .accessibilityLabel("Add \(card.name)")
            }
            if !card.description.isEmpty { Text(card.description).font(.subheadline) }
            if !card.tryText.isEmpty { Text("Try: “\(card.tryText)”").font(.footnote.italic()).foregroundStyle(Tolkien.textDim) }
            ForEach(card.notes, id: \.self) { Faint($0) }
            if card.isImported { Pill("imported", tone: .plain) }
        }
    }
}

private struct TeamTemplateRow: View {
    let card: TemplateCard
    let load: () -> Void
    var body: some View {
        Card {
            HStack(alignment: .top, spacing: 12) {
                Image(systemName: "person.3").font(.title2).foregroundStyle(Tolkien.sage).frame(width: 40)
                VStack(alignment: .leading, spacing: 3) {
                    Text(card.name).font(.headline)
                    if !card.blurb.isEmpty { Text(card.blurb).font(.subheadline).foregroundStyle(Tolkien.textDim) }
                    if !card.description.isEmpty { Text(card.description).font(.subheadline) }
                    Faint(TemplateRules.teamLine(card))
                    ForEach(card.notes, id: \.self) { Faint($0) }
                    if card.isImported { Pill("imported", tone: .plain) }
                }
                Spacer()
                Button("Load", action: load).buttonStyle(.borderedProminent).tint(Tolkien.sage).accessibilityLabel("Load \(card.name)")
            }
        }
    }
}

private struct ConfirmTemplateSheet: View {
    let card: TemplateCard
    @ObservedObject var model: TemplatesModel
    let done: () -> Void
    @Environment(\.dismiss) private var dismiss

    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            Text(card.isTeam ? "Load \(card.name)?" : "Add \(card.name)?").font(.title3.weight(.semibold))
            if card.isTeam {
                Text("This adds \(card.bots == 1 ? "1 bot" : "\(card.bots) bots") and \(card.playbooks == 1 ? "1 playbook" : "\(card.playbooks) playbooks") to your team.")
                ForEach(Array(card.members.enumerated()), id: \.offset) { _, m in
                    Text("• \(m.name)" + (m.blurb.isEmpty ? "" : " — \(m.blurb)")).font(.subheadline)
                }
                ForEach(card.playbookTitles, id: \.self) { Text("Playbook: \($0)").font(.footnote) }
            } else {
                Text("This adds one bot to your team: \(card.name)\(card.blurb.isEmpty ? "" : ", \(card.blurb)").")
            }
            if !card.connectors.isEmpty { Faint("Works with \(card.connectors.joined(separator: ", ")).") }
            ForEach(card.notes, id: \.self) { Faint($0) }
            Faint("Nothing you already have is changed. Its tools still ask you first, exactly as for any bot.")
            Spacer(minLength: 8)
            HStack {
                Button("Cancel") { model.confirming = nil; dismiss() }
                Spacer()
                Button(model.working ? "Adding…" : (card.isTeam ? "Load team" : "Add bot")) {
                    Task { if await model.confirm() { dismiss(); done() } }
                }.buttonStyle(.borderedProminent).tint(Tolkien.sage).disabled(model.working)
            }
        }.padding(20)
    }
}

// MARK: Import

private struct ImportTab: View {
    @ObservedObject var model: TemplatesModel
    @State private var repo = ""
    @State private var picking = false

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            Card {
                Label("From GitHub", systemImage: "chevron.left.forwardslash.chevron.right").font(.headline)
                Faint("A public repository of template files. The service reads the template files and nothing else — nothing in it is ever run.")
                HStack {
                    TextField("owner/repo or https://github.com/…", text: $repo).textFieldStyle(.roundedBorder)
                        #if os(iOS)
                        .textInputAutocapitalization(.never).autocorrectionDisabled().keyboardType(.URL)
                        #endif
                    Button("Import") { let r = repo; repo = ""; Task { await model.importTemplates(repo: r, files: nil) } }
                        .disabled(TemplateRules.repoProblem(repo) != nil || model.working)
                }
            }
            Card {
                Label("From a folder", systemImage: "folder").font(.headline)
                Faint("Template files (.json, .yaml) on this device. Up to \(TemplateRules.maxFiles) files, \(TemplateRules.maxFileBytes / 1024) KB each. Imported templates show up under Explore, marked “imported”, and are only loaded when you choose.")
                Button("Choose a folder…") { picking = true }.disabled(model.working)
            }
        }
        .fileImporter(isPresented: $picking, allowedContentTypes: [.folder]) { result in
            guard case .success(let url) = result else { return }
            let files = Self.readFolder(url)
            if files.isEmpty { model.say("That folder has no .json or .yaml template files.", error: true) }
            else { Task { await model.importTemplates(repo: nil, files: files) } }
        }
    }

    /// The template files in a picked folder: top level and one level down, within the limits.
    static func readFolder(_ root: URL) -> [TemplateFile] {
        let scoped = root.startAccessingSecurityScopedResource(); defer { if scoped { root.stopAccessingSecurityScopedResource() } }
        guard let walk = FileManager.default.enumerator(at: root, includingPropertiesForKeys: [.fileSizeKey, .isRegularFileKey],
                                                        options: [.skipsHiddenFiles]) else { return [] }
        var out: [TemplateFile] = []
        for case let url as URL in walk {
            if walk.level > 2 { walk.skipDescendants(); continue }
            let rel = url.path.replacingOccurrences(of: root.path + "/", with: "")
            guard TemplateRules.importable([rel]).count == 1, out.count < TemplateRules.maxFiles,
                  (try? url.resourceValues(forKeys: [.fileSizeKey]).fileSize ?? 0) ?? 0 <= TemplateRules.maxFileBytes,
                  let text = try? String(contentsOf: url, encoding: .utf8) else { continue }
            out.append(TemplateFile(path: rel, text: text))
        }
        return out
    }
}

// MARK: Share

/// The template file the Share tab hands to the system save panel.
struct TemplateFileDocument: FileDocument {
    static var readableContentTypes: [UTType] { [.json] }
    var data: Data
    init(data: Data) { self.data = data }
    init(configuration: ReadConfiguration) throws { data = configuration.file.regularFileContents ?? Data() }
    func fileWrapper(configuration: WriteConfiguration) throws -> FileWrapper { FileWrapper(regularFileWithContents: data) }
}

private struct ShareTab: View {
    @EnvironmentObject var app: AppModel
    @ObservedObject var model: TemplatesModel
    @State private var exporting = false
    @State private var document = TemplateFileDocument(data: Data())
    @State private var fileName = "template.template.json"

    var body: some View {
        let mine = app.bots.filter { !$0.isChief }
        VStack(alignment: .leading, spacing: 12) {
            Faint("Share a bot or your whole team as a template file. Anyone can import it — it carries the bot's settings and soul, never your memory, files or keys.")
            Card {
                HStack {
                    VStack(alignment: .leading) {
                        Text("Your whole team").font(.headline)
                        Faint("\(mine.count) bot\(mine.count == 1 ? "" : "s") + the chief's playbooks")
                    }
                    Spacer()
                    Button("Export team") { share(id: "team", from: "team", name: "my-team") }.disabled(mine.isEmpty)
                }
            }
            Text("ONE BOT").font(.caption.weight(.medium)).foregroundStyle(Tolkien.textDim)
            if mine.isEmpty { Faint("You have no bots of your own yet. Add one from Explore.") }
            ForEach(mine) { b in
                Card {
                    HStack(spacing: 10) {
                        AvatarView(b.avatar, size: 36)
                        VStack(alignment: .leading) { Text(b.name).font(.subheadline.weight(.semibold)); if !b.role.isEmpty { Faint(b.role) } }
                        Spacer()
                        Button("Export") { share(id: b.id, from: "bot", name: b.name) }.accessibilityLabel("Export \(b.name)")
                    }
                }
            }
        }
        .fileExporter(isPresented: $exporting, document: document, contentType: .json, defaultFilename: fileName) { result in
            if case .success = result { model.say("Template file saved. Anyone can import it from the Import tab.") }
            else if case .failure(let e) = result { model.say(e.localizedDescription, error: true) }
        }
    }

    private func share(id: String, from: String, name: String) {
        Task {
            guard let data = await model.export(id: id, from: from) else { return }
            document = TemplateFileDocument(data: data); fileName = TemplateRules.fileName(name); exporting = true
        }
    }
}
