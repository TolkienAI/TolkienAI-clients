package ai.tolkien.client.relay

import ai.tolkien.client.api.ApiClient
import ai.tolkien.client.api.ApiException
import ai.tolkien.client.api.str
import ai.tolkien.client.api.strList
import android.content.Context
import android.security.keystore.KeyGenParameterSpec
import android.security.keystore.KeyProperties
import android.util.Base64
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import java.net.URI
import java.security.KeyStore
import javax.crypto.Cipher
import javax.crypto.KeyGenerator
import javax.crypto.SecretKey
import javax.crypto.spec.GCMParameterSpec

/**
 * Reply to POST /api/v1/connectors/{id}/auth/start for in-app connector sign-in
 * (browser OAuth or device-code flow; never asks the user to paste API keys in chat).
 */
data class ConnectorAuthStart(
    val connectorId: String,
    val flow: String,
    val authUrl: String,
    val state: String,
    val userCode: String,
    val verificationUri: String,
    val expiresInSeconds: Int,
    val note: String,
) {
    val isDeviceCode: Boolean get() = flow.equals("device_code", ignoreCase = true) || userCode.isNotBlank()
    val launchUrl: String get() = authUrl.ifBlank { verificationUri }

    companion object {
        fun from(connectorId: String, o: JsonObject) = ConnectorAuthStart(
            connectorId = o.str("connector_id").ifBlank { connectorId },
            flow = o.str("flow", "browser"),
            authUrl = o.str("auth_url").ifBlank { o.str("url") },
            state = o.str("state"),
            userCode = o.str("user_code"),
            verificationUri = o.str("verification_uri").ifBlank { o.str("verification_uri_complete") },
            expiresInSeconds = o.str("expires_in").toIntOrNull() ?: 300,
            note = o.str("note"),
        )
    }
}

/**
 * Reply to polling or completing connector sign-in.
 * Any returned [clientToken] MUST be sealed in Android Keystore via [ConnectorSecretStorage] —
 * never written to plain prefs, files, or logs.
 */
data class ConnectorAuthResult(
    val connectorId: String,
    val status: String,
    val account: String,
    val scopes: List<String>,
    val message: String,
    val clientToken: String? = null,
) {
    val isConnected: Boolean get() = status.equals("connected", ignoreCase = true)
    val isPending: Boolean get() = status.equals("pending", ignoreCase = true)

    override fun toString(): String =
        "ConnectorAuthResult(id=$connectorId, status=$status, account=$account, hasToken=${!clientToken.isNullOrEmpty()})"

    companion object {
        fun from(connectorId: String, o: JsonObject): ConnectorAuthResult {
            val tok = o.str("client_token").ifBlank { o.str("access_token") }.ifBlank { null }
            return ConnectorAuthResult(
                connectorId = o.str("connector_id").ifBlank { connectorId },
                status = o.str("status", "pending"),
                account = o.str("account"),
                scopes = o.strList("scopes"),
                message = o.str("message").ifBlank { o.str("note") },
                clientToken = tok,
            )
        }
    }
}

/** Validates authorization URLs before launching the browser / Custom Tab. */
object ConnectorSignInGuard {
    fun isSafeAuthUrl(raw: String?, allowLoopback: Boolean = false): Boolean {
        if (raw.isNullOrBlank()) return false
        val uri = runCatching { URI(raw.trim()) }.getOrNull() ?: return false
        val scheme = uri.scheme?.lowercase() ?: return false
        val host = uri.host?.lowercase() ?: return false
        if (!uri.userInfo.isNullOrEmpty()) return false
        if (scheme == "https") return true
        if (scheme != "http") return false
        if (allowLoopback && (host == "localhost" || host == "127.0.0.1")) return true
        val parts = host.split('.')
        if (parts.size == 4) {
            val nums = parts.map { it.toIntOrNull() ?: return false }
            if (nums.all { it in 0..255 } && nums[0] == 100 && nums[1] in 64..127) return true
        }
        return false
    }
}

/** One connector secret sealed in the OS secure store. Never prints the secret. */
data class ConnectorSecret(val connectorId: String, val account: String, val secret: String) {
    override fun toString(): String = "ConnectorSecret(id=$connectorId, account=$account, secret=[REDACTED])"
}

interface ConnectorSecretStorage {
    fun load(connectorId: String): ConnectorSecret?
    fun save(secret: ConnectorSecret)
    fun clear(connectorId: String)
    fun clearAll()
    fun hasSecret(connectorId: String): Boolean
}

/**
 * Seals per-connector client credentials using an AES-256-GCM key in Android Keystore.
 * Only ciphertext and IV are persisted in app-private SharedPreferences (allowBackup="false").
 */
