import SwiftUI

public extension Color {
    /// "#6fb39f" or "6fb39f". Anything unreadable becomes the sage accent so a bad avatar colour never hides a bot.
    init(hex: String) {
        var s = hex.trimmingCharacters(in: .whitespaces)
        if s.hasPrefix("#") { s.removeFirst() }
        guard s.count == 6, let v = UInt32(s, radix: 16) else { self = Tolkien.sage; return }
        self.init(red: Double((v >> 16) & 0xFF) / 255, green: Double((v >> 8) & 0xFF) / 255, blue: Double(v & 0xFF) / 255)
    }
}

/// TolkienAI's own look: charcoal #15171a / #1e2126, sage #6fb39f, gold #f0c060. Same palette as the
/// Android `Theme.kt` dark scheme. Dark-first: the layout forces the dark scheme; a light scheme (Android
/// has one) is a follow-up, listed in LAYOUT.md.
public enum Tolkien {
    public static let background = Color(hex: "#15171a")
    public static let surface = Color(hex: "#1e2126")
    public static let surfaceHigh = Color(hex: "#24282e")
    public static let surfaceHighest = Color(hex: "#2a2e35")
    public static let line = Color(hex: "#343840")
    public static let sage = Color(hex: "#6fb39f")
    public static let sageDim = Color(hex: "#24302b")
    public static let gold = Color(hex: "#f0c060")
    public static let goldDim = Color(hex: "#3a2f12")
    public static let text = Color(hex: "#e8e6e1")
    public static let textDim = Color(hex: "#9aa0a9")
    public static let ok = Color(hex: "#7fd19b")
    public static let bad = Color(hex: "#ff8f85")
    public static let badDim = Color(hex: "#3d1c1a")

    /// The avatar colours offered when making a bot (same list as Android `AvatarPalette`; sage is the chief's).
    public static let avatarPalette = ["#6fb39f", "#d98c5f", "#7aa2d6", "#c58fc9", "#d9c35f", "#8fc97a",
                                       "#d97a8c", "#5fc9c3", "#b3a16f", "#9a8fd9", "#d9a05f", "#6f9fb3"]
}

public extension View {
    /// The app-wide page: charcoal background, light text, dark scheme.
    func tolkienPage() -> some View {
        self.background(Tolkien.background.ignoresSafeArea())
            .foregroundStyle(Tolkien.text)
            .tint(Tolkien.sage)
            .preferredColorScheme(.dark)
    }
}

/// The credit line, in ONE place. Its wording belongs to a separate job — this file carries the line exactly
/// as the build brief quotes it and must not be edited as part of the iOS/macOS layout.
public enum Credit {
    public static let line = "Dreamed by Tolkien · Coded by Muse & Claude"
}
