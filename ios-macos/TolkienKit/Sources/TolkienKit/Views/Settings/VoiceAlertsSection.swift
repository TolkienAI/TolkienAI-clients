import SwiftUI

/// Voice & alerts — LAYOUT ONLY. The contract has no voice or alert settings, and push needs APNs + a
/// Mac to set up. These switches keep their value on this device (@AppStorage) and change nothing else.
struct VoiceAlertsSection: View {
    @ObservedObject var model: BotSettingsModel
    @AppStorage("layout.voice.speakReplies") private var speak = false
    @AppStorage("layout.alerts.approval") private var alertApproval = true
    @AppStorage("layout.alerts.taskDone") private var alertDone = false

    var body: some View {
        SectionBody(section: .voiceAlerts, model: model) {
            Card {
                FieldLabel("Voice")
                Toggle("Read replies aloud", isOn: $speak)
                FieldLabel("Alerts")
                Toggle("When a bot needs my yes", isOn: $alertApproval)
                Toggle("When a task finishes", isOn: $alertDone)
                Faint("Alerts will arrive as push notifications once the service can send them (see LAYOUT.md, “Needs a Mac”).")
            }
        }
    }
}
