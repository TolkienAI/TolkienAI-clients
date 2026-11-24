using System.Net.Http.Headers;

namespace TolkienAI.Client;

// Section 10 of the served contract: a bot's settings and files, /commands, the library, routines.
public sealed partial class ApiClient
{
    private static string BotPath(string id) => "/api/v1/bots/" + Uri.EscapeDataString(id);

    /// <summary>PUT /api/v1/bots/{id}: only what the change sets is sent. Returns the bot detail as it is now.</summary>
    public Task<BotDetail> SaveSettingsAsync(string token, string id, SettingsChange change, CancellationToken ct = default) =>
        SendAsync<BotDetail>(HttpMethod.Put, BotPath(id), token, change.ToBody(), DefaultTimeout, ct);

    // -- the uploaded picture --

    /// <summary>The picture goes up as base64 JSON; the app shrinks it first (the service takes at most 196,608 bytes).</summary>
    public Task<BotDetail> UploadAvatarAsync(string token, string id, byte[] image, CancellationToken ct = default) =>
        SendAsync<BotDetail>(HttpMethod.Put, BotPath(id) + "/avatar", token,
            new Dictionary<string, object> { ["image"] = Convert.ToBase64String(image) }, DefaultTimeout, ct);

    public Task<BotDetail> DeleteAvatarAsync(string token, string id, CancellationToken ct = default) =>
        SendAsync<BotDetail>(HttpMethod.Delete, BotPath(id) + "/avatar", token, null, DefaultTimeout, ct);

