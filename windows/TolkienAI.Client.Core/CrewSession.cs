namespace TolkienAI.Client;

/// <summary>Something the owner must confirm before it is sent: the abliterated-brain warning. Nothing was sent.</summary>
public sealed class NeedsConfirmationException : Exception
{
    public NeedsConfirmationException(string warning) : base(warning) { }
}

/// <summary>
/// The team view's working parts: reads the crew from the service and carries out what the owner clicks.
/// No UI in here — the window draws this object's state and calls its methods; the acceptance tests drive
/// this same class against a real service. Calls throw <see cref="ApiException"/>; nothing is swallowed
/// except where a comment says why. Not thread-safe: use it from one thread (the UI thread).
/// </summary>
public sealed class CrewSession
{
    /// <summary>The open thread's id while a new thread has no task yet.</summary>
    public const string NewThread = "(new)";
    /// <summary>Rolling cap on <see cref="BrowserActivity"/>: enough for the Browser agent view without growing forever.</summary>
    public const int MaxBrowserActivity = 40;

    private readonly ApiClient _api;
    private readonly Func<string> _token;
    private readonly HashSet<string> _awaited = new();   // tasks handed over in the chief's chat whose report has not arrived
    private readonly List<LocalLine> _chiefLocal = new();
    private readonly Dictionary<string, string> _footers = new();
    private readonly HashSet<string> _localPausedBots = new(StringComparer.OrdinalIgnoreCase);
    private string? _pendingOwnerKey;                    // the owner's line of the turn in flight, until its turn id is known
    // The private tab's own transcript: never merged with the chief's chat, never written to history, cleared on close.
    private readonly List<LocalLine> _privateLocal = new();
    private string? _pendingPrivateKey;
    private int _seq;
    private readonly Dictionary<string, List<CrewTask>> _botTasks = new(StringComparer.OrdinalIgnoreCase);
    private readonly TaskProgressAggregator _progressStream = new();
    private readonly List<BrowserActivity> _browserActivity = new();

    /// <summary>The chief's own `browser` tool calls this chat, oldest first, for the Browser agent view.</summary>
    public IReadOnlyList<BrowserActivity> BrowserActivity => _browserActivity;

    /// <summary>Feeds a streamed progress event (service #47 SSE or stub preview) into live snapshots.</summary>
    public void ApplyProgressEvent(TaskProgressEvent ev, TaskProgressSourceMode mode = TaskProgressSourceMode.Stream) =>
        _progressStream.Apply(ev, mode);

    public void ClearProgressEvents(string botId) => _progressStream.Clear(botId);

    public CrewSession(ApiClient api, Func<string> token, string chiefSession)
    {
        _api = api;
        _token = token;
        ChiefSession = chiefSession;
    }

    /// <summary>The session this PC talks with the chief in ("windows-&lt;node id&gt;").</summary>
    public string ChiefSession { get; }

    public IReadOnlyList<Bot> Bots { get; private set; } = Array.Empty<Bot>();
    public bool Loaded { get; private set; }
    /// <summary>False when the service is older than 0.5.0 and has no crew: the chief is shown alone.</summary>
    public bool CrewAvailable { get; private set; } = true;
    /// <summary>Pending approvals across the whole team (the "To review" pill), each with its bot and task.</summary>
    public IReadOnlyList<Approval> Review { get; private set; } = Array.Empty<Approval>();
    public int ReviewCount { get; private set; }
    /// <summary>Pending and past approvals, as last read: inline cards and Approvals History come from here.</summary>
    public IReadOnlyList<Approval> Approvals { get; private set; } = Array.Empty<Approval>();
    public BotDetail? OpenBot { get; private set; }
    public string? OpenThreadId { get; private set; }
    public IReadOnlyList<HistoryMessage> ThreadHistory { get; private set; } = Array.Empty<HistoryMessage>();
    public IReadOnlyList<HistoryMessage> ChiefHistory { get; private set; } = Array.Empty<HistoryMessage>();
    /// <summary>A turn with the chief is in flight (it can wait on an approval for up to ten minutes).</summary>
    public bool Sending { get; private set; }
    /// <summary>A turn in the private tab is in flight — tracked apart from <see cref="Sending"/> since the two chats are independent.</summary>
    public bool SendingPrivate { get; private set; }

    /// <summary>The owner's custom /commands (section 10.7), as last read.</summary>
    public IReadOnlyList<CustomCommand> Commands { get; private set; } = Array.Empty<CustomCommand>();
    /// <summary>Private (Q&amp;A-only) mode for the chief's chat on this device: each message goes alone, nothing is kept.</summary>
    public bool PrivateMode { get; set; }
    /// <summary>The brain the owner picked for the chief's chat; null = the service's default.</summary>
    public string? ChiefBrain { get; set; }
    /// <summary>Per-chat reasoning override for the chief's chat; null = follow bot default.</summary>
    public string? ChiefReasoningOverride { get; set; }
    /// <summary>Per-chat Fast mode override for the chief's chat; null = follow bot default.</summary>
    public bool? ChiefFastModeOverride { get; set; }
    /// <summary>Per-thread reasoning overrides (keyed by thread id or NewThread); null/absent = follow bot default.</summary>
    public Dictionary<string, string?> ThreadReasoningOverrides { get; } = new(StringComparer.Ordinal);
    /// <summary>Per-thread Fast mode overrides (keyed by thread id or NewThread); null/absent = follow bot default.</summary>
    public Dictionary<string, bool?> ThreadFastModeOverrides { get; } = new(StringComparer.Ordinal);

    public string? ActiveThreadReasoningOverride =>
        OpenThreadId is { } tid && ThreadReasoningOverrides.TryGetValue(tid, out var lvl) ? lvl : null;
    public bool? ActiveThreadFastModeOverride =>
        OpenThreadId is { } tid && ThreadFastModeOverrides.TryGetValue(tid, out var fm) ? fm : null;

    /// <summary>Raised after any change, so the window can redraw.</summary>
    public event Action? Changed;

    public Bot? Chief => Bots.FirstOrDefault(b => b.IsChief);
    public Bot? Bot(string id) => Bots.FirstOrDefault(b => b.Id == id);
    public List<TeamCard> TeamCards => Team.Cards(Bots);
    public List<Department> Departments => TolkienAI.Client.Departments.Of(Bots);
    public WorkBoardSnapshot BuildWorkBoard(string? filterBotId = null) => WorkBoardBuilder.Build(Bots, _botTasks, Review, filterBotId);

