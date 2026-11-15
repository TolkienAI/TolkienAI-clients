import SwiftUI

/// Routines: recurring prompts. GET/POST/DELETE /api/v1/routines. How a schedule is written (cron text,
/// “every day 9:00”, …) is the service's call; the field is free text until the contract says otherwise.
struct RoutinesSection: View {
    @ObservedObject var model: BotSettingsModel
    @State private var name = ""
    @State private var schedule = ""
    @State private var prompt = ""

    var body: some View {
        SectionBody(section: .routines, model: model) {
            Card {
                FieldLabel("New routine")
                TextField("Name", text: $name).textFieldStyle(.roundedBorder)
                TextField("When (as the service reads it)", text: $schedule).textFieldStyle(.roundedBorder)
                TextArea(text: $prompt, minHeight: 90)
                Button("Save routine") {
                    let (n, s, p) = (name, schedule, prompt); name = ""; schedule = ""; prompt = ""
                    Task { await model.act(reload: .routines) { api, t, _ in try await api.saveRoutine(token: t, name: n, schedule: s, prompt: p) } }
                }.buttonStyle(.borderedProminent).disabled(name.isEmpty || schedule.isEmpty || prompt.isEmpty)
            }
            if model.routines.isEmpty { EmptyNote("No routines", "A routine runs a prompt on a schedule.") }
            ForEach(model.routines) { r in
                Card {
                    HStack {
                        VStack(alignment: .leading, spacing: 3) {
                            Text(r.name).font(.headline)
                            Faint(r.schedule + (r.nextRun.isEmpty ? "" : " · next \(r.nextRun)"))
                            Text(r.prompt).font(.footnote).lineLimit(3)
                        }
                        Spacer()
                        Button(role: .destructive) {
                            Task { await model.act(reload: .routines) { api, t, _ in try await api.deleteRoutine(token: t, id: r.id) } }
                        } label: { Image(systemName: "trash") }.buttonStyle(.borderless)
                    }
                }
            }
        }
    }
}
