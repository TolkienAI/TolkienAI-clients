import Foundation

/// Tailnet-only rule, enforced on the device before any request. Port of the Android `BaseUrlGuard`.
/// Allowed: https://<name>.ts.net, or http(s) to a 100.64.0.0/10 address. Debug builds may also allow
/// loopback so a Simulator or local Mac can reach a dev service; release builds never do.
public enum BaseURLGuard {
    public struct Rejected: Error, LocalizedError {
        public let reason: String
        public var errorDescription: String? { reason }
    }

    public static func check(_ raw: String, allowLoopback: Bool = false) throws -> String {
        var text = raw.trimmingCharacters(in: .whitespacesAndNewlines)
        while text.hasSuffix("/") { text.removeLast() }
        guard let comps = URLComponents(string: text), let scheme = comps.scheme?.lowercased(),
              scheme == "http" || scheme == "https" else {
            throw Rejected(reason: "Address must start with https:// or http://")
        }
        guard let host = comps.host?.lowercased(), !host.isEmpty else { throw Rejected(reason: "Address has no host.") }
        if !comps.path.isEmpty || comps.query != nil || comps.user != nil {
            throw Rejected(reason: "Give the address only, like https://name.tailnet.ts.net")
        }
        let tailnetIP = isTailnetIP(host), tailnetName = host.hasSuffix(".ts.net")
        let loop = allowLoopback && isLoopback(host)
        if scheme == "https" && (tailnetName || tailnetIP || loop) { return text }
        if scheme == "http" && (tailnetIP || loop) { return text }
        if scheme == "http" && tailnetName { throw Rejected(reason: "Use https:// with a .ts.net name.") }
        throw Rejected(reason: "Only tailnet addresses are allowed (https://….ts.net or 100.64–100.127.x.x).")
    }

    public static func isLoopback(_ host: String) -> Bool { host == "127.0.0.1" || host == "localhost" || host == "::1" }

    public static func isTailnetIP(_ host: String) -> Bool {
        let parts = host.split(separator: ".", omittingEmptySubsequences: false)
        guard parts.count == 4 else { return false }
        let nums = parts.compactMap { Int($0) }
        guard nums.count == 4, nums.allSatisfy({ (0...255).contains($0) }) else { return false }
        return nums[0] == 100 && (64...127).contains(nums[1])
    }
}