    /// <summary>The Inbox screen's last read: needs you / working / to review / routines, server-aggregated.</summary>
    public InboxSnapshot? Inbox { get; private set; }

    /// <summary>GET /api/v1/inbox. Quiet on a service that does not have the route yet (older than this slice).</summary>
    public async Task RefreshInboxAsync()
    {
        try { Inbox = await _api.InboxAsync(_token()); }
        catch (ApiException e) when (e.HttpCode is 404 or 403) { Inbox = null; }
        Raise();
    }

    /// <summary>Approvals History: past decisions only, newest first.</summary>
    public List<Approval> History => Approvals.Where(a => !a.IsPending)
        .OrderByDescending(a => Times.Epoch(string.IsNullOrEmpty(a.DecidedAt) ? a.CreatedAt : a.DecidedAt))
        .ThenByDescending(a => a.CreatedEpoch ?? 0).ToList();

    private string Key(string prefix) => $"{prefix}-{_seq++}";
    private void Raise() => Changed?.Invoke();

    // ---- reading ----

    /// <summary>The poll: bots, what is waiting for review, and (when that changed) the approvals themselves.</summary>
    public async Task RefreshTeamAsync(bool forceApprovals = false)
    {
        var token = _token();
        var list = await _api.BotsAsync(token);
        List<Approval> review;
        try { review = await _api.ReviewAsync(token); }
        catch (ApiException e) when (e.HttpCode is 404 or 403)
        {
            // Older service (no /review), or a device without the approvals capability: fall back to the plain list.
            try { review = await _api.ApprovalsAsync(token); }
            catch (ApiException e2) when (e2.HttpCode == 403) { review = new List<Approval>(); }
        }
        var before = Review.Select(a => a.Id).ToHashSet();
        // Read the approvals again when the waiting set changed — and while a yes is still being carried out
        // (approved → running → done), so an inline card ends on how it really ended.
        var settling = Approvals.Any(a => a.Status is "approved" or "running");
        if (forceApprovals || !Loaded || settling || !before.SetEquals(review.Select(a => a.Id)))
        {
            try { Approvals = await _api.ApprovalsAsync(token, includeClosed: true); }
            catch (ApiException e) when (e.HttpCode == 403) { Approvals = review; }
        }
        Bots = list.Bots;
        CrewAvailable = list.CrewAvailable;
        Review = review;
        ReviewCount = Math.Max(list.ReviewCount, review.Count);
        Loaded = true;
        NoteChiefApprovals();
        Raise();
        if (_awaited.Count > 0) await LoadChiefHistoryAsync();
    }

    public async Task RefreshApprovalsAsync()
    {
        Approvals = await _api.ApprovalsAsync(_token(), includeClosed: true);
        NoteChiefApprovals();
        Raise();
    }

    /// <summary>The custom /commands. A service without them (404) has none.</summary>
    public async Task RefreshCommandsAsync()
    {
        try { Commands = await _api.CommandsAsync(_token()); }
        catch (ApiException e) when (e.HttpCode == 404) { Commands = Array.Empty<CustomCommand>(); }
        Raise();
    }

    public void SetCommands(IReadOnlyList<CustomCommand> commands)
    {
        Commands = commands;
        Raise();
    }

    /// <summary>The conversation's running total as the service last counted it (from /api/status at start-up).</summary>
    public void SetSessionTotal(Bucket total)
    {
        if (SessionTurns > 0) return; // a reply this run already said
        SessionTokens = total.TotalTokens;
        SessionTurnsKnown = total.Turns;
        Raise();
    }

    /// <summary>History is optional in spirit: a service without it answers 404 and the chat starts empty.</summary>
    public async Task LoadChiefHistoryAsync()
    {
        List<HistoryMessage> history;
        try { history = await _api.HistoryAsync(_token(), ChiefSession, 200); }
        catch (ApiException e) when (e.HttpCode == 404) { history = new List<HistoryMessage>(); }
        foreach (var m in history.Where(m => m.IsCrewReport)) _awaited.Remove(m.TaskId ?? "");
        ChiefHistory = history;
        Raise();
    }

    /// <summary>A pending approval asked in the chief's chat, before the history has its turn: give it a place in the thread.</summary>
    private void NoteChiefApprovals()
    {
        var turns = ChiefHistory.Select(m => m.TurnId ?? "").ToHashSet();
        var known = _chiefLocal.Where(l => l.Item.Kind == ChatItemKind.Ask).Select(l => l.Item.Approval!.Id).ToHashSet();
        foreach (var a in Approvals.Where(a => a.IsPending && a.Session == ChiefSession && !turns.Contains(a.TurnId ?? "") && !known.Contains(a.Id))
                     .OrderBy(a => a.CreatedEpoch ?? 0))
            _chiefLocal.Add(new LocalLine(new ChatItem(ChatItemKind.Ask, "a-" + a.Id) { Approval = a }, ChiefHistory.Count, a.TurnId ?? ""));
    }

    /// <summary>Click a bot: its threads and tasks.</summary>
    public async Task OpenBotAsync(string id)
    {
        OpenBot = await _api.BotAsync(_token(), id);
        _botTasks[OpenBot.Bot.Id] = OpenBot.Tasks;
        OpenThreadId = null;
        ThreadHistory = Array.Empty<HistoryMessage>();
        Raise();
    }

    /// <summary>Click a thread: the chat with that bot.</summary>
    public async Task OpenThreadAsync(string threadId)
    {
        List<HistoryMessage> history;
        try { history = await _api.HistoryAsync(_token(), threadId, 200); }
        catch (ApiException e) when (e.HttpCode is 404 or 400) { history = new List<HistoryMessage>(); }
        OpenThreadId = threadId;
        ThreadHistory = history;
        Raise();
    }

    /// <summary>A new thread with the open bot: an empty chat until the first task is sent.</summary>
    public void StartThread()
    {
        OpenThreadId = NewThread;
        ThreadHistory = Array.Empty<HistoryMessage>();
        Raise();
    }

    public void CloseThread()
    {
        OpenThreadId = null;
        ThreadHistory = Array.Empty<HistoryMessage>();
        Raise();
    }

    public void CloseBot()
    {
        OpenBot = null;
        CloseThread();
    }

