using System.Globalization;
using System.Text.RegularExpressions;

namespace TolkienAI.Client;

// What the team screens show, worked out from what the service sent. No UI and no network in this
// file, so every rule here is tested off-Windows. The Android app carries the same rules in Kotlin
// (android/.../crew/Crew.kt); the two are kept word for word alike on purpose.

/// <summary>A department card: a group the owner named, and the bots in it.</summary>
public sealed record Department(string Title, string Group, IReadOnlyList<Bot> Bots);

public static class Departments
{
    public const string Headquarters = "Headquarters";
    public const string Ungrouped = "No group yet";

    /// <summary>The avatar colours offered when making a bot: TolkienAI's own palette (sage is the chief's; no teal).</summary>
    public static readonly string[] AvatarPalette =
    {
        "#6fb39f", "#d98c5f", "#7aa2d6", "#c58fc9", "#d9c35f", "#8fc97a", "#d97a8c", "#a3b36f", "#b3a16f", "#9a8fd9", "#d9a05f", "#6f9fb3",
    };

    /// <summary>
    /// The colour a bot is drawn in. Teal and mint are retired: a bot that still has one (the service's own list and
    /// older bots may) is drawn in the colour that replaced it.
    /// </summary>
    public static string Drawn(string? hex) => (hex ?? "").Trim().ToLowerInvariant() switch
    {
        "#5fc9c3" or "#84c4b1" => "#a3b36f",
        _ => hex ?? "",
    };

    /// <summary>
    /// A colour for a new bot: the first in the palette (after the chief's sage) that no bot has yet, else the next in
    /// turn. Sent with the new bot, so the service never falls back to a colour of its own.
    /// </summary>
    public static string FreeColor(IEnumerable<string?> taken)
    {
        var used = taken.Select(h => (h ?? "").Trim().ToLowerInvariant()).ToList();
        return AvatarPalette.Skip(1).FirstOrDefault(h => !used.Contains(h)) ?? AvatarPalette[1 + used.Count % (AvatarPalette.Length - 1)];
    }

    /// <summary>
    /// Bots sorted into the owner's groups. A group is only a field on the bot: naming one creates it.
    /// The chief comes first — under "Headquarters" unless the owner gave it a group. Named groups follow
    /// in the order their first bot was made; bots with no group come last.
    /// </summary>
    public static List<Department> Of(IEnumerable<Bot> all)
    {
        var bots = all.ToList();
        var result = new List<Department>();
        var chief = bots.FirstOrDefault(b => b.IsChief);
        if (chief is not null && string.IsNullOrWhiteSpace(chief.Group))
            result.Add(new Department(Headquarters, "", new[] { chief }));
        var order = new List<string>();
        var members = new Dictionary<string, List<Bot>>();
        var titles = new Dictionary<string, string>();
        foreach (var bot in bots)
        {
            if (string.IsNullOrWhiteSpace(bot.Group)) continue;
            var key = bot.Group.Trim().ToLowerInvariant();
            if (!members.ContainsKey(key))
            {
                members[key] = new List<Bot>();
                titles[key] = bot.Group.Trim();
                order.Add(key);
            }
            members[key].Add(bot);
        }
        foreach (var key in order) result.Add(new Department(titles[key], titles[key], members[key]));
        var loose = bots.Where(b => !b.IsChief && string.IsNullOrWhiteSpace(b.Group)).ToList();
        if (loose.Count > 0) result.Add(new Department(Ungrouped, "", loose));
        return result;
    }

    /// <summary>The group names in use, for "pick one or name a new one".</summary>
    public static List<string> GroupNames(IEnumerable<Bot> bots) =>
        Of(bots).Where(d => d.Group.Length > 0).Select(d => d.Group).ToList();

    /// <summary>The sidebar search: a bot matches on its name, role or group.</summary>
    public static List<Bot> Search(IEnumerable<Bot> bots, string query)
    {
        var q = (query ?? "").Trim();
        if (q.Length == 0) return bots.ToList();
        bool Has(string s) => s.Contains(q, StringComparison.OrdinalIgnoreCase);
        return bots.Where(b => Has(b.Name) || Has(b.Role) || Has(b.Group) || (b.IsChief && Has("chief"))).ToList();
    }
}

public enum MentionKind { None, Chief, One, Group, Everyone, Unknown }

/// <summary>Who a message is for, read from a leading @tag, and the message without the tag.</summary>
public sealed record Addressed(MentionKind Kind, string Body, IReadOnlyList<Bot> Bots, string Name = "");

