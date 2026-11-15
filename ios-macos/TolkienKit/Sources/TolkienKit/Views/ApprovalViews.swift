import SwiftUI

/// One approval request. Shown inline in the chat that asked, pinned above the composer while pending,
/// and listed (decided) in Approvals History. The action is shown in full before Approve is usable:
/// one yes is for one exact action (contract section 5).
public struct ApprovalCard: View {
    let approval: Approval
    let onDecide: ((Bool) -> Void)?       // nil → read-only (history)
    @State private var seen = false
    public init(_ approval: Approval, onDecide: ((Bool) -> Void)? = nil) { self.approval = approval; self.onDecide = onDecide }

    public var body: some View {
        Card {
            HStack {
                Label(approval.isPending ? "Needs your yes" : outcome, systemImage: approval.isPending ? "checkmark.shield" : "clock.arrow.circlepath")
                    .font(.subheadline.weight(.semibold)).foregroundStyle(approval.isPending ? Tolkien.gold : Tolkien.textDim)
                Spacer()
                if !approval.kind.isEmpty { Pill(approval.kind) }
            }
            Text(approval.action).font(.system(.callout, design: .monospaced))
                .padding(10).frame(maxWidth: .infinity, alignment: .leading)
                .background(Tolkien.background, in: RoundedRectangle(cornerRadius: 8))
                .textSelection(.enabled)
            if !approval.whyAsked.isEmpty { labeled("Why it asked", approval.whyAsked) }
            if !approval.agentReason.isEmpty { labeled("The bot's reason", approval.agentReason) }
            if !approval.effects.isEmpty { labeled("What it would do", approval.effects) }
            if approval.isPending, let onDecide {
                Toggle("I read the whole action above", isOn: $seen).font(.footnote)
                HStack {
                    Button("Deny", role: .destructive) { onDecide(false) }.buttonStyle(.bordered)
                    Button("Approve") { onDecide(true) }.buttonStyle(.borderedProminent).disabled(!seen)
                }
            } else if !approval.decisionNote.isEmpty {
                Faint(approval.decisionNote)
            }
        }
        .overlay(RoundedRectangle(cornerRadius: 14).stroke(approval.isPending ? Tolkien.gold : Color.clear))
    }

    private var outcome: String {
        switch approval.status {
        case "approved", "running", "done": return "Approved"
        case "denied": return "Denied"
        default: return approval.status.capitalized
        }
    }
    private func labeled(_ label: String, _ text: String) -> some View {
        VStack(alignment: .leading, spacing: 2) {
            Text(label.uppercased()).font(.caption2.weight(.medium)).foregroundStyle(Tolkien.textDim)
            Text(text).font(.footnote)
        }
    }
}

/// Approvals History: past decisions only, newest first. NOT a live tab — pending requests live in the chat
/// that asked and in the To review sheet.
public struct ApprovalsHistoryView: View {
    @EnvironmentObject var app: AppModel
    public init() {}
    public var body: some View {
        ScrollView {
            LazyVStack(spacing: 12) {
                if app.decidedApprovals.isEmpty {
                    EmptyNote("No decisions yet", "Requests you approve or deny show up here afterwards.")
                }
                ForEach(app.decidedApprovals) { ApprovalCard($0) }
            }.padding()
        }
        .navigationTitle("Approvals History")
        .task { await app.refresh() }
    }
}

/// "To review": every pending approval across the whole crew, from GET /api/v1/review. A sheet opened from
/// a badge button (iOS toolbar / macOS sidebar) — not a tab.
public struct ReviewSheet: View {
    @EnvironmentObject var app: AppModel
    @Environment(\.dismiss) private var dismiss
    public init() {}
    public var body: some View {
        NavigationStack {
            ScrollView {
                LazyVStack(spacing: 12) {
                    if app.reviewItems.isEmpty { EmptyNote("Nothing to review", "When a bot asks for a yes, it shows here and in its chat.") }
                    ForEach(app.reviewItems) { item in
                        VStack(alignment: .leading, spacing: 6) {
                            HStack(spacing: 8) {
                                AvatarView(item.botAvatar ?? Avatar(), size: 24)
                                Text(item.botName.isEmpty ? "TolkienAI" : item.botName).font(.subheadline.weight(.semibold))
                                if !item.taskTitle.isEmpty { Text("· \(item.taskTitle)").font(.footnote).foregroundStyle(Tolkien.textDim).lineLimit(1) }
                            }
                            ApprovalCard(item.approval) { approve in Task { await app.decide(item.approval, approve: approve) } }
                        }
                    }
                }.padding()
            }
            .navigationTitle("To review")
            .toolbar { ToolbarItem(placement: .confirmationAction) { Button("Done") { dismiss() } } }
        }
        .tolkienPage()
        .task { await app.refresh() }
    }
}