    /// <summary>The poll while a bot's page is open: its tasks grow `progress` while it works.</summary>
    public async Task RefreshOpenBotAsync()
    {
        if (OpenBot is not { } open) return;
        var detail = await _api.BotAsync(_token(), open.Bot.Id);
        if (OpenBot?.Bot.Id != detail.Bot.Id) return;
        OpenBot = detail;
        _botTasks[detail.Bot.Id] = detail.Tasks;
        Raise();
    }

    // ---- close / reopen / delete a thread ----
    // docs/SESSIONS-API-ASSUMED.md: NOT CONFIRMED against a running service. Close keeps history and is
    // restorable; delete does not and the caller confirms with the owner first — see MainWindow.Menus.cs.

    /// <summary>The open bot's closed threads, as last read. Empty until <see cref="RefreshClosedThreadsAsync"/> runs.</summary>
    public IReadOnlyList<Session> ClosedThreads { get; private set; } = Array.Empty<Session>();

    /// <summary>The Closed view for the open bot. GET /api/v1/sessions is not scoped to a bot, so this filters client-side.</summary>
    public async Task RefreshClosedThreadsAsync()
    {
        if (OpenBot is not { } open) { ClosedThreads = Array.Empty<Session>(); return; }
        var all = await _api.SessionsAsync(_token(), includeClosed: true);
        if (OpenBot?.Bot.Id != open.Bot.Id) return;
        ClosedThreads = all.Where(s => s.Closed && s.BotId == open.Bot.Id).ToList();
        Raise();
    }

    /// <summary>Close removes the thread from the open list; history stays, restorable with <see cref="ReopenThreadAsync"/>.</summary>
    public async Task CloseThreadAsync(string threadId)
    {
        await _api.CloseSessionAsync(_token(), threadId);
        if (OpenThreadId == threadId) CloseThread();
        try { await RefreshOpenBotAsync(); } catch (ApiException) { }
        try { await RefreshClosedThreadsAsync(); } catch (ApiException) { }
        Raise();
    }

    public async Task ReopenThreadAsync(string threadId)
    {
        await _api.ReopenSessionAsync(_token(), threadId);
        try { await RefreshOpenBotAsync(); } catch (ApiException) { }
        try { await RefreshClosedThreadsAsync(); } catch (ApiException) { }
        Raise();
    }

    /// <summary>Destroys the thread's history for good. The caller confirms with the owner before this runs.</summary>
    public async Task DeleteThreadAsync(string threadId)
    {
        await _api.DeleteSessionAsync(_token(), threadId);
        if (OpenThreadId == threadId) CloseThread();
        try { await RefreshOpenBotAsync(); } catch (ApiException) { }
        try { await RefreshClosedThreadsAsync(); } catch (ApiException) { }
        Raise();
    }

    // ---- what is on screen ----

    public List<ChatItem> ChiefItems => Transcript.ForChief(ChiefSession, ChiefHistory, Approvals, _chiefLocal,
        Bots.ToDictionary(b => b.Id, b => b.Name), _footers);

    /// <summary>The library's file paths, last read by whoever loaded the Library panel; empty until then
    /// (a finished task naming a file just reads as plain text until the library has been read once).</summary>
    public List<string> LibraryPaths { get; set; } = new();

    public List<ChatItem> ThreadItems => OpenBot is { } open && OpenThreadId is { } thread
        ? Transcript.ForThread(thread, open.Bot.Name, open.Tasks, ThreadHistory, Approvals, LibraryPaths)
        : new List<ChatItem>();

    /// <summary>
    /// The private tab's own transcript: local only (the service keeps nothing of it either), so there is no
    /// history to merge in. Gone for good once <see cref="ClosePrivateTab"/> runs.
    /// </summary>
    public List<ChatItem> PrivateItems => _privateLocal.Select(l => l.Item).ToList();

    /// <summary>Pending approvals of the chat on screen: pinned above the composer until answered.</summary>
    public List<Approval> Pinned(bool chief) => Transcript.Pinned(chief ? ChiefSession : OpenThreadId ?? "", Approvals);

    // ---- sending ----

    private void AddLocal(ChatItem item, string turnId = "")
    {
        _chiefLocal.Add(new LocalLine(item, ChiefHistory.Count, turnId));
        Raise();
    }

    private void Note(string text) => AddLocal(new ChatItem(ChatItemKind.Note, Key("n")) { Text = text });

    /// <summary>
    /// Drops a recorded voice note into the chief's chat as its own bubble. Local-only: there is no audio
    /// endpoint on the service, so this never becomes a turn and <paramref name="filePath"/> is never sent
    /// anywhere. Like other local-only lines it has no TurnId, so it stays in <see cref="ChiefItems"/> for
    /// the rest of this run but is not saved to disk and is gone after the app restarts.
    /// </summary>
    public void AddVoiceNote(string filePath, int durationSeconds) =>
        AddLocal(new ChatItem(ChatItemKind.VoiceNote, Key("vn")) { FromOwner = true, At = Now(), VoiceNotePath = filePath, VoiceNoteDurationSeconds = durationSeconds });

    private void NotePrivate(string text)
    {
        _privateLocal.Add(new LocalLine(new ChatItem(ChatItemKind.Note, Key("pv")) { Text = text }, 0));
        Raise();
    }

    /// <summary>The owner said no to the warning: say so in the thread. Nothing was sent.</summary>
    public void NotSent(string reason)
    {
        _pendingOwnerKey = null;
        Note("Not sent — " + reason);
    }

