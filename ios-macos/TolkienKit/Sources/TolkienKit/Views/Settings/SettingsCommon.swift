import SwiftUI

/// Wraps every section: loads its data when it appears, and says so plainly when the service has no such
/// endpoint (404) instead of showing an empty list that looks like "you have none".
struct SectionBody<Content: View>: View {
    let section: BotSettingsSection
    @ObservedObject var model: BotSettingsModel
    @ViewBuilder var content: () -> Content

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            if section.isLayoutOnly { LayoutOnlyBanner("this section is a placeholder; the service has no endpoint for it yet.") }
            if model.unavailable.contains(section) {
                Card { Text("Not on this service yet").font(.headline)
                    Faint("The service answered “not found” for \(section.title). It fills in when the service gains this feature.") }
            } else {
                content()
            }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .task { await model.load(section) }
    }
}

struct SaveRow: View {
    let enabled: Bool
    let saved: Bool
    let action: () -> Void
    var body: some View {
        HStack {
            Button("Save", action: action).buttonStyle(.borderedProminent).disabled(!enabled)
            if saved { Label("Saved", systemImage: "checkmark").font(.footnote).foregroundStyle(Tolkien.ok) }
        }
    }
}

struct FieldLabel: View {
    let text: String
    init(_ t: String) { text = t }
    var body: some View { Text(text.uppercased()).font(.caption.weight(.medium)).foregroundStyle(Tolkien.textDim) }
}

/// A multi-line editor on the surface colour (Soul, MEMORY.md, command prompt).
struct TextArea: View {
    @Binding var text: String
    var mono = false
    var minHeight: CGFloat = 140
    var body: some View {
        TextEditor(text: $text)
            .font(mono ? .system(.callout, design: .monospaced) : .body)
            .scrollContentBackground(.hidden)
            .padding(8).frame(minHeight: minHeight)
            .background(Tolkien.surface, in: RoundedRectangle(cornerRadius: 10))
            .overlay(RoundedRectangle(cornerRadius: 10).stroke(Tolkien.line))
    }
}

/// Renders one section by value, so a platform shell only needs to pick a `BotSettingsSection`.
public struct BotSettingsSectionView: View {
    let section: BotSettingsSection
    @ObservedObject var model: BotSettingsModel
    public init(section: BotSettingsSection, model: BotSettingsModel) { self.section = section; self.model = model }
    public var body: some View {
        switch section {
        case .identity: IdentitySection(model: model)
        case .soul: SoulSection(model: model)
        case .skills: SkillsSection(model: model)
        case .memory: MemorySection(model: model)
        case .library: LibrarySection(model: model)
        case .routines: RoutinesSection(model: model)
        case .access: AccessSection(model: model)
        case .model: ModelSection(model: model)
        case .permissions: PermissionsSection(model: model)
        case .voiceAlerts: VoiceAlertsSection(model: model)
        case .history: HistorySection(model: model)
        case .usage: UsageSection(model: model)
        case .commands: CommandsSection(model: model)
        }
    }
}
