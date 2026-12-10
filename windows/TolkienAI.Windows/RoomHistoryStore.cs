using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TolkienAI.Windows;

/// <summary>
/// The service's RoomStore only keeps room metadata (name, members, mode) — not the message exchanges sent
/// through a room. After a force-stop/relaunch there's nothing server-side to reload, so each PC keeps its own
/// copy here: %APPDATA%\TolkienAI\rooms-history.json, keyed by room id. No secrets.
/// </summary>
public sealed class RoomHistoryEntry
{
    [JsonPropertyName("who")] public string Who { get; set; } = "";
    [JsonPropertyName("why")] public string Why { get; set; } = "";
    [JsonPropertyName("text")] public string Text { get; set; } = "";
    [JsonPropertyName("task_note")] public string? TaskNote { get; set; }
    [JsonPropertyName("sent_at")] public DateTimeOffset SentAt { get; set; }

    [JsonIgnore] public bool HasWhy => !string.IsNullOrEmpty(Why);
    [JsonIgnore] public bool HasTaskNote => !string.IsNullOrEmpty(TaskNote);
}

public static class RoomHistoryStore
{
    private const int MaxPerRoom = 50;

    private static string File => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TolkienAI", "rooms-history.json");

    private static Dictionary<string, List<RoomHistoryEntry>> Load()
    {
        if (LocalPrefs.InMemoryOnly) return new(StringComparer.OrdinalIgnoreCase);
        try
        {
            var data = JsonSerializer.Deserialize<Dictionary<string, List<RoomHistoryEntry>>>(System.IO.File.ReadAllText(File));
            return data is null ? new(StringComparer.OrdinalIgnoreCase) : new(data, StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return new(StringComparer.OrdinalIgnoreCase);
        }
    }

    private static void Save(Dictionary<string, List<RoomHistoryEntry>> data)
    {
        if (LocalPrefs.InMemoryOnly) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(File)!);
            System.IO.File.WriteAllText(File, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* a message not kept locally is only lost on restart, same as before this fix */ }
    }

    /// <summary>Past exchanges for one room, oldest first. Empty when none have been sent yet from this PC.</summary>
    public static IReadOnlyList<RoomHistoryEntry> ForRoom(string roomId) =>
        Load().TryGetValue(roomId, out var list) ? list : Array.Empty<RoomHistoryEntry>();

    public static void Append(string roomId, RoomHistoryEntry entry)
    {
        var data = Load();
        if (!data.TryGetValue(roomId, out var list)) data[roomId] = list = new List<RoomHistoryEntry>();
        list.Add(entry);
        while (list.Count > MaxPerRoom) list.RemoveAt(0);
        Save(data);
    }

    public static void Forget(string roomId)
    {
        var data = Load();
        if (data.Remove(roomId)) Save(data);
    }
}