    /// <summary>
    /// A message typed in the chief's chat. A leading @tag sends it to one bot (the chief hands it over),
    /// to every bot of a department, or to @everyone; anything else is a turn with the chief. Throws
    /// <see cref="NeedsConfirmationException"/> when the brain is one the owner must confirm first.
    /// </summary>
    public async Task SendToChiefAsync(string typed, bool confirmWarning = false,
        IReadOnlyList<ChatAttachment>? attachments = null, string? brainOverride = null)
    {
        var hasAttachments = attachments is { Count: > 0 };
        var raw = (typed ?? "").Trim();
        if ((raw.Length == 0 && !hasAttachments) || Sending) return;
        var shown = hasAttachments ? AttachmentRules.FormatOutgoingSummary(raw, attachments) : raw;
        var text = raw.Length == 0 ? "Please look at the attached file(s)." : (Expand(raw) ?? "");
        if (raw.Length > 0 && text.Length == 0) return;
        var ran = (raw.Length == 0 || text == raw) ? "" : $"ran /{SlashCommands.NameIn(raw)}";
        if (PrivateMode)
        {
            await SendPrivateAsync(shown, text, ran, confirmWarning, attachments, brainOverride);
            return;
        }
        var to = Mentions.Parse(text, Bots);
        switch (to.Kind)
        {
            case MentionKind.Unknown:
                Note($"Not sent — {to.Name} is not a bot or a department here. Try @everyone, or a name from the team list.");
                return;
            case MentionKind.Group:
                await FanOutAsync(shown, to.Body, to.Bots, $"the {to.Name} department", confirmWarning, attachments);
                return;
            case MentionKind.Everyone:
                await FanOutAsync(shown, to.Body, to.Bots, "everyone", confirmWarning, attachments);
                return;
        }
        if (to.Body.Length == 0 && !hasAttachments) return;
        // One bot: the chief hands it over (the server recognises "@<bot id> …"). The chief: just the words.
        var wire = to.Kind switch
        {
            MentionKind.One => $"@{to.Bots[0].Id} {to.Body}",
            MentionKind.Chief => to.Body,
            _ => text,
        };
        if (!confirmWarning || _pendingOwnerKey is null)
        {
            _pendingOwnerKey = Key("me");
            AddLocal(new ChatItem(ChatItemKind.Message, _pendingOwnerKey) { FromOwner = true, Text = shown, At = Now(), Attachments = attachments ?? Array.Empty<ChatAttachment>() });
        }
        Sending = true;
        Raise();
        try
        {
            var effectiveBrain = !string.IsNullOrWhiteSpace(brainOverride) ? brainOverride : ChiefBrain;
            ChatReply reply;
            try
            {
                reply = await _api.ChatAsync(_token(), ChiefSession, wire, effectiveBrain, confirmWarning,
                    reasoningLevel: ChiefReasoningOverride, fastMode: ChiefFastModeOverride, attachments: attachments);
            }
            catch (ApiException e) when (hasAttachments && e.HttpCode is 400 or 415 or 422)
            {
                Note("This service rejected the attachments array — resending text-file excerpts inline instead.");
                var fallback = AttachmentRules.BuildTextFallback(wire, attachments!);
                reply = await _api.ChatAsync(_token(), ChiefSession, fallback, effectiveBrain, confirmWarning,
                    reasoningLevel: ChiefReasoningOverride, fastMode: ChiefFastModeOverride);
            }
            await FinishTurnAsync(reply, ran);
        }
        catch (ApiException e) when (e.NeedsConfirmation)
        {
            throw new NeedsConfirmationException(string.IsNullOrEmpty(e.Warning) ? e.Message : e.Warning);
        }
        catch (ApiException e)
        {
            _pendingOwnerKey = null;
            Note("Not answered — " + e.Message);
            throw;
        }
        finally
        {
            Sending = false;
            Raise();
        }
    }

    /// <summary>
    /// A typed message with any custom /command expanded. Null (and a note in the chat) when it names a
    /// /command that does not exist — it is not sent, so a typo never reaches a brain as a stray slash.
    /// TolkienAI's own words (/task …) go through untouched.
    /// </summary>
    private string? Expand(string typed, bool privateTab = false)
    {
        if (SlashCommands.Match(typed, Commands) is { } hit) return hit.Text;
        if (!RejectUnknownCommand(typed, privateTab)) return SlashCommands.Literal(typed);
        return null;
    }

    /// <summary>
    /// A draft naming a /command that does not exist: say so in the chat and return true (nothing is sent, so the
    /// window can keep the draft). "//…" and paths are not commands. <paramref name="privateTab"/> routes the
    /// note to the private tab's own transcript instead of the chief's, so a typo there never leaks into it.
    /// </summary>
    public bool RejectUnknownCommand(string typed, bool privateTab = false)
    {
        if (SlashCommands.Unknown(typed, Commands) is not { } name) return false;
        var mine = Commands.Count == 0 ? "You have no custom commands yet — make one under Custom commands in a bot's panel."
            : "Yours: " + string.Join(", ", Commands.Select(c => "/" + c.Name)) + ".";
        var text = $"Not sent — there is no /{name} command. {mine} To send text that starts with /, begin it with //.";
        if (privateTab) NotePrivate(text); else Note(text);
        return true;
    }

    /// <summary>
    /// Private mode: the message alone goes to the brain (no system prompt, history, notes or tools), no @tag hands it
    /// to a bot, and the service keeps nothing of it. Both lines stay in this window only, marked private.
    /// </summary>
    private async Task SendPrivateAsync(string shown, string text, string ran, bool confirmWarning,
        IReadOnlyList<ChatAttachment>? attachments = null, string? brainOverride = null)
    {
        var hasAttachments = attachments is { Count: > 0 };
        if (!confirmWarning || _pendingOwnerKey is null)
        {
            _pendingOwnerKey = Key("me");
            AddLocal(new ChatItem(ChatItemKind.Message, _pendingOwnerKey) { FromOwner = true, Text = shown, At = Now(), Footer = "private", Attachments = attachments ?? Array.Empty<ChatAttachment>() });
        }
        Sending = true;
        Raise();
        try
        {
            var effectiveBrain = !string.IsNullOrWhiteSpace(brainOverride) ? brainOverride : ChiefBrain;
            ChatReply reply;
            try
            {
                reply = await _api.ChatAsync(_token(), ChiefSession, text, effectiveBrain, confirmWarning, privateMode: true,
                    reasoningLevel: ChiefReasoningOverride, fastMode: ChiefFastModeOverride, attachments: attachments);
            }
            catch (ApiException e) when (hasAttachments && e.HttpCode is 400 or 415 or 422)
            {
                var fallback = AttachmentRules.BuildTextFallback(text, attachments!);
                reply = await _api.ChatAsync(_token(), ChiefSession, fallback, effectiveBrain, confirmWarning, privateMode: true,
                    reasoningLevel: ChiefReasoningOverride, fastMode: ChiefFastModeOverride);
            }
            if (!reply.Private)
            {
                // A service older than private mode ignores the flag: say so plainly, and let the lines give way to
                // the server's record (it was kept) instead of pretending it was private.
                for (var i = 0; i < _chiefLocal.Count; i++)
                    if (_chiefLocal[i].Item.Key == _pendingOwnerKey)
                        _chiefLocal[i] = _chiefLocal[i] with { Item = _chiefLocal[i].Item with { Footer = "" } };
                Note("Not private: this service is older than private mode, so that message went out as an ordinary turn — "
                     + "with the chief's instructions and the conversation — and it was kept. Restart the service on the new version to use private mode.");
            }
            await FinishTurnAsync(reply, ran);
        }
        catch (ApiException e) when (e.NeedsConfirmation)
        {
            throw new NeedsConfirmationException(string.IsNullOrEmpty(e.Warning) ? e.Message : e.Warning);
        }
        catch (ApiException e)
        {
            _pendingOwnerKey = null;
            Note("Not answered — " + e.Message);
            throw;
        }
        finally
        {
            Sending = false;
            Raise();
        }
    }

