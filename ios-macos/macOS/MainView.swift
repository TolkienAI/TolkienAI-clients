import SwiftUI
import TolkienKit

/// Mac layout, matching the Windows window: a sidebar (search, inbox by department, Team map / Approvals History /
/// Status, To review) · a detail pane (chat or one of those screens) · a right inspector with the bot's settings.
struct MainView: View {
    @EnvironmentObject var app: AppModel
    @EnvironmentObject var nav: MacNav
    @State private var query = ""
    @State private var showReview = false

    var body: some View {
        NavigationSplitView {
            VStack(spacing: 0) {
                List(selection: Binding<MacNav.Selection?>(get: { nav.selection }, set: { if let s = $0 { nav.selection = s } })) {
                    InboxList(query: query) { bot in nav.selection = .bot(bot.id) }
                    Section("Tools") {
                        Label("Team map", systemImage: "person.3").tag(MacNav.Selection.team)
                        Label("Templates", systemImage: "sparkles").tag(MacNav.Selection.templates)
                        Label("Approvals History", systemImage: "clock.arrow.circlepath").tag(MacNav.Selection.history)
                        Label("Status", systemImage: "gauge.with.dots.needle.33percent").tag(MacNav.Selection.status)
                    }
                }
                .listStyle(.sidebar)
                Divider()
                HStack {
                    ReviewBadgeButton { showReview = true }
                    Spacer()
                }.padding(10)
            }
            .searchable(text: $query, placement: .sidebar, prompt: "Search bots")
            .navigationSplitViewColumnWidth(min: 240, ideal: 280, max: 360)
        } detail: {
            VStack(spacing: 0) {
                NoticeBar()
                DetailPane()
            }
        }
        .inspector(isPresented: $nav.inspectorOpen) {
            if case .bot(let id) = nav.selection, let bot = app.bots.first(where: { $0.id == id }) {
                BotInspector(app: app, bot: bot)
                    .id(bot.id)                 // a fresh settings model per bot
                    .inspectorColumnWidth(min: 320, ideal: 380, max: 520)
            } else {
                EmptyNote("Select a bot", "Pick a bot in the sidebar to see its settings.").inspectorColumnWidth(min: 320, ideal: 380, max: 520)
            }
        }
        .sheet(isPresented: $showReview) { ReviewSheet().frame(minWidth: 480, minHeight: 520) }
        .pollWhileVisible()
    }
}

private struct DetailPane: View {
    @EnvironmentObject var app: AppModel
    @EnvironmentObject var nav: MacNav
    var body: some View {
        switch nav.selection {
        case .bot(let id):
            if let bot = app.bots.first(where: { $0.id == id }) { MacChatHost(app: app, bot: bot).id(bot.id) }
            else { EmptyNote("Select a bot") }
        case .team:
            TeamView { bot in nav.selection = .bot(bot.id) }
        case .templates:
            TemplatesView { nav.selection = .team }
        case .history:
            ApprovalsHistoryView()
        case .status:
            StatusView()
        }
    }
}
