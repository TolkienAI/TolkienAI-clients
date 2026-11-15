import SwiftUI
import TolkienKit

// LAYOUT SCAFFOLD — never compiled. iPhone/iPad target entry point. See ../LAYOUT.md.

@main
struct TolkienAIApp: App {
    @StateObject private var app = AppModel(platformName: "ios", deviceName: UIDevice.current.name)

    var body: some Scene {
        WindowGroup {
            RootView()
                .environmentObject(app)
                .tolkienPage()
        }
    }
}

struct RootView: View {
    @EnvironmentObject var app: AppModel
    var body: some View {
        if app.isPaired {
            VStack(spacing: 0) {
                NoticeBar()
                MainTabs()
            }
        } else {
            PairingView()
        }
    }
}
