package ai.tolkien.client.api

import kotlinx.serialization.json.Json
import kotlinx.serialization.json.jsonObject
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertTrue

/**
 * Bot.abilities / Bot.firstRun: the service's abilities-off-by-default contract (service commit
 * 2d08d73) and the one-time setup card trigger. Both fields are open-ended (abilities today only
 * carries the "web family") and must default safely when an older service omits them.
 */
class BotAbilitiesTest {
    @Test
    fun botParsesAbilitiesMapAndFirstRunFlag() {
        val o = Json.parseToJsonElement(
            """{"id":"wren","name":"Wren","first_run":true,"abilities":{"web_search":true,"web_fetch":false}}"""
        ).jsonObject
        val bot = Bot.from(o)
        assertTrue(bot.firstRun)
        assertEquals(mapOf("web_search" to true, "web_fetch" to false), bot.abilities)
    }

    @Test
    fun botDefaultsAbilitiesEmptyAndFirstRunFalseWhenTheServiceOmitsThem() {
        val o = Json.parseToJsonElement("""{"id":"sage","name":"Sage"}""").jsonObject
        val bot = Bot.from(o)
        assertFalse(bot.firstRun)
        assertTrue(bot.abilities.isEmpty())
    }

    @Test
    fun chiefOnlyIsNeverFirstRunAndCarriesNoAbilities() {
        val chief = Bot.chiefOnly()
        assertTrue(chief.isChief)
        assertFalse(chief.firstRun)
        assertTrue(chief.abilities.isEmpty())
    }
}
