import SwiftUI

/// Memory: the MEMORY.md editor, topic files (tap to edit, trash, new topic), daily logs (read-only list),
/// and the Changes list with Undo and “show what changed”.
struct MemorySection: View {
    @ObservedObject var model: BotSettingsModel
    @State private var text = ""
    @State private var seeded = false
    @State private var newTopic = ""
    @State private var editing: MemoryFile?

    var body: some View {
        SectionBody(section: .memory, model: model) {
            Card {
                FieldLabel("MEMORY.md")
                TextArea(text: $text, mono: true, minHeight: 200)
                SaveRow(enabled: text != (model.memory?.text ?? ""), saved: model.savedFlash) {
                    let t = text
                    Task { await model.act(reload: .memory) { api, tok, id in try await api.putMemory(token: tok, bot: id, text: t) } }
                }
            }
            Card {
                FieldLabel("Topic files")
                Faint("Longer notes the bot reads on demand. Tap one to edit it.")
                if (model.memory?.topics ?? []).isEmpty { Faint("No topic files yet.") }
                ForEach(model.memory?.topics ?? []) { f in
                    FileRow(file: f, onTap: { editing = f }, onDelete: {
                        Task { await model.act(reload: .memory) { api, t, id in try await api.deleteTopic(token: t, bot: id, name: f.name) } }
                    })
                }
                HStack {
                    TextField("New topic name, e.g. clients", text: $newTopic).textFieldStyle(.roundedBorder)
                    Button("New topic") {
                        let n = newTopic.trimmingCharacters(in: .whitespaces); newTopic = ""
                        Task { await model.act(reload: .memory) { api, t, id in try await api.putTopic(token: t, bot: id, name: n, text: "") } }
                    }.disabled(newTopic.trimmingCharacters(in: .whitespaces).isEmpty)
                }
            }
            Card {
                FieldLabel("Daily logs")
                Faint("What the bot did each day, in its own words. Not loaded into conversations.")
                if model.logs.isEmpty { Faint("No logs yet.") }
                ForEach(model.logs) { FileRow(file: $0, onTap: nil, onDelete: nil) }
            }
            Card {
                FieldLabel("Changes")
                Faint("Every change to these files, whoever made it. Undo puts a file back the way it was before that change.")
                if model.changes.isEmpty { Faint("No changes yet.") }
                ForEach(model.changes) { c in ChangeRow(change: c) {
                    Task { await model.act(reload: .memory) { api, t, id in try await api.undoChange(token: t, bot: id, id: c.id) } }
                } }
            }
        }
        .onChange(of: model.memory) { _, m in if !seeded || text.isEmpty { text = m?.text ?? ""; seeded = true } }
        .sheet(item: $editing) { f in TopicEditor(model: model, file: f) }
    }
}

private struct FileRow: View {
    let file: MemoryFile
    let onTap: (() -> Void)?
    let onDelete: (() -> Void)?
    var body: some View {
        HStack {
            Button { onTap?() } label: {
                HStack {
                    Image(systemName: "doc.text").foregroundStyle(Tolkien.textDim)
                    Text(file.name).font(.system(.body, design: .monospaced))
                    Text("\(ByteCountFormatter.string(fromByteCount: Int64(file.sizeBytes), countStyle: .file)) · \(file.modified)")
                        .font(.caption).foregroundStyle(Tolkien.textDim).lineLimit(1)
                    Spacer()
                }.contentShape(Rectangle())
            }.buttonStyle(.plain).disabled(onTap == nil)
            if let onDelete { Button(role: .destructive, action: onDelete) { Image(systemName: "trash") }.buttonStyle(.borderless) }
        }
    }
}

private struct ChangeRow: View {
    let change: MemoryChange
    let undo: () -> Void
    @State private var open = false
    var body: some View {
        VStack(alignment: .leading, spacing: 6) {
            HStack(alignment: .top) {
                VStack(alignment: .leading, spacing: 2) {
                    Text(change.summary).font(.subheadline)
                    Faint([change.at, change.source].filter { !$0.isEmpty }.joined(separator: " · "))
                }
                Spacer()
                Button { undo() } label: { Label("Undo", systemImage: "arrow.uturn.backward") }
                    .buttonStyle(.borderless).disabled(change.undone)
            }
            if !change.diff.isEmpty {
                DisclosureGroup("+\(change.added) −\(change.removed) · show what changed", isExpanded: $open) {
                    Text(change.diff).font(.system(.caption, design: .monospaced)).frame(maxWidth: .infinity, alignment: .leading).textSelection(.enabled)
                }.font(.footnote)
            }
        }
    }
}

/// Editing one topic file in a sheet.
private struct TopicEditor: View {
    @ObservedObject var model: BotSettingsModel
    let file: MemoryFile
    @Environment(\.dismiss) private var dismiss
    @EnvironmentObject var app: AppModel
    @State private var text = ""
    var body: some View {
        NavigationStack {
            TextArea(text: $text, mono: true, minHeight: 300).padding()
                .navigationTitle(file.name)
                .toolbar {
                    ToolbarItem(placement: .cancellationAction) { Button("Cancel") { dismiss() } }
                    ToolbarItem(placement: .confirmationAction) {
                        Button("Save") {
                            let t = text
                            Task { await model.act(reload: .memory) { api, tok, id in try await api.putTopic(token: tok, bot: id, name: file.name, text: t) }; dismiss() }
                        }
                    }
                }
        }
        .tolkienPage()
        .task { text = (try? await app.api().topic(token: app.token, bot: model.bot.id, name: file.name)) ?? "" }
    }
}
