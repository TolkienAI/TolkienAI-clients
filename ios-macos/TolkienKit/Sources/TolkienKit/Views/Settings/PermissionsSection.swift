import SwiftUI

/// Permissions: which of the chief's tools this bot may use. None ticked is chat-only (the default).
/// A tool here never loosens its leash: the allowlist, your approvals and the file jail still apply.
struct PermissionsSection: View {
    @ObservedObject var model: BotSettingsModel
    @State private var picked: Set<String> = []
    var body: some View {
        SectionBody(section: .permissions, model: model) {
            Card {
                if model.allTools.isEmpty { Faint("The list of tools has not been read yet (Status).") }
                ForEach(model.allTools, id: \.self) { tool in
                    if model.bot.isChief {
                        Text(tool).font(.system(.callout, design: .monospaced))
                    } else {
                        Toggle(isOn: Binding(get: { picked.contains(tool) }, set: { on in if on { picked.insert(tool) } else { picked.remove(tool) } })) {
                            Text(tool).font(.system(.callout, design: .monospaced))
                        }
                    }
                }
                if model.bot.isChief {
                    Faint("The chief has every tool; each bot's tools are cut from these.")
                } else {
                    Faint(picked.isEmpty ? "Chat-only: \(model.bot.name) can answer but cannot touch files, commands or the web."
                                         : "A tool here never loosens its leash: the allowlist, your approvals and the file jail still apply.")
                    SaveRow(enabled: picked != Set(model.bot.tools), saved: model.savedFlash) {
                        Task { await model.save(BotFields(tools: model.allTools.filter { picked.contains($0) })) }
                    }
                }
            }
        }
        .onAppear { picked = Set(model.bot.tools) }
        .onChange(of: model.bot.tools) { _, t in picked = Set(t) }
    }
}
