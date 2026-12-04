using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

public static class RoomsTests
{
    private const string WritersRoom = """
        {"id":"writers","name":"Writers","members":["wren","quill"],"mode":"manual","lead":"chief","created_at":"2026-12-01T09:00:00-0800"}
        """;

    public static async Task RunAsync(T t)
    {
        var canned = new Canned()
            .On("GET /api/v1/rooms", 200, $"{{\"ok\":true,\"rooms\":[{WritersRoom}]}}")
            .On("GET /api/v1/rooms/writers", 200, $"{{\"ok\":true,\"room\":{WritersRoom}}}")
            .On("POST /api/v1/rooms", 200, $"{{\"ok\":true,\"room\":{WritersRoom}}}")
            .On("PUT /api/v1/rooms/writers", 200,
                """{"ok":true,"room":{"id":"writers","name":"Writers Room","members":["wren"],"mode":"auto","lead":"chief","created_at":"2026-12-01T09:00:00-0800"}}""")
            .On("DELETE /api/v1/rooms/writers", 200, """{"ok":true,"removed":"writers"}""")
            .On("POST /api/v1/rooms/writers/messages", 200,
                """{"ok":true,"bot":"wren","name":"Wren","how":"mention","why":"you named it","text":"draft it"}""");
        using var api = new ApiClient("https://example.ts.net:8443", canned);

        var rooms = await api.RoomsAsync("T");
        t.Equal("GET /rooms sends the bearer token", "Bearer T", canned.Seen[^1].Auth);
        t.Equal("…and reads the room", (1, "writers", "Writers", "manual", "chief"),
            (rooms.Count, rooms[0].Id, rooms[0].Name, rooms[0].Mode, rooms[0].Lead));
        t.Seq("…and its members, the lead excluded", new[] { "wren", "quill" }, rooms[0].Members);
        t.Check("manual mode is not auto", !rooms[0].IsAuto);

        var one = await api.RoomAsync("T", "writers");
        t.Equal("GET one room", "writers", one.Id);

        await api.CreateRoomAsync("T", "Writers", new[] { "wren", "quill" });
        t.Equal("create sends name, members and the default mode", """{"name":"Writers","members":["wren","quill"],"mode":"manual"}""",
            canned.Seen[^1].Body);

        var edited = await api.EditRoomAsync("T", "writers", name: "Writers Room", members: new[] { "wren" }, mode: "auto");
        t.Equal("edit is a PUT with only the changed fields", ("PUT", "/api/v1/rooms/writers",
            """{"name":"Writers Room","members":["wren"],"mode":"auto"}"""),
            (canned.Seen[^1].Method, canned.Seen[^1].PathAndQuery, canned.Seen[^1].Body));
        t.Equal("…and reads back the room as it now stands", ("Writers Room", "auto", true), (edited.Name, edited.Mode, edited.IsAuto));

        await api.EditRoomAsync("T", "writers", mode: "manual");
        t.Equal("edit with only one field sends only that field", """{"mode":"manual"}""", canned.Seen[^1].Body);

        await api.DeleteRoomAsync("T", "writers");
        t.Equal("delete is a DELETE on the room's own path", ("DELETE", "/api/v1/rooms/writers"), (canned.Seen[^1].Method, canned.Seen[^1].PathAndQuery));

        var sent = await api.SendRoomMessageAsync("T", "writers", "@wren draft it");
        t.Equal("a room message sends the text", """{"text":"@wren draft it"}""", canned.Seen[^1].Body);
        t.Equal("…and reads who answered, how, and why", ("wren", "Wren", "mention", "you named it", "draft it"),
            (sent.Bot, sent.Name, sent.How, sent.Why, sent.Text));
        t.Check("no confidence and no task on a plain mention", sent.Confidence is null && sent.Task is null);

        using var autoCanned = new ApiClient("https://example.ts.net:8443",
            new Canned().On("POST /api/v1/rooms/writers/messages", 200,
                """{"ok":true,"bot":"wren","name":"Wren","how":"auto","why":"auto pick: fits the message","text":"status?","confidence":0.82}"""));
        var auto = await autoCanned.SendRoomMessageAsync("T", "writers", "status?");
        t.Equal("an auto pick carries its confidence", 0.82, auto.Confidence!.Value);

        using var taskCanned = new ApiClient("https://example.ts.net:8443",
            new Canned().On("POST /api/v1/rooms/writers/messages", 200,
                """{"ok":true,"bot":"wren","name":"Wren","how":"task","text":"/task draft it","task":{"id":"t-9","status":"queued","bot":"wren","bot_name":"Wren","title":"draft it","text":"draft it","thread":"crew-wren-t-9"}}"""));
        var withTask = await taskCanned.SendRoomMessageAsync("T", "writers", "/task draft it");
        t.Equal("/task routing unwraps the created task", ("t-9", "queued", "wren"), (withTask.Task!.Id, withTask.Task!.Status, withTask.Task!.Bot));
    }
}
