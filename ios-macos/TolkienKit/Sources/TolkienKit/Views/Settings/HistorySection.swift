import SwiftUI

/// History: this bot's past chats and tasks (GET …/history), newest first.
struct HistorySection: View {
    @ObservedObject var model: BotSettingsModel
    var body: some View {
        SectionBody(section: .history, model: model) {
            if model.history.isEmpty { EmptyNote("No chats or tasks yet") }
            ForEach(model.history) { h in
                Card {
                    HStack { Text(h.title.isEmpty ? "Untitled" : h.title).font(.headline).lineLimit(1); Spacer()
                        if !h.status.isEmpty { Pill(Transcript.statusWord(h.status), tone: h.status == "failed" ? .bad : .plain) } }
                    if !h.preview.isEmpty { Text(h.preview).font(.footnote).lineLimit(3) }
                    Faint(h.at)
                }
            }
        }
    }
}
