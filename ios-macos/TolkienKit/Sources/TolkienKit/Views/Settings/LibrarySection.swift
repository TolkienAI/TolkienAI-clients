import SwiftUI

/// Library: what GET /api/v1/library lists (shared across the crew, read-only here).
struct LibrarySection: View {
    @ObservedObject var model: BotSettingsModel
    var body: some View {
        SectionBody(section: .library, model: model) {
            if model.library.isEmpty { EmptyNote("The library is empty", "Items the crew shares show up here.") }
            ForEach(model.library) { item in
                Card {
                    HStack { Text(item.title).font(.headline); Spacer(); if !item.kind.isEmpty { Pill(item.kind) } }
                    if !item.summary.isEmpty { Text(item.summary).font(.footnote) }
                }
            }
        }
    }
}