/// <summary>One row of the @ hint under the composer.</summary>
public sealed record MentionHint(string Tag, string Label);

public static class Mentions
{
    private static readonly string[] EveryoneWords = { "everyone", "all", "team" };
    private static readonly string[] ChiefWords = { "chief", "tolkienai" };

    private static string Dashed(string s) => Regex.Replace(s.Trim().ToLowerInvariant(), @"\s+", "-");

    /// <summary>Does <paramref name="rest"/> start with <paramref name="name"/> as a whole word? The text after it, or null.</summary>
    private static string? After(string rest, string name)
    {
        if (name.Length == 0 || !rest.StartsWith(name, StringComparison.OrdinalIgnoreCase)) return null;
        var tail = rest[name.Length..];
        if (tail.Length > 0 && !(char.IsWhiteSpace(tail[0]) || tail[0] == ',' || tail[0] == ':')) return null;
        return tail.TrimStart(',', ':', ' ', '\t', '\n', '\r');
    }

    /// <summary>
    /// "@wren draft it" is for one bot, "@writing …" for a department, "@everyone …" for every bot.
    /// A bot's name wins over a group of the same name; the longest name wins. Names with spaces can be
    /// typed as they are or with dashes.
    /// </summary>
    public static Addressed Parse(string typed, IReadOnlyList<Bot> bots)
    {
        var text = (typed ?? "").Trim();
        if (!text.StartsWith('@')) return new Addressed(MentionKind.None, text, Array.Empty<Bot>());
        var rest = text[1..];
        var crew = bots.Where(b => !b.IsChief).ToList();
        foreach (var word in EveryoneWords)
            if (After(rest, word) is { } body) return new Addressed(MentionKind.Everyone, body, crew, "everyone");
        foreach (var word in ChiefWords)
            if (After(rest, word) is { } body) return new Addressed(MentionKind.Chief, body, Array.Empty<Bot>());
        var botNames = crew.SelectMany(b => new[] { b.Name, b.Id, Dashed(b.Name) }.Select(n => (Name: n, Bot: b)))
            .OrderByDescending(p => p.Name.Length);
        foreach (var (name, bot) in botNames)
            if (After(rest, name) is { } body) return new Addressed(MentionKind.One, body, new[] { bot }, bot.Name);
        var groups = Departments.Of(bots).Where(d => d.Group.Length > 0)
            .SelectMany(d => new[] { d.Group, Dashed(d.Group) }.Select(n => (Name: n, Dept: d)))
            .OrderByDescending(p => p.Name.Length);
        foreach (var (name, dept) in groups)
            if (After(rest, name) is { } body)
                return new Addressed(MentionKind.Group, body, dept.Bots.Where(b => !b.IsChief).ToList(), dept.Group);
        var tag = "@" + new string(rest.TakeWhile(c => !char.IsWhiteSpace(c)).ToArray()).TrimEnd(',', ':');
        return new Addressed(MentionKind.Unknown, text, Array.Empty<Bot>(), tag);
    }

    /// <summary>What to offer while the owner is typing a tag (the draft is "@" plus a few letters, no space yet).</summary>
    public static List<MentionHint> Hints(string draft, IReadOnlyList<Bot> bots)
    {
        if (string.IsNullOrEmpty(draft) || !draft.StartsWith('@') || draft.Any(char.IsWhiteSpace)) return new List<MentionHint>();
        var q = draft[1..].ToLowerInvariant();
        var all = new List<MentionHint>();
        foreach (var b in bots.Where(b => !b.IsChief))
            all.Add(new MentionHint("@" + Dashed(b.Name), $"{b.Name} · {(b.Role.Length == 0 ? "bot" : b.Role)}"));
        foreach (var d in Departments.Of(bots).Where(d => d.Group.Length > 0))
            all.Add(new MentionHint("@" + Dashed(d.Group), $"department · {d.Bots.Count(b => !b.IsChief)} bot(s)"));
        if (bots.Any(b => !b.IsChief)) all.Add(new MentionHint("@everyone", "every bot on the team"));
        return all.Where(h => h.Tag[1..].StartsWith(q, StringComparison.Ordinal)).DistinctBy(h => h.Tag).Take(6).ToList();
    }
}

public static class Times
{
    private static readonly string[] Formats = { "yyyy-MM-dd'T'HH:mm:sszzz", "yyyy-MM-dd'T'HH:mm:ssK" };

