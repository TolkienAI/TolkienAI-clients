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
    [JsonPropertyName("prompt")] public string Prompt { get; set; } = "";
    [JsonPropertyName("who")] public string Who { get; set; } = "";
    [JsonPropertyName("why")] public string Why { get; set; } = "";
    [JsonPropertyName("text")] public string Text { get; set; } = "";
    [JsonPropertyName("task_note")] public string? TaskNote { get; set; }
    [JsonPropertyName("sent_at")] public DateTimeOffset SentAt { get; set; }

    [JsonIgnore] public bool HasWhy => !string.IsNullOrEmpty(Why);
    [JsonIgnore] public bool HasTaskNote => !string.IsNullOrEmpty(TaskNote);
}

/// <summary>Where RoomHistoryStore reads and writes the saved rooms. Swappable so tests never touch the real file.</summary>
public interface IRoomHistoryBackend
{
    Dictionary<string, List<RoomHistoryEntry>> Load();
    void Save(Dictionary<string, List<RoomHistoryEntry>> data);
}

/// <summary>The real backend: %APPDATA%\TolkienAI\rooms-history.json.</summary>
public sealed class FileRoomHistoryBackend : IRoomHistoryBackend
{
    private static string File => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TolkienAI", "rooms-history.json");

    public Dictionary<string, List<RoomHistoryEntry>> Load()
    {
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

    public void Save(Dictionary<string, List<RoomHistoryEntry>> data)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(File)!);
            System.IO.File.WriteAllText(File, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* a message not kept locally is only lost on restart, same as before this fix */ }
    }
}

/// <summary>Holds rooms history in memory only, for headless tests (and LocalPrefs.InMemoryOnly) so nothing touches %APPDATA%. Lives only as long as this instance — a fresh one, as under the old no-op behavior, starts empty.</summary>
public sealed class InMemoryRoomHistoryBackend : IRoomHistoryBackend
{
    private Dictionary<string, List<RoomHistoryEntry>> _data = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, List<RoomHistoryEntry>> Load() => new(_data, StringComparer.OrdinalIgnoreCase);
    public void Save(Dictionary<string, List<RoomHistoryEntry>> data) => _data = new(data, StringComparer.OrdinalIgnoreCase);
}

public static class RoomHistoryStore
{
    private const int MaxPerRoom = 50;

    /// <summary>Swappable by tests (InMemoryRoomHistoryBackend) and by LocalPrefs.InMemoryOnly builds; the real file otherwise.</summary>
    public static IRoomHistoryBackend Backend { get; set; } =
        LocalPrefs.InMemoryOnly ? new InMemoryRoomHistoryBackend() : new FileRoomHistoryBackend();

    /// <summary>Past exchanges for one room, oldest first. Empty when none have been sent yet from this PC.</summary>
    public static IReadOnlyList<RoomHistoryEntry> ForRoom(string roomId) =>
        Backend.Load().TryGetValue(roomId, out var list) ? list : Array.Empty<RoomHistoryEntry>();

    public static void Append(string roomId, RoomHistoryEntry entry)
    {
        var data = Backend.Load();
        if (!data.TryGetValue(roomId, out var list)) data[roomId] = list = new List<RoomHistoryEntry>();
        list.Add(entry);
        while (list.Count > MaxPerRoom) list.RemoveAt(0);
        Backend.Save(data);
    }

    public static void Forget(string roomId)
    {
        var data = Backend.Load();
        if (data.Remove(roomId)) Backend.Save(data);
    }
}
