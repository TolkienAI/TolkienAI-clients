import SwiftUI

/// The avatar mascot builder. What the contract stores is a colour and a glyph (`avatar: {color, glyph}`),
/// so those two controls are real and saved. The body-shape row only changes the preview here; saving a shape,
/// facial expressions, seasonal sets, image upload and "generate with AI" all need server support and
/// artwork that do not exist — they are NOT built, and the banner says so. TolkienAI's own drawing, not
/// anyone else's mascot art.
struct MascotBuilder: View {
    @Binding var color: String
    @Binding var glyph: String
    @Binding var shape: AvatarShape
    let onReset: () -> Void

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack {
                FieldLabel("Avatar")
                Spacer()
                Button("Reset", action: onReset).font(.footnote)
            }
            AvatarView(Avatar(color: color, glyph: glyph), size: 96, shape: shape).frame(maxWidth: .infinity)

            FieldLabel("Glyph")
            TextField("One or two characters", text: $glyph).textFieldStyle(.roundedBorder)
                .onChange(of: glyph) { _, v in if v.count > 2 { glyph = String(v.prefix(2)) } }

            FieldLabel("Color")
            LazyVGrid(columns: [GridItem(.adaptive(minimum: 40), spacing: 10)], spacing: 10) {
                ForEach(Tolkien.avatarPalette, id: \.self) { hex in
                    Button { color = hex } label: {
                        Circle().fill(Color(hex: hex)).frame(width: 36, height: 36)
                            .overlay(Circle().stroke(Tolkien.text, lineWidth: color.lowercased() == hex ? 3 : 0))
                    }.buttonStyle(.plain).accessibilityLabel("Color \(hex)")
                }
            }

            FieldLabel("Shape (preview only)")
            Picker("Shape", selection: $shape) {
                ForEach(AvatarShape.allCases) { Text($0.rawValue.capitalized).tag($0) }
            }.pickerStyle(.segmented)

            LayoutOnlyBanner("shape, expressions, seasonal sets, image upload and AI generation are not in the service's avatar yet. Only color and glyph are saved.")
        }
    }
}
