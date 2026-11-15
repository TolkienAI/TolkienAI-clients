import SwiftUI

/// Picks a brain from the service's list (GET /api/status → brains). `selection == nil` means
/// "the default brain". Used in the chat header (per conversation) and in Model settings (per bot).
public struct BrainPicker: View {
    let brains: [BrainStatus]
    let defaultBrain: String
    @Binding var selection: String?
    public init(brains: [BrainStatus], defaultBrain: String, selection: Binding<String?>) {
        self.brains = brains; self.defaultBrain = defaultBrain; _selection = selection
    }
    public var body: some View {
        Picker("Brain", selection: $selection) {
            Text("Default" + (defaultBrain.isEmpty ? "" : " (\(defaultBrain))")).tag(String?.none)
            ForEach(brains) { b in
                Text(b.name + (b.isReady ? "" : " — \(b.state)")).tag(Optional(b.name))
            }
        }
    }
}

/// The rows form of the picker, with detail lines and the abliterated warning (Model settings).
public struct BrainChoiceList: View {
    let brains: [BrainStatus]
    let defaultBrain: String
    @Binding var choice: String          // "" = the chief's default
    public init(brains: [BrainStatus], defaultBrain: String, choice: Binding<String>) {
        self.brains = brains; self.defaultBrain = defaultBrain; _choice = choice
    }
    public var body: some View {
        VStack(alignment: .leading, spacing: 4) {
            row("The chief's default" + (defaultBrain.isEmpty ? "" : " (\(defaultBrain))"), detail: "", value: "")
            ForEach(brains) { b in
                row(b.name, detail: [b.label, b.model, b.kind == "standard" ? "" : b.kind, b.isReady ? "" : b.state]
                        .filter { !$0.isEmpty }.joined(separator: " · "), value: b.name)
            }
            if brains.isEmpty { Faint("The list of brains has not been read yet (Status).") }
            if brains.first(where: { $0.name == choice })?.kind == "abliterated" {
                Text("An abliterated brain: every task will show a warning and ask you to confirm first. Short jobs only.")
                    .font(.footnote).foregroundStyle(Tolkien.gold)
            }
        }
    }
    private func row(_ title: String, detail: String, value: String) -> some View {
        Button { choice = value } label: {
            HStack(alignment: .top) {
                Image(systemName: choice == value ? "largecircle.fill.circle" : "circle").foregroundStyle(Tolkien.sage)
                VStack(alignment: .leading) {
                    Text(title)
                    if !detail.isEmpty { Text(detail).font(.caption).foregroundStyle(Tolkien.textDim) }
                }
                Spacer()
            }.contentShape(Rectangle())
        }.buttonStyle(.plain)
    }
}
