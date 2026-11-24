namespace TolkienAI.Client;

/// <summary>
/// Name normalization for the device-only "don't relearn" list (LocalPrefs.NeverRelearnTopics).
/// The service has no relearn-prevention flag yet (checked docs/API-CONTRACT.md and both API
/// clients for "relearn" -- nothing exists), so this is a reminder on this device only, never
/// enforced server-side: deleting a topic still just deletes it there. Normalized so re-typing
/// the same topic name with different case or spacing still matches.
/// </summary>
public static class NeverRelearnTopics
{
    public static string Normalize(string name) => name.Trim().ToLowerInvariant();
}
