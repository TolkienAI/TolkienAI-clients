package ai.tolkien.client.crew

import ai.tolkien.client.api.AttachmentRules
import ai.tolkien.client.api.ChatAttachment
import ai.tolkien.client.api.LibraryFile
import org.testng.annotations.Test
import java.io.File
import java.nio.file.Files
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertNotNull
import kotlin.test.assertNull
import kotlin.test.assertTrue

class FileReferencesTest {
    @Test
    fun extractsActiveAtQueryAndIgnoresEmails() {
        assertEquals(7 to "plan", FileReferenceGuard.extractActiveAtQuery("review @plan"))
        assertNull(FileReferenceGuard.extractActiveAtQuery("send to alice@example.com"))
        assertNull(FileReferenceGuard.extractActiveAtQuery("plain text"))
    }

    @Test
    fun rejectsTraversalAbsoluteAndDrivePaths() {
        assertTrue(FileReferenceGuard.isSafeWorkspaceRelativePath("docs/spec.md"))
        assertFalse(FileReferenceGuard.isSafeWorkspaceRelativePath("../secrets.env"))
        assertFalse(FileReferenceGuard.isSafeWorkspaceRelativePath("/etc/passwd"))
        assertFalse(FileReferenceGuard.isSafeWorkspaceRelativePath("C:\\Windows\\win.ini"))
    }

    @Test
    fun enforcesCanonicalContainmentInAllowedRoot() {
        val root = Files.createTempDirectory("tolkienai-root").toFile()
        val outside = Files.createTempDirectory("tolkienai-out").toFile()
        try {
            val insideFile = File(root, "notes.md").apply { writeText("hello") }
            val outsideFile = File(outside, "secret.txt").apply { writeText("nope") }
            assertTrue(FileReferenceGuard.verifyContainedLocalFile(root, insideFile).isSuccess)
            assertTrue(FileReferenceGuard.verifyContainedLocalFile(root, outsideFile).isFailure)
            assertTrue(FileReferenceGuard.verifyContainedLocalFile(root, File(root, "../${outside.name}/secret.txt")).isFailure)
        } finally {
            root.deleteRecursively()
            outside.deleteRecursively()
        }
    }

    @Test
    fun matchesWorkspaceAndUserFilesAndEnforcesAttachmentCaps() {
        val workspace = listOf(
            LibraryFile("docs/spec.md", 120, ""),
            LibraryFile("../evil.txt", 10, ""),
        )
        val userFiles = listOf(
            FileRefCandidate("spec-notes.txt", "spec-notes.txt", FileRefSource.UserLocal, 50),
        )
        val matched = FileReferenceGuard.match("spec", workspace, userFiles)
        assertEquals(2, matched.size)
        assertTrue(matched.none { it.relativePath.contains("..") })

        val existing = mutableListOf<ChatAttachment>()
        val (att, err) = FileReferenceGuard.buildWorkspaceAttachment("docs/spec.md", "Spec content", existing)
        assertNotNull(att)
        assertNull(err)

        repeat(AttachmentRules.MAX_COUNT) { existing += att }
        val (att5, err5) = FileReferenceGuard.buildWorkspaceAttachment("docs/extra.md", "More", existing)
        assertNull(att5)
        assertNotNull(err5)
    }
}
