import SwiftUI

/// The inbox: every bot as a row, grouped by the owner's departments (Headquarters first). Shared by the
/// iPhone Inbox tab and the Mac sidebar; the shell supplies `selection` handling.
/// Row = avatar, name, role tag, last-activity preview, thread count (same fields as the Windows sidebar).
public struct InboxList: View {
    @EnvironmentObject var app: AppModel
    let query: String
    let onSelect: (Bot) -> Void
    public init(query: String, onSelect: @escaping (Bot) -> Void) { self.query = query; self.onSelect = onSelect }

    public var body: some View {
        let visible = Departments.search(app.bots, query)
        let sections = Departments.of(visible)
        if visible.isEmpty {
            EmptyNote(query.isEmpty ? "No bots yet" : "No bot matches that search.",
                      query.isEmpty ? "The chief is always here; make a bot with New." : "")
        }
        ForEach(sections, id: \.title) { dept in
            Section(dept.title) {
                ForEach(dept.bots) { bot in
                    Button { onSelect(bot) } label: { InboxRow(bot: bot) }
                        .buttonStyle(.plain)
                }
            }
        }
    }
}

public struct InboxRow: View {
    let bot: Bot
    public init(bot: Bot) { self.bot = bot }
    public var body: some View {
        HStack(spacing: 12) {
            AvatarView(bot.avatar, size: 40)
            VStack(alignment: .leading, spacing: 2) {
                HStack(spacing: 6) {
                    Text(bot.name).font(.body.weight(.semibold)).lineLimit(1)
                    if !bot.role.isEmpty && !bot.isChief { Pill(bot.role) }
                }
                Text(preview).font(.footnote).foregroundStyle(previewColor).lineLimit(1)
            }
            Spacer(minLength: 4)
            if bot.threadCount > 0 { Text("\(bot.threadCount)").font(.caption.monospacedDigit()).foregroundStyle(Tolkien.textDim) }
        }
        .contentShape(Rectangle())
        .accessibilityElement(children: .combine)
    }
    private var preview: String {
        if bot.status == "waiting-review" { return "waiting for your yes" }
        if let last = bot.lastActivity, !last.preview.isEmpty { return last.preview }
        return bot.isChief ? "your private agent" : Transcript.statusWord(bot.status)
    }
    private var previewColor: Color { bot.status == "waiting-review" ? Tolkien.gold : Tolkien.textDim }
}

/// The "To review" badge button: pending approvals across the crew. Opens ReviewSheet.
public struct ReviewBadgeButton: View {
    @EnvironmentObject var app: AppModel
    let action: () -> Void
    public init(action: @escaping () -> Void) { self.action = action }
    public var body: some View {
        Button(action: action) {
            HStack(spacing: 6) {
                Image(systemName: "checkmark.shield")
                Text("To review")
                if app.pendingCount > 0 { Pill("\(app.pendingCount)", tone: .warn) }
            }
        }
        .tint(app.pendingCount > 0 ? Tolkien.gold : Tolkien.textDim)
        .accessibilityLabel("To review, \(app.pendingCount) waiting")
    }
}
