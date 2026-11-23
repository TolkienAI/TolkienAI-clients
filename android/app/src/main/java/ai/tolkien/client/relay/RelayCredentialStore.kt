package ai.tolkien.client.relay

import android.content.Context
import android.security.keystore.KeyGenParameterSpec
import android.security.keystore.KeyProperties
import android.util.Base64
import java.security.KeyStore
import java.security.SecureRandom
import javax.crypto.Cipher
import javax.crypto.KeyGenerator
import javax.crypto.SecretKey
import javax.crypto.spec.GCMParameterSpec

/**
 * Storage contract for the Android phone relay's 256-bit credential (Security Requirement 1).
 * The credential is NEVER kept in plain preferences, logs, screenshots, or reports.
 */
interface RelayCredentialStorage {
    val isPaired: Boolean
    val baseUrl: String?
    val deviceId: String?
    fun credential(): String?
    fun save(baseUrl: String, deviceId: String, relayCredential: String)
    fun clear()
}

/**
 * Seals the 256-bit relay credential with an AES-256-GCM key inside the Android Keystore.
 * Only ciphertext and IV are persisted in app-private SharedPreferences (with android:allowBackup="false").
 * The plaintext relay credential never touches plain preferences or logs.
 */
class KeystoreRelayCredentialStore(context: Context) : RelayCredentialStorage {
    private val prefs = context.applicationContext.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE)

    override val baseUrl: String? get() = prefs.getString(K_URL, null)
    override val deviceId: String? get() = prefs.getString(K_DEVICE, null)
    override val isPaired: Boolean get() = prefs.contains(K_BLOB) && prefs.contains(K_IV) && !baseUrl.isNullOrBlank()

    override fun save(baseUrl: String, deviceId: String, relayCredential: String) {
        require(baseUrl.isNotBlank()) { "Relay base URL is required." }
        require(relayCredential.isNotBlank()) { "Relay credential must not be blank." }
        val cipher = Cipher.getInstance(TRANSFORM)
        cipher.init(Cipher.ENCRYPT_MODE, key())
        val blob = cipher.doFinal(relayCredential.toByteArray(Charsets.UTF_8))
        prefs.edit()
            .putString(K_URL, baseUrl.trim().trimEnd('/'))
            .putString(K_DEVICE, deviceId.trim())
            .putString(K_IV, Base64.encodeToString(cipher.iv, Base64.NO_WRAP))
            .putString(K_BLOB, Base64.encodeToString(blob, Base64.NO_WRAP))
            .apply()
    }

    override fun credential(): String? {
        val iv = prefs.getString(K_IV, null) ?: return null
        val blob = prefs.getString(K_BLOB, null) ?: return null
        return try {
            val cipher = Cipher.getInstance(TRANSFORM)
            cipher.init(Cipher.DECRYPT_MODE, key(), GCMParameterSpec(128, Base64.decode(iv, Base64.NO_WRAP)))
            String(cipher.doFinal(Base64.decode(blob, Base64.NO_WRAP)), Charsets.UTF_8)
                .takeIf { it.isNotBlank() }
        } catch (_: Exception) {
            null
        }
    }

    override fun clear() {
        prefs.edit().clear().apply()
        runCatching { KeyStore.getInstance(STORE).apply { load(null) }.deleteEntry(ALIAS) }
    }

    override fun toString(): String =
        "KeystoreRelayCredentialStore(paired=$isPaired, deviceId=${deviceId ?: "none"})"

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
        const val PREFS_NAME = "relay_credential"
        const val STORE = "AndroidKeyStore"
        const val ALIAS = "tolkienai_relay_credential"
        const val TRANSFORM = "AES/GCM/NoPadding"
        const val K_URL = "relay_base_url"
        const val K_DEVICE = "relay_device_id"
        const val K_IV = "relay_token_iv"
        const val K_BLOB = "relay_token_blob"
    }
}

/** Pure-JVM in-memory credential store for unit tests (never prints the secret). */
class InMemoryRelayCredentialStore : RelayCredentialStorage {
    private var storedUrl: String? = null
    private var storedDevice: String? = null
    private var storedToken: String? = null

    override val isPaired: Boolean get() = !storedToken.isNullOrBlank() && !storedUrl.isNullOrBlank()
    override val baseUrl: String? get() = storedUrl
    override val deviceId: String? get() = storedDevice
    override fun credential(): String? = storedToken

    override fun save(baseUrl: String, deviceId: String, relayCredential: String) {
        require(baseUrl.isNotBlank() && relayCredential.isNotBlank())
        storedUrl = baseUrl.trim().trimEnd('/')
        storedDevice = deviceId.trim()
        storedToken = relayCredential
    }

    override fun clear() {
        storedUrl = null
        storedDevice = null
        storedToken = null
    }

    override fun toString(): String = "InMemoryRelayCredentialStore(paired=$isPaired)"
}

/**
 * Short-lived owner-initiated 6-digit relay pairing code (5-minute TTL per relay contract).
 * Lives strictly in memory and expires automatically.
 */
data class RelayPairingCode(
    val code: String,
    val createdAtMs: Long,
    val expiresAtMs: Long,
) {
    fun isExpired(nowMs: Long = System.currentTimeMillis()): Boolean = nowMs >= expiresAtMs
    fun remainingSeconds(nowMs: Long = System.currentTimeMillis()): Int =
        ((expiresAtMs - nowMs).coerceAtLeast(0L) / 1000L).toInt()

    companion object {
        const val TTL_MS = 5 * 60 * 1000L
        private val rng = SecureRandom()

        fun generate(nowMs: Long = System.currentTimeMillis()): RelayPairingCode {
            val value = rng.nextInt(1_000_000)
            return RelayPairingCode(
                code = "%06d".format(value),
                createdAtMs = nowMs,
                expiresAtMs = nowMs + TTL_MS,
            )
        }

        fun isValidFormat(code: String): Boolean = code.trim().length == 6 && code.trim().all(Char::isDigit)
    }
}