    /// <summary>The service's timestamps ("2026-11-14T07:16:39-0800"), or null if unreadable.</summary>
    public static DateTimeOffset? Parse(string? iso)
    {
        if (string.IsNullOrWhiteSpace(iso)) return null;
        var text = iso.Trim();
        // "-0800" → "-08:00": .NET wants the colon.
        if (text.Length >= 5 && (text[^5] == '+' || text[^5] == '-') && text[^3] != ':') text = text[..^2] + ":" + text[^2..];
        return DateTimeOffset.TryParseExact(text, Formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t
            : DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? t : null;
    }

    public static double Epoch(string? iso) => Parse(iso)?.ToUnixTimeSeconds() ?? 0;

    /// <summary>"7:16 AM" today, "Nov 13, 7:16 AM" otherwise; the raw text if it cannot be read.</summary>
    public static string Short(string? iso, DateTimeOffset? now = null)
    {
        var t = Parse(iso);
        if (t is null) return iso ?? "";
        var local = t.Value.ToLocalTime();
        var today = (now ?? DateTimeOffset.Now).ToLocalTime().Date;
        return local.Date == today ? local.ToString("h:mm tt", CultureInfo.InvariantCulture)
            : local.ToString("MMM d, h:mm tt", CultureInfo.InvariantCulture);
    }
}

public enum ChatItemKind { Message, Working, Ask, Note, VoiceNote, Deliverable }

/// <summary>One thing in a chat pane, top to bottom.</summary>
public sealed record ChatItem(ChatItemKind Kind, string Key)
{
    /// <summary>Message: the owner's bubbles sit on the right.</summary>
    public bool FromOwner { get; init; }
    public string Text { get; init; } = "";
    /// <summary>When it was said, as the service wrote it ("" for lines this app added).</summary>
    public string At { get; init; } = "";
    public string Footer { get; init; } = "";
    /// <summary>Who answered ("" for the owner).</summary>
    public string Speaker { get; init; } = "";
    public bool IsReport { get; init; }
    public bool IsError { get; init; }
    /// <summary>Working: the open task's status word and what the bot is doing now.</summary>
    public string Status { get; init; } = "";
    /// <summary>Ask: the approval request, pending or decided.</summary>
    public Approval? Approval { get; init; }
    /// <summary>VoiceNote: where the recording was saved on this device. Never uploaded.</summary>
    public string VoiceNotePath { get; init; } = "";
    /// <summary>VoiceNote: how long the recording runs, in seconds.</summary>
    public int VoiceNoteDurationSeconds { get; init; }
    /// <summary>Deliverable: the library path a finished task's own words named.</summary>
    public string DeliverablePath { get; init; } = "";
    /// <summary>Message: files attached when this message was sent (sent side only; the service never echoes files back).</summary>
    public IReadOnlyList<ChatAttachment> Attachments { get; init; } = Array.Empty<ChatAttachment>();
}

/// <summary>
/// A line the app adds itself while the chief's chat is open, before the server's history carries it.
/// Anchor is how many history messages existed when it was added: it is drawn after that many, so the
/// order never depends on this PC's clock agreeing with the server's. Once the history carries TurnId,
/// the line is dropped in favour of the server's record.
/// </summary>
public sealed record LocalLine(ChatItem Item, int Anchor, string TurnId = "");

public static class Transcript
{
    public static string StatusWord(string? status) => status switch
    {
        "queued" => "queued",
        "running" or "working" => "working",
        "waiting-review" => "waiting for your yes",
        "done" => "done",
        "failed" => "failed",
        "idle" or null or "" => "idle",
        _ => status,
    };

    private static string TaskFooter(CrewTask t)
    {
        var lines = new List<string>();
        if (!string.IsNullOrWhiteSpace(t.Note)) lines.Add(t.Note!);
        foreach (var u in t.ToolsUsed ?? new List<ToolUse>())
            lines.Add($"{(u.Tool.Length == 0 ? "tool" : u.Tool)} · {u.Status} · {u.Action}");
        if (!string.IsNullOrEmpty(t.Brain)) lines.Add($"{t.Brain} · {t.TotalTokens ?? 0} tokens");
        return string.Join("\n", lines);
    }

