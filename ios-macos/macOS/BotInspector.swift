import SwiftUI
import TolkienKit

/// The bot-settings panel, as a right-hand inspector. A section menu on top (the Windows panel uses an accordion),
/// the chosen section's shared view below.
struct BotInspector: View {
    @StateObject private var model: BotSettingsModel
    @State private var section: BotSettingsSection = .identity

    init(app: AppModel, bot: Bot) { _model = StateObject(wrappedValue: BotSettingsModel(app: app, bot: bot)) }

    var body: some View {
        VStack(spacing: 0) {
            HStack(spacing: 10) {
                AvatarView(model.bot.avatar, size: 34)
                VStack(alignment: .leading) {
                    Text(model.bot.name).font(.headline).lineLimit(1)
                    Text(model.bot.isChief ? "chief" : (model.bot.role.isEmpty ? "bot" : model.bot.role)).font(.caption).foregroundStyle(Tolkien.textDim).lineLimit(1)
                }
                Spacer()
            }.padding(12)
            Picker("Section", selection: $section) {
                ForEach(BotSettingsSection.allCases) { Label($0.title, systemImage: $0.symbol).tag($0) }
            }
            .pickerStyle(.menu).padding(.horizontal, 12).padding(.bottom, 8)
            Divider()
            ScrollView { BotSettingsSectionView(section: section, model: model).padding(12) }
        }
    }
}
