using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace TolkienAI.Client;

/// <summary>
/// Distinguishes where live task steps came from so the UI is always honest (#47).
/// </summary>
public enum TaskProgressSourceMode
{
    Polling,
    Stream,
    Stub,
}

public enum TaskProgressStreamOutcome
{
    Completed,
    UnsupportedEndpoint,
    Disconnected,
    Cancelled,
}

/// <summary>
/// [STUB CONTRACT — Service #47] Expected wire event from GET /api/v1/tasks/{id}/events (SSE).
/// Until the service ships this stream, clients fall back cleanly to GET /api/v1/bots/{id} polling
/// and mark any stubbed preview as TaskProgressSourceMode.Stub.
/// </summary>
public sealed record TaskProgressEvent(
    string EventType,
    string TaskId,
    string BotId,
    string StepId,
    string StepName,
    string Tool,
    string State,
    string Detail,
    string OutputDelta,
    string At);

public static class TaskProgressEventParser
{
    public static TaskProgressEvent? ParseSseBlock(string block)
    {
        if (string.IsNullOrWhiteSpace(block)) return null;
        string? eventName = null;
        var dataLines = new List<string>();
        foreach (var raw in block.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.TrimEnd();
            if (line.Length == 0 || line.StartsWith(':')) continue;
            if (line.StartsWith("event:", StringComparison.OrdinalIgnoreCase))
                eventName = line[6..].Trim();
            else if (line.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                dataLines.Add(line[5..].TrimStart());
        }
        if (dataLines.Count == 0) return null;
        var payload = string.Join("\n", dataLines).Trim();
        if (payload == "[DONE]") return null;
        return ParseJson(payload, eventName);
    }

    public static TaskProgressEvent? ParseJson(string json, string? eventHint = null)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;
            var r = doc.RootElement;
            var evType = First(r, "event", "type") ?? eventHint ?? "status";
            var taskId = First(r, "task_id", "task") ?? "";
            var botId = First(r, "bot_id", "bot") ?? "";
            var stepId = First(r, "step_id", "id") ?? "";
            var tool = First(r, "tool", "tool_name") ?? "";
            var stepName = First(r, "step_name", "step", "name", "title") ?? (tool.Length > 0 ? tool : evType);
            var state = First(r, "state", "status") ?? InferStateFromEvent(evType);
            var detail = First(r, "detail", "note", "message", "summary") ?? "";
            var delta = First(r, "output_delta", "delta", "chunk", "output") ?? "";
            var at = First(r, "at", "timestamp") ?? "";
            return new TaskProgressEvent(evType, taskId, botId, stepId, stepName, tool, state, detail, delta, at);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? First(JsonElement obj, params string[] names)
    {
        foreach (var n in names)
        {
            if (obj.TryGetProperty(n, out var el) && el.ValueKind == JsonValueKind.String)
            {
                var s = el.GetString();
                if (!string.IsNullOrEmpty(s)) return s;
            }
        }
        return null;
    }

    private static string InferStateFromEvent(string eventType) => (eventType ?? "").Trim().ToLowerInvariant() switch
    {
        "step_done" or "done" or "completed" => "done",
        "step_failed" or "failed" or "error" => "failed",
        _ => "running",
    };
}

/// <summary>
/// Merges streamed TaskProgressEvent items into bounded, collapsible LiveStep entries per bot.
/// </summary>
public sealed class TaskProgressAggregator
{
    private const int MaxDetailChars = 16_384;
    private readonly Dictionary<string, BotStreamBuffer> _byBot = new(StringComparer.OrdinalIgnoreCase);

    public void Apply(TaskProgressEvent ev, TaskProgressSourceMode mode = TaskProgressSourceMode.Stream)
    {
        if (string.IsNullOrWhiteSpace(ev.BotId)) return;
        if (!_byBot.TryGetValue(ev.BotId, out var buf)
            || (!string.IsNullOrEmpty(ev.TaskId) && !string.Equals(buf.TaskId, ev.TaskId, StringComparison.OrdinalIgnoreCase)))
        {
            buf = new BotStreamBuffer(ev.TaskId, mode);
            _byBot[ev.BotId] = buf;
        }
        buf.Mode = mode;
        buf.LastAt = string.IsNullOrEmpty(ev.At) ? buf.LastAt : ev.At;

        var key = !string.IsNullOrEmpty(ev.StepId)
            ? ev.StepId
            : !string.IsNullOrEmpty(ev.StepName) ? ev.StepName : $"step-{buf.Steps.Count + 1}";

        var existing = buf.Steps.FirstOrDefault(s => string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase));
        if (existing is null)
        {
            if (string.Equals(ev.EventType, "step_started", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var prev in buf.Steps.Where(s => s.State == StepState.Running))
                    prev.State = StepState.Done;
            }
            existing = new MutableStep(key, string.IsNullOrWhiteSpace(ev.StepName) ? "Working" : ev.StepName, ev.At);
            buf.Steps.Add(existing);
        }

