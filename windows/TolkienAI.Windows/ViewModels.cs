using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using TolkienAI.Client;

namespace TolkienAI.Windows;

/// <summary>
/// Bot letters: a bot drawn as its letter instead of a template face (the owner's choice on this PC, or the
/// fallback when the art cannot be read). A colour and a glyph from the service, drawn here.
/// </summary>
public static class Avatars
{
    private static readonly Dictionary<string, ImageSource> Cache = new();
    private static readonly Typeface Face = new(new FontFamily("Sitka Heading, Georgia, Segoe UI Emoji"),
        FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Color Gold = Color.FromRgb(0xf0, 0xc0, 0x60);
    private static readonly Color Tile = Color.FromRgb(0x23, 0x26, 0x2b);

    /// <summary>The chief (TolkienAI itself) at rest: the robot face; its gold letter if the art cannot be read.</summary>
    public static ImageSource Chief => AvatarArt.Face("faces-robot", AvatarState.Idle) ?? For("#f0c060", "T");

    /// <summary>The private tab: gold, with a lock — the same colour the old private-mode toggle used.</summary>
    public static ImageSource Private { get; } = For("#f0c060", "🔒");

    public static Color Parse(string? hex)
    {
        var h = Departments.Drawn(hex).Trim().TrimStart('#'); // a retired teal is drawn in its replacement
        return h.Length == 6 && int.TryParse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v)
            ? Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v)
            : Gold;
    }

    /// <summary>A dark tile edged in the bot's colour, a facet in its corner as on the TolkienAI mark, and its glyph in the serif.</summary>
    public static ImageSource For(string? colorHex, string? glyph)
    {
        var key = $"{colorHex}|{glyph}";
        if (Cache.TryGetValue(key, out var cached)) return cached;
        var color = Parse(colorHex);
        var ink = new SolidColorBrush(color);
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 40, 40))));
        var tile = new RectangleGeometry(new Rect(1.5, 1.5, 37, 37), 7, 7);
        group.Children.Add(new GeometryDrawing(new SolidColorBrush(Tile), null, tile));
        var facet = new DrawingGroup { ClipGeometry = tile };
        facet.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromArgb(0x5a, color.R, color.G, color.B)), null,
            Geometry.Parse("M24,0 L40,0 L40,16 Z")));
        group.Children.Add(facet);
        group.Children.Add(new GeometryDrawing(null, new Pen(ink, 1.6), tile));
        var text = string.IsNullOrWhiteSpace(glyph) ? "?" : glyph!.Trim();
        var formatted = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face,
            text.Length > 1 && text.All(c => c < 0x2000) ? 14 : 20, ink, 1.0);
        var mark = formatted.BuildGeometry(new Point(0, 0));
        var bounds = mark.Bounds;
        if (!bounds.IsEmpty)
            mark.Transform = new TranslateTransform(20 - (bounds.X + bounds.Width / 2), 20.5 - (bounds.Y + bounds.Height / 2));
        group.Children.Add(new GeometryDrawing(ink, null, mark));
        group.Freeze();
        var image = new DrawingImage(group);
        image.Freeze();
        Cache[key] = image;
        return image;
    }

    public static ImageSource For(Avatar? avatar, string fallbackName = "") =>
        For(string.IsNullOrEmpty(avatar?.Color) ? "#f0c060" : avatar!.Color,
            string.IsNullOrEmpty(avatar?.Glyph) ? (fallbackName.Length > 0 ? fallbackName[..1].ToUpperInvariant() : "?") : avatar!.Glyph);
}

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void Changed([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>One emoji reaction pill beneath a chat message.</summary>
public sealed class ReactionChip
{
    public string MessageId { get; init; } = "";
    public string Emoji { get; init; } = "";
    public int Count { get; init; } = 1;
    public string Label => Count > 1 ? $"{Emoji} {Count}" : Emoji;
    public string AutomationName => $"Toggle {Emoji} reaction";
}

/// <summary>One bubble in the thread.</summary>
public sealed class ChatMessage : Observable
{
    private bool _pinned;
    private List<ReactionChip> _reactions = new();

    public string Id { get; init; } = "";
    public bool IsMine { get; init; }
    public string Text { get; init; } = "";
    public bool HasText => !string.IsNullOrWhiteSpace(Text);
    public List<ChatWidgetVm> Widgets { get; init; } = new();
    public bool HasWidgets => Widgets.Count > 0;
    /// <summary>Small print under an agent bubble: notes, tools used, token counter.</summary>
    public string Meta { get; init; } = "";
    public bool HasMeta => Meta.Length > 0;
    /// <summary>When it was said ("" if not known).</summary>
    public string Time { get; init; } = "";
    public bool HasTime => Time.Length > 0;
    /// <summary>Who answered: the chief or a bot, drawn beside the bubble.</summary>
    public ImageSource Avatar { get; init; } = Avatars.Chief;
    /// <summary>A small tag above a report bubble ("report on Wren").</summary>
    public string Tag { get; init; } = "";
    public bool HasTag => Tag.Length > 0;
    public bool IsError { get; init; }
    /// <summary>The owner's line of a private (Q&amp;A-only) exchange: kept in this window only.</summary>
    public bool IsPrivate { get; init; }
    public bool IsPinned
    {
        get => _pinned;
        set { if (_pinned == value) return; _pinned = value; Changed(); Changed(nameof(PinMenuHeader)); }
    }
    public string PinMenuHeader => IsPinned ? "Unpin message" : "Pin message";
    public List<ReactionChip> Reactions
    {
        get => _reactions;
        set { _reactions = value; Changed(); Changed(nameof(HasReactions)); }
    }
    public bool HasReactions => _reactions.Count > 0;
    /// <summary>A bot's words sit on the page; only an error gets a ground of its own.</summary>
    public Brush BubbleBrush => IsError ? (Brush)Application.Current.Resources["BadSurface"] : Brushes.Transparent;
    /// <summary>The rule in the margin beside a bot's words: gold, or red for an error.</summary>
    public Brush RuleBrush => (Brush)Application.Current.Resources[IsError ? "Bad" : "Rule"];
    /// <summary>Files sent with this message (sent side only — the service never echoes files back).</summary>
    public List<AttachmentChipRow> Attachments { get; init; } = new();
    public bool HasAttachments => Attachments.Count > 0;
}

/// <summary>One file chip on a sent message: name, size, a save/open action, and its own busy/error state.</summary>
public sealed class AttachmentChipRow : Observable
{
    private bool _saving;
    private string? _error;

    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string SizeLabel { get; init; } = "";
    public string KindBadge { get; init; } = "";
    /// <summary>Carried for Save As — this file was never written to disk under its own name.</summary>
    public string Base64Data { get; init; } = "";
    public bool IsSaving
    {
        get => _saving;
        set { if (_saving == value) return; _saving = value; Changed(); Changed(nameof(CanSave)); Changed(nameof(StatusText)); Changed(nameof(HasStatus)); }
    }
    public string? Error
    {
        get => _error;
        set { _error = value; Changed(); Changed(nameof(HasError)); Changed(nameof(StatusText)); Changed(nameof(HasStatus)); }
    }
    public bool HasError => !string.IsNullOrEmpty(_error);
    public bool CanSave => !_saving;
    /// <summary>Announced to screen readers as it changes, not just shown with an icon.</summary>
    public string StatusText => HasError ? $"Could not save {Name}: {_error}" : IsSaving ? $"Saving {Name}…" : "";
    public bool HasStatus => StatusText.Length > 0;
}

/// <summary>A bot at work on an open task: the three dots, its status and what it is doing now.</summary>
public sealed class WorkingRow
{
    public ImageSource Avatar { get; init; } = Avatars.Chief;
    public string Status { get; init; } = "";
    public string Note { get; init; } = "";
    public bool HasNote => Note.Length > 0;
    public Brush StatusBrush => (Brush)Application.Current.Resources[Status.StartsWith("waiting", StringComparison.Ordinal) ? "Warn" : "TextDim"];
}

/// <summary>A local line in the thread that is not a message (for example "not sent").</summary>
public sealed class ChatNote
{
    public string Text { get; init; } = "";
}

/// <summary>A recorded voice note bubble: local-only, played back on this device, never sent as a turn.</summary>
public sealed class VoiceNoteRow : Observable
{
    private bool _isPlaying;

    public string Id { get; init; } = "";
    public string FilePath { get; init; } = "";
    public string DurationText { get; init; } = "";
    public string Time { get; init; } = "";
    public bool HasTime => Time.Length > 0;
    public bool IsPlaying
    {
        get => _isPlaying;
        set { if (_isPlaying == value) return; _isPlaying = value; Changed(); Changed(nameof(PlayIcon)); Changed(nameof(PlayTooltip)); }
    }
    public Geometry PlayIcon => (Geometry)Application.Current.Resources[IsPlaying ? "IcoPause" : "IcoPlay"];
    public string PlayTooltip => IsPlaying ? "Pause voice note" : "Play voice note";
}

/// <summary>A finished task's own words naming a library file: a card with an Open button, not just text.</summary>
public sealed class DeliverableCard
{
    public string Path { get; init; } = "";
    public string FileName => Path.Contains('/') ? Path[(Path.LastIndexOf('/') + 1)..] : Path;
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

    public ApprovalCard(Approval approval, string who) : this(approval) => Who = who;

    public string Id => _a.Id;
    /// <summary>Who asked and for which task, where the chat it is shown in does not already say.</summary>
    public string Who { get; } = "";
    public bool HasWho => Who.Length > 0;
    public ImageSource Avatar { get; init; } = Avatars.Chief;
    /// <summary>The thread to jump to from "To review", if the request came from a bot's task.</summary>
    public string Session => _a.Session ?? "";
    public string BotId => _a.BotId;
    public bool CanOpenChat => Session.StartsWith("crew-", StringComparison.Ordinal) && BotId.Length > 0;
    public string Heading => $"{(IsPending ? "Approval needed" : "Approval")} · {_a.Kind} · {_a.Id}";
    /// <summary>The exact action, in full.</summary>
    public string Action => _a.Action;
    public string Why => string.IsNullOrWhiteSpace(_a.WhyAsked) ? "—" : _a.WhyAsked!;
    public string BrainSays => string.IsNullOrWhiteSpace(_a.AgentReason) ? "—" : _a.AgentReason!;
    public string HowItRuns => string.IsNullOrWhiteSpace(_a.Effects) ? "—" : _a.Effects!;
    public string AskedVia => string.Join(" · ", new[] { _a.Door, _a.Brain, _a.Session }.Where(s => !string.IsNullOrEmpty(s)));

    private PhoneApprovalPreview? PhonePreview => PhoneApprovalPreview.Parse(_a);
    public bool HasPhonePreview => PhonePreview is not null;
    public string PhonePreviewHeader => PhonePreview?.HeaderNote ?? "";
    public string PhoneRecipientLabel => PhonePreview?.IsSms == true ? "SMS RECIPIENT (FULL NUMBER)" : "PHONE NUMBER TO CALL (FULL)";
    public string PhoneRecipient => PhonePreview?.Recipient ?? "";
    public bool HasPhoneBody => PhonePreview is { IsSms: true } p && !string.IsNullOrEmpty(p.FullBody);
    public string PhoneFullBody => PhonePreview?.FullBody ?? "";

    public string ApproveLabel => _a.Kind switch
    {
        "command" => "Approve — run it once",
        "build_merge" => "Approve — merge this build",
        "sms_send" => "Approve — send this exact SMS",
        "call_place" => "Approve — place this call (you talk)",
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
        "approved" or "running" or "done" => "Ok",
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
            "Approved" => "Ok",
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

    public HistoryRow(Approval a, string askedBy) : this(a)
    {
        if (askedBy.Length > 0) AskedVia = AskedVia == "—" ? askedBy : $"{askedBy} · {AskedVia}";
    }

    public string Heading { get; }
    public string Action { get; }
    public string Decision { get; }
    public Brush DecisionBrush { get; }
    public string When { get; }
    public string DecidedBy { get; }
    public string AskedVia { get; private set; }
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
    public Brush StateBrush => (Brush)Application.Current.Resources[State == "ready" ? "Ok" : "Warn"];
}

public sealed class DoorChip
{
    public string Name { get; init; } = "";
    public bool On { get; init; }
    public string State => On ? "on" : "off";
    public Brush Dot => (Brush)Application.Current.Resources[On ? "Ok" : "TextFaint"];
}

public sealed class CounterTile
{
    public string Title { get; init; } = "";
    public string Total { get; init; } = "";
    public string Line1 { get; init; } = "";
    public string Line2 { get; init; } = "";
}

// ---- The team ----

/// <summary>A bot in the sidebar inbox: avatar, name, role tag, last-activity preview, thread count.</summary>
public sealed class BotRow
{
    public BotRow(TeamCard card, bool selected, ImageSource? avatar = null, LiveBotSnapshot? live = null, bool paused = false) : this(card, selected, live, paused) => Avatar = avatar ?? Avatar;

    public BotRow(TeamCard card, bool selected, LiveBotSnapshot? live = null, bool paused = false)
    {
        Id = card.Id;
        Name = card.Name;
        RoleTag = card.RoleTag;
        IsPaused = paused;
        LiveState = live?.State ?? (card.NeedsYou ? LiveBotState.WaitingReview : card.Status == "working" ? LiveBotState.Working : card.Status == "queued" ? LiveBotState.Queued : LiveBotState.Idle);
        StatusBadge = paused ? "PAUSED" : (live?.StateLabel ?? (LiveState switch
        {
            LiveBotState.Stuck => "STUCK",
            LiveBotState.Working => "working",
            LiveBotState.WaitingReview => "waiting",
            LiveBotState.Queued => "queued",
            _ => "idle",
        }));
        LiveLine = paused ? "Paused — resume to accept tasks" : (live is not null ? LiveWork.SummaryLine(live) : StatusBadge);
        Preview = LiveState == LiveBotState.Stuck ? LiveLine
            : card.NeedsYou ? "waiting for your yes"
            : LiveState == LiveBotState.Working ? LiveLine
            : card.Preview;
        Threads = card.IsChief ? "" : card.ThreadCount.ToString(CultureInfo.InvariantCulture);
        IsChief = card.IsChief;
        NeedsYou = card.NeedsYou;
        IsSelected = selected;
        Avatar = Avatars.For(card.AvatarColor, card.AvatarGlyph);
        Status = card.Status;
    }

    public string Id { get; }
    public bool IsPaused { get; }
    public string Name { get; }
    public string RoleTag { get; }
    public string Preview { get; }
    public LiveBotState LiveState { get; }
    public string StatusBadge { get; }
    /// <summary>Always-visible status line: working/idle/STUCK + elapsed + task.</summary>
    public string LiveLine { get; }
    public bool IsStuck => LiveState == LiveBotState.Stuck;
    public Brush StatusBadgeBack => (Brush)Application.Current.Resources[LiveState switch
    {
        LiveBotState.Stuck => "BadSurface",
        LiveBotState.Working or LiveBotState.WaitingReview => "GoldDim",
        _ => "Bg",
    }];
    public Brush StatusBadgeBrush => (Brush)Application.Current.Resources[LiveState switch
    {
        LiveBotState.Stuck => "Bad",
        LiveBotState.Working or LiveBotState.WaitingReview => "Gold",
        _ => "TextDim",
    }];
    /// <summary>The thread count, as text ("" for the chief, whose row opens its chat).</summary>
    public string Threads { get; }
    public bool HasThreads => Threads.Length > 0 && Threads != "0";
    public bool IsChief { get; }
    public bool NeedsYou { get; }
    public bool IsSelected { get; }
    public string Status { get; }
    public ImageSource Avatar { get; private set; }
    public Brush PreviewBrush => (Brush)Application.Current.Resources[NeedsYou ? "Warn" : "TextDim"];
    public Brush TagBrush => (Brush)Application.Current.Resources[IsChief ? "AccentHi" : "TextDim"];
    public Brush TagBack => (Brush)Application.Current.Resources[IsChief ? "AccentDim" : "SurfaceHi"];
    /// <summary>A card on the bench: raised when it is the open bot, plain otherwise.</summary>
    public Brush RowBrush => (Brush)Application.Current.Resources[IsSelected ? "SurfaceHi" : "Surface"];
    public string AutomationName => "bot " + Name;
    /// <summary>What the bot's face shows right now (idle, working, thinking, done, needs you, failed).</summary>
    public AvatarState? Face { get; init; }
    /// <summary>The face in words, for screen readers and the tooltip: "Ada needs you".</summary>
    public string FaceHelp => Face switch
    {
        AvatarState.Idle => $"{Name} is resting",
        AvatarState.Working => $"{Name} is working",
        AvatarState.Thinking => $"{Name} is thinking",
        AvatarState.Done => $"{Name} has just finished",
        AvatarState.NeedsYou => $"{Name} needs you",
        AvatarState.Failed => $"{Name}'s last task failed",
        _ => "",
    };
    /// <summary>The selected card's top rule on the bench.</summary>
    public Brush Rule => IsSelected ? (Brush)Application.Current.Resources["Gold"] : Brushes.Transparent;
    /// <summary>The gear on the row: what a screen reader and the tooltip call it.</summary>
    public string SettingsName => "Settings for " + Name;
    public string SettingsTip => $"{Name}'s settings";
}

/// <summary>A group on the bench: the owner's name for it, and its bots.</summary>
public sealed class GroupRow
{
    public string Title { get; init; } = "";
    public List<BotRow> Bots { get; init; } = new();
}

/// <summary>One of a bot's threads on its page.</summary>
public sealed class ThreadRow
{
    public ThreadRow(BotThread t)
    {
        Id = t.Id;
        Title = t.Title;
        Line = Team.ThreadLine(t);
        Preview = t.Preview ?? "";
        NeedsYou = t.Status == "waiting-review";
        Closed = false;
    }

    /// <summary>A row in the Closed view: history kept, restorable.</summary>
    public ThreadRow(Session s)
    {
        Id = s.Id;
        Title = s.Title;
        Line = Team.SessionLine(s);
        Preview = s.Preview ?? "";
        NeedsYou = false;
        Closed = true;
    }

    public string Id { get; }
    public string Title { get; }
    public string Line { get; }
    public string Preview { get; }
    public bool HasPreview => Preview.Length > 0;
    public bool NeedsYou { get; }
    /// <summary>True in the Closed view, where Reopen and Delete replace the usual click-to-open.</summary>
    public bool Closed { get; }
    public Brush LineBrush => (Brush)Application.Current.Resources[NeedsYou ? "Warn" : "TextFaint"];
    public string AutomationName => (Closed ? "closed thread " : "thread ") + Title;
}

/// <summary>A bot card on the team map: avatar, name, role tag, model badge.</summary>
public sealed class MapBot
{
    public MapBot(Bot bot)
    {
        Id = bot.Id;
        Name = bot.Name;
        Role = bot.Role.Length == 0 ? "no role yet" : bot.Role;
        Model = (string.IsNullOrEmpty(bot.BrainEffective) ? "default LLM (brain)" : bot.BrainEffective!)
                + (bot.BrainKind == "abliterated" ? " · abliterated" : "");
        Avatar = AvatarsFor.Bot(bot);
        Status = Transcript.StatusWord(bot.Status);
        NeedsYou = bot.Status == "waiting-review";
    }

    public string Id { get; }
    public string Name { get; }
    public string Role { get; }
    public string Model { get; }
    public string Status { get; }
    public bool NeedsYou { get; }
    public ImageSource Avatar { get; }
    public Brush Edge => (Brush)Application.Current.Resources[NeedsYou ? "Warn" : "Line"];
    public string AutomationName => "map bot " + Name;
}

/// <summary>A department card on the team map.</summary>
public sealed class DeptCard
{
    public string Title { get; init; } = "";
    /// <summary>The group name to add a bot to ("" for the bots that have no group yet).</summary>
    public string Group { get; init; } = "";
    public bool CanAdd => Group.Length > 0;
    public string Count { get; init; } = "";
    /// <summary>Every card's own spoke back to the hub — the same words for every card, never a link to another card.</summary>
    public string Spoke { get; init; } = "";
    public List<MapBot> Bots { get; init; } = new();
    public string AddName => "Add a bot to " + Title;
}

/// <summary>A choice in a list the owner picks from: a brain (one of), a tool (any of), a bot for a new task.</summary>
/// <summary>One reasoning-level option row with plain-English what / when-to-use / when-not-to-use guidance.</summary>
public sealed class ReasoningChoiceRow : Observable
{
    private bool _on;
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public string WhatItIs { get; init; } = "";
    public string WhenToUse { get; init; } = "";
    public string WhenNotToUse { get; init; } = "";
    public bool Enabled { get; init; } = true;
    public bool On
    {
        get => _on;
        set { if (_on == value) return; _on = value; Changed(); }
    }
}

public sealed class Choice : Observable
{
    private bool _on;
    public string Name { get; init; } = "";
    public string Title { get; init; } = "";
    public string Detail { get; init; } = "";
    public bool HasDetail => Detail.Length > 0;
    /// <summary>False for a choice that cannot be made now (a brain with no key); <see cref="Warn"/> says why.</summary>
    public bool Enabled { get; init; } = true;
    public string Warn { get; init; } = "";
    public bool HasWarn => Warn.Length > 0;
    public bool On
    {
        get => _on;
        set { if (_on == value) return; _on = value; Changed(); }
    }
}

/// <summary>One provider row in the API Keys (Vault) section, with per-provider setup steps.</summary>
public sealed class VaultRow : Observable
{
    private bool _editing;
    public string Id { get; init; } = "";
    public string Label { get; init; } = "";
    /// <summary>Named secret key when saving by secret name (e.g. ELEVENLABS_API_KEY); null for registered LLM providers.</summary>
    public string? SecretName { get; init; }
    public bool Configured { get; init; }
    public bool NotConfigured => !Configured;
    /// <summary>Masked suffix as the service sends it - never the real key.</summary>
    public string Masked { get; init; } = "";
    public string Source { get; init; } = "";
    public string ConsoleUrl { get; init; } = "";
    public string ConsoleLabel { get; init; } = "";
    public bool HasConsoleUrl => ConsoleUrl.Length > 0;
    public string KeyHint { get; init; } = "Paste your API key";
    public List<string> Steps { get; init; } = new();
    public string StepsText => string.Join(Environment.NewLine, Steps.Select((s, i) => $"{i + 1}. {s}"));
    public string StateBadge => Configured ? "✓ Ready" : "○ Not set";
    public Brush StateBrush => (Brush)Application.Current.Resources[Configured ? "Ok" : "TextDim"];
    public string StatusLine => Configured
        ? (Masked.Length > 0 ? $"Key in {(Source.Length > 0 ? Source : "vault")}, ending {Masked}" : "Key stored in vault.")
        : "No key set — add one here to enable this provider.";
    public bool Editing
    {
        get => _editing;
        set { if (_editing == value) return; _editing = value; Changed(); }
    }
    public string AddActionName => $"Add key for {Label}";
    public string ChangeActionName => $"Change key for {Label}";
}

/// <summary>One basic ability toggle (always starts OFF by default on new bots).</summary>
public sealed class AbilityRow : Observable
{
    private bool _on;
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public string Description { get; init; } = "";
    public string Category { get; init; } = "Read-only";
    public bool NeedsApproval { get; init; }
    public bool On
    {
        get => _on;
        set { if (_on == value) return; _on = value; Changed(); Changed(nameof(StateTag)); }
    }
    public string StateTag => On ? "● ON" : "○ OFF";
    /// <summary>Shape + text category badge so states never rely on color alone.</summary>
    public string CategoryBadge => Category switch
    {
        "Network" => "◈ Network · Approval",
        "Interactive" => NeedsApproval ? "▸ Interactive · Approval" : "▸ Interactive",
        _ => "◆ Read-only",
    };
    public string AutomationName => $"Ability {Title}";
}

/// <summary>One pinned message shown in the thread's pinned bar.</summary>
public sealed class PinnedRow
{
    public string MessageId { get; init; } = "";
    public string Preview { get; init; } = "";
    public string Who { get; init; } = "";
    public string JumpName => $"Jump to pinned message from {Who}";
    public string UnpinName => $"Unpin message from {Who}";
}

/// <summary>A row of the @ hint above the composer.</summary>
public sealed record HintRow(string Tag, string Label);

/// <summary>One step in the Browser agent view, built fresh from <see cref="CrewSession.BrowserActivity"/> each time the popup opens.</summary>
public sealed class BrowserActivityRow
{
    public string Summary { get; init; } = "";
    public Geometry Icon { get; init; } = Geometry.Empty;
    public Brush IconBrush { get; init; } = Brushes.Gray;
}

// ---- the bot panel's settings sections (MainWindow.Settings.cs) ----

/// <summary>
/// One template in the avatar picker: its resting face and its name, outlined in gold when it is the bot's.
/// Picking another flips Selected in place, so the tile under the keyboard keeps its focus.
/// </summary>
public sealed class TemplateTile : Observable
{
    private bool _selected;
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Blurb { get; init; } = "";
    public ImageSource? Image { get; init; }
    public bool Selected
    {
        get => _selected;
        set
        {
            if (_selected == value) return;
            _selected = value;
            Changed();
            Changed(nameof(Ring));
            Changed(nameof(NameBrush));
            Changed(nameof(AutomationName));
        }
    }
    public Brush Ring => (Brush)Application.Current.Resources[Selected ? "Gold" : "Line"];
    public Brush NameBrush => (Brush)Application.Current.Resources[Selected ? "Gold" : "TextDim"];
    public string AutomationName => $"Template {Name}{(Selected ? ", chosen" : "")}";
}

/// <summary>One face in the picker's preview: a state and how the chosen template draws it.</summary>
public sealed class StateFace
{
    public string Word { get; init; } = "";
    public ImageSource? Image { get; init; }
    public string AutomationName => "Face when " + Word;
}

public sealed class SkillRow : Observable
{
    private bool _enabled;
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public string Source { get; init; } = "";
    public bool Enabled
    {
        get => _enabled;
        set { if (_enabled == value) return; _enabled = value; Changed(); }
    }
    public string SwitchName => $"Skill {Name} on";
    public string DeleteName => $"Delete skill {Name}";
    public string ViewName => $"View skill {Name}";
}

/// <summary>A file-like row: a topic file, a daily log, a library file, a past conversation.</summary>
public sealed class FileRow
{
    public string Key { get; init; } = "";
    public string Name { get; init; } = "";
    public string Line { get; init; } = "";
    public string Preview { get; init; } = "";
    public string Text { get; init; } = "";
    public string OpenName => "open " + Name;
    public string DeleteName => "delete " + Name;
}

public sealed class ChangeRow
{
    public string Id { get; init; } = "";
    public string Text { get; init; } = "";
    public string Counts { get; init; } = "";
    public string Diff { get; init; } = "";
    public string File { get; init; } = "";
    public bool HasDiff => Diff.Length > 0;
    public bool CanUndo { get; init; } = true;
    public string Undone { get; init; } = "";
    public string UndoTip => CanUndo ? "Put the file back as it was before this change" : "Already undone";
    public string UndoName => "Undo " + Id;
}

public sealed class RoutineRow : Observable
{
    private bool _enabled;
    public string Id { get; init; } = "";
    public string BotId { get; init; } = "";
    public string Text { get; init; } = "";
    public string Title { get; init; } = "";
    public string When { get; init; } = "";
    public string Next { get; init; } = "";
    public string Last { get; init; } = "";
    public bool LastIsError { get; init; }
    public Brush LastBrush => (Brush)Application.Current.Resources[LastIsError ? "Warn" : "TextFaint"];
    public bool Enabled
    {
        get => _enabled;
        set { if (_enabled == value) return; _enabled = value; Changed(); }
    }
    public string SwitchName => $"Routine {Title} on";
    public string RunName => $"Run routine {Title} now";
    public string DeleteName => $"Delete routine {Title}";
}

/// <summary>A tool on the Permissions list: on or off, and whether every use asks first.</summary>
public sealed class PermRow : Observable
{
    private bool _on;
    private bool _ask;
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public string Policy { get; init; } = "";
    public bool Editable { get; init; } = true;
    public bool On
    {
        get => _on;
        set
        {
            if (_on == value) return;
            _on = value;
            if (!value) _ask = false;
            Changed(); Changed(nameof(CanAsk)); Changed(nameof(AskFirst));
        }
    }
    public bool AskFirst
    {
        get => _ask;
        set { if (_ask == value) return; _ask = value; Changed(); }
    }
    public bool CanAsk => Editable && _on;
    public string AskName => $"Ask before {Name}";
}

public sealed class CommandRow
{
    public string Name { get; init; } = "";
    public string Slash => "/" + Name;
    public string Description { get; init; } = "";
    public string Prompt { get; init; } = "";
    public string EditName => $"Edit /{Name}";
    public string DeleteName => $"Delete /{Name}";
}

/// <summary>One row inside a task's collapsible live output step list.</summary>
public sealed class LiveStepRow
{
    public LiveStepRow(LiveStep step)
    {
        Index = step.Index;
        Name = step.Name;
        Detail = step.Detail;
        At = step.At;
        State = step.State;
    }

    public int Index { get; }
    public string Name { get; }
    public string Detail { get; }
    public string At { get; }
    public bool HasAt => At.Length > 0;
    public StepState State { get; }
    public string Glyph => State switch
    {
        StepState.Done => "✓",
        StepState.Failed => "✕",
        _ => "●",
    };
    public Brush GlyphBrush => (Brush)Application.Current.Resources[State switch
    {
        StepState.Done => "Accent",
        StepState.Failed => "Bad",
        _ => "Gold",
    }];
}

/// <summary>One bot card in the Live work screen (and the backing model for LiveOutputWindow).</summary>
public sealed class LiveBotRow
{
    public LiveBotRow(LiveBotSnapshot snap, ImageSource avatar, bool paused = false)
    {
        BotId = snap.BotId;
        BotName = snap.BotName;
        IsChief = snap.IsChief;
        IsPaused = paused;
        Avatar = avatar;
        State = snap.State;
        StateLabel = paused ? "PAUSED" : snap.StateLabel;
        TaskId = snap.TaskId ?? "";
        TaskTitle = snap.TaskTitle;
        ElapsedText = snap.ElapsedText;
        LastActivityText = snap.LastActivityText;
        StepsHeader = snap.StepsHeader;
        Steps = snap.Steps.Select(s => new LiveStepRow(s)).ToList();
        ResultOrError = snap.ResultOrError ?? "";
        IsErrorResult = snap.IsErrorResult;
        CanStop = snap.CanStop;
        SourceMode = snap.SourceMode;
        SourceBadge = LiveWork.SourceBadge(snap.SourceMode);
    }

    public string BotId { get; }
    public string BotName { get; }
    public bool IsChief { get; }
    public ImageSource Avatar { get; }
    public LiveBotState State { get; }
    public string StateLabel { get; }
    public string TaskId { get; }
    public string TaskTitle { get; }
    public bool HasTaskTitle => TaskTitle.Length > 0;
    public string ElapsedText { get; }
    public bool HasElapsed => ElapsedText.Length > 0;
    public string LastActivityText { get; }
    public bool HasLastActivity => LastActivityText.Length > 0;
    public string StepsHeader { get; }
    public TaskProgressSourceMode SourceMode { get; }
    public string SourceBadge { get; }
    public List<LiveStepRow> Steps { get; }
    public bool HasSteps => Steps.Count > 0;
    public string ResultOrError { get; }
    public bool HasResultOrError => ResultOrError.Length > 0;
    public bool IsErrorResult { get; }
    public bool CanStop { get; }
    public bool IsPaused { get; }
    public string PauseLabel => IsPaused ? "Resume" : "Pause";
    public string PauseName => IsPaused ? $"Resume {BotName}" : $"Pause {BotName}";
    public string StopName => $"Stop {BotName}";
    public string PopOutName => $"Pop out live output for {BotName}";
    public Brush StateBack => (Brush)Application.Current.Resources[State switch
    {
        LiveBotState.Stuck => "BadSurface",
        LiveBotState.Working or LiveBotState.WaitingReview => "GoldDim",
        _ => "SurfaceHi",
    }];
    public Brush StateBrush => (Brush)Application.Current.Resources[State switch
    {
        LiveBotState.Stuck => "Bad",
        LiveBotState.Working or LiveBotState.WaitingReview => "Gold",
        _ => "TextDim",
    }];
    public Brush ResultBrush => (Brush)Application.Current.Resources[IsErrorResult ? "Bad" : "TextDim"];
}


/// <summary>One free TTS engine row in Settings -> Voice &amp; alerts (§2).</summary>
public sealed class FreeVoiceEngineRow
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public string CostNote { get; init; } = "";
    public string Summary { get; init; } = "";
    public bool Ready { get; init; }
    public string StatusBadge { get; init; } = "";
    public bool On { get; set; }
    public Brush BadgeBrush => (Brush)Application.Current.Resources[Ready ? "Good" : "TextDim"];
    public string RadioName => $"Free voice engine: {Title}";
}

/// <summary>One saved username+password row in Password Vault (§2). Never stores plaintext password.</summary>
public sealed class VaultLoginRow
{
    public string Id { get; init; } = "";
    public string Site { get; init; } = "";
    public string Username { get; init; } = "";
    public string MaskedPassword { get; init; } = "••••••••";
    public string CredentialSummary => $"{Username}  ·  {MaskedPassword}";
    public string Notes { get; init; } = "";
    public bool HasNotes => !string.IsNullOrWhiteSpace(Notes);
    public string Source { get; init; } = "vault";
    public bool IsLocalFallback => string.Equals(Source, "local_dpapi", StringComparison.OrdinalIgnoreCase);
    public string SourceBadge => IsLocalFallback ? "◆ Encrypted on this PC (DPAPI)" : "✓ Encrypted in Vault";
    public Brush SourceBrush => (Brush)Application.Current.Resources[IsLocalFallback ? "Gold" : "Good"];
    public string CopyUserName => $"Copy username for {Site}";
    public string EditName => $"Change password for {Site}";
    public string RemoveName => $"Remove login for {Site}";
}

/// <summary>One bot shortcut button inside a Connector card ("Turn on per bot → Permissions").</summary>
public sealed class ConnectorBotLink
{
    public string BotId { get; init; } = "";
    public string BotName { get; init; } = "";
    public string ConnectorName { get; init; } = "";
    public string Label => $"{BotName} → Permissions";
    public string AutomationName => $"Configure {ConnectorName} for {BotName}";
}

/// <summary>One concrete alternative button shown when a connector is blocked (no-hard-no).</summary>
public sealed class ConnectorAltRow
{
    public string Id { get; init; } = "";
    public string Label { get; init; } = "";
    public string Detail { get; init; } = "";
    public string ActionKind { get; init; } = "";
    public string AutomationName => $"Alternative: {Label}";
}

/// <summary>
/// One connector card inside Desktop App Settings -> Connectors.
/// Status-only (Security Requirement 1): never carries OAuth or Slack tokens.
/// </summary>
public sealed class ConnectorRow
{
    public ConnectorRow(ConnectorSummary summary, IReadOnlyList<Bot> bots)
    {
        Id = summary.Id;
        Name = summary.Name;
        Category = summary.Category;
        Status = summary.Status;
        IsPhoneRelay = summary.IsPhoneRelay;
        StatusLine = summary.StatusLine switch
        {
            "Not connected" => "",
            "Not connected · Service update needed for live status" => "Update TolkienAI to check this connection.",
            "Blocked — choose an alternative below" => "",
            _ => summary.StatusLine,
        };
        ReadSummary = summary.ReadSummary;
        WriteSummary = summary.WriteSummary;
        BlockedReason = summary.BlockedReason;
        SetupDoc = summary.SetupDoc;
        SetupStepsText = string.Join(Environment.NewLine, summary.SetupSteps.Select((s, i) => $"{i + 1}. {s}"));
        Alternatives = summary.EffectiveAlternatives
            .Select(a => new ConnectorAltRow { Id = a.Id, Label = a.Label, Detail = a.Detail, ActionKind = a.ActionKind })
            .ToList();

        var enabledBots = bots
            .Where(b => summary.Tools.Any(t => b.Tools.Any(bt => string.Equals(bt, t, StringComparison.OrdinalIgnoreCase))))
            .Select(b => b.Name)
            .ToList();
        PerBotSummary = enabledBots.Count == 0
            ? "Off for every bot. Choose a bot below to give it access."
            : $"Can use this app: {string.Join(", ", enabledBots)}. Off for all other bots.";

        BotLinks = bots
            .Take(6)
            .Select(b => new ConnectorBotLink { BotId = b.Id, BotName = b.Name, ConnectorName = summary.Name })
            .ToList();
    }

    public string Id { get; }
    public string Name { get; }
    public string Category { get; }
    public ConnectorStatus Status { get; }
    public bool IsPhoneRelay { get; }
    public bool CanSignIn => !IsPhoneRelay && Status != ConnectorStatus.Connected;
    public bool CanDisconnect => !IsPhoneRelay && Status == ConnectorStatus.Connected;
    public string SignInAutomationName => $"Sign in to connect {Name}";
    public string DisconnectAutomationName => $"Disconnect {Name}";
    public string StatusLine { get; }
    public bool HasStatusLine => StatusLine.Length > 0;
    public string ReadSummary { get; }
    public string WriteSummary { get; }
    public string BlockedReason { get; }
    public bool IsBlocked => Status == ConnectorStatus.Blocked && BlockedReason.Length > 0;
    public string SetupDoc { get; }
    public string SetupStepsText { get; }
    public string SetupHeader => "Setup help";
    public List<ConnectorAltRow> Alternatives { get; }
    public bool HasAlternatives => Alternatives.Count > 0;
    public string PerBotSummary { get; }
    public List<ConnectorBotLink> BotLinks { get; }
    public bool HasBotLinks => BotLinks.Count > 0;
    public string StatusBadge => Status switch
    {
        ConnectorStatus.Connected => "✓ Connected",
        ConnectorStatus.Blocked => "⚠ Blocked · choices below",
        _ => "○ Not connected",
    };
    public Brush StatusBrush => (Brush)Application.Current.Resources[Status switch
    {
        ConnectorStatus.Connected => "Ok",
        ConnectorStatus.Blocked => "Warn",
        _ => "TextDim",
    }];
    public Brush CardBorder => (Brush)Application.Current.Resources[Status == ConnectorStatus.Blocked ? "Warn" : "Line"];
    public string AutomationName => $"Connector {Name}: {StatusBadge}";
}

// ---- Interactive chat widgets (native WPF only) ----

public sealed class ChatWidgetVm : Observable
{
    private bool _submitted;
    private string _submittedSummary = "";
    private string _validationError = "";

    public ChatWidgetVm(string messageKey, ChatWidget model)
    {
        MessageKey = messageKey;
        Model = model;
        Options = model.Options.Select(o => new ChatWidgetOptionVm(this, o)).ToList();
        Fields = model.Fields.Select(f => new ChatWidgetFieldVm(this, f)).ToList();
    }

    public string MessageKey { get; }
    public ChatWidget Model { get; }
    public string Title => Model.Title;
    public bool HasTitle => Title.Length > 0;
    public string Description => Model.Description;
    public bool HasDescription => Description.Length > 0;
    public bool IsButtons => Model.Kind == ChatWidgetKind.Buttons;
    public bool IsPicker => Model.Kind == ChatWidgetKind.Picker;
    public bool IsForm => Model.Kind == ChatWidgetKind.Form;
    public bool IsCredentialRequest => Model.Kind == ChatWidgetKind.CredentialRequest;
    public bool IsSignInHandoff => Model.Kind == ChatWidgetKind.SignInHandoff;
    public bool HasSafeSignInUrl => IsSignInHandoff && ConnectorSignInGuard.IsSafeAuthUrl(Model.ActionUrl, allowLoopback: false);
    public string SignInServiceLine => string.IsNullOrWhiteSpace(Model.ServiceName) ? "" : $"Service: {Model.ServiceName}";
    public bool HasSignInService => SignInServiceLine.Length > 0;
    public string AskingBotLine => string.IsNullOrWhiteSpace(Model.BotName) ? "" : $"Requested by {Model.BotName}";
    public bool HasAskingBot => AskingBotLine.Length > 0;
    public string PurposeText => string.IsNullOrWhiteSpace(Model.Purpose) ? "" : $"Purpose: {Model.Purpose}";
    public bool HasPurpose => PurposeText.Length > 0;
    public string CredentialFieldLabel => string.IsNullOrWhiteSpace(Model.FieldLabel)
        ? $"Secret ({Model.SecretKeyName})"
        : $"{Model.FieldLabel} ({Model.SecretKeyName})";
    public string CredentialPlaceholder => string.IsNullOrWhiteSpace(Model.Placeholder)
        ? "Enter secret (never shown in chat)"
        : Model.Placeholder;
    public string CredentialCancelLabel => string.IsNullOrWhiteSpace(Model.CancelLabel) ? "Decline" : Model.CancelLabel;
    public string CredentialInputName => $"Secure credential input for {Model.SecretKeyName}";
    public string SubmitLabel => Model.SubmitLabel.Length > 0 ? Model.SubmitLabel : "Submit";
    public override string ToString() => $"ChatWidgetVm({Model.Kind}, {Model.Id})";
    public List<ChatWidgetOptionVm> Options { get; }
    public List<ChatWidgetFieldVm> Fields { get; }

    public bool IsSubmitted => _submitted;
    public bool IsInteractive => !_submitted;
    public string SubmittedSummary => _submittedSummary;
    public bool HasSubmittedSummary => _submittedSummary.Length > 0;

    public string ValidationError
    {
        get => _validationError;
        set
        {
            if (_validationError == value) return;
            _validationError = value;
            Changed();
            Changed(nameof(HasValidationError));
        }
    }
    public bool HasValidationError => _validationError.Length > 0;

    public void MarkSubmitted(string summary)
    {
        _submitted = true;
        _submittedSummary = summary;
        _validationError = "";
        Changed(nameof(IsSubmitted));
        Changed(nameof(IsInteractive));
        Changed(nameof(SubmittedSummary));
        Changed(nameof(HasSubmittedSummary));
        Changed(nameof(ValidationError));
        Changed(nameof(HasValidationError));
    }
}

public sealed class ChatWidgetOptionVm : Observable
{
    private bool _selected;

    public ChatWidgetOptionVm(ChatWidgetVm parent, ChatWidgetOption model)
    {
        Parent = parent;
        Model = model;
    }

    public ChatWidgetVm Parent { get; }
    public ChatWidgetOption Model { get; }
    public string Label => Model.Label;
    public string Style => Model.Style;

    public bool IsSelected
    {
        get => _selected;
        set
        {
            if (_selected == value) return;
            _selected = value;
            Changed();
        }
    }

    public Brush ButtonBackground => (Brush)Application.Current.Resources[Model.Style switch
    {
        "primary" => "Accent",
        "danger" => "BadSurface",
        _ => "Surface",
    }];

    public Brush ButtonForeground => (Brush)Application.Current.Resources[Model.Style switch
    {
        "primary" => "OnAccent",
        "danger" => "BadText",
        _ => "Text",
    }];

    public Brush ButtonBorder => (Brush)Application.Current.Resources[Model.Style switch
    {
        "primary" => "Accent",
        "danger" => "Bad",
        _ => "Edge",
    }];
}

public sealed class ChatWidgetFieldVm : Observable
{
    private string _value;

    public ChatWidgetFieldVm(ChatWidgetVm parent, ChatWidgetField model)
    {
        Parent = parent;
        Model = model;
        ChoiceOptions = model.Options?.ToList() ?? new List<string>();
        _value = model.DefaultValue;
        if (IsChoice && string.IsNullOrEmpty(_value) && ChoiceOptions.Count > 0)
            _value = ChoiceOptions[0];
    }

    public ChatWidgetVm Parent { get; }
    public ChatWidgetField Model { get; }
    public string Label => Model.Label;
    public string DisplayLabel => Model.Required ? Model.Label + " *" : Model.Label;
    public string Placeholder => Model.Placeholder;
    public bool IsSingleLine => Model.Kind == "text";
    public bool IsMultiLine => Model.Kind == "multiline";
    public bool IsChoice => Model.Kind == "choice";
    public List<string> ChoiceOptions { get; }

    public string Value
    {
        get => _value;
        set
        {
            var next = value ?? "";
            if (_value == next) return;
            _value = next;
            Parent.ValidationError = "";
            Changed();
        }
    }
}
