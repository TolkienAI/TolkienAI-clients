import SwiftUI

/// The chat pane: bubbles, inline approvals, pinned approvals above the composer, @-mention hints, the
/// composer. Shared by both platforms; the shell adds the header (title, brain picker, token counter,
/// private toggle, settings button) around it.
public struct ChatPane: View {
    @EnvironmentObject var app: AppModel
    @ObservedObject var chat: ChatModel
    let speakerName: String
    let speakerAvatar: Avatar
    public init(chat: ChatModel, speakerName: String, speakerAvatar: Avatar) {
        self.chat = chat; self.speakerName = speakerName; self.speakerAvatar = speakerAvatar
    }

    public var body: some View {
        VStack(spacing: 0) {
            ScrollViewReader { proxy in
                ScrollView {
                    LazyVStack(alignment: .leading, spacing: 10) {
                        if chat.items.isEmpty && !chat.sending {
                            EmptyNote("Say something to \(speakerName).",
                                      chat.target == .chief ? "Tag a bot with @name, a department with @group, or everyone with @everyone." : "A message here is a task for this bot.")
                        }
                        ForEach(chat.items) { item in row(item).id(item.id) }
                        if chat.sending { ThinkingRow(avatar: speakerAvatar) }
                    }.padding(.horizontal, 14).padding(.vertical, 10)
                }
                .onChange(of: chat.items.count) { _, _ in
                    if let last = chat.items.last { withAnimation { proxy.scrollTo(last.id, anchor: .bottom) } }
                }
            }
            Divider().overlay(Tolkien.line)
            // Pending approvals stay pinned here until answered. (The same cards also sit inline above, where they were asked.)
            if !chat.pinned.isEmpty {
                VStack(spacing: 8) {
                    ForEach(chat.pinned) { a in ApprovalCard(a) { ok in Task { await app.decide(a, approve: ok) } } }
                }.padding(.horizontal, 14).padding(.top, 8)
            }
            if let w = chat.warning { WarningBar(text: w, yes: { Task { await chat.confirmWarning() } }, no: { chat.cancelWarning() }) }
            if !chat.hints.isEmpty { MentionHintBar(hints: chat.hints) { tag in chat.draft = tag + " " } }
            Composer(draft: $chat.draft, canSend: !chat.sending, placeholder: "Message \(speakerName)") { Task { await chat.send() } }
        }
        .task { await chat.load() }
    }

    @ViewBuilder private func row(_ item: ChatItem) -> some View {
        switch item {
        case .message(_, let mine, let text, let speaker, let footer, let isError):
            Bubble(mine: mine, text: text, speaker: speaker, footer: footer, isError: isError)
        case .working(_, let status, let note):
            HStack { ThinkingRow(avatar: speakerAvatar, label: status + (note.isEmpty ? "" : " — \(note)")) }
        case .ask(let a):
            ApprovalCard(a, onDecide: a.isPending ? { ok in Task { await app.decide(a, approve: ok) } } : nil)
        case .note(_, let text):
            Text(text).font(.footnote).foregroundStyle(Tolkien.textDim).frame(maxWidth: .infinity)
        }
    }
}

struct Bubble: View {
    let mine: Bool, text: String, speaker: String, footer: String, isError: Bool
    var body: some View {
        HStack {
            if mine { Spacer(minLength: 48) }
            VStack(alignment: mine ? .trailing : .leading, spacing: 3) {
                if !speaker.isEmpty { Text(speaker).font(.caption.weight(.medium)).foregroundStyle(Tolkien.sage) }
                Text(text).textSelection(.enabled)
                    .padding(.horizontal, 14).padding(.vertical, 10)
                    .background(mine ? Tolkien.sageDim : (isError ? Tolkien.badDim : Tolkien.surface),
                                in: UnevenRoundedRectangle(topLeadingRadius: mine ? 14 : 4, bottomLeadingRadius: 14,
                                                           bottomTrailingRadius: mine ? 4 : 14, topTrailingRadius: 14))
                if !footer.isEmpty { Text(footer).font(.caption2).foregroundStyle(Tolkien.textDim) }
            }
            if !mine { Spacer(minLength: 48) }
        }
        .accessibilityElement(children: .combine)
    }
}

struct ThinkingRow: View {
    let avatar: Avatar
    var label = "thinking…"
    var body: some View {
        HStack(spacing: 8) {
            AvatarView(avatar, size: 24)
            ProgressView().controlSize(.small)
            Text(label).font(.footnote).foregroundStyle(Tolkien.textDim)
        }
    }
}

struct MentionHintBar: View {
    let hints: [MentionHint]
    let pick: (String) -> Void
    var body: some View {
        ScrollView(.horizontal, showsIndicators: false) {
            HStack {
                ForEach(hints) { h in
                    Button { pick(h.tag) } label: {
                        HStack(spacing: 6) {
                            Text(h.tag).fontWeight(.semibold).foregroundStyle(Tolkien.sage)
                            Text(h.label).foregroundStyle(Tolkien.textDim)
                        }.font(.footnote).padding(.horizontal, 10).padding(.vertical, 6)
                        .background(Tolkien.surface, in: Capsule())
                    }.buttonStyle(.plain)
                }
            }.padding(.horizontal, 14).padding(.top, 6)
        }
    }
}

struct WarningBar: View {
    let text: String
    let yes: () -> Void, no: () -> Void
    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            Label("This brain is uncensored", systemImage: "exclamationmark.triangle").font(.subheadline.weight(.semibold)).foregroundStyle(Tolkien.gold)
            Text(text).font(.footnote)
            HStack { Button("Cancel", action: no).buttonStyle(.bordered); Button("Send anyway", action: yes).buttonStyle(.borderedProminent) }
        }.padding(12).background(Tolkien.goldDim)
    }
}

/// The @-mention composer: a growing text field and a send button. Return sends on macOS (⌘↩ on iOS keyboards
/// with a return key adds a newline, matching Messages).
struct Composer: View {
    @Binding var draft: String
    let canSend: Bool
    let placeholder: String
    let send: () -> Void
    var body: some View {
        HStack(alignment: .bottom, spacing: 8) {
            TextField(placeholder, text: $draft, axis: .vertical)
                .lineLimit(1...6).textFieldStyle(.plain)
                .padding(.horizontal, 12).padding(.vertical, 9)
                .background(Tolkien.surface, in: RoundedRectangle(cornerRadius: 18))
                #if os(macOS)
                .onSubmit(send)
                #endif
            Button(action: send) { Image(systemName: "arrow.up.circle.fill").font(.system(size: 30)) }
                .buttonStyle(.plain).foregroundStyle(canSend && !draft.trimmingCharacters(in: .whitespaces).isEmpty ? Tolkien.sage : Tolkien.textDim)
                .disabled(!canSend || draft.trimmingCharacters(in: .whitespaces).isEmpty)
                .accessibilityLabel("Send")
        }.padding(.horizontal, 12).padding(.vertical, 8)
    }
}
