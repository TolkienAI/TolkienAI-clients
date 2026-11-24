package ai.tolkien.client.crew

/**
 * Whether a finished task's own answer names a file that is really in the workspace library, so a
 * chat bubble can offer "Open" instead of just printing the path as text. The service has no
 * separate "this is a deliverable" flag on a task result (checked docs/API-CONTRACT.md section 10,
 * the task model, and the library endpoints: none of them carry such a field) - so this only trusts
 * a path if it is both named in the answer's own words and already listed by GET /api/v1/library,
 * never a path that merely looks file-shaped. That keeps "Open" from ever pointing at nothing.
 */
object Deliverables {
    /** Every library [path] that appears as its own token (not as part of a longer word) in [resultText]. */
    fun named(resultText: String, libraryPaths: List<String>): List<String> {
        if (resultText.isBlank() || libraryPaths.isEmpty()) return emptyList()
        return libraryPaths.distinct().filter { path ->
            path.isNotBlank() && Regex("(?<![\\w/.-])" + Regex.escape(path) + "(?![\\w/.-])").containsMatchIn(resultText)
        }
    }
}
