import SwiftUI
import TolkienKit

// LAYOUT SCAFFOLD — never compiled. macOS target entry point. See ../LAYOUT.md.

@main
struct TolkienAIMacApp: App {
    @StateObject private var app = AppModel(platformName: "macos", deviceName: Host.current().localizedName ?? "Mac")
    @StateObject private var nav = MacNav()

    var body: some Scene {
        WindowGroup {
            Group {
                if app.isPaired { MainView() } else { PairingView() }
            }
            .environmentObject(app)
            .environmentObject(nav)
            .tolkienPage()
            .frame(minWidth: 900, minHeight: 560)
        }
        .commands {
            // A "Go" menu with keyboard shortcuts, the Mac way (Windows uses a header menu).
            CommandMenu("Go") {
                Button("Inbox") { nav.selection = .bot("chief") }.keyboardShortcut("1")
                Button("Team Map") { nav.selection = .team }.keyboardShortcut("2")
                Button("Approvals History") { nav.selection = .history }.keyboardShortcut("3")
                Button("Status") { nav.selection = .status }.keyboardShortcut("4")
                Divider()
                Button("Toggle Bot Settings") { nav.inspectorOpen.toggle() }.keyboardShortcut("i", modifiers: [.command, .option])
            }
        }

        // ⌘, — app-level settings (connection, notifications), where Mac users look for them.
        Settings {
            MacSettingsView().environmentObject(app).tolkienPage().frame(width: 460, height: 360)
        }
    }
}

/// What the main window shows, and whether the bot-settings inspector is open.
@MainActor
final class MacNav: ObservableObject {
    enum Selection: Hashable { case bot(String), team, templates, history, status }
    @Published var selection: Selection = .bot("chief")
    @Published var inspectorOpen = false
}
