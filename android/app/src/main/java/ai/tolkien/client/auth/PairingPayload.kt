package ai.tolkien.client.auth

import java.net.URI
import java.net.URLDecoder

/** What a scanned QR code means for the pairing screen. */
sealed interface PairingPayload {
    /** A full pairing URL: [address] is the origin (scheme + host + port), [code] the one-time code. */
    data class Url(val address: String, val code: String, val name: String?) : PairingPayload

    /** A bare code (`ABCD-2345`): fill the code field only, keep whatever address is typed. */
    data class BareCode(val code: String) : PairingPayload

    /** Anything else. */
    data object Invalid : PairingPayload
}

/**
 * Parses the text `tolkienai pair` encodes in its QR code: `<base>/?code=<CODE>&name=<NAME>`.
 * Pure Kotlin (no Android classes) so it runs in plain JVM unit tests.
 */
object PairingPayloadParser {
    private val bareCode = Regex("^[A-Z0-9]{4}-[A-Z0-9]{4}$")

    fun parse(raw: String): PairingPayload {
        val text = raw.trim()
        if (bareCode.matches(text)) return PairingPayload.BareCode(text)
        val uri = try { URI(text) } catch (_: Exception) { return PairingPayload.Invalid }
        val scheme = uri.scheme?.lowercase()
        if (scheme != "http" && scheme != "https") return PairingPayload.Invalid
        val host = uri.host?.takeIf { it.isNotBlank() } ?: return PairingPayload.Invalid
        val params = queryParams(uri.rawQuery)
        val code = params["code"]?.trim()?.uppercase()?.takeIf { it.isNotEmpty() } ?: return PairingPayload.Invalid
        val hostPart = if (host.contains(':')) "[${host.trim('[', ']')}]" else host
        val address = "$scheme://$hostPart" + if (uri.port != -1) ":${uri.port}" else ""
        return PairingPayload.Url(address, code, params["name"]?.trim()?.takeIf { it.isNotEmpty() })
    }

    private fun queryParams(rawQuery: String?): Map<String, String> {
        if (rawQuery.isNullOrEmpty()) return emptyMap()
        val out = LinkedHashMap<String, String>()
        for (pair in rawQuery.split('&')) {
            if (pair.isEmpty()) continue
            val i = pair.indexOf('=')
            val k = decode(if (i < 0) pair else pair.substring(0, i))
            val v = if (i < 0) "" else decode(pair.substring(i + 1))
            if (k !in out) out[k] = v
        }
        return out
    }

    private fun decode(s: String) = try { URLDecoder.decode(s, "UTF-8") } catch (_: Exception) { s }
}