    /// <summary>
    /// A bot's thread. Each task is the owner's words, then any approval it asked for (right where it was
    /// asked), then how it stands: the answer, the failure, or what the bot is doing now. Older turns that
    /// the task list no longer carries come from the thread's history.
    /// </summary>
    public static List<ChatItem> ForThread(string threadId, string botName, IEnumerable<CrewTask> tasks,
        IEnumerable<HistoryMessage> history, IEnumerable<Approval> approvals, IEnumerable<string>? libraryPaths = null)
    {
        // The service sends tasks newest first; two made in the same second keep the order they were made in.
        var mine = tasks.Where(t => t.Thread == threadId).Reverse().OrderBy(t => Times.Epoch(t.CreatedAt)).ToList();
        var covered = mine.Select(t => "task-" + t.Id).ToHashSet();
        var asks = approvals.ToList();
        var items = new List<ChatItem>();
        var i = 0;
        foreach (var m in history.Where(m => !covered.Contains(m.TurnId ?? "")))
        {
            items.Add(new ChatItem(ChatItemKind.Message, $"h{i++}-{m.TurnId}")
            {
                FromOwner = m.FromOwner, Text = m.Text, At = m.At ?? "",
                Footer = m.FromOwner ? "" : m.Brain ?? "", Speaker = m.FromOwner ? "" : botName,
            });
        }
        foreach (var t in mine)
        {
            items.Add(new ChatItem(ChatItemKind.Message, $"t-{t.Id}-ask") { FromOwner = true, Text = t.Text ?? "", At = t.CreatedAt ?? "" });
            foreach (var a in asks.Where(a => a.Session == threadId && (a.TurnId == "task-" + t.Id || a.TaskId == t.Id))
                         .OrderBy(a => a.CreatedEpoch ?? 0))
                items.Add(new ChatItem(ChatItemKind.Ask, "a-" + a.Id) { Approval = a });
            items.Add(t.Status switch
            {
                "done" => new ChatItem(ChatItemKind.Message, $"t-{t.Id}-result")
                {
                    Text = string.IsNullOrWhiteSpace(t.Result) ? "(no answer text)" : t.Result!, At = t.FinishedAt ?? "",
                    Footer = TaskFooter(t), Speaker = botName,
                },
                "failed" => new ChatItem(ChatItemKind.Message, $"t-{t.Id}-result")
                {
                    Text = string.IsNullOrWhiteSpace(t.Error) ? "It failed." : t.Error!, At = t.FinishedAt ?? "",
                    Footer = "Nothing more ran.", Speaker = botName, IsError = true,
                },
                _ => new ChatItem(ChatItemKind.Working, $"t-{t.Id}-working")
                {
                    Status = t.Status, Text = t.Progress?.LastOrDefault()?.Note ?? "", Speaker = botName,
                },
            });
            if (t.Status == "done")
                foreach (var path in Deliverables.Named(t.Result, libraryPaths))
                    items.Add(new ChatItem(ChatItemKind.Deliverable, $"t-{t.Id}-file-{path}") { DeliverablePath = path, At = t.FinishedAt ?? "" });
        }
        return items;
    }

    /// <summary>
    /// The conversation with the chief: the server's history with this app's own lines slotted in where
    /// they were added. An approval sits right after the message that led to it. <paramref name="footers"/>
    /// holds the small print the app saw when a reply arrived (tokens, tools).
    /// </summary>
    public static List<ChatItem> ForChief(string sessionId, IReadOnlyList<HistoryMessage> history, IEnumerable<Approval> approvals,
        IEnumerable<LocalLine> local, IReadOnlyDictionary<string, string>? botNames = null,
        IReadOnlyDictionary<string, string>? footers = null)
    {
        var mine = approvals.Where(a => a.Session == sessionId).ToList();
        var byId = mine.GroupBy(a => a.Id).ToDictionary(g => g.Key, g => g.Last());
        var turns = history.Select(m => m.TurnId ?? "").Where(t => t.Length > 0).ToHashSet();
        var live = local.Where(l => l.TurnId.Length == 0 || !turns.Contains(l.TurnId)).ToList();
        var items = new List<ChatItem>();

        void EmitLocal(int at, bool last)
        {
            foreach (var line in live.Where(l => last ? l.Anchor >= at : l.Anchor == at))
            {
                var item = line.Item;
                if (item.Kind == ChatItemKind.Ask && item.Approval is not null && byId.TryGetValue(item.Approval.Id, out var fresh))
                    item = item with { Approval = fresh };
                items.Add(item);
            }
        }

        for (var i = 0; i < history.Count; i++)
        {
            EmitLocal(i, last: false);
            var m = history[i];
            var speaker = m.FromOwner ? ""
                : m.IsCrewReport ? (botNames is not null && botNames.TryGetValue(m.Bot ?? "", out var name)
                    ? $"TolkienAI · report on {name}" : "TolkienAI · report")
                : "TolkienAI";
            var footer = m.FromOwner || m.IsCrewReport ? ""
                : footers is not null && footers.TryGetValue(m.TurnId ?? "", out var f) ? f : m.Brain ?? "";
            items.Add(new ChatItem(ChatItemKind.Message, $"h{i}-{m.TurnId}")
            {
                FromOwner = m.FromOwner, Text = m.Text, At = m.At ?? "", Footer = footer, Speaker = speaker, IsReport = m.IsCrewReport,
            });
            if (m.FromOwner && !string.IsNullOrEmpty(m.TurnId))
                foreach (var a in mine.Where(a => a.TurnId == m.TurnId).OrderBy(a => a.CreatedEpoch ?? 0))
                    items.Add(new ChatItem(ChatItemKind.Ask, "a-" + a.Id) { Approval = a });
        }
        EmitLocal(history.Count, last: true);
        return items;
    }

