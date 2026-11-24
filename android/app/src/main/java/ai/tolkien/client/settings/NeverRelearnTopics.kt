package ai.tolkien.client.settings

/**
 * Name normalization for the device-only "don't relearn" list (DevicePrefs.neverRelearn*). The
 * service has no relearn-prevention flag yet (checked against docs/API-CONTRACT.md and both API
 * clients — none exists), so this is a reminder on this device only, never enforced server-side:
 * deleting a topic still just deletes it there. Normalized so re-typing the same topic name with
 * different case or spacing still matches.
 */
object NeverRelearnTopics {
    fun normalize(name: String): String = name.trim().lowercase()
}
