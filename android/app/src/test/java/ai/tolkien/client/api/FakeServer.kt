package ai.tolkien.client.api

import java.io.BufferedInputStream
import java.net.InetAddress
import java.net.ServerSocket
import java.net.Socket
import java.util.Collections
import kotlin.concurrent.thread

/** One recorded request. */
class Seen(val method: String, val path: String, val auth: String?, val contentType: String?, val body: String)

/**
 * A tiny loopback HTTP/1.1 server (java.base only) standing in for the server.
 * Routes are "METHOD /path" -> (status, json). One request per connection.
 */
class FakeServer : AutoCloseable {
    private val socket = ServerSocket(0, 50, InetAddress.getLoopbackAddress())
    val seen: MutableList<Seen> = Collections.synchronizedList(mutableListOf())
    private val routes = mutableMapOf<String, Pair<Int, String>>()
    private val redirects = mutableMapOf<String, String>()
    val url: String get() = "http://127.0.0.1:${socket.localPort}"

    init {
        thread(isDaemon = true, name = "fake-server") {
            while (!socket.isClosed) {
                val client = try { socket.accept() } catch (e: Exception) { break }
                thread(isDaemon = true) { runCatching { handle(client) } }
            }
        }
    }

    private fun handle(c: Socket) = c.use {
        val input = BufferedInputStream(c.getInputStream())
        fun line(): String {
            val sb = StringBuilder()
            while (true) {
                val b = input.read(); if (b < 0 || b == '\n'.code) break
                if (b != '\r'.code) sb.append(b.toChar())
            }
            return sb.toString()
        }
        val (method, target) = line().split(" ").let { it[0] to it[1] }
        val headers = mutableMapOf<String, String>()
        while (true) {
            val l = line(); if (l.isEmpty()) break
            val i = l.indexOf(':'); headers[l.substring(0, i).trim().lowercase()] = l.substring(i + 1).trim()
        }
        val len = headers["content-length"]?.toInt() ?: 0
        val body = if (len > 0) String(input.readNBytes(len), Charsets.UTF_8) else ""
        seen += Seen(method, target, headers["authorization"], headers["content-type"], body)
        val key = "$method ${target.substringBefore('?')}"
        val out = c.getOutputStream()
        val redirect = redirects[key]
        if (redirect != null) {
            out.write("HTTP/1.1 302 Found\r\nLocation: $redirect\r\nContent-Length: 0\r\nConnection: close\r\n\r\n".toByteArray())
        } else {
            val (code, json) = routes[key] ?: (404 to """{"ok":false,"error":"no such endpoint","code":"not_found"}""")
            val bytes = json.toByteArray()
            out.write("HTTP/1.1 $code X\r\nContent-Type: application/json\r\nContent-Length: ${bytes.size}\r\nConnection: close\r\n\r\n".toByteArray())
            out.write(bytes)
        }
        out.flush()
    }

    fun on(route: String, status: Int, json: String) { routes[route] = status to json }
    fun redirect(route: String, to: String) { redirects[route] = to }
    override fun close() = socket.close()
}
