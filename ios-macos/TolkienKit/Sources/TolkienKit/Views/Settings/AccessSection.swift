import SwiftUI

/// Access: where this bot sits in the team — its department. (Which tools it may use is Permissions.)
struct AccessSection: View {
    @ObservedObject var model: BotSettingsModel
    @State private var group = ""
    var body: some View {
        SectionBody(section: .access, model: model) {
            Card {
                FieldLabel("Department")
                GroupPicker(group: $group, existing: model.groupNames)
                Faint("A group is only a name on the bot: naming one creates it, and a group with no bots disappears. The chief sits under Headquarters unless you give it a group.")
                SaveRow(enabled: group != model.bot.group, saved: model.savedFlash) { Task { await model.save(BotFields(group: group)) } }
            }
            LayoutOnlyBanner("per-device and per-door access (who may message this bot, and from where) has no field in the contract yet.")
        }
        .onAppear { group = model.bot.group }
        .onChange(of: model.bot.group) { _, g in group = g }
    }
}