        if (!string.IsNullOrWhiteSpace(ev.StepName)) existing.Name = ev.StepName;
        if (!string.IsNullOrWhiteSpace(ev.At)) existing.At = ev.At;
        existing.State = ParseStepState(ev.State, ev.EventType, existing.State);

        if (!string.IsNullOrEmpty(ev.Detail))
        {
            if (existing.Detail.Length > 0 && !existing.Detail.ToString().EndsWith('\n'))
                existing.Detail.AppendLine();
            AppendBounded(existing.Detail, ev.Detail);
        }
        if (!string.IsNullOrEmpty(ev.OutputDelta))
            AppendBounded(existing.Detail, ev.OutputDelta);

        if (string.Equals(ev.EventType, "done", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var s in buf.Steps.Where(s => s.State == StepState.Running))
                s.State = StepState.Done;
        }
    }

    public (IReadOnlyList<LiveStep> Steps, TaskProgressSourceMode Mode, string? TaskId) SnapshotFor(string botId)
    {
        if (!_byBot.TryGetValue(botId, out var buf))
            return (Array.Empty<LiveStep>(), TaskProgressSourceMode.Polling, null);
        var steps = buf.Steps.Select((s, idx) => new LiveStep(
            Index: idx,
            Name: s.Name,
            Detail: s.Detail.Length > 0 ? s.Detail.ToString() : s.Name,
            State: s.State,
            At: s.At)).ToList();
        return (steps, buf.Mode, buf.TaskId);
    }

    public void Clear(string botId) => _byBot.Remove(botId);

    private static StepState ParseStepState(string state, string eventType, StepState fallback)
    {
        var s = (state ?? "").Trim().ToLowerInvariant();
        if (s is "done" or "ok" or "completed" or "passed") return StepState.Done;
        if (s is "failed" or "error" or "denied" or "expired" or "abandoned") return StepState.Failed;
        if (s is "running" or "working" or "in_progress") return StepState.Running;
        var ev = (eventType ?? "").Trim().ToLowerInvariant();
        if (ev is "step_done" or "done") return StepState.Done;
        if (ev is "step_failed" or "failed") return StepState.Failed;
        return fallback;
    }

    private static void AppendBounded(StringBuilder sb, string chunk)
    {
        if (sb.Length >= MaxDetailChars) return;
        var remain = MaxDetailChars - sb.Length;
        sb.Append(chunk.Length <= remain ? chunk : chunk[..remain] + "…");
    }

    private sealed class BotStreamBuffer
    {
        public string TaskId { get; }
        public TaskProgressSourceMode Mode { get; set; }
        public string? LastAt { get; set; }
        public List<MutableStep> Steps { get; } = new();
        public BotStreamBuffer(string taskId, TaskProgressSourceMode mode) { TaskId = taskId; Mode = mode; }
    }

    private sealed class MutableStep
    {
        public string Key { get; }
        public string Name { get; set; }
        public string At { get; set; }
        public StepState State { get; set; } = StepState.Running;
        public StringBuilder Detail { get; } = new();
        public MutableStep(string key, string name, string at) { Key = key; Name = name; At = at; }
    }
}

/// <summary>
/// Clearly marked stub event generator for unit tests and headless UI verification until
/// service #47 exposes a real brain-progress event stream.
/// </summary>
public static class StubTaskProgressFeed
{
    public static IReadOnlyList<TaskProgressEvent> SampleEvents(string botId, string taskId, string taskTitle, DateTimeOffset? now = null)
    {
        var t0 = (now ?? DateTimeOffset.UtcNow).AddSeconds(-8);
        return new[]
        {
            new TaskProgressEvent("step_started", taskId, botId, "s1", "Reading context", "read_file", "done",
                $"Loaded workspace context for \"{taskTitle}\".", "", t0.ToString("O")),
            new TaskProgressEvent("step_started", taskId, botId, "s2", "Checking tools", "network_tools", "running",
                "Streaming brain progress (stub preview — awaiting service #47 event stream).", "\nChecking local targets…", t0.AddSeconds(4).ToString("O")),
        };
    }
}
