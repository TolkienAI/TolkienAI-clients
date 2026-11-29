using System.Net.Http.Headers;
using System.Text.Json;

namespace TolkienAI.Client;

public sealed partial class ApiClient
{
    /// <summary>
    /// Reads the unified Dispatch snapshot from GET /api/v1/dispatch/status.
    /// If the connected service has not loaded /api/v1/dispatch/status yet (HTTP 404/405/501),
    /// degrades seamlessly to a live Kin preview built from /api/v1/bots and /api/v1/review.
    /// </summary>
    public async Task<DispatchStatus> DispatchStatusAsync(string token, CancellationToken ct = default)
    {
        try
        {
            var status = await SendAsync<DispatchStatus>(HttpMethod.Get, "/api/v1/dispatch/status", token, null, DefaultTimeout, ct);
            status.ServiceSupported = true;
            status.StatusText = DispatchTextSanitizer.Clean(status.StatusText);
            status.NextStep = DispatchTextSanitizer.Clean(status.NextStep);
            if (status.Presets.Count == 0)
                status.Presets = DispatchPreset.Defaults.ToList();
            status.Circle ??= KindredCircleSnapshot.DefaultEmpty();
            return status;
        }
        catch (ApiException e) when (e.HttpCode is 404 or 405 or 501)
        {
            var bots = await BotsAsync(token, ct);
            List<Approval>? review = null;
            try { review = await ReviewAsync(token, ct); }
            catch (ApiException) { /* optional enrichment */ }
            return DispatchFallbackBuilder.FromBots(bots, review);
        }
    }

    /// <summary>
    /// Reads live ANSI-stripped output and summary report for one Dispatch job (GET /api/v1/dispatch/jobs/{id}/output).
    /// </summary>
    public async Task<DispatchJobOutput> DispatchJobOutputAsync(string token, string jobId, CancellationToken ct = default)
    {
        try
        {
            var path = $"/api/v1/dispatch/jobs/{Uri.EscapeDataString(jobId)}/output";
            var res = await SendAsync<DispatchJobOutput>(HttpMethod.Get, path, token, null, DefaultTimeout, ct);
            res.StatusText = DispatchTextSanitizer.Clean(res.StatusText);
            return res;
        }
        catch (ApiException e) when (e.HttpCode is 404 or 405 or 501)
        {
            return new DispatchJobOutput
            {
                Ok = true,
                Connected = false,
                JobId = jobId,
                StatusText = "Live log output will appear here as soon as your service updates to the Dispatch bridge.",
                Output = "Waiting for live Dispatch log stream.",
                HasOutput = false,
            };
        }
    }

    /// <summary>Reads full job-output snapshots from the Dispatch event stream.</summary>
    public async Task<TaskProgressStreamOutcome> StreamDispatchJobOutputAsync(
        string token, string jobId, Func<DispatchJobOutput, Task> onSnapshot, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get, $"/api/v1/dispatch/jobs/{Uri.EscapeDataString(jobId)}/events");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(ct);
        idle.CancelAfter(DefaultTimeout);

        try
        {
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, idle.Token)
                .ConfigureAwait(false);
            if ((int)response.StatusCode is 404 or 405 or 501)
                return TaskProgressStreamOutcome.UnsupportedEndpoint;
            if (!response.IsSuccessStatusCode ||
                !string.Equals(response.Content.Headers.ContentType?.MediaType, "text/event-stream",
                    StringComparison.OrdinalIgnoreCase))
                return TaskProgressStreamOutcome.Disconnected;

