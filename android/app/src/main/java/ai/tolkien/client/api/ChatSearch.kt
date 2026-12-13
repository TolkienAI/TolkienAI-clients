package ai.tolkien.client.api

data class ChatHit(val session: String, val title: String, val snippet: String, val bot: String?)

suspend fun ApiClient.searchChats(token: String, query: String): List<ChatHit> {
    val term = query.trim()
    if (term.isEmpty()) return emptyList()
    return call("GET", "/api/v1/chat/search?q=${enc(term)}", token, null).objs("hits").mapNotNull {
        val session = it.str("session_id").takeIf(String::isNotBlank) ?: return@mapNotNull null
        ChatHit(session, it.str("title").ifBlank { session }, it.str("snippet"), it.optStr("bot"))
    }
}
