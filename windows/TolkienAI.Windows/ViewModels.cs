using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using TolkienAI.Client;

namespace TolkienAI.Windows;

/// <summary>Bot avatars: a colored vector mark drawn here, one color per bot. No image files.</summary>
public static class Avatars
{
    /// <summary>The chief (TolkienAI itself): sage.</summary>
    public static ImageSource Chief { get; } = Make(Color.FromRgb(0x6f, 0xb3, 0x9f));

    /// <summary>A tinted disc with a three-point "spark" mark in the bot's color.</summary>
    public static ImageSource Make(Color color)
    {
        var group = new DrawingGroup();
        var disc = Color.FromArgb(0x38, color.R, color.G, color.B);
        group.Children.Add(new GeometryDrawing(new SolidColorBrush(disc), null, new EllipseGeometry(new Point(20, 20), 20, 20)));
        var mark = Geometry.Parse("M20,8 L30.5,27.5 L20,22.5 L9.5,27.5 Z");
        group.Children.Add(new GeometryDrawing(new SolidColorBrush(color), null, mark));
        group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0x15, 0x17, 0x1a)), null,
            new EllipseGeometry(new Point(20, 19.2), 2.1, 2.1)));
        group.Freeze();
        var image = new DrawingImage(group);
        image.Freeze();
        return image;
    }
}

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void Changed([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>One bubble in the thread.</summary>
public sealed class ChatMessage
{
    public bool IsMine { get; init; }
    public string Text { get; init; } = "";
    /// <summary>Small print under an agent bubble: notes, tools used, token counter.</summary>
    public string Meta { get; init; } = "";
    public bool HasMeta => Meta.Length > 0;
    public DateTime At { get; init; } = DateTime.Now;
    public string Time => At.ToString("h:mm tt", CultureInfo.CurrentCulture);
}

/// <summary>A local line in the thread that is not a message (for example "not sent").</summary>
public sealed class ChatNote
{
    public string Text { get; init; } = "";
}

/// <summary>
/// One approval request. The same object is shown inline in the thread where it was asked
/// and, while pending, pinned above the composer.
/// </summary>
public sealed class ApprovalCard : Observable
{
    private Approval _a;
    private string _countdown = "";
    private bool _busy;
    private string _outcome = "";

    public ApprovalCard(Approval approval) => _a = approval;

    public string Id => _a.Id;
    public string Heading => $"Approval needed · {_a.Kind} · {_a.Id}";
    /// <summary>The exact action, in full.</summary>
    public string Action => _a.Action;
    public string Why => string.IsNullOrWhiteSpace(_a.WhyAsked) ? "—" : _a.WhyAsked!;
    public string BrainSays => string.IsNullOrWhiteSpace(_a.AgentReason) ? "—" : _a.AgentReason!;
    public string HowItRuns => string.IsNullOrWhiteSpace(_a.Effects) ? "—" : _a.Effects!;
    public string AskedVia => string.Join(" · ", new[] { _a.Door, _a.Brain, _a.Session }.Where(s => !string.IsNullOrEmpty(s)));

    public string ApproveLabel => _a.Kind switch
    {
        "command" => "Approve — run it once",
        "build_merge" => "Approve — merge this build",
        _ => "Approve — allow it once",
    };
    public string DenyLabel => "Deny — nothing runs";

    public bool IsPending => _a.Status == "pending" && _outcome.Length == 0;
    public bool IsDecided => !IsPending;
    public bool CanDecide => IsPending && !_busy;
    public string Countdown => _countdown;

    /// <summary>How it ended, once it has.</summary>
    public string Outcome
    {
        get
        {
            if (_outcome.Length > 0) return _outcome;
            if (_a.Status == "pending") return "";
            return Describe(_a);
        }
    }

    public Brush OutcomeBrush => (Brush)Application.Current.Resources[_a.Status switch
    {
        "approved" or "running" or "done" => "Accent",
        "denied" => "Bad",
        _ => "Warn",
    }];

    public bool Busy
    {
        get => _busy;
        set { _busy = value; Changed(); Changed(nameof(CanDecide)); }
    }

    /// <summary>Called once a second while pending.</summary>
    public void Tick(double nowEpoch)
    {
        if (!IsPending) return;
        if (_a.ExpiresEpoch is not { } until)
        {
            Set($"Expires {_a.ExpiresAt} — no answer means no.");
            return;
        }
        var left = (int)Math.Ceiling(until - nowEpoch);
        Set(left > 0
            ? $"{left / 60}:{left % 60:00} left — no answer means no."
            : "Time is up — no answer means no.");

        void Set(string text)
        {
            if (text == _countdown) return;
            _countdown = text;
            Changed(nameof(Countdown));
        }
    }

    /// <summary>The server's record after a decision (or after it closed some other way).</summary>
    public void Close(Approval? record, string fallback)
    {
        if (record is not null) _a = record;
        _outcome = record is null || record.Status == "pending" ? fallback : "";
        _busy = false;
        foreach (var name in new[] { nameof(IsPending), nameof(IsDecided), nameof(CanDecide), nameof(Outcome), nameof(OutcomeBrush) })
            Changed(name);
    }

    public static string Describe(Approval a)
    {
        var verb = a.Status switch
        {
            "approved" => "Approved",
            "running" => "Approved — running",
            "done" => "Approved — done",
            "denied" => "Denied — nothing ran",
            "expired" => "Expired with no answer — nothing ran",
            "abandoned" => "Abandoned — nothing ran",
            _ => a.Status,
        };
        var by = string.IsNullOrEmpty(a.DecidedBy) ? "" : $" · by {a.DecidedBy}";
        var at = string.IsNullOrEmpty(a.DecidedAt) ? "" : $" · {ShortTime(a.DecidedAt!)}";
        return verb + by + at;
    }

    public static string ShortTime(string iso) =>
        DateTimeOffset.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)
            ? t.ToLocalTime().ToString("MMM d, h:mm tt", CultureInfo.CurrentCulture)
            : iso;
}

/// <summary>A row on the Approvals History page: closed requests only.</summary>
public sealed class HistoryRow
{
    public HistoryRow(Approval a)
    {
        Action = a.Action;
        Heading = $"{a.Kind} · {a.Id}";
        Decision = a.Status switch
        {
            "approved" or "running" or "done" => "Approved",
            "denied" => "Denied",
            "expired" => "Expired",
            "abandoned" => "Abandoned",
            _ => a.Status,
        };
        DecisionBrush = (Brush)Application.Current.Resources[Decision switch
        {
            "Approved" => "Accent",
            "Denied" => "Bad",
            _ => "Warn",
        }];
        When = ApprovalCard.ShortTime(string.IsNullOrEmpty(a.DecidedAt) ? a.CreatedAt : a.DecidedAt!);
        DecidedBy = string.IsNullOrEmpty(a.DecidedBy) ? "nobody (no answer)" : a.DecidedBy!;
        AskedVia = string.Join(" · ", new[] { a.Door, a.Brain }.Where(s => !string.IsNullOrEmpty(s)));
        if (AskedVia.Length == 0) AskedVia = "—";
        Why = string.IsNullOrWhiteSpace(a.WhyAsked) ? "—" : a.WhyAsked!;
        Note = a.DecisionNote ?? "";
    }

    public string Heading { get; }
    public string Action { get; }
    public string Decision { get; }
    public Brush DecisionBrush { get; }
    public string When { get; }
    public string DecidedBy { get; }
    public string AskedVia { get; }
    public string Why { get; }
    public string Note { get; }
    public bool HasNote => Note.Length > 0;
}

// Status dashboard rows.
public sealed record Fact(string Label, string Value);

public sealed class BrainRow
{
    public string Name { get; init; } = "";
    public string Label { get; init; } = "";
    public string State { get; init; } = "";
    public string Detail { get; init; } = "";
    public string OwnerAction { get; init; } = "";
    public bool HasOwnerAction => OwnerAction.Length > 0;
    public bool IsDefault { get; init; }
    public Brush StateBrush => (Brush)Application.Current.Resources[State == "ready" ? "Accent" : "Warn"];
}

public sealed class DoorChip
{
    public string Name { get; init; } = "";
    public bool On { get; init; }
    public string State => On ? "on" : "off";
    public Brush Dot => (Brush)Application.Current.Resources[On ? "Accent" : "TextFaint"];
}

public sealed class CounterTile
{
    public string Title { get; init; } = "";
    public string Total { get; init; } = "";
    public string Line1 { get; init; } = "";
    public string Line2 { get; init; } = "";
}
