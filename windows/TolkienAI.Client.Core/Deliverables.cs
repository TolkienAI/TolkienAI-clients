namespace TolkienAI.Client;

/// <summary>
/// Spots a finished task's own words naming a file the library already has, so the chat can offer
/// it as an openable deliverable instead of just text. Only a path the library actually lists
/// counts — never a guess, so there is never an Open button for something that cannot open.
/// </summary>
public static class Deliverables
{
    public static List<string> Named(string? resultText, IEnumerable<string>? libraryPaths)
    {
        if (string.IsNullOrWhiteSpace(resultText) || libraryPaths is null) return new List<string>();
        var text = resultText;
        var found = new List<string>();
        foreach (var path in libraryPaths.Distinct())
        {
            if (string.IsNullOrWhiteSpace(path) || !path.Contains('.')) continue; // skip folders / extension-less noise
            if (text.Contains(path, StringComparison.OrdinalIgnoreCase)) found.Add(path);
        }
        return found;
    }
}
