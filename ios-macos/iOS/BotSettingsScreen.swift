import SwiftUI
import TolkienKit

/// Per-bot settings on iPhone: an inset list of sections (Apple's Settings pattern) where each row pushes one
/// section's screen. Android/Windows use an accordion; iOS uses push navigation instead — see LAYOUT.md.
struct BotSettingsScreen: View {
    @StateObject private var model: BotSettingsModel

    init(app: AppModel, bot: Bot) {
        _model = StateObject(wrappedValue: BotSettingsModel(app: app, bot: bot))
    }

    var body: some View {
        List {
            Section {
                HStack(spacing: 12) {
                    AvatarView(model.bot.avatar, size: 52)
                    VStack(alignment: .leading) {
                        Text(model.bot.name).font(.headline)
                        Text(model.bot.role.isEmpty ? (model.bot.isChief ? "the chief" : "bot") : model.bot.role).font(.footnote).foregroundStyle(Tolkien.textDim)
                    }
                }
            }
            Section {
                ForEach(BotSettingsSection.allCases) { section in
                    NavigationLink {
                        ScrollView { BotSettingsSectionView(section: section, model: model).padding() }
                            .navigationTitle(section.title)
                            .navigationBarTitleDisplayMode(.inline)
                            .tolkienPage()
                    } label: {
                        Label(section.title, systemImage: section.symbol)
                    }
                }
            }
        }
        .navigationTitle("Settings")
        .navigationBarTitleDisplayMode(.inline)
        .scrollContentBackground(.hidden)
        .task { await model.load(.identity) }
    }
}
