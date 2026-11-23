import SwiftUI

/// Pairing: the address of the service (a tailnet address) and the one-time code from `tolkienai pair`
/// on your service host. The token is stored in the Keychain by AppModel and never shown.
public struct PairingView: View {
    @EnvironmentObject var app: AppModel
    @State private var url = "https://"
    @State private var code = ""
    public init() {}

    public var body: some View {
        ScrollView {
            VStack(spacing: 16) {
                BrandMark(size: 56)
                Text("Welcome to TolkienAI").font(.title.weight(.semibold))
                Faint("Pair this device with your TolkienAI. On the computer that runs it, make a one-time code with “tolkienai pair”, then enter it here.")
                    .multilineTextAlignment(.center)
                VStack(alignment: .leading, spacing: 6) {
                    Text("Address").font(.footnote.weight(.medium)).foregroundStyle(Tolkien.textDim)
                    TextField("https://name.tailnet.ts.net", text: $url)
                        .textFieldStyle(.roundedBorder)
                        #if os(iOS)
                        .textInputAutocapitalization(.never).keyboardType(.URL).autocorrectionDisabled()
                        #endif
                    Text("Pairing code").font(.footnote.weight(.medium)).foregroundStyle(Tolkien.textDim).padding(.top, 6)
                    TextField("ABCD-2345", text: $code)
                        .textFieldStyle(.roundedBorder).font(.system(.body, design: .monospaced))
                        #if os(iOS)
                        .textInputAutocapitalization(.characters).autocorrectionDisabled()
                        #endif
                }
                Button { Task { await app.pair(url: url, code: code) } } label: {
                    HStack { if app.busy { ProgressView().controlSize(.small) }; Text("Pair this device") }.frame(maxWidth: .infinity)
                }
                .buttonStyle(.borderedProminent).controlSize(.large)
                .disabled(app.busy || code.trimmingCharacters(in: .whitespaces).isEmpty)
                if let n = app.notice { Text(n).font(.footnote).foregroundStyle(Tolkien.bad).multilineTextAlignment(.center) }
                Faint("Only tailnet addresses work. Turn Tailscale on first.")
                Text(Credit.line).font(.caption2).foregroundStyle(Tolkien.textDim).padding(.top, 20)
            }
            .frame(maxWidth: 440).padding(28).frame(maxWidth: .infinity)
        }
        .tolkienPage()
    }
}
