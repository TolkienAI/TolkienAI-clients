import Foundation
import Security

/// Where the bearer token lives. Never logged, never in a plain file, never in a URL (contract section 1).
public protocol TokenStore: Sendable {
    func load() -> (baseURL: String, token: String)?
    func save(baseURL: String, token: String) throws
    func clear()
}

/// Keychain-backed store. Needs the Keychain capability in Xcode (see LAYOUT.md checklist); on macOS the
/// sandbox entitlement is enough for the app's own items. UNTESTED — written without a Mac.
public struct KeychainTokenStore: TokenStore {
    private let service = "ai.tolkien.client"
    public init() {}

    private func query(_ account: String) -> [String: Any] {
        [kSecClass as String: kSecClassGenericPassword, kSecAttrService as String: service, kSecAttrAccount as String: account]
    }
    private func read(_ account: String) -> String? {
        var q = query(account)
        q[kSecReturnData as String] = true
        q[kSecMatchLimit as String] = kSecMatchLimitOne
        var out: AnyObject?
        guard SecItemCopyMatching(q as CFDictionary, &out) == errSecSuccess, let data = out as? Data else { return nil }
        return String(data: data, encoding: .utf8)
    }
    private func write(_ account: String, _ value: String) throws {
        SecItemDelete(query(account) as CFDictionary)
        var q = query(account)
        q[kSecValueData as String] = Data(value.utf8)
        // This device only; never synced through iCloud Keychain, never in backups.
        q[kSecAttrAccessible as String] = kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly
        let status = SecItemAdd(q as CFDictionary, nil)
        guard status == errSecSuccess else { throw NSError(domain: NSOSStatusErrorDomain, code: Int(status)) }
    }

    public func load() -> (baseURL: String, token: String)? {
        guard let url = read("base_url"), let token = read("token") else { return nil }
        return (url, token)
    }
    public func save(baseURL: String, token: String) throws { try write("base_url", baseURL); try write("token", token) }
    public func clear() { SecItemDelete(query("base_url") as CFDictionary); SecItemDelete(query("token") as CFDictionary) }
}
