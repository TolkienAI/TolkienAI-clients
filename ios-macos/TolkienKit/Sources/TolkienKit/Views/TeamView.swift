import SwiftUI

/// The team map: Headquarters (the chief) on top, each department as a card of its bots. Tapping a bot
/// calls `onSelect`. Mirrors Android `TeamMapScreen` / Windows "Team map".
public struct TeamView: View {
    @EnvironmentObject var app: AppModel
    let onSelect: (Bot) -> Void
    public init(onSelect: @escaping (Bot) -> Void) { self.onSelect = onSelect }

    public var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 16) {
                if !app.crewAvailable {
                    Card { Text("No team on this service yet").font(.headline)
                        Faint("The service is older than 0.5.0, so only the chief is shown.") }
                }
                ForEach(Departments.of(app.bots), id: \.title) { dept in
                    VStack(alignment: .leading, spacing: 8) {
                        Text(dept.title.uppercased()).font(.caption.weight(.medium)).foregroundStyle(Tolkien.textDim)
                        LazyVGrid(columns: [GridItem(.adaptive(minimum: 150), spacing: 10)], spacing: 10) {
                            ForEach(dept.bots) { bot in
                                Button { onSelect(bot) } label: {
                                    VStack(spacing: 6) {
                                        AvatarView(bot.avatar, size: 48)
                                        Text(bot.name).font(.subheadline.weight(.semibold)).lineLimit(1)
                                        Text(bot.isChief ? "chief" : (bot.role.isEmpty ? "bot" : bot.role)).font(.caption).foregroundStyle(Tolkien.textDim).lineLimit(1)
                                        Pill(Transcript.statusWord(bot.status), tone: bot.status == "waiting-review" ? .warn : (bot.status == "idle" ? .plain : .ok))
                                    }
                                    .frame(maxWidth: .infinity).padding(12)
                                    .background(Tolkien.surface, in: RoundedRectangle(cornerRadius: 14))
                                }.buttonStyle(.plain)
                            }
                        }
                    }
                }
            }.padding()
        }
        .navigationTitle("Team")
    }
}
