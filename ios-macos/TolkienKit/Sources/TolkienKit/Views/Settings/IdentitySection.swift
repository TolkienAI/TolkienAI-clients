import SwiftUI

/// Identity: name, blurb, department, and the avatar mascot builder. The chief may only change its avatar
/// and group (contract section 6), so name and blurb are read-only for it.
struct IdentitySection: View {
    @ObservedObject var model: BotSettingsModel
    @State private var name = ""
    @State private var blurb = ""
    @State private var group = ""
    @State private var color = ""
    @State private var glyph = ""
    @State private var shape = AvatarShape.circle
    @State private var loaded = false

    private var bot: Bot { model.bot }
    private var changed: Bool {
        name != bot.name || blurb != bot.role || group != bot.group || color != bot.avatar.color || glyph != bot.avatar.glyph
    }

    var body: some View {
        SectionBody(section: .identity, model: model) {
            Card {
                MascotBuilder(color: $color, glyph: $glyph, shape: $shape, onReset: resetAvatar)
            }
            Card {
                FieldLabel("Name")
                TextField("Name", text: $name).textFieldStyle(.roundedBorder).disabled(bot.isChief)
                FieldLabel("Blurb")
                TextField("One line on what this bot is for", text: $blurb, axis: .vertical)
                    .lineLimit(2...4).textFieldStyle(.roundedBorder).disabled(bot.isChief)
                Faint("Shown in rosters, on your devices, and to other bots. Standing instructions belong in Soul, which has room for a full document.")
                FieldLabel("Department")
                GroupPicker(group: $group, existing: model.groupNames)
                SaveRow(enabled: changed, saved: model.savedFlash) {
                    Task {
                        await model.save(bot.isChief
                            ? BotFields(avatarColor: color, avatarGlyph: glyph, group: group)
                            : BotFields(name: name, role: blurb, avatarColor: color, avatarGlyph: glyph, group: group))
                    }
                }
            }
        }
        .onAppear(perform: fill)
        .onChange(of: model.bot) { _, _ in fill() }
    }

    private func fill() {
        guard !loaded || !changed else { return }
        name = bot.name; blurb = bot.role; group = bot.group; color = bot.avatar.color; glyph = bot.avatar.glyph; loaded = true
    }
    private func resetAvatar() { color = Tolkien.avatarPalette[0]; glyph = String(bot.name.prefix(1)).uppercased(); shape = .circle }
}

/// Pick one of the owner's groups, or name a new one (naming a group creates it).
struct GroupPicker: View {
    @Binding var group: String
    let existing: [String]
    var body: some View {
        VStack(alignment: .leading, spacing: 6) {
            if !existing.isEmpty {
                ScrollView(.horizontal, showsIndicators: false) {
                    HStack {
                        ForEach(existing, id: \.self) { g in
                            Button { group = g } label: { Pill(g, tone: g == group ? .ok : .plain) }.buttonStyle(.plain)
                        }
                        Button { group = "" } label: { Pill("none", tone: group.isEmpty ? .ok : .plain) }.buttonStyle(.plain)
                    }
                }
            }
            TextField("Or name a new group", text: $group).textFieldStyle(.roundedBorder)
        }
    }
}