    /// <summary>The picture's bytes, or null if the bot has none.</summary>
    public async Task<byte[]?> AvatarImageAsync(string token, string id, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, BotPath(id) + "/avatar");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(DefaultTimeout);
        try
        {
            using var response = await _http.SendAsync(request, cts.Token);
            if ((int)response.StatusCode == 404) return null;
            if (!response.IsSuccessStatusCode) throw new ApiException((int)response.StatusCode, $"http_{(int)response.StatusCode}", "The picture could not be read.");
            return await response.Content.ReadAsByteArrayAsync(cts.Token);
        }
        catch (HttpRequestException e)
        {
            throw new ApiException(0, "unreachable", $"Cannot reach TolkienAI. Is Tailscale on? ({e.GetType().Name})");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new ApiException(0, "timeout", "TolkienAI did not answer in time.");
        }
    }

    // -- memory --

    public Task<MemoryFile> MemoryAsync(string token, string id, CancellationToken ct = default) =>
        SendAsync<MemoryFile>(HttpMethod.Get, BotPath(id) + "/memory", token, null, DefaultTimeout, ct);

    public Task<MemoryFile> SaveMemoryAsync(string token, string id, string text, CancellationToken ct = default) =>
        SendAsync<MemoryFile>(HttpMethod.Put, BotPath(id) + "/memory", token, new Dictionary<string, object> { ["text"] = text }, DefaultTimeout, ct);

    public async Task<List<TopicInfo>> TopicsAsync(string token, string id, CancellationToken ct = default) =>
        (await SendAsync<TopicsEnvelope>(HttpMethod.Get, BotPath(id) + "/memory/topics", token, null, DefaultTimeout, ct)).Topics;

    public async Task<Topic> TopicAsync(string token, string id, string name, CancellationToken ct = default) =>
        (await SendAsync<TopicEnvelope>(HttpMethod.Get, BotPath(id) + "/memory/topics/" + Uri.EscapeDataString(name), token, null, DefaultTimeout, ct)).Topic;

    /// <summary>A new topic file. The service stores the name its own way ("My Clients" → my-clients) and returns it.</summary>
    public async Task<Topic> CreateTopicAsync(string token, string id, string name, string text = "", CancellationToken ct = default) =>
        (await SendAsync<TopicEnvelope>(HttpMethod.Post, BotPath(id) + "/memory/topics", token,
            new Dictionary<string, object> { ["name"] = name, ["text"] = text }, DefaultTimeout, ct)).Topic;

    public async Task<(Topic Topic, MemoryChange? Change)> SaveTopicAsync(string token, string id, string name, string text, CancellationToken ct = default)
    {
        var env = await SendAsync<TopicEnvelope>(HttpMethod.Put, BotPath(id) + "/memory/topics/" + Uri.EscapeDataString(name), token,
            new Dictionary<string, object> { ["text"] = text }, DefaultTimeout, ct);
        return (env.Topic, env.Change);
    }

    public async Task<List<TopicInfo>> DeleteTopicAsync(string token, string id, string name, CancellationToken ct = default) =>
        (await SendAsync<TopicsEnvelope>(HttpMethod.Delete, BotPath(id) + "/memory/topics/" + Uri.EscapeDataString(name), token, null, DefaultTimeout, ct)).Topics;

    public async Task<List<DailyLog>> LogsAsync(string token, string id, CancellationToken ct = default) =>
        (await SendAsync<LogsEnvelope>(HttpMethod.Get, BotPath(id) + "/memory/logs", token, null, DefaultTimeout, ct)).Logs;

    public async Task<List<MemoryChange>> ChangesAsync(string token, string id, CancellationToken ct = default) =>
        (await SendAsync<ChangesEnvelope>(HttpMethod.Get, BotPath(id) + "/memory/changes", token, null, DefaultTimeout, ct)).Changes;

    /// <summary>Puts the file back as it was before that change. Returns the undo (itself a change) and the list as it is now.</summary>
    /// <remarks>
    /// When the file changed again after that change, undoing it would also lose the later changes: the service
    /// refuses (409) unless <paramref name="force"/> says the owner was told and agreed.
    /// </remarks>
    public async Task<(MemoryChange? Undo, List<MemoryChange> Changes)> UndoAsync(string token, string id, string changeId, bool force = false,
        CancellationToken ct = default)
    {
        var body = new Dictionary<string, object>();
        if (force) body["force"] = true;
        var env = await SendAsync<ChangesEnvelope>(HttpMethod.Post, BotPath(id) + "/memory/changes/" + Uri.EscapeDataString(changeId) + "/undo",
            token, body, DefaultTimeout, ct);
        return (env.Change, env.Changes);
    }

    // -- skills --

    public async Task<List<Skill>> SkillsAsync(string token, string id, CancellationToken ct = default) =>
        (await SendAsync<SkillsEnvelope>(HttpMethod.Get, BotPath(id) + "/skills", token, null, DefaultTimeout, ct)).Skills;

    public async Task<Skill> SkillAsync(string token, string id, string name, CancellationToken ct = default) =>
        (await SendAsync<SkillsEnvelope>(HttpMethod.Get, BotPath(id) + "/skills/" + Uri.EscapeDataString(name), token, null, DefaultTimeout, ct)).Skill
        ?? throw new ApiException(200, "bad_response", "The server sent no skill.");

    public async Task<Skill> SetSkillAsync(string token, string id, string name, bool enabled, CancellationToken ct = default) =>
        (await SendAsync<SkillsEnvelope>(HttpMethod.Put, BotPath(id) + "/skills/" + Uri.EscapeDataString(name), token,
            new Dictionary<string, object> { ["enabled"] = enabled }, DefaultTimeout, ct)).Skill
        ?? throw new ApiException(200, "bad_response", "The server sent no skill.");

    public async Task<List<Skill>> DeleteSkillAsync(string token, string id, string name, CancellationToken ct = default) =>
        (await SendAsync<SkillsEnvelope>(HttpMethod.Delete, BotPath(id) + "/skills/" + Uri.EscapeDataString(name), token, null, DefaultTimeout, ct)).Skills;

    /// <summary>The service reads SKILL.md files from a public GitHub repository (owner/repo or a github.com address).</summary>
    public Task<SkillImport> ImportSkillsAsync(string token, string id, string repo, CancellationToken ct = default) =>
        SendAsync<SkillImport>(HttpMethod.Post, BotPath(id) + "/skills/import", token, new Dictionary<string, object> { ["repo"] = repo.Trim() },
            TimeSpan.FromSeconds(90), ct);

    // -- usage, history --

    public Task<BotUsageReport> BotUsageAsync(string token, string id, CancellationToken ct = default) =>
        SendAsync<BotUsageReport>(HttpMethod.Get, BotPath(id) + "/usage", token, null, DefaultTimeout, ct);

    public Task<BotHistory> BotHistoryAsync(string token, string id, int limit = 50, CancellationToken ct = default) =>
        SendAsync<BotHistory>(HttpMethod.Get, BotPath(id) + "/history?limit=" + limit, token, null, DefaultTimeout, ct);

    // -- custom /commands --

    public async Task<List<CustomCommand>> CommandsAsync(string token, CancellationToken ct = default) =>
        (await SendAsync<CommandsEnvelope>(HttpMethod.Get, "/api/v1/commands", token, null, DefaultTimeout, ct)).Commands;

    /// <summary>Creates the command, or replaces the one with that name. Returns the list as it is now.</summary>
    public async Task<List<CustomCommand>> SaveCommandAsync(string token, string name, string description, string prompt, CancellationToken ct = default) =>
        (await SendAsync<CommandsEnvelope>(HttpMethod.Post, "/api/v1/commands", token,
            new Dictionary<string, object> { ["name"] = name, ["description"] = description, ["prompt"] = prompt }, DefaultTimeout, ct)).Commands;

    public Task DeleteCommandAsync(string token, string name, CancellationToken ct = default) =>
        SendAsync<System.Text.Json.JsonElement>(HttpMethod.Delete, "/api/v1/commands/" + Uri.EscapeDataString(name.TrimStart('/')), token, null, DefaultTimeout, ct);

    // -- the library --

    public Task<LibraryListing> LibraryAsync(string token, CancellationToken ct = default) =>
        SendAsync<LibraryListing>(HttpMethod.Get, "/api/v1/library", token, null, DefaultTimeout, ct);

    public Task<LibraryText> LibraryFileAsync(string token, string path, CancellationToken ct = default) =>
        SendAsync<LibraryText>(HttpMethod.Get, "/api/v1/library/file?path=" + Uri.EscapeDataString(path), token, null, DefaultTimeout, ct);

    // -- routines --

    public Task<RoutineList> RoutinesAsync(string token, string? bot = null, CancellationToken ct = default) =>
        SendAsync<RoutineList>(HttpMethod.Get, "/api/v1/routines" + (bot is null ? "" : "?bot=" + Uri.EscapeDataString(bot)), token, null, DefaultTimeout, ct);

    public async Task<Routine> AddRoutineAsync(string token, string bot, string text, Schedule schedule, string title = "", bool enabled = true,
        string? sessionId = null, CancellationToken ct = default)
    {
        var body = new Dictionary<string, object?>
        {
            ["bot"] = bot, ["text"] = text, ["title"] = title, ["schedule"] = schedule.ToBody(), ["enabled"] = enabled,
        };
        if (sessionId is not null) body["session_id"] = sessionId;
        return (await SendAsync<RoutineEnvelope>(HttpMethod.Post, "/api/v1/routines", token, body, DefaultTimeout, ct)).Routine;
    }

    public async Task<Routine> SetRoutineAsync(string token, string routineId, bool enabled, CancellationToken ct = default) =>
        (await SendAsync<RoutineEnvelope>(HttpMethod.Put, "/api/v1/routines/" + Uri.EscapeDataString(routineId), token,
            new Dictionary<string, object> { ["enabled"] = enabled }, DefaultTimeout, ct)).Routine;

    public Task DeleteRoutineAsync(string token, string routineId, CancellationToken ct = default) =>
        SendAsync<System.Text.Json.JsonElement>(HttpMethod.Delete, "/api/v1/routines/" + Uri.EscapeDataString(routineId), token, null, DefaultTimeout, ct);

    /// <summary>
    /// Trigger one routine right now (POST /api/v1/routines/{id}/run).
    /// Returns UnsupportedEndpoint=true cleanly on 404/405/501 so callers can fall back to assigning the task directly.
    /// </summary>
    public async Task<RunRoutineResult> RunRoutineAsync(string token, string routineId, CancellationToken ct = default)
    {
        try
        {
            var raw = await SendAsync<System.Text.Json.JsonElement>(
                HttpMethod.Post,
                "/api/v1/routines/" + Uri.EscapeDataString(routineId) + "/run",
                token,
                new Dictionary<string, object>(),
                DefaultTimeout,
                ct);
            string? taskId = null;
            if (raw.ValueKind == System.Text.Json.JsonValueKind.Object)
            {
                if (raw.TryGetProperty("task_id", out var tid) && tid.ValueKind == System.Text.Json.JsonValueKind.String)
                    taskId = tid.GetString();
                else if (raw.TryGetProperty("task", out var tObj) && tObj.ValueKind == System.Text.Json.JsonValueKind.Object
                         && tObj.TryGetProperty("id", out var nestedId) && nestedId.ValueKind == System.Text.Json.JsonValueKind.String)
                    taskId = nestedId.GetString();
            }
            var msg = raw.ValueKind == System.Text.Json.JsonValueKind.Object
                      && raw.TryGetProperty("message", out var m) && m.ValueKind == System.Text.Json.JsonValueKind.String
                      && !string.IsNullOrWhiteSpace(m.GetString())
                ? m.GetString()!
                : "Routine started now.";
            return new RunRoutineResult(true, msg, taskId, false);
        }
        catch (ApiException e) when (e.HttpCode is 404 or 405 or 501)
        {
            return new RunRoutineResult(false, "Service does not expose /routines/{id}/run yet.", null, true);
        }
    }

    // -- consult (ask for advice; no task, no polling) --

    /// <summary>POST /api/v1/bots/{id}/consult: one question, one answer, nothing queued.</summary>
    public async Task<ConsultResult> ConsultBotAsync(string token, string id, string question, CancellationToken ct = default)
    {
        var raw = await SendAsync<System.Text.Json.JsonElement>(HttpMethod.Post, BotPath(id) + "/consult", token,
            new Dictionary<string, object> { ["question"] = question }, DefaultTimeout, ct);
        return Consult.FromResponse(raw);
    }

    // -- the audit log (the "Activity" menu) --

    /// <summary>GET /api/v1/audit (needs the status capability): the latest records, oldest first.</summary>
    public async Task<List<System.Text.Json.JsonElement>> AuditAsync(string token, int limit = 200, CancellationToken ct = default) =>
        (await SendAsync<AuditEnvelope>(HttpMethod.Get, "/api/v1/audit?limit=" + limit, token, null, DefaultTimeout, ct)).Records;

    // -- paired devices (Access: who may give a bot work) --

    /// <summary>GET /api/v1/nodes (needs the status capability).</summary>
    public async Task<List<NodeInfo>> NodesAsync(string token, CancellationToken ct = default) =>
        (await SendAsync<NodesEnvelope>(HttpMethod.Get, "/api/v1/nodes", token, null, DefaultTimeout, ct)).Nodes;
}
