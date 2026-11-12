package ai.tolkien.client.api

import java.net.URI

/**
 * Tailnet-only rule, enforced on the device before any request is made.
 * Allowed: https://<name>.ts.net, or http(s) to a 100.64.0.0/10 address.
 */
object BaseUrlGuard {
    /** Returns the normalised base URL (no trailing slash) or throws with the reason. */
    fun check(raw: String): String {
        val text = raw.trim().trimEnd('/')
        val uri = try { URI(text) } catch (e: Exception) { throw IllegalArgumentException("Not a valid address.") }
        val scheme = uri.scheme?.lowercase() ?: throw IllegalArgumentException("Address must start with https:// or http://")
        val host = uri.host?.lowercase() ?: throw IllegalArgumentException("Address has no host.")
        val tailnetIp = isTailnetIp(host)
        val tailnetName = host.endsWith(".ts.net")
        when {
            scheme == "https" && (tailnetName || tailnetIp) -> Unit
            scheme == "http" && tailnetIp -> Unit
            scheme == "http" && tailnetName ->
                throw IllegalArgumentException("Use https:// with a .ts.net name.")
            else -> throw IllegalArgumentException("Only tailnet addresses are allowed (https://….ts.net or 100.64–100.127.x.x).")
        }
        return text
    }

    fun isTailnetIp(host: String): Boolean {
        val parts = host.split(".")
        if (parts.size != 4) return false
        val n = parts.map { it.toIntOrNull() ?: return false }
        if (n.any { it !in 0..255 }) return false
        return n[0] == 100 && n[1] in 64..127
    }
}
