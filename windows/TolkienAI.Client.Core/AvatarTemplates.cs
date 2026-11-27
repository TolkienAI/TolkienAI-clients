namespace TolkienAI.Client;

/// <summary>
/// The six live states a robot avatar can show. The bot's live state picks the face; the owner never does
/// (the owner picks the template).
/// </summary>
public enum AvatarState { Idle, Working, Thinking, Done, NeedsYou, Failed }

/// <summary>One avatar template: a still or a drawn set with one face per state. Id is the art folder's name.</summary>
public sealed record AvatarTemplate(string Id, string Name, string Blurb);

/// <summary>How a bot is drawn on this PC.</summary>
public enum AvatarDraw { Template, Letter, Picture }

public static class AvatarTemplates
{
    // Keep the existing saved ID for bots using Murmur's letter clips.
    public const string Letter = "letter";
    public const string Robot = "faces-robot";

    public static readonly IReadOnlyList<AvatarTemplate> All = new[]
    {
        new AvatarTemplate(Robot, "Robot", "A visor that changes with the work."),
        new AvatarTemplate(Letter, "Murmur", "A quiet letter avatar."),
        new AvatarTemplate("faces-hollow", "Hollow", "A dark silhouette in a gold ring."),
        new AvatarTemplate("faces-facet", "Facet", "A geometric gem."),
    };

    /// <summary>Every state in the order the picker shows them.</summary>
    public static readonly IReadOnlyList<AvatarState> States = new[]
    {
        AvatarState.Idle, AvatarState.Working, AvatarState.Thinking, AvatarState.Done, AvatarState.NeedsYou, AvatarState.Failed,
    };

    public static AvatarTemplate? Find(string? id) => All.FirstOrDefault(t => t.Id == id);

    public static AvatarTemplate For(bool isChief, string? picked) =>
        Find(picked) ?? (isChief && string.IsNullOrEmpty(picked) ? All[0] : All[1]);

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

    public static AvatarDraw Resolve(string? serviceStyle, bool pictureReady, string templateId) =>
        serviceStyle == "image" && pictureReady ? AvatarDraw.Picture
        : templateId == Letter ? AvatarDraw.Letter
        : AvatarDraw.Template;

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
