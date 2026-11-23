package ai.tolkien.client.api

import java.net.URI

/**
 * Tailnet-only rule, enforced on the device before any request is made.
 * Allowed: https://<name>.ts.net, or http(s) to a 100.64.0.0/10 address.
 * Debug builds (allowLoopback = true) also accept loopback, so an emulator can reach the
 * service host through `adb reverse`. Release builds never do.
 */
object BaseUrlGuard {
    /** Returns the normalised base URL (no trailing slash) or throws with the reason. */
    fun check(raw: String, allowLoopback: Boolean = false): String {
        val text = raw.trim().trimEnd('/')
        val uri = try { URI(text) } catch (e: Exception) { throw IllegalArgumentException("Not a valid address.") }
        val scheme = uri.scheme?.lowercase() ?: throw IllegalArgumentException("Address must start with https:// or http://")
        if (scheme != "http" && scheme != "https") throw IllegalArgumentException("Address must start with https:// or http://")
        val host = uri.host?.lowercase() ?: throw IllegalArgumentException("Address has no host.")
        if (uri.rawPath.orEmpty().isNotEmpty() || uri.rawQuery != null || uri.rawUserInfo != null)
            throw IllegalArgumentException("Give the address only, like https://name.tailnet.ts.net")
        val tailnetIp = isTailnetIp(host)
        val tailnetName = host.endsWith(".ts.net")
        val loopback = allowLoopback && isLoopback(host)
        when {
            scheme == "https" && (tailnetName || tailnetIp || loopback) -> Unit
            scheme == "http" && (tailnetIp || loopback) -> Unit
            scheme == "http" && tailnetName ->
                throw IllegalArgumentException("Use https:// with a .ts.net name.")
            else -> throw IllegalArgumentException(
                "Only tailnet addresses are allowed (https://….ts.net or 100.64–100.127.x.x).")
        }
        return text
    }

    fun isLoopback(host: String): Boolean = host == "127.0.0.1" || host == "localhost" || host == "[::1]"

    fun isTailnetIp(host: String): Boolean {
        val parts = host.split(".")
        if (parts.size != 4) return false
        val n = parts.map { it.toIntOrNull() ?: return false }
        if (n.any { it !in 0..255 }) return false
        return n[0] == 100 && n[1] in 64..127
    }
}
