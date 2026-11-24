package ai.tolkien.client.crew

import ai.tolkien.client.api.AttachmentRules
import ai.tolkien.client.api.ChatAttachment
import ai.tolkien.client.api.LibraryFile
import java.io.File
import java.util.Base64
import java.util.UUID

enum class FileRefSource { WorkspaceLibrary, UserLocal }

data class FileRefCandidate(
    val displayName: String,
    val relativePath: String,
    val source: FileRefSource,
    val sizeBytes: Long,
    val localAttachment: ChatAttachment? = null,
) {
    val sourceBadge: String get() = if (source == FileRefSource.WorkspaceLibrary) "workspace" else "your file"
    val mentionToken: String get() = "@$displayName"
    val suggestionLabel: String get() = "$sourceBadge \u00b7 $relativePath"
}

/**
 * Security guard and matcher for @file context references on Android.
 * Invariants:
 *   - Only workspace library files (from GET /api/v1/library) and explicitly user-picked files are offered.
 *   - Real-path containment rejects '..', leading slashes, URI/drive prefixes, and symlink escapes.
 *   - Reuses Batch 1 AttachmentRules caps (max 4, 10 MB/file, 20 MB total, 64 KB inline text cap).
 */
object FileReferenceGuard {
    const val MAX_SUGGESTIONS = 8

    fun extractActiveAtQuery(draft: String): Pair<Int, String>? {
        if (draft.isEmpty()) return null
        var i = draft.length - 1
        while (i >= 0 && !draft[i].isWhitespace()) i--
        val start = i + 1
        if (start >= draft.length || draft[start] != '@') return null
        val query = draft.substring(start + 1)
        if ('\n' in query || '\r' in query) return null
        return start to query
    }

    fun isSafeWorkspaceRelativePath(relPath: String?): Boolean {
        val p = relPath?.trim() ?: return false
        if (p.isEmpty() || p.length > 260) return false
        if (p.startsWith("/") || p.startsWith("\\") || '\u0000' in p || ':' in p) return false
        val segments = p.replace('\\', '/').split('/').filter { it.isNotEmpty() }
        if (segments.isEmpty()) return false
        return segments.none { seg -> seg == "." || seg == ".." || seg.any { it.isISOControl() } }
    }

    /**
     * Verifies that [candidateFile] resolves canonically inside [allowedRoot] (rejects '..' and symlink escapes).
     */
    fun verifyContainedLocalFile(allowedRoot: File, candidateFile: File): Result<File> = runCatching {
        val rootCanonical = allowedRoot.canonicalFile
        require(rootCanonical.exists() && rootCanonical.isDirectory) { "Allowed folder is not available." }
        val targetCanonical = candidateFile.canonicalFile
        require(targetCanonical.exists() && targetCanonical.isFile) { "That file does not exist." }
        val rootPrefix = rootCanonical.path.trimEnd(File.separatorChar) + File.separatorChar
        require(targetCanonical.path.startsWith(rootPrefix)) {
            "That file points outside the allowed folder (symlink or path escape blocked)."
        }
        targetCanonical
    }

    fun match(
        query: String,
        workspaceFiles: List<LibraryFile>,
        userFiles: List<FileRefCandidate>,
        maxResults: Int = MAX_SUGGESTIONS,
    ): List<FileRefCandidate> {
        val q = query.trim().lowercase()
        val out = mutableListOf<FileRefCandidate>()
        val seen = mutableSetOf<String>()

        fun tryAdd(c: FileRefCandidate) {
            if (out.size >= maxResults) return
            val key = "${c.source}:${c.relativePath.lowercase()}"
            if (!seen.add(key)) return
            if (q.isEmpty()
                || c.displayName.lowercase().contains(q)
                || c.relativePath.lowercase().contains(q)
            ) {
                out += c
            }
        }

        userFiles.forEach(::tryAdd)
        workspaceFiles.forEach { wf ->
            if (!isSafeWorkspaceRelativePath(wf.path)) return@forEach
            val name = wf.path.replace('\\', '/').substringAfterLast('/').ifBlank { wf.path }
            tryAdd(FileRefCandidate(name, wf.path, FileRefSource.WorkspaceLibrary, wf.size))
        }
        return out
    }

    fun buildWorkspaceAttachment(
        relativePath: String,
        content: String,
        existing: List<ChatAttachment>,
    ): Pair<ChatAttachment?, String?> {
        if (!isSafeWorkspaceRelativePath(relativePath)) return null to "That workspace file path is not valid."
        var bytes = content.toByteArray(Charsets.UTF_8)
        if (bytes.isEmpty()) return null to "$relativePath is empty."
        if (bytes.size > AttachmentRules.MAX_INLINE_TEXT_BYTES) {
            val clipped = String(bytes, 0, AttachmentRules.MAX_INLINE_TEXT_BYTES, Charsets.UTF_8) + "\n\u2026[truncated at 64 KB]"
            bytes = clipped.toByteArray(Charsets.UTF_8)
        }
        val mime = guessTextMime(relativePath)
        val err = AttachmentRules.validateAdd(existing, relativePath, mime, bytes.size.toLong())
        if (err != null) return null to err
        val att = ChatAttachment(
            id = UUID.randomUUID().toString().replace("-", "").take(10),
            name = relativePath,
            mimeType = mime,
            sizeBytes = bytes.size.toLong(),
            base64Data = Base64.getEncoder().encodeToString(bytes),
            textPreview = String(bytes, Charsets.UTF_8),
        )
        return att to null
    }

    private fun guessTextMime(name: String): String = when (name.substringAfterLast('.', "").lowercase()) {
        "md", "markdown" -> "text/markdown"
        "json" -> "application/json"
        "xml" -> "application/xml"
        "yml", "yaml" -> "application/x-yaml"
        "csv" -> "text/csv"
        "html", "htm" -> "text/html"
        else -> "text/plain"
    }

    fun applyFileReferenceToDraft(draft: String, candidate: FileRefCandidate): String {
        val active = extractActiveAtQuery(draft)
            ?: return if (draft.isBlank()) "${candidate.mentionToken} " else "$draft ${candidate.mentionToken} "
        return draft.substring(0, active.first) + candidate.mentionToken + " "
    }
}
