import SwiftUI
import TolkienKit

/// The chat detail pane on the Mac: shared ChatPane with a toolbar for the brain picker (chief), the token
/// counter, private mode and the settings-inspector toggle.
struct MacChatHost: View {
    @EnvironmentObject var app: AppModel
    @EnvironmentObject var nav: MacNav
    @StateObject private var chat: ChatModel
    let bot: Bot

    init(app: AppModel, bot: Bot) {
        self.bot = bot
        _chat = StateObject(wrappedValue: ChatModel(app: app, target: bot.isChief ? .chief : .bot(bot, thread: nil)))
    }

    var body: some View {
        ChatPane(chat: chat, speakerName: bot.name, speakerAvatar: bot.avatar)
            .navigationTitle(bot.name)
            .navigationSubtitle(bot.isChief ? "chief · your private agent" : (bot.role.isEmpty ? "bot" : bot.role))
            .toolbar {
                ToolbarItemGroup(placement: .primaryAction) {
                    if bot.isChief {
                        BrainPicker(brains: app.status?.brains ?? [], defaultBrain: app.status?.defaultBrain ?? "", selection: $chat.brain)
                            .frame(maxWidth: 200)
                    }
                    TokenCounter(chat.usage)
                    PrivateModeToggle(isOn: $app.privateMode)
                    Button { nav.inspectorOpen.toggle() } label: { Image(systemName: "sidebar.right") }
                        .help("Bot settings (⌥⌘I)")
                }
            }
    }
}
