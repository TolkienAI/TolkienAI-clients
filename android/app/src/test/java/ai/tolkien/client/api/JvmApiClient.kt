package ai.tolkien.client.api

import java.net.HttpURLConnection

/**
 * The shipped ApiClient, with one line changed for the desktop JVM the tests run on: its
 * HttpURLConnection refuses "PATCH" in setRequestMethod, so the verb is set on the field instead
 * (the test task opens java.net for this). On Android the stock line works and this class does not exist.
 */
class JvmApiClient(
    baseUrl: String, connectTimeoutMs: Int = 2_000, readTimeoutMs: Int = 5_000, chatTimeoutMs: Int = 30_000,
) : ApiClient(baseUrl, allowLoopback = true, connectTimeoutMs = connectTimeoutMs, readTimeoutMs = readTimeoutMs, chatTimeoutMs = chatTimeoutMs) {
    override fun setMethod(conn: HttpURLConnection, method: String) {
        if (method != "PATCH") return super.setMethod(conn, method)
        var type: Class<*>? = conn.javaClass
        while (type != null) {
            runCatching {
                val field = type!!.getDeclaredField("method")
                field.isAccessible = true
                field.set(conn, method)
            }
            type = type.superclass
        }
        // An https connection wraps a delegate that carries the real method.
        runCatching {
            val delegate = conn.javaClass.getDeclaredField("delegate").apply { isAccessible = true }.get(conn)
            if (delegate is HttpURLConnection) setMethod(delegate, method)
        }
    }
}