    /// <summary>
    /// A message typed in the private tab — its own place, not a toggle on the chief's chat. Always private
    /// (no @tag, no /task hand-over), kept in <see cref="PrivateItems"/> only, never in <see cref="ChiefItems"/>
    /// or on disk. <see cref="ClosePrivateTab"/> is the only thing that clears it.
    /// </summary>
    public async Task SendPrivateTabAsync(string typed, bool confirmWarning = false,
        IReadOnlyList<ChatAttachment>? attachments = null, string? brainOverride = null)
    {
        var hasAttachments = attachments is { Count: > 0 };
        var raw = (typed ?? "").Trim();
        if ((raw.Length == 0 && !hasAttachments) || SendingPrivate) return;
        var shown = hasAttachments ? AttachmentRules.FormatOutgoingSummary(raw, attachments) : raw;
        var text = raw.Length == 0 ? "Please look at the attached file(s)." : (Expand(raw, privateTab: true) ?? "");
        if (raw.Length > 0 && text.Length == 0) return;
        var ran = (raw.Length == 0 || text == raw) ? "" : $"ran /{SlashCommands.NameIn(raw)}";
        if (!confirmWarning || _pendingPrivateKey is null)
        {
            _pendingPrivateKey = Key("pv");
            _privateLocal.Add(new LocalLine(new ChatItem(ChatItemKind.Message, _pendingPrivateKey)
                { FromOwner = true, Text = shown, At = Now(), Footer = "private", Attachments = attachments ?? Array.Empty<ChatAttachment>() }, 0));
            Raise();
        }
        SendingPrivate = true;
        Raise();
        try
        {
            var effectiveBrain = !string.IsNullOrWhiteSpace(brainOverride) ? brainOverride : ChiefBrain;
            ChatReply reply;
            try
            {
                reply = await _api.ChatAsync(_token(), ChiefSession, text, effectiveBrain, confirmWarning, privateMode: true,
                    reasoningLevel: ChiefReasoningOverride, fastMode: ChiefFastModeOverride, attachments: attachments);
            }
            catch (ApiException e) when (hasAttachments && e.HttpCode is 400 or 415 or 422)
            {
                var fallback = AttachmentRules.BuildTextFallback(text, attachments!);
                reply = await _api.ChatAsync(_token(), ChiefSession, fallback, effectiveBrain, confirmWarning, privateMode: true,
                    reasoningLevel: ChiefReasoningOverride, fastMode: ChiefFastModeOverride);
            }
            var mine = _pendingPrivateKey;
            _pendingPrivateKey = null;
            if (!reply.Private)
            {
                // Same honesty check as the chief's chat: never let a kept exchange sit here looking private.
                for (var i = 0; i < _privateLocal.Count; i++)
                    if (_privateLocal[i].Item.Key == mine)
                        _privateLocal[i] = _privateLocal[i] with { Item = _privateLocal[i].Item with { Footer = "" } };
                _privateLocal.Add(new LocalLine(new ChatItem(ChatItemKind.Note, Key("pv"))
                {
                    Text = "Not private: this service is older than private mode, so that message went out as an ordinary turn — "
                         + "with the chief's instructions and the conversation — and it was kept. Restart the service on the new version to use private mode.",
                }, 0));
            }
            var footer = ReplyFooter(reply, ran);
            SessionTokens = reply.Counter.Session.TotalTokens;
            LastTurnTokens = reply.Counter.Turn.TotalTokens;
            _privateLocal.Add(new LocalLine(new ChatItem(ChatItemKind.Message, Key("pv"))
            {
                Text = string.IsNullOrEmpty(reply.Text) ? "(no text)" : reply.Text, At = Now(), Footer = footer, Speaker = "TolkienAI",
            }, 0));
        }
        catch (ApiException e) when (e.NeedsConfirmation)
        {
            throw new NeedsConfirmationException(string.IsNullOrEmpty(e.Warning) ? e.Message : e.Warning);
        }
        catch (ApiException e)
        {
            _pendingPrivateKey = null;
            _privateLocal.Add(new LocalLine(new ChatItem(ChatItemKind.Note, Key("pv")) { Text = "Not answered — " + e.Message }, 0));
            throw;
        }
        finally
        {
            SendingPrivate = false;
            Raise();
        }
    }

    /// <summary>Closing the private tab: wipe its transcript. There is nothing to tell the service — it kept nothing either.</summary>
    public void ClosePrivateTab()
    {
        _privateLocal.Clear();
        _pendingPrivateKey = null;
        Raise();
    }

    private static string Now() => DateTimeOffset.Now.ToString("yyyy-MM-dd'T'HH:mm:sszzz", System.Globalization.CultureInfo.InvariantCulture);

    private static string ReplyFooter(ChatReply reply, string ran)
    {
        var lines = new List<string>();
        if (reply.Private) lines.Add("private — this exchange was not kept; the brain saw this message alone");
        if (ran.Length > 0) lines.Add(ran);
        if (!string.IsNullOrEmpty(reply.Status) && reply.Status != "complete") lines.Add("status: " + reply.Status);
        if (!string.IsNullOrEmpty(reply.Note)) lines.Add(reply.Note!);
        foreach (var tool in reply.ToolsUsed) lines.Add($"{(tool.Tool.Length == 0 ? "tool" : tool.Tool)} · {tool.Status} · {tool.Action}");
        if (!string.IsNullOrEmpty(reply.SwitchedTo)) lines.Add("switched to: " + reply.SwitchedTo);
        if (reply.Reminder is { Text.Length: > 0 } r)
            lines.Add("reminder: " + r.Text + (r.SwitchOptions.Count > 0 ? $" (switch to: {string.Join(", ", r.SwitchOptions)})" : ""));
        lines.Add(reply.Task is not null
            ? $"handed to {reply.Bot?.Name ?? reply.Task.BotName} · no brain called"
            : $"{reply.Brain} · {reply.Counter.Turn.TotalTokens:N0} tokens this turn · {reply.Counter.Session.TotalTokens:N0} in session");
        return string.Join("\n", lines);
    }