    /// <summary>The pending approvals of one conversation: these stay pinned above the composer.</summary>
    public static List<Approval> Pinned(string sessionId, IEnumerable<Approval> approvals) =>
        approvals.Where(a => a.IsPending && a.Session == sessionId).OrderBy(a => a.CreatedEpoch ?? 0).ToList();

    /// <summary>How a closed approval ended, in plain words.</summary>
    public static string Outcome(Approval a)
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
        var at = string.IsNullOrEmpty(a.DecidedAt) ? "" : $" · {Times.Short(a.DecidedAt)}";
        return verb + by + at;
    }
}

/// <summary>The team list card, exactly as it is drawn: one per bot, the chief first.</summary>
public sealed record TeamCard(string Id, string Name, string RoleTag, string AvatarColor, string AvatarGlyph, string Preview,
    int ThreadCount, string Status, bool IsChief, bool NeedsYou);

public static class Team
{
    /// <summary>What the chief's row says when it has done nothing yet: the owner's own blurb if they wrote one, else the shipped line.</summary>
    public static string ChiefBlurb(string role) =>
        role.Length == 0 || role == "the chief" || role.StartsWith("the chief — ", StringComparison.Ordinal)
            ? "Talks with you, hands out the work, reports back." : role;

    public static List<TeamCard> Cards(IEnumerable<Bot> bots) => bots.OrderByDescending(b => b.IsChief).Select(b => new TeamCard(
        b.Id, b.Name, b.IsChief ? "chief" : b.Role.Length == 0 ? "bot" : b.Role,
        string.IsNullOrEmpty(b.Avatar.Color) ? Departments.AvatarPalette[0] : b.Avatar.Color,
        string.IsNullOrEmpty(b.Avatar.Glyph) ? (b.Name.Length > 0 ? b.Name[..1].ToUpperInvariant() : "?") : b.Avatar.Glyph,
        b.LastActivity?.Preview ?? (b.IsChief ? ChiefBlurb(b.Role) : "No tasks yet."),
        b.ThreadCount, b.Status, b.IsChief, b.Status == "waiting-review")).ToList();

    public static string ThreadLine(BotThread t) =>
        $"{Transcript.StatusWord(t.Status)} · {t.TaskCount} task{(t.TaskCount == 1 ? "" : "s")} · {Times.Short(t.UpdatedAt)}";

    /// <summary>The Closed view's row line: what ThreadLine shows, with the status word swapped for when it was closed.</summary>
    public static string SessionLine(Session s) =>
        $"{s.TaskCount} task{(s.TaskCount == 1 ? "" : "s")} · closed {Times.Short(s.ClosedAt ?? s.UpdatedAt)}";
}

/// <summary>Suggests a numbered copy name when a starter bot already exists ("Roam" -> "Roam2", "Roam3", ...).</summary>
public static class BotNameSuggester
{
    public static bool Exists(string name, IEnumerable<string> existingNames)
    {
        var target = (name ?? "").Trim();
        if (target.Length == 0) return false;
        return existingNames.Any(n => string.Equals((n ?? "").Trim(), target, StringComparison.OrdinalIgnoreCase));
    }

