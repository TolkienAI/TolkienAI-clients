namespace TolkienAI.Client;

// Rooms: a named group chat with a member-bot list, a mode, and a lead who is always the Chief.
// GET needs the "chat" capability; create/edit/delete need "approvals" — the service returns 403 for a
// device that lacks it, surfaced here as any other ApiException.
public sealed partial class ApiClient
{
    private static string RoomPath(string id) => "/api/v1/rooms/" + Uri.EscapeDataString(id);

    /// <summary>GET /api/v1/rooms.</summary>
    public async Task<List<Room>> RoomsAsync(string token, CancellationToken ct = default) =>
        (await SendAsync<RoomList>(HttpMethod.Get, "/api/v1/rooms", token, null, DefaultTimeout, ct)).Rooms;

    /// <summary>GET /api/v1/rooms/{id}.</summary>
    public async Task<Room> RoomAsync(string token, string id, CancellationToken ct = default) =>
        (await SendAsync<RoomEnvelope>(HttpMethod.Get, RoomPath(id), token, null, DefaultTimeout, ct)).Room;

    /// <summary>POST /api/v1/rooms {name, members, mode?}. `members` are bot ids; the Chief is never sent, it is always the lead.</summary>
    public async Task<Room> CreateRoomAsync(string token, string name, IEnumerable<string> members, string mode = "manual",
        CancellationToken ct = default) =>
        (await SendAsync<RoomEnvelope>(HttpMethod.Post, "/api/v1/rooms", token,
            new Dictionary<string, object> { ["name"] = name, ["members"] = members.ToList(), ["mode"] = mode },
            DefaultTimeout, ct)).Room;

    /// <summary>PUT /api/v1/rooms/{id}: send only what changes (name, members, and/or mode).</summary>
    public async Task<Room> EditRoomAsync(string token, string id, string? name = null, IEnumerable<string>? members = null,
        string? mode = null, CancellationToken ct = default)
    {
        var body = new Dictionary<string, object>();
        if (name is not null) body["name"] = name;
        if (members is not null) body["members"] = members.ToList();
        if (mode is not null) body["mode"] = mode;
        return (await SendAsync<RoomEnvelope>(HttpMethod.Put, RoomPath(id), token, body, DefaultTimeout, ct)).Room;
    }

    /// <summary>DELETE /api/v1/rooms/{id}.</summary>
    public Task DeleteRoomAsync(string token, string id, CancellationToken ct = default) =>
        SendAsync<System.Text.Json.JsonElement>(HttpMethod.Delete, RoomPath(id), token, null, DefaultTimeout, ct);

    /// <summary>POST /api/v1/rooms/{id}/messages {text}: who answers — named, /task, Auto pick, or the lead.</summary>
    public Task<RoomMessageResult> SendRoomMessageAsync(string token, string id, string text, CancellationToken ct = default) =>
        SendAsync<RoomMessageResult>(HttpMethod.Post, RoomPath(id) + "/messages", token,
            new Dictionary<string, object> { ["text"] = text }, ChatTimeout, ct);
}