    private async Task FinishTurnAsync(ChatReply reply, string ran = "")
    {
        var footer = ReplyFooter(reply, ran);
        if (reply.Task is not null) _awaited.Add(reply.Task.Id);
        SessionTokens = reply.Counter.Session.TotalTokens;
        LastTurnTokens = reply.Counter.Turn.TotalTokens;
        SessionTurns++;
        // The owner's own line was added before the turn id was known: tie both lines to the turn now,
        // so they give way to the server's record once the history carries it.
        var mine = _pendingOwnerKey;
        _pendingOwnerKey = null;
        for (var i = 0; i < _chiefLocal.Count; i++)
            if (_chiefLocal[i].Item.Key == mine) _chiefLocal[i] = _chiefLocal[i] with { TurnId = reply.TurnId };
        // A private turn is never in the server's history, so its lines carry no turn id and stay here.
        _chiefLocal.Add(new LocalLine(new ChatItem(ChatItemKind.Message, Key("r"))
        {
            Text = string.IsNullOrEmpty(reply.Text) ? "(no text)" : reply.Text, At = Now(), Footer = footer, Speaker = "TolkienAI",
        }, ChiefHistory.Count, reply.Private ? "" : reply.TurnId));
        if (reply.Private)
            for (var i = 0; i < _chiefLocal.Count; i++)
                if (_chiefLocal[i].Item.Key == mine) _chiefLocal[i] = _chiefLocal[i] with { TurnId = "" };
        _footers[reply.TurnId] = footer;
        _browserActivity.AddRange(BrowserActivityParser.Parse(reply.ToolsUsed));
        if (_browserActivity.Count > MaxBrowserActivity) _browserActivity.RemoveRange(0, _browserActivity.Count - MaxBrowserActivity);
        // The server's record now holds this turn (and any approval asked during it, in its place).
        try { await RefreshApprovalsAsync(); } catch (ApiException) { }
        try { await LoadChiefHistoryAsync(); } catch (ApiException) { }
    }

    /// <summary>Tokens and turns of the chief's conversation, as the last reply reported them.</summary>
    public long SessionTokens { get; private set; }
    /// <summary>Replies seen in this run of the app.</summary>
    public int SessionTurns { get; private set; }
    /// <summary>Turns the service had counted for this conversation when the app started.</summary>
    public long SessionTurnsKnown { get; private set; }
    public long LastTurnTokens { get; private set; }

    /// <summary>One task per bot, each a thread of its own; every report comes back to the chief's chat.</summary>
    private async Task FanOutAsync(string typed, string body, IReadOnlyList<Bot> bots, string whom, bool confirmWarning,
        IReadOnlyList<ChatAttachment>? attachments = null)
    {
        var hasAttachments = attachments is { Count: > 0 };
        if (body.Length == 0 && !hasAttachments) return;
        if (bots.Count == 0)
        {
            Note($"Not sent — there are no bots in {whom} yet. Make one with + New.");
            return;
        }
        AddLocal(new ChatItem(ChatItemKind.Message, Key("me")) { FromOwner = true, Text = typed, At = Now(), Attachments = attachments ?? Array.Empty<ChatAttachment>() });
        var said = new List<string>();
        foreach (var bot in bots)
        {
            try
            {
                var taskBody = body.Length == 0 ? "Please look at the attached file(s)." : body;
                var sent = await _api.AssignTaskAsync(_token(), bot.Id, taskBody, sessionId: ChiefSession,
                    confirmWarning: confirmWarning, attachments: attachments);
                _awaited.Add(sent.Task.Id);
                said.Add(sent.Chief);
            }
            catch (ApiException e)
            {
                said.Add(e.NeedsConfirmation
                    ? $"{bot.Name}: not sent — its brain needs your confirmation; send it to {bot.Name} alone to see the warning."
                    : $"{bot.Name}: not sent — {e.Message}");
            }
        }
        AddLocal(new ChatItem(ChatItemKind.Message, Key("r"))
        {
            Text = string.Join("\n", said), At = Now(), Speaker = "TolkienAI",
            Footer = $"sent to {whom} · {bots.Count} bot(s) · no brain called yet",
        });
        try { await RefreshTeamAsync(); } catch (ApiException) { }
    }

    /// <summary>
    /// A message typed in a bot's chat: a task for that bot, continuing the open thread (or starting one).
    /// Returns what the chief said. Throws <see cref="NeedsConfirmationException"/> for an unconfirmed abliterated brain.
    /// </summary>
    public Task<TaskAssigned?> SendToBotAsync(string typed, bool confirmWarning = false,
        IReadOnlyList<ChatAttachment>? attachments = null)
    {
        var hasAttachments = attachments is { Count: > 0 };
        var shown = (typed ?? "").Trim();
        if (OpenBot is not { } open || (shown.Length == 0 && !hasAttachments)) return Task.FromResult<TaskAssigned?>(null);
        if (shown.Length > 0 && SlashCommands.Unknown(shown, Commands) is { } name)
            throw new ApiException(0, "not_sent", $"There is no /{name} command, so nothing was sent. "
                + (Commands.Count == 0 ? "Make one under Custom commands in a bot's panel." : "Yours: " + string.Join(", ", Commands.Select(c => "/" + c.Name)) + ".")
                + " To send text that starts with /, begin it with //.");
        var text = shown.Length == 0
            ? "Please look at the attached file(s)."
            : (SlashCommands.Match(shown, Commands)?.Text ?? SlashCommands.Literal(shown));
        var thread = OpenThreadId == NewThread ? null : OpenThreadId;
        return AssignAsync(open.Bot.Id, text, thread, false, confirmWarning, attachments)!;
    }

    /// <summary>"+ New → task": for one bot, or (null) for whichever bot the chief picks by role match.</summary>
    public async Task<TaskAssigned> NewTaskAsync(string? botId, string text, bool confirmWarning = false) =>
        (await AssignAsync(botId ?? "chief", text.Trim(), null, botId is null, confirmWarning))!;

    public bool IsBotPaused(string botId)
    {
        if (string.IsNullOrWhiteSpace(botId)) return false;
        if (_localPausedBots.Contains(botId)) return true;
        return Bot(botId)?.IsPaused == true;
    }

