import Foundation

/// A loosely-typed JSON value. The Android client reads the service with `JsonObject.str("x")` style
/// accessors and ignores unknown fields; this does the same, so a field the service adds later never
/// breaks decoding. (Also why there is no `convertFromSnakeCase`: that strategy rewrites dictionary keys
/// such as brain names too.)
public enum JSONValue: Codable, Equatable, Sendable {
    case null
    case bool(Bool)
    case number(Double)
    case string(String)
    case array([JSONValue])
    case object([String: JSONValue])

    public init(from decoder: Decoder) throws {
        let c = try decoder.singleValueContainer()
        if c.decodeNil() { self = .null }
        else if let b = try? c.decode(Bool.self) { self = .bool(b) }
        else if let n = try? c.decode(Double.self) { self = .number(n) }
        else if let s = try? c.decode(String.self) { self = .string(s) }
        else if let a = try? c.decode([JSONValue].self) { self = .array(a) }
        else if let o = try? c.decode([String: JSONValue].self) { self = .object(o) }
        else { throw DecodingError.dataCorruptedError(in: c, debugDescription: "Unreadable JSON value") }
    }

    public func encode(to encoder: Encoder) throws {
        var c = encoder.singleValueContainer()
        switch self {
        case .null: try c.encodeNil()
        case .bool(let b): try c.encode(b)
        case .number(let n): try c.encode(n)
        case .string(let s): try c.encode(s)
        case .array(let a): try c.encode(a)
        case .object(let o): try c.encode(o)
        }
    }

    // MARK: reading (missing or wrong-typed fields give the default, never a throw)

    public subscript(key: String) -> JSONValue {
        if case .object(let o) = self { return o[key] ?? .null }
        return .null
    }
    public func str(_ key: String, _ fallback: String = "") -> String {
        if case .string(let s) = self[key] { return s }
        return fallback
    }
    public func int(_ key: String) -> Int {
        if case .number(let n) = self[key] { return Int(n) }
        return 0
    }
    public func double(_ key: String) -> Double {
        if case .number(let n) = self[key] { return n }
        return 0
    }
    public func bool(_ key: String, _ fallback: Bool = false) -> Bool {
        if case .bool(let b) = self[key] { return b }
        return fallback
    }
    /// The object at `key`, or nil when it is absent / not an object.
    public func obj(_ key: String) -> JSONValue? {
        if case .object = self[key] { return self[key] }
        return nil
    }
    public func list(_ key: String) -> [JSONValue] {
        if case .array(let a) = self[key] { return a }
        return []
    }
    public func strList(_ key: String) -> [String] {
        list(key).compactMap { if case .string(let s) = $0 { return s } else { return nil } }
    }
    public var isNull: Bool { if case .null = self { return true } else { return false } }
}

/// Build a request body without ceremony: `body(["text": .string("hi")])`.
public func body(_ fields: [String: JSONValue]) -> JSONValue { .object(fields) }
