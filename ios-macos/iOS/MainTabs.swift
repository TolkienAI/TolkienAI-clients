import SwiftUI
import TolkienKit

/// iPhone navigation: a tab bar (Apple convention) in place of Android's drawer.
///   Inbox   — bots grouped by department → chat → bot settings
///   Team    — the team map
///   Templates — ready-made bots and team templates: Explore / Import / Share
///   History — Approvals History (past decisions; live requests are in chats and the To review sheet)
///   Status  — service, brains, token counter, private mode, unpair
/// There is deliberately no live "Approvals" tab.
struct MainTabs: View {
    @EnvironmentObject var app: AppModel
    var body: some View {
        TabView {
            NavigationStack { InboxScreen() }
                .tabItem { Label("Inbox", systemImage: "tray") }
                .badge(app.pendingCount)
            TeamTab()
                .tabItem { Label("Team", systemImage: "person.3") }
            NavigationStack { TemplatesView() }
                .tabItem { Label("Templates", systemImage: "sparkles") }
            NavigationStack { ApprovalsHistoryView() }
                .tabItem { Label("History", systemImage: "clock.arrow.circlepath") }
            NavigationStack { StatusView() }
                .tabItem { Label("Status", systemImage: "gauge.with.dots.needle.33percent") }
        }
        .task { await app.refresh() }
    }
}

/// The team tab: a tap on a bot pushes that bot's chat (same screen the inbox pushes).
private struct TeamTab: View {
    @State private var path: [String] = []
    var body: some View {
        NavigationStack(path: $path) {
            TeamView { bot in path.append(bot.id) }
                .navigationDestination(for: String.self) { id in ChatScreen(botId: id) }
        }
    }
}