    public async Task<BotPauseResult> SetBotPausedAsync(string botId, bool paused)
    {
        var res = await _api.SetBotPausedAsync(_token(), botId, paused);
        if (paused) _localPausedBots.Add(botId);
        else _localPausedBots.Remove(botId);
        if (res.SupportedByService)
        {
            try { await RefreshTeamAsync(); } catch (ApiException) { }
            // Keep local override cleared once service confirms state
            if (Bot(botId)?.IsPaused == paused) _localPausedBots.Remove(botId);
        }
        Raise();
        return res;
    }

    private async Task<TaskAssigned?> AssignAsync(string botId, string text, string? thread, bool delegateToChief, bool confirmWarning,
        IReadOnlyList<ChatAttachment>? attachments = null)
    {
        if (!delegateToChief && IsBotPaused(botId))
        {
            var who = Bot(botId)?.Name ?? botId;
            throw new ApiException(0, "bot_paused", $"{who} is paused — resume it before sending new tasks.");
        }
        var hasAttachments = attachments is { Count: > 0 };
        TaskAssigned sent;
        try
        {
            sent = await _api.AssignTaskAsync(_token(), botId, text, thread: thread, delegateToChief: delegateToChief,
                confirmWarning: confirmWarning, reasoningLevel: ActiveThreadReasoningOverride, fastMode: ActiveThreadFastModeOverride,
                attachments: attachments);
        }
        catch (ApiException e) when (hasAttachments && e.HttpCode is 400 or 415 or 422)
        {
            var fallback = AttachmentRules.BuildTextFallback(text, attachments!);
            sent = await _api.AssignTaskAsync(_token(), botId, fallback, thread: thread, delegateToChief: delegateToChief,
                confirmWarning: confirmWarning, reasoningLevel: ActiveThreadReasoningOverride, fastMode: ActiveThreadFastModeOverride);
        }
        catch (ApiException e) when (e.NeedsConfirmation)
        {
            throw new NeedsConfirmationException(string.IsNullOrEmpty(e.Warning) ? e.Message : e.Warning);
        }
        // Show the bot the task went to (the chief may have picked another), in the task's thread.
        var detail = await _api.BotAsync(_token(), sent.Task.Bot);
        if (OpenThreadId != sent.Task.Thread) ThreadHistory = Array.Empty<HistoryMessage>();
        OpenBot = detail;
        _botTasks[detail.Bot.Id] = detail.Tasks;
        OpenThreadId = sent.Task.Thread;
        Raise();
        try { await RefreshTeamAsync(); } catch (ApiException) { }
        return sent;
    }

    // ---- bots ----

    public async Task<Bot> CreateBotAsync(BotFields fields)
    {
        var bot = await _api.CreateBotAsync(_token(), fields);
        await RefreshTeamAsync();
        return bot;
    }

    public async Task<Bot> EditBotAsync(string id, BotFields changes)
    {
        var bot = await _api.EditBotAsync(_token(), id, changes);
        await RefreshTeamAsync();
        if (OpenBot?.Bot.Id == id) await RefreshOpenBotAsync();
        return bot;
    }

    /// <summary>Delete a bot for good. The caller confirms with the owner first — see MainWindow.Menus.cs.</summary>
    public async Task DeleteBotAsync(string id)
    {
        await _api.DeleteBotAsync(_token(), id);
        if (OpenBot?.Bot.Id == id) CloseBot();
        await RefreshTeamAsync();
    }

    // ---- approvals ----

    /// <summary>The owner's click. One yes is for one exact action, once; the server's record is read back after.</summary>
    public async Task<Decision> DecideAsync(string id, bool approve)
    {
        try
        {
            return await _api.DecideAsync(_token(), id, approve);
        }
        finally
        {
            try { await RefreshTeamAsync(forceApprovals: true); } catch (ApiException) { }
            try { await RefreshOpenBotAsync(); } catch (ApiException) { }
        }
    }

    // ---- live work & stop controls (Workstream 6) ----

    /// <summary>Tasks last polled for one bot via GET /api/v1/bots/&lt;id&gt;.</summary>
    public IReadOnlyList<CrewTask> TasksFor(string botId)
    {
        if (OpenBot is { } open && string.Equals(open.Bot.Id, botId, StringComparison.OrdinalIgnoreCase))
            return open.Tasks;
        return _botTasks.TryGetValue(botId, out var tasks) ? tasks : Array.Empty<CrewTask>();
    }

    /// <summary>Always-visible live snapshots for every bot on the team, ordered active/stuck first.</summary>
    public List<LiveBotSnapshot> LiveSnapshots(DateTimeOffset? now = null)
    {
        var clock = now ?? DateTimeOffset.Now;
        var snaps = Bots.Select(b => {
            var (streamed, mode, _) = _progressStream.SnapshotFor(b.Id);
            return LiveWork.ForBot(b, TasksFor(b.Id), clock, chiefBusy: b.IsChief && Sending, streamedSteps: streamed, sourceMode: mode);
        }).ToList();
        return LiveWork.OrderForView(snaps);
    }

    /// <summary>Snapshot for a single bot (used by pop-out live output windows and sidebar rows).</summary>
    public LiveBotSnapshot? LiveSnapshotFor(string botId, DateTimeOffset? now = null)
    {
        var bot = Bot(botId);
        if (bot is null) return null;
        var (streamed, mode, _) = _progressStream.SnapshotFor(bot.Id);
        return LiveWork.ForBot(bot, TasksFor(bot.Id), now ?? DateTimeOffset.Now, chiefBusy: bot.IsChief && Sending, streamedSteps: streamed, sourceMode: mode);
    }

    /// <summary>Poll GET /api/v1/bots/&lt;id&gt; for one bot so its task status, started_at, updated_at, and progress stay fresh.</summary>
    public async Task<BotDetail?> RefreshBotTasksAsync(string botId)
    {
        var detail = await _api.BotAsync(_token(), botId);
        _botTasks[detail.Bot.Id] = detail.Tasks;
        if (OpenBot is { } open && string.Equals(open.Bot.Id, detail.Bot.Id, StringComparison.OrdinalIgnoreCase))
            OpenBot = detail;
        Raise();
        return detail;
    }

