import SwiftUI

/// Model: which brain the bot prefers. “The chief's default” follows whichever brain is the default that day.
/// The chief itself has no choice here: it runs on the default brain.
struct ModelSection: View {
    @ObservedObject var model: BotSettingsModel
    @State private var choice = ""
    var body: some View {
        SectionBody(section: .model, model: model) {
            Card {
                if model.bot.isChief {
                    Text("Brain").font(.headline)
                    Text(model.bot.brainEffective.isEmpty ? model.defaultBrain : model.bot.brainEffective)
                    Faint("The chief runs on the default brain. Change it in the service's settings; every bot set to “the chief's default” follows.")
                } else {
                    BrainChoiceList(brains: model.brains, defaultBrain: model.defaultBrain, choice: $choice)
                    SaveRow(enabled: choice != (model.bot.brain ?? ""), saved: model.savedFlash) { Task { await model.save(BotFields(brain: choice)) } }
                }
            }
        }
        .onAppear { choice = model.bot.brain ?? "" }
        .onChange(of: model.bot.brain) { _, b in choice = b ?? "" }
    }
}
