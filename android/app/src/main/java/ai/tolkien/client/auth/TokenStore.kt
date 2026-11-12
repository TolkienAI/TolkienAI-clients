package ai.tolkien.client.auth

import android.content.Context
import android.security.keystore.KeyGenParameterSpec
import android.security.keystore.KeyProperties
import android.util.Base64
import java.security.KeyStore
import javax.crypto.Cipher
import javax.crypto.KeyGenerator
import javax.crypto.SecretKey
import javax.crypto.spec.GCMParameterSpec

/**
 * Holds the pairing token. The token is encrypted with an AES-256-GCM key that
 * lives in the Android Keystore and cannot be exported; only the ciphertext and
 * IV are kept in the app's private preferences. The plain token is never
 * written to disk and never logged. The base URL and node id are not secret
 * and sit beside it in the same preferences file.
 */
class TokenStore(context: Context) {
    private val prefs = context.applicationContext.getSharedPreferences("pairing", Context.MODE_PRIVATE)

    val baseUrl: String? get() = prefs.getString(K_URL, null)
    val nodeId: String? get() = prefs.getString(K_NODE, null)
    val isPaired: Boolean get() = prefs.contains(K_BLOB) && baseUrl != null

    fun save(baseUrl: String, nodeId: String, token: String) {
        val cipher = Cipher.getInstance(TRANSFORM)
        cipher.init(Cipher.ENCRYPT_MODE, key())
        val blob = cipher.doFinal(token.toByteArray(Charsets.UTF_8))
        prefs.edit()
            .putString(K_URL, baseUrl).putString(K_NODE, nodeId)
            .putString(K_IV, Base64.encodeToString(cipher.iv, Base64.NO_WRAP))
            .putString(K_BLOB, Base64.encodeToString(blob, Base64.NO_WRAP))
            .apply()
    }

    /** Null when not paired or when the key is gone (e.g. restored onto another phone). */
    fun token(): String? {
        val iv = prefs.getString(K_IV, null) ?: return null
        val blob = prefs.getString(K_BLOB, null) ?: return null
        return try {
            val cipher = Cipher.getInstance(TRANSFORM)
            cipher.init(Cipher.DECRYPT_MODE, key(), GCMParameterSpec(128, Base64.decode(iv, Base64.NO_WRAP)))
            String(cipher.doFinal(Base64.decode(blob, Base64.NO_WRAP)), Charsets.UTF_8)
        } catch (e: Exception) {
            null
        }
    }

    fun clear() {
        prefs.edit().clear().apply()
        runCatching { KeyStore.getInstance(STORE).apply { load(null) }.deleteEntry(ALIAS) }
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
                .build()
        )
        return gen.generateKey()
    }

    private companion object {
        const val STORE = "AndroidKeyStore"
        const val ALIAS = "tolkienai_pairing_token"
        const val TRANSFORM = "AES/GCM/NoPadding"
        const val K_URL = "base_url"
        const val K_NODE = "node_id"
        const val K_IV = "token_iv"
        const val K_BLOB = "token_blob"
    }
}