            using var stream = await response.Content.ReadAsStreamAsync(idle.Token).ConfigureAwait(false);
            using var reader = new StreamReader(stream);
            string? snapshotJson = null;
            var receivedSnapshot = false;
            while (await reader.ReadLineAsync(idle.Token).ConfigureAwait(false) is { } line)
            {
                idle.CancelAfter(DefaultTimeout);
                if (line.StartsWith("data: ", StringComparison.Ordinal))
                    snapshotJson = line[6..];
                else if (line.Length == 0 && snapshotJson is not null)
                {
                    var snapshot = JsonSerializer.Deserialize<DispatchJobOutput>(snapshotJson, Json);
                    snapshotJson = null;
                    if (snapshot is null || snapshot.JobId != jobId)
                        return TaskProgressStreamOutcome.Disconnected;
                    ct.ThrowIfCancellationRequested();
                    snapshot.StatusText = DispatchTextSanitizer.Clean(snapshot.StatusText);
                    await onSnapshot(snapshot).ConfigureAwait(false);
                    receivedSnapshot = true;
                }
            }
            return receivedSnapshot ? TaskProgressStreamOutcome.Completed : TaskProgressStreamOutcome.Disconnected;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return TaskProgressStreamOutcome.Cancelled;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException or OperationCanceledException)
        {
            return TaskProgressStreamOutcome.Disconnected;
        }
    }

    /// <summary>
    /// Deploys a task or Kindred Circle in one click (POST /api/v1/dispatch/deploy).
    /// Defaults to execution_mode="interactive" (visible window) and approve_now=true.
    /// If the connected service does not have /api/v1/dispatch/deploy yet (404), hands the goal cleanly to the Chief.
    /// </summary>
    public async Task<DispatchDeployResult> DeployDispatchAsync(string token, DispatchDeployRequest request, CancellationToken ct = default)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));
        if (string.IsNullOrWhiteSpace(request.Goal))
            throw new ArgumentException("Enter what you would like your Kin to work on.", nameof(request));

        try
        {
            var res = await SendAsync<DispatchDeployResult>(
                HttpMethod.Post,
                "/api/v1/dispatch/deploy",
                token,
                request.ToWireBody(),
                TimeSpan.FromSeconds(45),
                ct);
            res.StatusText = DispatchTextSanitizer.Clean(res.StatusText);
            foreach (var s in res.Steps)
                s.Label = DispatchTextSanitizer.Clean(s.Label);
            return res;
        }
        catch (ApiException e) when (e.HttpCode is 404 or 405 or 501)
        {
            try
            {
                var assigned = await AssignTaskAsync(token, "chief", request.Goal.Trim(), delegateToChief: true, ct: ct);
                return new DispatchDeployResult
                {
                    Ok = true,
                    Connected = false,
                    Deployed = true,
                    UsedChiefFallback = true,
                    Preset = request.Preset,
                    ExecutionMode = "interactive",
                    ModeLabel = "Live Kin",
                    StatusText = DispatchTextSanitizer.Clean(
                        !string.IsNullOrWhiteSpace(assigned.Chief)
                            ? assigned.Chief
                            : "Handed directly to your Chief while your service updates to Dispatch."),
                    Steps = new List<DispatchDeployStep>
                    {
                        new() { Step = "prepare", Label = "Prepared plain-language goal", Done = true },
                        new() { Step = "handoff", Label = $"Handed to {assigned.Bot.Name} via Chief", Done = true },
                    },
                };
            }
            catch (ApiException)
            {
                return new DispatchDeployResult
                {
                    Ok = true,
                    Connected = false,
                    Deployed = false,
                    UsedChiefFallback = true,
                    Preset = request.Preset,
                    ExecutionMode = "interactive",
                    ModeLabel = "Visible window",
                    StatusText = "Ready to deploy as soon as your TolkienAI service restarts on the Dispatch update. Your task text is kept safe above.",
                    Steps = new List<DispatchDeployStep>
                    {
                        new() { Step = "prepare", Label = "Task kept ready in Dispatch", Done = true },
                    },
                };
            }
        }
    }

    /// <summary>
    /// Runs a plain-English queue or job action (approve, pause, resume, cancel, stop, complete, unblock, move_up, move_down, move, reorder).
    /// </summary>
    public async Task<DispatchJobActionResult> DispatchJobActionAsync(
        string token, string jobId, DispatchJobActionRequest action, CancellationToken ct = default)
    {
        try
        {
            var path = $"/api/v1/dispatch/jobs/{Uri.EscapeDataString(jobId)}/action";
            var res = await SendAsync<DispatchJobActionResult>(HttpMethod.Post, path, token, action.ToWireBody(), DefaultTimeout, ct);
            res.StatusText = DispatchTextSanitizer.Clean(res.StatusText);
            return res;
        }
        catch (ApiException e) when (e.HttpCode is 404 or 405 or 501)
        {
            return new DispatchJobActionResult
            {
                Ok = false,
                Connected = false,
                Action = action.Action,
                JobId = jobId,
                StatusText = "Queue controls activate once your TolkienAI service updates to the Dispatch bridge.",
            };
        }
    }

    public Task<DispatchJobActionResult> DispatchJobActionAsync(
        string token, string jobId, string action, CancellationToken ct = default) =>
        DispatchJobActionAsync(token, jobId, new DispatchJobActionRequest { Action = action }, ct);

    /// <summary>
    /// Reads live ANSI-stripped output tail for an active external session on a machine
    /// (GET /api/v1/dispatch/machines/{machine}/external/{pid}/output).
    /// </summary>
    public async Task<DispatchExternalOutput> DispatchExternalOutputAsync(
        string token, string machine, int pid, CancellationToken ct = default)
    {
        try
        {
            var path = $"/api/v1/dispatch/machines/{Uri.EscapeDataString(machine)}/external/{pid}/output";
            var res = await SendAsync<DispatchExternalOutput>(HttpMethod.Get, path, token, null, DefaultTimeout, ct);
            res.StatusText = DispatchTextSanitizer.Clean(res.StatusText);
            return res;
        }
        catch (ApiException e) when (e.HttpCode is 404 or 405 or 501)
        {
            return new DispatchExternalOutput
            {
                Ok = true,
                Connected = false,
                Machine = machine,
                Pid = pid,
                StatusText = "This session has finished or is not streaming output right now.",
                Output = "",
                HasOutput = false,
            };
        }
    }

    /// <summary>
    /// Requests a clean stop for an active external session on a machine
    /// (POST /api/v1/dispatch/machines/{machine}/external/{pid}/stop).
    /// </summary>
    public async Task<DispatchExternalStopResult> StopDispatchExternalAsync(
        string token, string machine, int pid, CancellationToken ct = default)
    {
        try
        {
            var path = $"/api/v1/dispatch/machines/{Uri.EscapeDataString(machine)}/external/{pid}/stop";
            var res = await SendAsync<DispatchExternalStopResult>(HttpMethod.Post, path, token, new Dictionary<string, object>(), DefaultTimeout, ct);
            res.StatusText = DispatchTextSanitizer.Clean(res.StatusText);
            return res;
        }
        catch (ApiException e) when (e.HttpCode is 404 or 405 or 501)
        {
            return new DispatchExternalStopResult
            {
                Ok = false,
                Connected = false,
                Machine = machine,
                Pid = pid,
                Status = "unavailable",
                StopRequested = false,
                StatusText = "That session has already ended or finished on its computer.",
            };
        }
    }
}
