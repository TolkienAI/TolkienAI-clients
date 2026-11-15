import SwiftUI
import TolkienKit

/// Inbox tab: bots grouped by department, searchable. A tap pushes the chat. Toolbar: To review (sheet).
struct InboxScreen: View {
    @EnvironmentObject var app: AppModel
    @State private var query = ""
    @State private var path: [String] = []
    @State private var showReview = false

    var body: some View {
        NavigationStack(path: $path) {
            List {
                InboxList(query: query) { bot in path.append(bot.id) }
                    .listRowBackground(Tolkien.background)
            }
            .listStyle(.plain)
            .scrollContentBackground(.hidden)
            .navigationTitle("Inbox")
            .searchable(text: $query, prompt: "Search bots")
            .navigationDestination(for: String.self) { id in ChatScreen(botId: id) }
            .toolbar {
                ToolbarItem(placement: .topBarLeading) { BrandMark(size: 26) }
                ToolbarItem(placement: .topBarTrailing) { ReviewBadgeButton { showReview = true } }
            }
            .refreshable { await app.refresh() }
            .pollWhileVisible()
        }
        .sheet(isPresented: $showReview) { ReviewSheet() }
    }
}
