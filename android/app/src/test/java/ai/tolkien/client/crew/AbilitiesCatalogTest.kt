package ai.tolkien.client.crew

import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertTrue

/**
 * BasicAbilityCatalog: the fixed six basic & interactive abilities (mirrors Windows'
 * BasicAbilityCatalog in Crew.cs), plus the merge of any additional server-reported ability id.
 */
class AbilitiesCatalogTest {
    @Test
    fun catalogWithNoServerIdsHasExactlyTheFixedSixAbilities() {
        val ids = BasicAbilityCatalog.catalog(null).map { it.id }
        assertEquals(listOf("web_search", "web_fetch", "read_file", "network_tools", "run_command", "write_file"), ids)
    }

    @Test
    fun networkToolsAndRunCommandNeedApprovalButWebSearchDoesNot() {
        val byId = BasicAbilityCatalog.catalog(null).associateBy { it.id }
        assertFalse(byId.getValue("web_search").needsApproval)
        assertTrue(byId.getValue("network_tools").needsApproval)
        assertTrue(byId.getValue("run_command").needsApproval)
    }

    @Test
    fun aServerAbilityIdNotInTheFixedListIsMergedInAndHumanized() {
        val ids = BasicAbilityCatalog.catalog(listOf("calendar_sync")).map { it.id }
        assertTrue(ids.contains("calendar_sync"))
        val merged = BasicAbilityCatalog.catalog(listOf("calendar_sync")).first { it.id == "calendar_sync" }
        assertEquals("Calendar sync", merged.title)
        assertTrue(merged.needsApproval)
    }

    @Test
    fun aServerAbilityIdAlreadyInTheFixedListIsNotDuplicated() {
        val catalog = BasicAbilityCatalog.catalog(listOf("web_search", "read_file"))
        assertEquals(6, catalog.size)
    }
}