class KeystoreConnectorSecretStore(context: Context) : ConnectorSecretStorage {
    private val prefs = context.applicationContext.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE)

    private fun safeKey(id: String): String =
        id.trim().lowercase().filter { it.isLetterOrDigit() || it == '_' || it == '-' }.also {
            require(it.isNotEmpty()) { "Invalid connector id." }
        }

    override fun save(secret: ConnectorSecret) {
        val k = safeKey(secret.connectorId)
        require(secret.secret.isNotBlank()) { "Connector secret must not be blank." }
        val cipher = Cipher.getInstance(TRANSFORM)
        cipher.init(Cipher.ENCRYPT_MODE, key())
        val blob = cipher.doFinal(secret.secret.toByteArray(Charsets.UTF_8))
        prefs.edit()
            .putString("acct.$k", secret.account.trim())
            .putString("iv.$k", Base64.encodeToString(cipher.iv, Base64.NO_WRAP))
            .putString("blob.$k", Base64.encodeToString(blob, Base64.NO_WRAP))
            .apply()
    }

    override fun load(connectorId: String): ConnectorSecret? {
        val k = safeKey(connectorId)
        val iv = prefs.getString("iv.$k", null) ?: return null
        val blob = prefs.getString("blob.$k", null) ?: return null
        val acct = prefs.getString("acct.$k", "") ?: ""
        return try {
            val cipher = Cipher.getInstance(TRANSFORM)
            cipher.init(Cipher.DECRYPT_MODE, key(), GCMParameterSpec(128, Base64.decode(iv, Base64.NO_WRAP)))
            val plain = String(cipher.doFinal(Base64.decode(blob, Base64.NO_WRAP)), Charsets.UTF_8)
            if (plain.isBlank()) null else ConnectorSecret(k, acct, plain)
        } catch (_: Exception) {
            null
        }
    }

    override fun clear(connectorId: String) {
        val k = safeKey(connectorId)
        prefs.edit().remove("acct.$k").remove("iv.$k").remove("blob.$k").apply()
    }

    override fun clearAll() {
        prefs.edit().clear().apply()
        runCatching { KeyStore.getInstance(STORE).apply { load(null) }.deleteEntry(ALIAS) }
    }

    override fun hasSecret(connectorId: String): Boolean {
        val k = safeKey(connectorId)
        return prefs.contains("blob.$k") && prefs.contains("iv.$k")
    }

    private fun key(): SecretKey {
        val store = KeyStore.getInstance(STORE).apply { load(null) }
        (store.getKey(ALIAS, null) as? SecretKey)?.let { return it }
        val gen = KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, STORE)
        gen.init(
            KeyGenParameterSpec.Builder(ALIAS, KeyProperties.PURPOSE_ENCRYPT or KeyProperties.PURPOSE_DECRYPT)
                .setBlockModes(KeyProperties.BLOCK_MODE_GCM)
                .setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE)
                .setKeySize(256)
                .build(),
        )
        return gen.generateKey()
    }

    private companion object {
        const val PREFS_NAME = "connector_secrets"
        const val STORE = "AndroidKeyStore"
        const val ALIAS = "tolkienai_connector_secrets"
        const val TRANSFORM = "AES/GCM/NoPadding"
    }
}

/** Pure-JVM store for unit tests (never logs or prints secrets). */
class InMemoryConnectorSecretStore : ConnectorSecretStorage {
    private val map = mutableMapOf<String, ConnectorSecret>()
    override fun load(connectorId: String): ConnectorSecret? = map[connectorId.lowercase()]
    override fun save(secret: ConnectorSecret) {
        require(secret.connectorId.isNotBlank() && secret.secret.isNotBlank())
        map[secret.connectorId.lowercase()] = secret
    }
    override fun clear(connectorId: String) { map.remove(connectorId.lowercase()) }
    override fun clearAll() { map.clear() }
    override fun hasSecret(connectorId: String): Boolean = map.containsKey(connectorId.lowercase())
}

// ---- ApiClient extensions for in-app connector sign-in ----

suspend fun ApiClient.startConnectorSignIn(token: String, connectorId: String): ConnectorAuthStart {
    val body = JsonObject(mapOf("platform" to JsonPrimitive("android")))
    val o = call("POST", "/api/v1/connectors/${enc(connectorId)}/auth/start", token, body)
    return ConnectorAuthStart.from(connectorId, o)
}

suspend fun ApiClient.pollConnectorSignIn(token: String, connectorId: String, state: String): ConnectorAuthResult {
    val q = if (state.isNotBlank()) "?state=${enc(state)}" else ""
    val o = call("GET", "/api/v1/connectors/${enc(connectorId)}/auth/poll$q", token, null)
    return ConnectorAuthResult.from(connectorId, o)
}

suspend fun ApiClient.completeConnectorSignIn(
    token: String, connectorId: String, state: String, code: String,
): ConnectorAuthResult {
    val fields = linkedMapOf<String, JsonElement>("code" to JsonPrimitive(code.trim()))
    if (state.isNotBlank()) fields["state"] = JsonPrimitive(state)
    val o = call("POST", "/api/v1/connectors/${enc(connectorId)}/auth/complete", token, JsonObject(fields))
    return ConnectorAuthResult.from(connectorId, o)
}

suspend fun ApiClient.disconnectConnector(token: String, connectorId: String): Boolean {
    return try {
        call("DELETE", "/api/v1/connectors/${enc(connectorId)}/auth", token, null)
        true
    } catch (e: ApiException) {
        if (e.isMissingEndpoint) false else throw e
    }
}
