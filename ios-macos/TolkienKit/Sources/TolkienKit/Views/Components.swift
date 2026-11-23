import SwiftUI

/// TolkienAI's own mark: a sage rounded tile with a "T". Drawn here; no image asset (the real app icon is
/// an asset-catalog job on the Mac — see LAYOUT.md).
public struct BrandMark: View {
    public var size: CGFloat = 30
    public init(size: CGFloat = 30) { self.size = size }
    public var body: some View {
        RoundedRectangle(cornerRadius: size * 0.3).fill(Tolkien.sage)
            .frame(width: size, height: size)
            .overlay(Text("T").font(.system(size: size * 0.55, weight: .bold, design: .rounded)).foregroundStyle(Color(hex: "#10221d")))
            .accessibilityHidden(true)
    }
}

/// A bot's avatar: its colour and glyph, drawn here (the contract has no image files). `shape` lets the
/// mascot builder preview a body shape; the saved avatar is colour + glyph only.
public enum AvatarShape: String, CaseIterable, Identifiable {
    case circle, rounded, square, diamond
    public var id: String { rawValue }
}

public struct AvatarView: View {
    let avatar: Avatar
    var size: CGFloat
    var shape: AvatarShape
    public init(_ avatar: Avatar, size: CGFloat = 40, shape: AvatarShape = .circle) { self.avatar = avatar; self.size = size; self.shape = shape }
    public var body: some View {
        let c = Color(hex: avatar.color.isEmpty ? "#6fb39f" : avatar.color)
        ZStack {
            switch shape {
            case .circle: Circle().fill(c)
            case .rounded: RoundedRectangle(cornerRadius: size * 0.3).fill(c)
            case .square: RoundedRectangle(cornerRadius: size * 0.08).fill(c)
            case .diamond: RoundedRectangle(cornerRadius: size * 0.12).fill(c).rotationEffect(.degrees(45)).scaleEffect(0.72)
            }
            Text(avatar.glyph.isEmpty ? "·" : String(avatar.glyph.prefix(2)))
                .font(.system(size: size * 0.42, weight: .semibold, design: .rounded)).foregroundStyle(Color(hex: "#10221d"))
        }
        .frame(width: size, height: size)
        .accessibilityHidden(true)
    }
}

public struct Pill: View {
    public enum Tone { case plain, ok, warn, bad }
    let text: String, tone: Tone
    public init(_ text: String, tone: Tone = .plain) { self.text = text; self.tone = tone }
    public var body: some View {
        Text(text).font(.caption.weight(.medium))
            .padding(.horizontal, 8).padding(.vertical, 3)
            .background(bg, in: Capsule()).foregroundStyle(fg)
    }
    private var bg: Color { switch tone { case .plain: return Tolkien.surfaceHighest; case .ok: return Tolkien.sageDim; case .warn: return Tolkien.goldDim; case .bad: return Tolkien.badDim } }
    private var fg: Color { switch tone { case .plain: return Tolkien.textDim; case .ok: return Tolkien.ok; case .warn: return Tolkien.gold; case .bad: return Tolkien.bad } }
}

/// A rounded card on the surface colour.
public struct Card<Content: View>: View {
    let content: Content
    public init(@ViewBuilder _ content: () -> Content) { self.content = content() }
    public var body: some View {
        VStack(alignment: .leading, spacing: 10) { content }
            .padding(14).frame(maxWidth: .infinity, alignment: .leading)
            .background(Tolkien.surface, in: RoundedRectangle(cornerRadius: 14))
            .overlay(RoundedRectangle(cornerRadius: 14).stroke(Tolkien.line))
    }
}

public struct Faint: View {
    let text: String
    public init(_ text: String) { self.text = text }
    public var body: some View { Text(text).font(.footnote).foregroundStyle(Tolkien.textDim).fixedSize(horizontal: false, vertical: true) }
}

/// Marks a screen or block that is a layout placeholder: the contract (or the service) does not carry its
/// data yet. Visible on purpose so nobody mistakes it for a working feature.
public struct LayoutOnlyBanner: View {
    let what: String
    public init(_ what: String) { self.what = what }
    public var body: some View {
        HStack(alignment: .top, spacing: 8) {
            Image(systemName: "hammer").foregroundStyle(Tolkien.gold)
            Text("Layout only — \(what)").font(.footnote).foregroundStyle(Tolkien.gold)
        }
        .padding(10).frame(maxWidth: .infinity, alignment: .leading)
        .background(Tolkien.goldDim, in: RoundedRectangle(cornerRadius: 10))
    }
}

/// An honest empty state: says what is missing and why. Used wherever a list has no rows.
public struct EmptyNote: View {
    let title: String, detail: String
    public init(_ title: String, _ detail: String = "") { self.title = title; self.detail = detail }
    public var body: some View {
        VStack(spacing: 6) {
            Text(title).font(.headline)
            if !detail.isEmpty { Text(detail).font(.footnote).foregroundStyle(Tolkien.textDim).multilineTextAlignment(.center) }
        }.frame(maxWidth: .infinity).padding(.vertical, 28)
    }
}

public struct StatTile: View {
    let label: String, value: String
    public init(_ label: String, _ value: String) { self.label = label; self.value = value }
    public var body: some View {
        VStack(alignment: .leading, spacing: 2) {
            Text(value).font(.title3.weight(.semibold).monospacedDigit())
            Text(label).font(.caption).foregroundStyle(Tolkien.textDim)
        }
        .padding(10).frame(maxWidth: .infinity, alignment: .leading)
        .background(Tolkien.surfaceHigh, in: RoundedRectangle(cornerRadius: 10))
    }
}

public func compactCount(_ n: Int) -> String {
    if n >= 1_000_000 { return String(format: "%.1fM", Double(n) / 1_000_000) }
    if n >= 1_000 { return String(format: "%.1fk", Double(n) / 1_000) }
    return "\(n)"
}

/// The token counter chip (chat header): tokens for this conversation, tap-through to Usage on the platform shell.
public struct TokenCounter: View {
    let usage: Bucket
    public init(_ usage: Bucket) { self.usage = usage }
    public var body: some View {
        HStack(spacing: 4) {
            Image(systemName: "number.circle").imageScale(.small)
            Text(usage.turns == 0 ? "no turns yet" : "\(compactCount(usage.totalTokens)) tokens")
        }
        .font(.caption.monospacedDigit()).foregroundStyle(Tolkien.textDim)
        .padding(.horizontal, 8).padding(.vertical, 4).background(Tolkien.surface, in: Capsule())
        .accessibilityLabel(usage.turns == 0 ? "Token counter: no turns yet" : "Token counter: \(usage.totalTokens) tokens")
    }
}

/// Private mode. LAYOUT-ONLY: the contract has no field for it; the toggle flips `AppModel.privateMode`
/// and shows a lock badge, nothing more. Do not wire to the service until the server defines what it does.
public struct PrivateModeToggle: View {
    @Binding var isOn: Bool
    public init(isOn: Binding<Bool>) { _isOn = isOn }
    public var body: some View {
        Toggle(isOn: $isOn) { Label("Private mode", systemImage: isOn ? "lock.fill" : "lock.open") }
            .toggleStyle(.button)
            .accessibilityHint("Layout only. Not connected to the service yet.")
    }
}
