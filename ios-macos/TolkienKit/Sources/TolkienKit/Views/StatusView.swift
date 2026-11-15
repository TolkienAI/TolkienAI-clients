import SwiftUI

/// Status: the service's version and brains, the usage totals (token counter), the private-mode toggle, and
/// Unpair. From GET /api/status. Same content on both platforms.
public struct StatusView: View {
    @EnvironmentObject var app: AppModel
    @State private var confirmUnpair = false
    public init() {}

    public var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 14) {
                if let s = app.status {
                    Card {
                        FieldLabel("Service")
                        Text("TolkienAI \(s.version)").font(.headline)
                        Faint(app.baseURL)
                        if !s.commandPolicy.isEmpty { Faint("Command policy: \(s.commandPolicy)") }
                    }
                    Card {
                        FieldLabel("Brains")
                        ForEach(s.brains) { b in
                            HStack {
                                VStack(alignment: .leading) {
                                    Text(b.name + (b.name == s.defaultBrain ? "  (default)" : "")).font(.body.weight(.medium))
                                    Faint([b.label, b.model].filter { !$0.isEmpty }.joined(separator: " · "))
                                    if !b.isReady && !b.ownerAction.isEmpty { Text(b.ownerAction).font(.footnote).foregroundStyle(Tolkien.gold) }
                                }
                                Spacer()
                                Pill(b.state, tone: b.isReady ? .ok : .warn)
                            }
                        }
                    }
                    Card {
                        FieldLabel("Token counter")
                        usageRow("Since reset", s.sinceReset)
                        usageRow("All time", s.allTime)
                        if app.sessionUsage.turns > 0 { usageRow("This session", app.sessionUsage) }
                    }
                } else {
                    EmptyNote("Status not read yet", "Pull to refresh, or check Tailscale.")
                }
                Card {
                    FieldLabel("Privacy")
                    PrivateModeToggle(isOn: $app.privateMode)
                    LayoutOnlyBanner("private mode is not connected to the service yet; it only changes this device's display.")
                }
                Card {
                    FieldLabel("This device")
                    Faint("Paired as \(app.deviceName).")
                    Button("Unpair this device", role: .destructive) { confirmUnpair = true }
                }
            }.padding()
        }
        .navigationTitle("Status")
        .task { await app.refresh() }
        .confirmationDialog("Unpair this device?", isPresented: $confirmUnpair) {
            Button("Unpair", role: .destructive) { Task { await app.unpair() } }
        } message: { Text("The token is removed from this device and revoked on the service.") }
    }

    private func usageRow(_ title: String, _ b: Bucket) -> some View {
        VStack(alignment: .leading, spacing: 6) {
            Text(title).font(.footnote).foregroundStyle(Tolkien.textDim)
            HStack(spacing: 8) {
                StatTile("turns", "\(b.turns)"); StatTile("tokens", compactCount(b.totalTokens)); StatTile("est. cost", String(format: "$%.2f", b.estCostUsd))
            }
        }
    }
}

/// The error/notice line both shells show above their content (service older than 0.5.0, 409 text, unreachable…).
public struct NoticeBar: View {
    @EnvironmentObject var app: AppModel
    public init() {}
    public var body: some View {
        if let n = app.notice {
            HStack(alignment: .top) {
                Image(systemName: "exclamationmark.circle").foregroundStyle(Tolkien.bad)
                Text(n).font(.footnote).foregroundStyle(Tolkien.text)
                Spacer()
                Button { app.notice = nil } label: { Image(systemName: "xmark") }.buttonStyle(.plain).accessibilityLabel("Dismiss")
            }.padding(10).background(Tolkien.badDim)
        }
    }
}

/// Re-reads the shell data every 5 s while it is on screen (contract section 5: no push in v1).
public struct PollWhileVisible: ViewModifier {
    @EnvironmentObject var app: AppModel
    public func body(content: Content) -> some View {
        content.task {
            while !Task.isCancelled {
                await app.refresh()
                try? await Task.sleep(nanoseconds: 5_000_000_000)
            }
        }
    }
}
public extension View { func pollWhileVisible() -> some View { modifier(PollWhileVisible()) } }
