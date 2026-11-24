using System.Globalization;

namespace TolkienAI.Client;

public sealed record CronPreset(string Label, string Expression);

public sealed record RunRoutineResult(bool Started, string Message, string? TaskId = null, bool UnsupportedEndpoint = false);

/// <summary>
/// 5-field cron parser, validator, and plain-English describer (minute hour dom month dow).
/// Shared client contract for Windows and Android routine schedules.
/// </summary>
public static class CronSchedule
{
    public static readonly IReadOnlyList<CronPreset> Presets = new[]
    {
        new CronPreset("Weekdays 9:00", "0 9 * * 1-5"),
        new CronPreset("Every 15 min", "*/15 * * * *"),
        new CronPreset("Every hour", "0 * * * *"),
        new CronPreset("Daily 8:30", "30 8 * * *"),
        new CronPreset("Mon 9:00", "0 9 * * 1"),
    };

    private static readonly Dictionary<string, int> MonthNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["jan"] = 1, ["feb"] = 2, ["mar"] = 3, ["apr"] = 4, ["may"] = 5, ["jun"] = 6,
        ["jul"] = 7, ["aug"] = 8, ["sep"] = 9, ["oct"] = 10, ["nov"] = 11, ["dec"] = 12,
    };

    private static readonly Dictionary<string, int> DowNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["sun"] = 0, ["mon"] = 1, ["tue"] = 2, ["wed"] = 3, ["thu"] = 4, ["fri"] = 5, ["sat"] = 6,
    };

    private static readonly string[] DowLabels = { "Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat" };

    public static string Normalize(string? raw) =>
        string.Join(' ', (raw ?? "").Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Returns null when valid, or an actionable plain-English error message.</summary>
    public static string? Validate(string? raw)
    {
        var norm = Normalize(raw);
        if (norm.Length == 0) return "Enter a 5-field cron schedule (minute hour day month weekday), e.g. 0 9 * * 1-5.";
        var parts = norm.Split(' ');
        if (parts.Length != 5)
            return $"Cron needs exactly 5 fields (minute hour day month weekday); got {parts.Length}.";

        if (ValidateField(parts[0], 0, 59, null, "minute") is { } e0) return e0;
        if (ValidateField(parts[1], 0, 23, null, "hour") is { } e1) return e1;
        if (ValidateField(parts[2], 1, 31, null, "day of month") is { } e2) return e2;
        if (ValidateField(parts[3], 1, 12, MonthNames, "month") is { } e3) return e3;
        if (ValidateField(parts[4], 0, 7, DowNames, "weekday") is { } e4) return e4;
        return null;
    }

    private static string? ValidateField(string field, int min, int max, Dictionary<string, int>? names, string label)
    {
        var segments = field.Split(',');
        foreach (var seg in segments)
        {
            if (seg.Length == 0) return $"Empty value in {label} field.";
            var slash = seg.Split('/');
            if (slash.Length > 2) return $"Invalid step '{seg}' in {label} field.";
            if (slash.Length == 2)
            {
                if (!int.TryParse(slash[1], NumberStyles.None, CultureInfo.InvariantCulture, out var step) || step <= 0 || step > max - min + 1)
                    return $"Step '{slash[1]}' in {label} field must be a positive number.";
            }
            var rangePart = slash[0];
            if (rangePart == "*") continue;
            var dash = rangePart.Split('-');
            if (dash.Length > 2) return $"Invalid range '{rangePart}' in {label} field.";
            if (!TryParseAtom(dash[0], min, max, names, out var start))
                return $"Value '{dash[0]}' in {label} field must be between {min} and {max}.";
            if (dash.Length == 2)
            {
                if (!TryParseAtom(dash[1], min, max, names, out var end))
                    return $"Value '{dash[1]}' in {label} field must be between {min} and {max}.";
                if (start > end)
                    return $"Range '{rangePart}' in {label} field starts after its end.";
            }
        }
        return null;
    }

    private static bool TryParseAtom(string atom, int min, int max, Dictionary<string, int>? names, out int value)
    {
        if (names is not null && names.TryGetValue(atom, out value))
            return value >= min && value <= max;
        if (int.TryParse(atom, NumberStyles.None, CultureInfo.InvariantCulture, out value))
            return value >= min && value <= max;
        value = 0;
        return false;
    }

    /// <summary>Human-readable summary of a valid 5-field cron expression.</summary>
    public static string Describe(string? raw)
    {
        if (Validate(raw) is not null) return "Invalid cron expression";
        var p = Normalize(raw).Split(' ');
        var (min, hour, dom, mon, dow) = (p[0], p[1], p[2], p[3], p[4]);

        if (min == "*" && hour == "*" && dom == "*" && mon == "*" && dow == "*")
            return "Every minute";
        if (min.StartsWith("*/", StringComparison.Ordinal) && hour == "*" && dom == "*" && mon == "*" && dow == "*")
            return $"Every {min[2..]} minutes";
        if (int.TryParse(min, out var m0) && hour == "*" && dom == "*" && mon == "*" && dow == "*")
            return m0 == 0 ? "Every hour on the hour" : $"Every hour at :{m0:00}";
        if (int.TryParse(min, out var m1) && hour.StartsWith("*/", StringComparison.Ordinal) && dom == "*" && mon == "*" && dow == "*")
            return m1 == 0 ? $"Every {hour[2..]} hours" : $"Every {hour[2..]} hours at :{m1:00}";

        if (int.TryParse(min, out var mm) && int.TryParse(hour, out var hh) && mon == "*")
        {
            var clock = $"{hh:00}:{mm:00}";
            if (dom == "*" && dow == "*") return $"Every day at {clock}";
            if (dom == "*" && (dow.Equals("1-5", StringComparison.OrdinalIgnoreCase) || dow.Equals("mon-fri", StringComparison.OrdinalIgnoreCase)))
                return $"Weekdays (Mon\u2013Fri) at {clock}";
            if (dom == "*" && (dow is "0,6" or "6,0" or "sat,sun" or "sun,sat"))
                return $"Weekends at {clock}";
            if (dom == "*" && TryParseAtom(dow, 0, 7, DowNames, out var singleDow))
                return $"Every {DowLabels[singleDow % 7]} at {clock}";
            if (dom != "*" && dow == "*")
                return $"Day {dom} of every month at {clock}";
            if (dom == "*" && dow != "*")
                return $"On weekdays ({dow}) at {clock}";
        }

        return $"Cron: {min} {hour} {dom} {mon} {dow}";
    }
}
