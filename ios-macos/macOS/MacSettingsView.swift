import SwiftUI
import TolkienKit

/// ⌘, window: connection and notifications. Per-bot settings live in the inspector, not here.
struct MacSettingsView: View {
    @EnvironmentObject var app: AppModel
    @State private var confirm = false
    var body: some View {
        TabView {
            Form {
                LabeledContent("Service", value: app.isPaired ? app.baseURL : "not paired")
                LabeledContent("This Mac", value: app.deviceName)
                Button("Unpair this Mac", role: .destructive) { confirm = true }.disabled(!app.isPaired)
            }
            .formStyle(.grouped)
            .tabItem { Label("Connection", systemImage: "network") }

            Form {
                LayoutOnlyBanner("push notifications need an Apple Developer account, APNs and a service-side sender. Nothing is wired.")
            }
            .formStyle(.grouped)
            .tabItem { Label("Notifications", systemImage: "bell") }
        }
        .confirmationDialog("Unpair this Mac?", isPresented: $confirm) {
            Button("Unpair", role: .destructive) { Task { await app.unpair() } }
        }
    }
}
