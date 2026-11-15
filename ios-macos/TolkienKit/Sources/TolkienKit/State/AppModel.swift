import SwiftUI

/// Everything the screens share: the pairing, the crew, status, approvals. One instance per app, passed in
/// the environment. @MainActor so views can bind to it directly.
@MainActor
public final class AppModel: ObservableObject {
    // pairing
    @Published public private(set) var baseURL = ""
    @Published public private(set) var token = ""
    public var isPaired: Bool { !token.isEmpty }

    // the crew
    @Published public var bots: [Bot] = []
    @Published public var reviewItems: [ReviewItem] = []
    @Published public var crewAvailable = true
    @Published public var status: ServiceStatus?
    /// Pending and past approvals, as last read: inline cards, the pin and Approvals History come from here.
    @Published public var approvals: [Approval] = []

    // chrome
    @Published public var notice: String?
    @Published public var busy = false
    /// LAYOUT-ONLY: private mode has no server field in the contract yet. This flag only drives the UI
    /// (a lock badge and a note); it does not change what the service stores. See LAYOUT.md.
    @Published public var privateMode = false
    /// Running total for this app session, summed from the `counter.session` of chat replies.
    @Published public var sessionUsage = Bucket()

    private let store: TokenStore
    public let platformName: String      // "ios" | "macos" — sent at pairing; see LAYOUT.md "Contract questions"
    public let deviceName: String
    private var client: APIClient?

    public init(store: TokenStore = KeychainTokenStore(), platformName: String, deviceName: String) {
        self.store = store; self.platformName = platformName; self.deviceName = deviceName
        if let saved = store.load() {
            baseURL = saved.baseURL; token = saved.token
            client = try? APIClient(baseURL: saved.baseURL)
        }
    }

    public var pendingCount: Int { reviewItems.count }
    public var chief: Bot { bots.first(where: { $0.isChief }) ?? Bot.chiefOnly }

    /// The client or a thrown "not paired". Views call model methods; they never see the token.
    public func api() throws -> APIClient {
        guard let client, isPaired else { throw APIError(http: 401, code: "unauthorized", message: "Not paired.") }
        return client
    }

    // MARK: pairing

    public func pair(url: String, code: String) async {
        busy = true; defer { busy = false }
        do {
            let c = try APIClient(baseURL: url)
            let r = try await c.pair(code: code, deviceName: deviceName, platform: platformName)
            let normalized = try BaseURLGuard.check(url)
            try store.save(baseURL: normalized, token: r.token)
            client = c; baseURL = normalized; token = r.token; notice = nil
            await refresh()
        } catch { notice = error.localizedDescription }
    }

    public func unpair() async {
        if let client, isPaired { try? await client.unpair(token: token) }
        store.clear(); client = nil; token = ""; baseURL = ""
        bots = []; reviewItems = []; approvals = []; status = nil; sessionUsage = Bucket()
    }

    // MARK: reading

    /// Re-read everything the shell shows. Called on appear and every 5 s while the inbox is visible
    /// (contract section 5: no push in v1).
    public func refresh() async {
        guard isPaired, let client else { return }
        do {
            let list = try await client.bots(token: token)
            bots = list.bots; crewAvailable = list.crewAvailable
            reviewItems = (try? await client.review(token: token)) ?? []
            approvals = (try? await client.approvals(token: token, includeClosed: true)) ?? approvals
            status = try? await client.status(token: token)
            notice = list.crewAvailable ? nil : "This service has no team yet (older than 0.5.0): showing the chief alone."
        } catch let e as APIError where e.isUnauthorized {
            await unpair(); notice = "This device was unpaired. Pair it again."
        } catch { notice = error.localizedDescription }
    }

    public func decide(_ approval: Approval, approve: Bool) async {
        do {
            _ = try await api().decide(token: token, id: approval.id, approve: approve)
        } catch { notice = error.localizedDescription }   // a 409 carries the server's "nothing changed" text
        await refresh()
    }

    /// Past decisions only, newest first (Approvals History).
    public var decidedApprovals: [Approval] { approvals.filter { !$0.isPending }.sorted { $0.createdAt > $1.createdAt } }
}
