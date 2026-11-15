import SwiftUI

/// Skills: the learned-skill list with an on/off toggle and delete per skill, and GitHub import
/// (“owner/repo” or a github.com URL). Endpoints: GET/PUT/DELETE …/skills, POST …/skills/import.
/// (The Android/Windows panels show a “not in the service yet” stub here; this is the first real layout.)
struct SkillsSection: View {
    @ObservedObject var model: BotSettingsModel
    @State private var repo = ""
    @State private var confirmDelete: Skill?

    var body: some View {
        SectionBody(section: .skills, model: model) {
            Card {
                Label("Learned skills", systemImage: "book").font(.headline)
                Faint("Import a skill from a GitHub repository. A skill the bot uses when it decides it is relevant; switch it off to keep it installed but unused.")
                HStack {
                    TextField("owner/repo or https://github.com/…", text: $repo).textFieldStyle(.roundedBorder)
                        #if os(iOS)
                        .textInputAutocapitalization(.never).autocorrectionDisabled().keyboardType(.URL)
                        #endif
                    Button("Import") {
                        let r = repo.trimmingCharacters(in: .whitespaces); repo = ""
                        Task { await model.act(reload: .skills) { api, t, id in try await api.importSkill(token: t, bot: id, repo: r) } }
                    }.disabled(repo.trimmingCharacters(in: .whitespaces).isEmpty)
                }
            }
            if model.skills.isEmpty { EmptyNote("No skills installed", "Import one above.") }
            ForEach(model.skills) { skill in
                Card {
                    HStack(alignment: .top) {
                        VStack(alignment: .leading, spacing: 4) {
                            Text(skill.name).font(.system(.body, design: .monospaced).weight(.semibold))
                            if !skill.summary.isEmpty { Text(skill.summary).font(.footnote).lineLimit(3) }
                            if !skill.source.isEmpty { Faint("Source: \(skill.source)") }
                        }
                        Spacer()
                        Toggle("", isOn: Binding(get: { skill.enabled }, set: { on in
                            Task { await model.act(reload: .skills) { api, t, id in try await api.setSkill(token: t, bot: id, name: skill.name, enabled: on) } }
                        })).labelsHidden().accessibilityLabel("\(skill.name) enabled")
                        Button(role: .destructive) { confirmDelete = skill } label: { Image(systemName: "trash") }.buttonStyle(.borderless)
                    }
                }
            }
        }
        .confirmationDialog("Remove this skill?", isPresented: Binding(get: { confirmDelete != nil }, set: { if !$0 { confirmDelete = nil } }),
                            presenting: confirmDelete) { s in
            Button("Remove \(s.name)", role: .destructive) {
                Task { await model.act(reload: .skills) { api, t, id in try await api.deleteSkill(token: t, bot: id, name: s.name) } }
            }
        }
    }
}
