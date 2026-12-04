using System.Text.Json.Serialization;

namespace TolkienAI.Client;

// Rooms (tolkienai/router/rooms.py + web/router_routes.py): a named group chat with a member-bot list,
// a mode (manual or auto) and a lead (always the Chief). GET needs the "chat" capability; create/edit/delete
// need "approvals".

/// <summary>One room. `Members` never includes the lead — the lead is always the Chief, by id "chief".</summary>
public sealed class Room
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("members")] public List<string> Members { get; set; } = new();
    /// <summary>manual | auto</summary>
    [JsonPropertyName("mode")] public string Mode { get; set; } = "manual";
    [JsonPropertyName("lead")] public string Lead { get; set; } = "chief";
    [JsonPropertyName("created_at")] public string? CreatedAt { get; set; }

    [JsonIgnore] public bool IsAuto => string.Equals(Mode, "auto", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Who answered a room message, and why: `How` is one of mention | task | auto | lead (never raises; an
/// unreachable decision layer or no clear fit falls back to the lead). `Confidence` is set only for an auto pick.
/// </summary>
public sealed class RoomMessageResult
{
    [JsonPropertyName("bot")] public string Bot { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("how")] public string How { get; set; } = "";
    [JsonPropertyName("why")] public string? Why { get; set; }
    [JsonPropertyName("text")] public string Text { get; set; } = "";
    [JsonPropertyName("confidence")] public double? Confidence { get; set; }
    /// <summary>Set when the room's /task routing created a task; shaped like any other crew task.</summary>
    [JsonPropertyName("task")] public CrewTask? Task { get; set; }
}

public sealed class RoomList
{
    [JsonPropertyName("rooms")] public List<Room> Rooms { get; set; } = new();
}

internal sealed class RoomEnvelope { [JsonPropertyName("room")] public Room Room { get; set; } = new(); }