    /// <summary>
    /// Poll GET /api/v1/bots/&lt;id&gt; for active bots (plus any popped-out bot ids, or all non-chief bots when Live work is open).
    /// Uses the existing bot detail endpoint — never invents a new endpoint.
    /// </summary>
    public async Task RefreshLiveWorkAsync(IEnumerable<string>? extraBotIds = null, bool allBots = false)
    {
        var extras = extraBotIds is null
            ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(extraBotIds, StringComparer.OrdinalIgnoreCase);
        var targets = Bots.Where(b => !b.IsChief && (allBots || b.Status != "idle" || extras.Contains(b.Id))).ToList();
        var updated = false;
        foreach (var bot in targets)
        {
            try
            {
                var detail = await _api.BotAsync(_token(), bot.Id);
                _botTasks[detail.Bot.Id] = detail.Tasks;
                if (OpenBot is { } open && string.Equals(open.Bot.Id, detail.Bot.Id, StringComparison.OrdinalIgnoreCase))
                    OpenBot = detail;
                updated = true;
            }
            catch (ApiException) { /* best effort per bot so one error never blinds the rest */ }
        }
        if (updated) Raise();
    }

    /// <summary>
    /// Stop one bot's open work: denies any waiting approval for it (live today) and tries POST /api/v1/tasks/{id}/cancel
    /// (reports honestly if the service does not expose HTTP task-cancel yet).
    /// </summary>
    public async Task<StopOutcome> StopBotAsync(string botId)
    {
        var denied = 0;
        var cancelled = 0;
        var unstoppable = 0;
        var missing = false;
        var bot = Bot(botId);
        var name = bot?.Name ?? botId;

        if (!string.Equals(botId, "chief", StringComparison.OrdinalIgnoreCase))
        {
            try { await RefreshBotTasksAsync(botId); } catch (ApiException) { }
        }

        var pendingForBot = Review.Where(a => a.IsPending && string.Equals(a.BotId, botId, StringComparison.OrdinalIgnoreCase)).ToList();
        foreach (var approval in pendingForBot)
        {
            try
            {
                await _api.DecideAsync(_token(), approval.Id, approve: false, note: $"Stopped {name} from Live work.");
                denied++;
            }
            catch (ApiException) { }
        }

        var openTasks = TasksFor(botId).Where(t => t.IsOpen).ToList();
        foreach (var task in openTasks)
        {
            if (task.Status == "waiting-review" && denied > 0) continue;
            try
            {
                await _api.CancelTaskAsync(_token(), task.Id);
                cancelled++;
            }
            catch (ApiException e) when (e.IsMissingEndpoint())
            {
                missing = true;
                unstoppable++;
            }
            catch (ApiException)
            {
                unstoppable++;
            }
        }

        try { await RefreshTeamAsync(forceApprovals: true); } catch (ApiException) { }
        if (!string.Equals(botId, "chief", StringComparison.OrdinalIgnoreCase))
        {
            try { await RefreshBotTasksAsync(botId); } catch (ApiException) { }
        }

        var parts = new List<string>();
        if (cancelled > 0) parts.Add($"cancelled {cancelled} task(s)");
        if (denied > 0) parts.Add($"denied {denied} waiting approval(s)");
        if (unstoppable > 0)
            parts.Add(missing
                ? $"{unstoppable} running task(s) cannot be cancelled over HTTP on this service yet (they finish their current step)"
                : $"{unstoppable} running task(s) could not be cancelled mid-step");
        if (parts.Count == 0) parts.Add($"no active tasks found for {name}");
        return new StopOutcome(0, denied, cancelled, unstoppable, missing, $"{name}: " + string.Join("; ", parts) + ".");
    }

    /// <summary>
    /// STOP ALL: runs the live /stop command to halt background jobs, denies pending waiting approvals,
    /// and attempts task cancellation for open crew tasks — reporting honestly what stopped vs what is finishing.
    /// </summary>
    public async Task<StopOutcome> StopAllAsync()
    {
        var stoppedBg = 0;
        var denied = 0;
        var cancelled = 0;
        var unstoppable = 0;
        var missing = false;
        string? stopReplyText = null;

        try
        {
            var reply = await _api.StopBackgroundAsync(_token(), ChiefSession);
            stopReplyText = reply.Text;
            if (!string.IsNullOrWhiteSpace(reply.Text))
            {
                var m = System.Text.RegularExpressions.Regex.Match(reply.Text, @"Stopped\s+(\d+)\s+background", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (m.Success && int.TryParse(m.Groups[1].Value, out var n)) stoppedBg = n;
            }
        }
        catch (ApiException) { }

        await RefreshLiveWorkAsync(allBots: true);

        foreach (var approval in Review.Where(a => a.IsPending).ToList())
        {
            try
            {
                await _api.DecideAsync(_token(), approval.Id, approve: false, note: "Stopped by STOP ALL.");
                denied++;
            }
            catch (ApiException) { }
        }

        foreach (var bot in Bots.Where(b => !b.IsChief))
        {
            foreach (var task in TasksFor(bot.Id).Where(t => t.IsOpen))
            {
                if (task.Status == "waiting-review" && denied > 0) continue;
                try
                {
                    await _api.CancelTaskAsync(_token(), task.Id);
                    cancelled++;
                }
                catch (ApiException e) when (e.IsMissingEndpoint())
                {
                    missing = true;
                    unstoppable++;
                }
                catch (ApiException)
                {
                    unstoppable++;
                }
            }
        }

        try { await RefreshTeamAsync(forceApprovals: true); } catch (ApiException) { }
        await RefreshLiveWorkAsync(allBots: true);

        var parts = new List<string>();
        if (stoppedBg > 0) parts.Add($"stopped {stoppedBg} background job(s)");
        if (cancelled > 0) parts.Add($"cancelled {cancelled} crew task(s)");
        if (denied > 0) parts.Add($"denied {denied} waiting approval(s)");
        if (unstoppable > 0)
            parts.Add(missing
                ? $"{unstoppable} running crew task(s) finish their current step (this service has no HTTP mid-step cancel yet)"
                : $"{unstoppable} running crew task(s) could not be cancelled mid-step");
        var summary = parts.Count > 0
            ? "STOP ALL: " + string.Join("; ", parts) + "."
            : !string.IsNullOrWhiteSpace(stopReplyText) ? $"STOP ALL: {stopReplyText}" : "STOP ALL: no active work was running.";
        return new StopOutcome(stoppedBg, denied, cancelled, unstoppable, missing, summary);
    }
}
