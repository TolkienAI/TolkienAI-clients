using System.Text.Json;
using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

public static class CronTests
{
    public static async Task RunAsync(T t)
    {
        // Validation
        t.Check("cron: weekdays 9am valid", CronSchedule.Validate("0 9 * * 1-5") is null);
        t.Check("cron: every 15 min valid", CronSchedule.Validate("*/15 * * * *") is null);
        t.Check("cron: named dow mon-fri valid", CronSchedule.Validate("30 8 * * mon-fri") is null);
        t.Check("cron: rejects 4 fields", CronSchedule.Validate("0 9 * *") is not null);
        t.Check("cron: rejects 6 fields", CronSchedule.Validate("0 0 9 * * 1-5") is not null);
        t.Check("cron: rejects out-of-range hour", CronSchedule.Validate("0 25 * * *") is not null);
        t.Check("cron: rejects inverted range", CronSchedule.Validate("0 9 * * 5-1") is not null);
        t.Check("cron: rejects zero step", CronSchedule.Validate("*/0 * * * *") is not null);

        // Plain-English descriptions
        t.Check("cron: describes weekdays", CronSchedule.Describe("0 9 * * 1-5").Contains("Weekdays") && CronSchedule.Describe("0 9 * * 1-5").Contains("09:00"));
        t.Equal("cron: describes every 15 minutes", "Every 15 minutes", CronSchedule.Describe("*/15 * * * *"));
        t.Equal("cron: describes hourly", "Every hour on the hour", CronSchedule.Describe("0 * * * *"));
        t.Equal("cron: describes daily", "Every day at 08:30", CronSchedule.Describe("30 8 * * *"));
        t.Equal("cron: describes single weekday", "Every Mon at 09:00", CronSchedule.Describe("0 9 * * 1"));

        // Wire serialization
        var sched = new Schedule { Kind = "cron", Cron = "  0  9 * * 1-5 " };
        var body = sched.ToBody();
        t.Equal("cron: Schedule.ToBody kind", "cron", body["kind"]);
        t.Equal("cron: Schedule.ToBody normalized cron", "0 9 * * 1-5", body["cron"]);

        // RunRoutineAsync: 200 and 404 fallback
        var canned = new Canned()
            .On("POST /api/v1/routines/r-1/run", 200, """{"ok":true,"task_id":"t-99","message":"Queued daily digest"}""")
            .On("POST /api/v1/routines/r-old/run", 404, """{"ok":false,"error":"not found"}""");
        using var api = new ApiClient("http://100.64.0.1:8787", canned);

        var ok = await api.RunRoutineAsync("tok", "r-1");
        t.Check("cron: RunRoutineAsync returns started=true on 200", ok.Started && !ok.UnsupportedEndpoint);
        t.Equal("cron: RunRoutineAsync parses task_id", "t-99", ok.TaskId);
        t.Equal("cron: RunRoutineAsync parses message", "Queued daily digest", ok.Message);

        var oldRes = await api.RunRoutineAsync("tok", "r-old");
        t.Check("cron: RunRoutineAsync degrades cleanly on 404", !oldRes.Started && oldRes.UnsupportedEndpoint);
    }
}
