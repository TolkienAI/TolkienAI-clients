import SwiftUI
import TolkienKit

/// One conversation on iPhone: the shared ChatPane under a navigation bar that carries the bot name, the token
/// counter, a menu (brain picker, private mode) and a gear that pushes the bot's settings.
struct ChatScreen: View {
    @EnvironmentObject var app: AppModel
    let botId: String
    var body: some View {
        if let bot = app.bots.first(where: { $0.id == botId }) {
            ChatHost(app: app, bot: bot)
        } else {
            EmptyNote("That bot is gone", "It was removed or the service is unreachable.")
        }
    }
}

private struct ChatHost: View {
    @EnvironmentObject var app: AppModel
    @StateObject private var chat: ChatModel
    let bot: Bot

    init(app: AppModel, bot: Bot) {
        self.bot = bot
        _chat = StateObject(wrappedValue: ChatModel(app: app, target: bot.isChief ? .chief : .bot(bot, thread: nil)))
    }

    var body: some View {
        ChatPane(chat: chat, speakerName: bot.name, speakerAvatar: bot.avatar)
            .navigationTitle(bot.name)
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .principal) {
                    VStack(spacing: 1) {
                        Text(bot.name).font(.headline)
                        TokenCounter(chat.usage)
                    }
                }
                ToolbarItemGroup(placement: .topBarTrailing) {
                    Menu {
                        if bot.isChief {
                            BrainPicker(brains: app.status?.brains ?? [], defaultBrain: app.status?.defaultBrain ?? "", selection: $chat.brain)
                        }
                        PrivateModeToggle(isOn: $app.privateMode)
                    } label: { Image(systemName: "slider.horizontal.3") }
                    NavigationLink { BotSettingsScreen(app: app, bot: bot) } label: { Image(systemName: "gearshape") }
                        .accessibilityLabel("Bot settings")
                }
            }
            .overlay(alignment: .top) {
                if app.privateMode { Pill("Private mode", tone: .warn).padding(.top, 6) }   // layout-only badge
            }
    }
}
