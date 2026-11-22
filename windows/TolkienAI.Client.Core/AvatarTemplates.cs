namespace TolkienAI.Client;

/// <summary>
/// The six faces every avatar template has. The bot's live state picks the face; the owner never does
/// (the owner picks the template).
/// </summary>
public enum AvatarState { Idle, Working, Thinking, Done, NeedsYou, Failed }

/// <summary>One avatar template: a drawn set with one face per state. Id is the art folder's name.</summary>
public sealed record AvatarTemplate(string Id, string Family, string Name, string Blurb);

/// <summary>How a bot is drawn on this PC.</summary>
public enum AvatarDraw { Template, Letter, Picture }

public static class AvatarTemplates
{
    /// <summary>
    /// The picker's order. Robot and sketch lead (the owner's favourites); tile stays available.
    /// Faces first, then Folk (an original small folk figure, nobody's film character).
    /// </summary>
    public static readonly IReadOnlyList<AvatarTemplate> All = new[]
    {
        new AvatarTemplate("faces-robot", "Faces", "Robot", "A visor that changes with the work."),
        new AvatarTemplate("faces-sketch", "Faces", "Sketch", "Pencil lines on paper."),
        new AvatarTemplate("faces-base", "Faces", "Ring", "A plain face in a ring that changes with the state."),
        new AvatarTemplate("faces-minimal-line", "Faces", "Line", "Only the lines that matter."),
        new AvatarTemplate("faces-neon", "Faces", "Neon", "A glow on dark."),
        new AvatarTemplate("faces-tile", "Faces", "Tile", "A square face."),
        new AvatarTemplate("folk-flat", "Folk", "Folk", "A small folk figure, flat colour."),
        new AvatarTemplate("folk-pixel", "Folk", "Folk pixel", "The folk figure in pixels."),
    };

    /// <summary>Every state in the order the picker shows them.</summary>
    public static readonly IReadOnlyList<AvatarState> States = new[]
    {
        AvatarState.Idle, AvatarState.Working, AvatarState.Thinking, AvatarState.Done, AvatarState.NeedsYou, AvatarState.Failed,
    };

    /// <summary>What this PC stores for a bot drawn as its letter instead of a template.</summary>
    public const string Letter = "letter";

    public static AvatarTemplate? Find(string? id) => All.FirstOrDefault(t => t.Id == id);

    /// <summary>
    /// A bot nobody has given a template yet: the chief gets the robot; every other bot a stable pick from
    /// its id, so a fresh team does not look like one face copied and the pick never changes between runs.
    /// </summary>
    public static AvatarTemplate DefaultFor(string botId, bool isChief) =>
        isChief ? All[0] : All[(int)(Fnv1a(botId) % (uint)All.Count)];

    /// <summary>The template a bot is drawn with: the one picked on this PC, else its default.</summary>
    public static AvatarTemplate For(string botId, bool isChief, string? picked) => Find(picked) ?? DefaultFor(botId, isChief);

    /// <summary>The art file's name for a state: idle, working, thinking, done, needs-you, failed.</summary>
    public static string FileName(AvatarState state) => state switch
    {
        AvatarState.Working => "working",
        AvatarState.Thinking => "thinking",
        AvatarState.Done => "done",
        AvatarState.NeedsYou => "needs-you",
        AvatarState.Failed => "failed",
        _ => "idle",
    };

    /// <summary>The state in plain words, for labels and screen readers.</summary>
    public static string Word(AvatarState state) => state switch
    {
        AvatarState.Working => "working",
        AvatarState.Thinking => "thinking",
        AvatarState.Done => "done",
        AvatarState.NeedsYou => "needs you",
        AvatarState.Failed => "failed",
        _ => "idle",
    };

    /// <summary>
    /// What to draw. The service's look decides only Picture (style "image" with a picture that has arrived);
    /// this PC's choice decides Letter or Template. The old blob mascot style is drawn as the template.
    /// </summary>
    public static AvatarDraw Resolve(string? serviceStyle, bool pictureReady, string? picked) =>
        serviceStyle == "image" && pictureReady ? AvatarDraw.Picture
        : picked == Letter ? AvatarDraw.Letter
        : AvatarDraw.Template;

    private static uint Fnv1a(string text)
    {
        var hash = 2166136261u;
        foreach (var c in text)
        {
            hash ^= c;
            hash *= 16777619u;
        }
        return hash;
    }
}

public static class AvatarStates
{
    /// <summary>How long a finished task keeps the "done" face before the bot rests again.</summary>
    public static readonly TimeSpan DoneFor = TimeSpan.FromMinutes(30);

    /// <summary>How long a failed task keeps the "failed" face if nothing else happens.</summary>
    public static readonly TimeSpan FailedFor = TimeSpan.FromHours(24);

    /// <summary>
    /// A bot's face from what the service says about it. status is the card's: idle | queued | working |
    /// waiting-review. busy is true while this app waits on the bot's answer in an open chat.
    /// Waiting for the owner beats everything: the owner has to act.
    /// </summary>
    public static AvatarState For(string? status, LastActivity? last, DateTimeOffset now, bool busy = false)
    {
        switch (status)
        {
            case "waiting-review": return AvatarState.NeedsYou;
            case "working" or "running": return AvatarState.Working;
            case "queued": return AvatarState.Thinking;
        }
        if (busy) return AvatarState.Thinking;
        if (last is null || Times.Parse(last.At) is not { } at) return AvatarState.Idle;
        var age = now - at;
        if (age < TimeSpan.FromMinutes(-5)) return AvatarState.Idle; // a clock far ahead of this PC's: no claims
        return last.Status switch
        {
            "failed" when age <= FailedFor => AvatarState.Failed,
            "done" when age <= DoneFor => AvatarState.Done,
            _ => AvatarState.Idle,
        };
    }
}

/// <summary>Simple or Advanced: what the desktop app shows. A fresh install opens Simple.</summary>
public static class UiModes
{
    public const string Simple = "simple";
    public const string Advanced = "advanced";

    /// <summary>Only an explicit "advanced" opens Advanced; nothing saved, or anything unknown, is Simple.</summary>
    public static bool IsAdvanced(string? saved) => string.Equals(saved?.Trim(), Advanced, StringComparison.OrdinalIgnoreCase);

    public static string Save(bool advanced) => advanced ? Advanced : Simple;
}
