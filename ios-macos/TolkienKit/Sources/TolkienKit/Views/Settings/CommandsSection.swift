import SwiftUI

/// Custom /commands: a short command for something asked often. “/name” in a chat runs it; anything after the
/// name fills in {input}. GET/POST/DELETE /api/v1/commands.
struct CommandsSection: View {
    @ObservedObject var model: BotSettingsModel
    @State private var name = ""
    @State private var summary = ""
    @State private var prompt = ""
    var body: some View {
        SectionBody(section: .commands, model: model) {
            Card {
                Label("Write a command", systemImage: "square.and.pencil").font(.headline)
                Faint("Give the bot a short command for something you ask often. Type /name in a chat to run it. Anything after the name fills in {input}.")
                HStack {
                    TextField("/ name", text: $name).textFieldStyle(.roundedBorder)
                        #if os(iOS)
                        .textInputAutocapitalization(.never).autocorrectionDisabled()
                        #endif
                    TextField("What it does, in one line", text: $summary).textFieldStyle(.roundedBorder)
                }
                TextArea(text: $prompt, minHeight: 100)
                Button("Save command") {
                    let n = name.trimmingCharacters(in: CharacterSet(charactersIn: "/ ")), s = summary, p = prompt
                    name = ""; summary = ""; prompt = ""
                    Task { await model.act(reload: .commands) { api, t, _ in try await api.saveCommand(token: t, name: n, summary: s, prompt: p) } }
                }.buttonStyle(.borderedProminent).disabled(name.isEmpty || prompt.isEmpty)
            }
            ForEach(model.commands) { c in
                Card {
                    HStack(alignment: .top) {
                        VStack(alignment: .leading, spacing: 3) {
                            Text("/" + c.name).font(.system(.body, design: .monospaced).weight(.semibold))
                            if !c.summary.isEmpty { Text(c.summary).font(.footnote) }
                            Faint(c.prompt)
                        }
                        Spacer()
                        Button(role: .destructive) {
                            Task { await model.act(reload: .commands) { api, t, _ in try await api.deleteCommand(token: t, name: c.name) } }
                        } label: { Image(systemName: "trash") }.buttonStyle(.borderless)
                    }
                }
            }
        }
    }
}
