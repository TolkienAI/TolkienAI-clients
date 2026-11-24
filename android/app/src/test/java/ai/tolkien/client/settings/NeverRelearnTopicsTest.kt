package ai.tolkien.client.settings

import kotlin.test.Test
import kotlin.test.assertEquals

class NeverRelearnTopicsTest {
    @Test
    fun normalizeTrimsAndLowercases() {
        assertEquals("my-clients", NeverRelearnTopics.normalize("  My-Clients  "))
        assertEquals("clients", NeverRelearnTopics.normalize("CLIENTS"))
    }
}