    public static string NextAvailable(string baseName, IEnumerable<string> existingNames)
    {
        var clean = (baseName ?? "").Trim();
        if (clean.Length == 0) clean = "Bot";
        var existing = new HashSet<string>(existingNames.Select(n => (n ?? "").Trim()), StringComparer.OrdinalIgnoreCase);
        if (!existing.Contains(clean)) return clean;
        var root = Regex.Replace(clean, @"\d+$", "");
        if (root.Length == 0) root = clean;
        for (int n = 2; n < 1000; n++)
        {
            var candidate = root + n;
            if (!existing.Contains(candidate)) return candidate;
        }
        return clean + "2";
    }
}

/// <summary>Metadata for a bot's basic &amp; interactive abilities (all start OFF by default; switchable in one click).</summary>
public sealed record BasicAbilityInfo(
    string Id,
    string Title,
    string Description,
    string Category = "Read-only",
    bool NeedsApproval = false,
    bool IsInteractiveDefault = false);

public static class BasicAbilityCatalog
{
    private static readonly BasicAbilityInfo[] Defaults =
    {
        new("web_search", "Web search", "Look up current facts and answers online (keyless, read-only).", "Read-only", NeedsApproval: false, IsInteractiveDefault: true),
        new("web_fetch", "Read web pages", "Fetch and read public web pages you share with this bot.", "Read-only", NeedsApproval: false, IsInteractiveDefault: true),
        new("read_file", "Read files", "Inspect files in folders you allow for this bot.", "Read-only", NeedsApproval: false, IsInteractiveDefault: true),
        new("network_tools", "Network tools", "Run local network diagnostics and checks (ping, DNS, LAN scan) with your approval.", "Network", NeedsApproval: true, IsInteractiveDefault: true),
        new("run_command", "Run commands", "Run interactive terminal commands in allowed folders; changes ask for your approval.", "Interactive", NeedsApproval: true, IsInteractiveDefault: true),
        new("write_file", "Edit files", "Create or edit files in allowed folders with your approval.", "Interactive", NeedsApproval: true, IsInteractiveDefault: false),
    };

    public static IReadOnlyList<string> RecommendedInteractiveIds { get; } =
        Defaults.Where(d => d.IsInteractiveDefault).Select(d => d.Id).ToArray();

    /// <summary>Maps an explicit list of ability IDs (backwards-compatible with service abilities dict).</summary>
    public static IReadOnlyList<BasicAbilityInfo> For(IEnumerable<string>? abilityIds)
    {
        var ids = (abilityIds ?? Array.Empty<string>()).Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (ids.Count == 0) return new[] { Defaults[0] };
        var byId = Defaults.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        return ids.Select(id => byId.TryGetValue(id, out var known)
            ? known
            : new BasicAbilityInfo(id, Humanize(id), "Bot ability (starts off by default).", "Interactive", NeedsApproval: true)).ToList();
    }

    /// <summary>
    /// Full creation-card catalog (#53): includes read-only, network, and interactive tools plus any
    /// additional server-advertised ability IDs. Every toggle still starts OFF by default (§4).
    /// </summary>
    public static IReadOnlyList<BasicAbilityInfo> InteractiveCreationCatalog(IEnumerable<string>? serverAbilityIds = null)
    {
        var list = Defaults.ToList();
        var seen = new HashSet<string>(list.Select(d => d.Id), StringComparer.OrdinalIgnoreCase);
        foreach (var raw in serverAbilityIds ?? Array.Empty<string>())
        {
            var id = (raw ?? "").Trim();
            if (id.Length == 0 || !seen.Add(id)) continue;
            list.Add(new BasicAbilityInfo(id, Humanize(id), "Bot ability (starts off by default).", "Interactive", NeedsApproval: true));
        }
        return list;
    }

    /// <summary>
    /// Walkthrough-gated interactive defaults (#53): returns recommended tool IDs only once the
    /// walkthrough has completed with tools enabled (preferring server-supplied default_tools if present).
    /// </summary>
    public static IReadOnlyList<string> WalkthroughDefaultToolIds(WalkthroughState? state)
    {
        if (state is null || !state.Completed || !state.ToolsEnabled) return Array.Empty<string>();
        var server = state.DefaultTools?.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return server is { Count: > 0 } ? server : RecommendedInteractiveIds;
    }

    private static string Humanize(string id)
    {
        var words = id.Replace('_', ' ').Replace('-', ' ').Trim();
        return words.Length == 0 ? id : char.ToUpperInvariant(words[0]) + words[1..];
    }
}
