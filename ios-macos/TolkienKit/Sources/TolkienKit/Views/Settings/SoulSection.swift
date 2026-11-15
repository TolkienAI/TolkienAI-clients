import SwiftUI

/// Soul: the bot's standing instructions, a full document (the `personality` field).
struct SoulSection: View {
    @ObservedObject var model: BotSettingsModel
    @State private var text = ""
    @State private var filled = false

    var body: some View {
        SectionBody(section: .soul, model: model) {
            Card {
                FieldLabel("Soul")
                TextArea(text: $text, minHeight: 260)
                Faint("Who this bot is and how it works, in your words. It is read at the start of every conversation.")
                SaveRow(enabled: text != model.bot.personality, saved: model.savedFlash) {
                    Task { await model.save(BotFields(personality: text)) }
                }
            }
        }
        .onChange(of: model.bot.personality) { _, v in if !filled || text.isEmpty { text = v; filled = true } }
        .onAppear { text = model.bot.personality; filled = true }
    }
}
