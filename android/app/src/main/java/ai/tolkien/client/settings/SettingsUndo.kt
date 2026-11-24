package ai.tolkien.client.settings

import ai.tolkien.client.api.BotSettings
import ai.tolkien.client.api.BotUpdate
import ai.tolkien.client.api.DeviceRule

/**
 * One-tap undo for a bot-settings save: for every field the owner is about to change, reads the
 * value it had a moment ago from the loaded [BotSettings] and builds the [BotUpdate] that would put
 * it straight back, in a single PATCH — even when the save touched several fields at once.
 */
object SettingsUndo {
    fun inverseOf(update: BotUpdate, prior: BotSettings): BotUpdate = BotUpdate(
        name = update.name?.let { prior.identity?.name ?: prior.bot.name },
        blurb = update.blurb?.let { prior.blurb },
        look = update.look?.let { prior.look },
        group = update.group?.let { prior.bot.group },
        soul = update.soul?.let { prior.soulText },
        brain = update.brain?.let { prior.brain ?: "" },
        reasoningLevel = update.reasoningLevel?.let { prior.model?.reasoningLevel },
        fastMode = update.fastMode?.let { prior.model?.fastMode },
        tools = update.tools?.let { prior.tools },
        askFirst = update.askFirst?.let { prior.permissions?.askFirst ?: emptyList() },
        doors = update.doors?.let { prior.access?.doors ?: emptyMap() },
        devices = update.devices?.let { DeviceRule(prior.access?.devices) },
        readAloud = update.readAloud?.let { prior.voice?.readAloud },
        voice = update.voice?.let { prior.voice?.voice },
        alerts = update.alerts?.let { prior.voice?.alerts ?: emptyMap() },
    )
}
