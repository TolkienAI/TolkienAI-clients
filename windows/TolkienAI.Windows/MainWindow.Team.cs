using System.Windows;
using System.Windows.Controls;
using TolkienAI.Client;

namespace TolkienAI.Windows;

// The team: the sidebar inbox (bots grouped the owner's way), a bot's threads, the team map,
// the "To review" pill and "+ New". Every call to the service goes through the CrewSession.
public partial class MainWindow
{
    private string _newPick = "";                // the template the new bot starts with
    /// <summary>The Threads page shows the open list unless this is set; reset whenever a different bot's page opens.</summary>
    private bool _showClosedThreads;

    // ----- sidebar: the inbox is the team list, the chief first -----

    private void OnSearch(object sender, TextChangedEventArgs e)
    {
        if (BotGroups is null) return; // still loading the XAML
        RenderSidebar();
    }

    private void RenderSidebar()
    {
        if (_crew is null) return;
        var shown = Departments.Search(_crew.Bots, Search.Text);
        var cards = Team.Cards(shown).ToDictionary(c => c.Id);
        var openId = _view == View.Chief ? "chief" : _view is View.Threads or View.Thread ? _crew.OpenBot?.Bot.Id : null;
        BotGroups.ItemsSource = Departments.Of(shown).Select(d => new GroupRow
        {
            Title = d.Title.ToUpperInvariant(),
            Bots = d.Bots.Select(b => new BotRow(cards[b.Id], b.Id == openId, AvatarsFor.Bot(b), _crew.LiveSnapshotFor(b.Id), _crew.IsBotPaused(b.Id)) { Face = AvatarsFor.State(b) }).ToList(),
        }).ToList();
        NoBotMatch.Visibility = shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        var note = !_crew.Loaded ? ""
            : !_crew.CrewAvailable ? "This service is older than 0.5.0, so it has no crew yet. You can talk to the chief as before."
            : _crew.Bots.All(b => b.IsChief) ? "No bots yet — TolkienAI ships with none built in. Choose New to make your first one."
            : "";
        TeamNote.Text = note;
        TeamNote.Visibility = note.Length > 0 && Search.Text.Trim().Length == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Click a bot (in the inbox or on the team map): the chief opens its chat, any other bot its threads.</summary>
    private async void OnBotClick(object sender, RoutedEventArgs e)
    {
        var id = (sender as FrameworkElement)?.DataContext switch { BotRow row => row.Id, MapBot bot => bot.Id, _ => null };
        if (id is not null) await OpenBotAsync(id);
    }

    private int _openBotSeq;

    private async Task OpenBotAsync(string id)
    {
        if (_crew is null) return;
        var seq = ++_openBotSeq;
        ClearError();
        _showClosedThreads = false;
        if (_crew.Bot(id)?.IsChief == true)
        {
            Go(View.Chief);
            Draft.Focus();
            if (DetailPanel.Visibility == Visibility.Visible) await ShowPanelAsync("chief");
            return;
        }
        try
        {
            await _crew.OpenBotAsync(id);
            if (seq != _openBotSeq) return;
            await OpenLatestOrNewThreadAsync();
            if (seq != _openBotSeq) return;
            if (DetailPanel.Visibility == Visibility.Visible) RenderPanel(refill: true);
        }
        catch (Exception ex) { ShowError(ex); }
    }

    /// <summary>Chat-first: a bot's page is its chat, not a list to pick from first. Lands in whichever open
    /// thread last had activity, or starts one if it has none. "Back to threads" still reaches the list.</summary>
    private async Task OpenLatestOrNewThreadAsync()
    {
        if (_crew?.OpenBot is not { } open) return;
        var latest = open.Threads.OrderByDescending(t => Times.Epoch(t.UpdatedAt ?? t.CreatedAt)).FirstOrDefault();
        if (latest is null) { StartNewThread(); return; }
        await OpenThreadAsync(latest.Id);
    }

    // ----- a bot's page: its threads -----

    private void RenderThreads()
    {
        if (_crew?.OpenBot is not { } open) return;
        var bot = open.Bot;
        ThreadsAvatar.Source = AvatarsFor.Bot(bot);
        ThreadsTitle.Text = bot.Name;
        ThreadsSubtitle.Text = $"{(bot.Role.Length == 0 ? "bot" : bot.Role)} · {Transcript.StatusWord(bot.Status)}";
        ThreadsClosedToggle.Content = _showClosedThreads ? "Back to open" : "Closed";
        NewThreadButton.Visibility = _showClosedThreads ? Visibility.Collapsed : Visibility.Visible;
        if (_showClosedThreads)
        {
            var closed = _crew.ClosedThreads;
            ThreadsLine.Text = (closed.Count == 0 ? "Nothing closed." : $"{closed.Count} closed") + " · click one to reopen it";
            ThreadList.ItemsSource = closed.Select(s => new ThreadRow(s)).ToList();
            ThreadsEmpty.Visibility = closed.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            ThreadsEmptyText.Text = "Nothing here yet. Right-click a thread and choose Close, and it lands here, ready to reopen.";
        }
        else
        {
            ThreadsLine.Text = $"{open.Threads.Count} of {_prefs.MaxOpenThreads} threads open · {bot.Tasks.Done} done"
                               + (bot.Tasks.Failed > 0 ? $" · {bot.Tasks.Failed} failed" : "") + " · click a thread to open the chat";
            ThreadList.ItemsSource = open.Threads.Select(t => new ThreadRow(t)).ToList();
            ThreadsEmpty.Visibility = open.Threads.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            ThreadsEmptyText.Text = $"Give {bot.Name} its first task with New thread. Each task starts a thread; you can keep talking in it afterwards.";
        }
    }

    /// <summary>Open ↔ Closed for the bot whose page is on screen.</summary>
    private async void OnToggleClosedThreads(object sender, RoutedEventArgs e)
    {
        if (_crew is null) return;
        ClearError();
        _showClosedThreads = !_showClosedThreads;
        if (_showClosedThreads)
        {
            try { await _crew.RefreshClosedThreadsAsync(); }
            catch (ApiException ex) when (ex.IsMissingEndpoint()) { ShowToast("This service cannot list closed threads yet."); _showClosedThreads = false; }
            catch (Exception ex) { ShowError(ex); _showClosedThreads = false; }
        }
        RenderThreads();
    }

    private async void OnThreadClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ThreadRow row } || _crew is null) return;
        if (row.Closed) { await ReopenAndOpenThreadAsync(row.Id); return; }
        await OpenThreadAsync(row.Id);
    }

    /// <summary>A click on a Closed row: reopen it, then go straight into its chat — the point of the Closed view.</summary>
    private async Task ReopenAndOpenThreadAsync(string threadId)
    {
        if (_crew is null) return;
        ClearError();
        try
        {
            await _crew.ReopenThreadAsync(threadId);
            _showClosedThreads = false;
            RenderThreads();
            await OpenThreadAsync(threadId);
        }
        catch (ApiException ex) when (ex.IsMissingEndpoint()) { ShowToast("This service cannot reopen threads yet."); }
        catch (Exception ex) { ShowError(ex); }
    }

    private async Task OpenThreadAsync(string threadId, string? botId = null)
    {
        if (_crew is null) return;
        ClearError();
        try
        {
            if (botId is not null && _crew.OpenBot?.Bot.Id != botId) await _crew.OpenBotAsync(botId);
            await _crew.OpenThreadAsync(threadId);
            Go(View.Thread);
            Draft.Focus();
        }
        catch (Exception ex) { ShowError(ex); }
    }

    private async void OnNewThread(object sender, RoutedEventArgs e) => await StartNewThreadAsync();

    private void StartNewThread() => _ = StartNewThreadAsync();

    /// <summary>Checks the open-threads cap before starting a thread or assigning a task.
    /// Never a hard "no": offers to open that bot's threads to close one, or jump to Settings to raise the limit.</summary>
    private async Task<bool> CheckThreadCapAsync(Bot bot, int openThreadsCount)
    {
        if (openThreadsCount < _prefs.MaxOpenThreads) return true;
        var openThreads = await AskAsync(
            $"{bot.Name} is at its {openThreadsCount}-thread limit",
            $"{bot.Name} already has {openThreadsCount} open threads (your current limit is {_prefs.MaxOpenThreads}). Close an old thread first, or raise the limit in Settings.",
            "Open threads to close one",
            "Raise limit in Settings");
        if (openThreads)
        {
            if (_crew?.OpenBot?.Bot.Id != bot.Id) await OpenBotAsync(bot.Id);
            else Go(View.Threads);
        }
        else
        {
            await OpenSettingsAsync(bot.Id);
        }
        return false;
    }

    /// <summary>The one place a thread is started client-side: enforces the open-threads cap (Settings) first.
    /// CrewSession.StartThread only flips local state — the thread itself is made server-side by the first
    /// message or task sent in it.</summary>
    private async Task StartNewThreadAsync()
    {
        if (_crew?.OpenBot is not { } open) return;
        if (!await CheckThreadCapAsync(open.Bot, open.Threads.Count)) return;
        _crew.StartThread();
        Go(View.Thread);
        Draft.Focus();
    }

    private void OnBackToThreads(object sender, RoutedEventArgs e)
    {
        if (_crew is null) return;
        _openBotSeq++;
        _crew.CloseThread();
        Go(View.Threads);
    }

    // ----- team map: department cards holding bot cards -----

    private void RenderTeamMap()
    {
        if (_crew is null) return;
        var chief = _crew.Chief;
        MapChiefAvatar.Source = AvatarsFor.Bot(chief);
        if (MapChiefName is not null) MapChiefName.Text = chief?.Name is { Length: > 0 } chiefName ? chiefName : "TolkienAI";
        if (MapChiefRole is not null) MapChiefRole.Text = chief?.Role is { Length: > 0 } chiefRole ? chiefRole : "Chief · runs your team";
        MapChiefModel.Text = string.IsNullOrEmpty(chief?.BrainEffective) ? "default LLM (brain)" : chief!.BrainEffective!;
        var cards = _crew.Departments
            .Where(d => d.Bots.Any(b => !b.IsChief) || d.Group.Length > 0)
            .Select(d =>
            {
                var bots = d.Bots.Where(b => !b.IsChief).ToList();
                return new DeptCard
                {
                    Title = d.Title, Group = d.Group, Count = $"{bots.Count} bot{(bots.Count == 1 ? "" : "s")}",
                    // Hub-and-spoke: every card reports straight to the chief, never to another card — so this
                    // never names a group (that reads as a chain) and it is never empty (that reads as nothing).
                    Spoke = "direct from the chief",
                    Bots = bots.Select(b => new MapBot(b)).ToList(),
                };
            }).ToList();
        MapDepartments.ItemsSource = cards;
        MapEmpty.Visibility = cards.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void OnMapChief(object sender, RoutedEventArgs e) => await OpenBotAsync("chief");

    private void OnAddBot(object sender, RoutedEventArgs e) => OpenNewBot("");

    private void OnAddToGroup(object sender, RoutedEventArgs e) =>
        OpenNewBot((sender as FrameworkElement)?.DataContext is DeptCard dept ? dept.Group : "");

    // ----- "To review": pending approvals across the team -----

    private void RenderReview()
    {
        if (_crew is null) return;
        var n = _crew.ReviewCount;
        ReviewCountText.Text = n.ToString();
        var hot = n > 0;
        ReviewCountText.Foreground = (System.Windows.Media.Brush)FindResource(hot ? "OnAccent" : "TextDim");
        ReviewBadge.Background = (System.Windows.Media.Brush)FindResource(hot ? "Warn" : "Bg");
        ReviewLabel.Foreground = (System.Windows.Media.Brush)FindResource(hot ? "Warn" : "Text");
        ReviewIcon.Stroke = (System.Windows.Media.Brush)FindResource(hot ? "Warn" : "TextDim");
        ReviewButton.BorderBrush = hot ? (System.Windows.Media.Brush)FindResource("Warn") : System.Windows.Media.Brushes.Transparent;
        if (ReviewOverlay.Visibility == Visibility.Visible) FillReview();
    }

    private void FillReview()
    {
        if (_crew is null) return;
        var waiting = _crew.Review;
        ReviewTitle.Text = waiting.Count == 0 ? "To review" : $"To review · {waiting.Count} waiting";
        ReviewEmpty.Visibility = waiting.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        // Keep the cards that are still there, so a countdown or a click in progress is not disturbed.
        var current = (ReviewList.ItemsSource as IEnumerable<ApprovalCard>)?.ToDictionary(c => c.Id) ?? new Dictionary<string, ApprovalCard>();
        ReviewList.ItemsSource = waiting.Select(a =>
        {
            if (current.TryGetValue(a.Id, out var same)) return same;
            var who = (a.BotName.Length > 0 ? a.BotName : a.BotIsChief || a.BotId.Length == 0 ? "TolkienAI" : a.BotId) + " asks"
                      + (string.IsNullOrEmpty(a.Task?.Title) ? "" : $" — for: {a.Task!.Title}");
            return Card(a, who);
        }).ToList();
    }

    private async void OnReviewOpen(object sender, RoutedEventArgs e)
    {
        ReviewOverlay.Visibility = Visibility.Visible;
        FillReview();
        if (_crew is null) return;
        try { await _crew.RefreshTeamAsync(); } catch (ApiException) { }
    }

    private void OnReviewClose(object sender, RoutedEventArgs e)
    {
        ReviewOverlay.Visibility = Visibility.Collapsed;
        ReviewList.ItemsSource = null;
    }

    private async void OnReviewOpenChat(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ApprovalCard card }) return;
        OnReviewClose(sender, e);
        await OpenThreadAsync(card.Session, card.BotId);
    }

    // ----- "+ New": a bot or a task -----

    private void ShowNew(string title, FrameworkElement part)
    {
        NewTitle.Text = title;
        foreach (var p in new FrameworkElement[] { NewChoice, NewBotForm, NewTaskForm, NewFromTemplateForm })
            p.Visibility = ReferenceEquals(p, part) ? Visibility.Visible : Visibility.Collapsed;
        NewOverlay.Visibility = Visibility.Visible;
    }

    private void OnNew(object sender, RoutedEventArgs e) => ShowNew("New", NewChoice);

    private void OnNewClose(object sender, RoutedEventArgs e) => NewOverlay.Visibility = Visibility.Collapsed;

    private void OnNewBotChoice(object sender, RoutedEventArgs e) => OpenNewBot("");

    private void OpenNewBot(string group)
    {
        if (_crew is null) return;
        NewBotName.Clear();
        NewBotRole.Clear();
        NewBotGlyph.Clear();
        NewBotSoul.Text = DefaultSoul.Text;
        NewBotGroup.Text = group;
        NewBotGroups.ItemsSource = Departments.GroupNames(_crew.Bots);
        NewBotError.Visibility = Visibility.Collapsed;
        _newPick = FreshPick();
        NewFromTemplateNote.Text = "";
        NewFromTemplateNote.Visibility = Visibility.Collapsed;
        ResetNewBotAbilities();
        RenderNewBot();
        ShowNew("New bot", NewBotForm);
        NewBotName.Focus();
    }

    /// <summary>A new bot's first template: the one the team wears least (the chief's robot last), so a team never looks copied.</summary>
    private string FreshPick()
    {
        var worn = _crew!.Bots.Where(b => !b.IsChief).Select(b => AvatarTemplates.For(b.Id, false, AvatarsFor.Picks.GetValueOrDefault(b.Id)).Id).ToList();
        return AvatarTemplates.All.Skip(1).Append(AvatarTemplates.All[0]).OrderBy(t => worn.Count(w => w == t.Id)).First().Id;
    }

    private void RenderNewBot()
    {
        if (NewBotTemplates is null || CreateBotButton is null) return; // still loading the XAML
        // The tiles are made once; a pick only moves the gold ring, so the tile under the keyboard keeps its focus.
        if (NewBotTemplates.ItemsSource is not List<TemplateTile> tiles)
            NewBotTemplates.ItemsSource = tiles = AvatarTemplates.All
                .Select(t => new TemplateTile { Id = t.Id, Name = t.Name, Blurb = t.Blurb, Image = AvatarArt.Face(t.Id, AvatarState.Idle) })
                .ToList();
        foreach (var tile in tiles) tile.Selected = tile.Id == _newPick;
        var look = AvatarTemplates.Find(_newPick) ?? AvatarTemplates.All[1];
        var name = NewBotName.Text.Trim();
        var glyph = NewBotGlyph.Text.Trim();
        NewBotLookLine.Text = $"{look.Name} — {look.Blurb} You can change it in its settings.";
        NewBotPreview.Source = AvatarArt.Face(look.Id, AvatarState.Idle)
            ?? Avatars.For(Departments.AvatarPalette[1], glyph.Length > 0 ? glyph : name.Length > 0 ? name[..1].ToUpperInvariant() : "?");
        CreateBotButton.IsEnabled = name.Length > 0 && !_working;
    }

    private void OnNewBotChanged(object sender, TextChangedEventArgs e) => RenderNewBot();

    private void OnNewTemplateTile(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: TemplateTile tile }) return;
        _newPick = tile.Id;
        RenderNewBot();
    }

    private void OnNewGroupPick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: string group }) NewBotGroup.Text = group;
    }

    private static string? Given(string text) => text.Trim().Length == 0 ? null : text.Trim();

    private async void OnCreateBot(object sender, RoutedEventArgs e)
    {
        if (_crew is null || _working || NewBotName.Text.Trim().Length == 0) return;
        _working = true;
        CreateBotButton.IsEnabled = false;
        NewBotError.Visibility = Visibility.Collapsed;
        try
        {
            // A colour from TolkienAI's palette goes with it (the letter is drawn in it), so the service never picks its own.
            var selectedAbilities = SelectedNewBotAbilityIds();
            var bot = await _crew.CreateBotAsync(new BotFields(Name: NewBotName.Text.Trim(), Role: Given(NewBotRole.Text),
                AvatarColor: Departments.FreeColor(_crew.Bots.Select(b => b.Avatar.Color)), AvatarGlyph: Given(NewBotGlyph.Text),
                Personality: Given(NewBotSoul.Text), Group: Given(NewBotGroup.Text),
                Tools: selectedAbilities.Count > 0 ? selectedAbilities : new List<string>()));
            RememberPick(bot.Id, AvatarDraw.Template, _newPick);
            NewOverlay.Visibility = Visibility.Collapsed;
            _working = false;
            await OpenBotAsync(bot.Id);
        }
        catch (Exception ex)
        {
            NewBotError.Text = Describe(ex); // the server's own words: a name already taken, a glyph too long
            NewBotError.Visibility = Visibility.Visible;
        }
        finally
        {
            _working = false;
            RenderNewBot();
        }
    }

    private void OnNewTaskChoice(object sender, RoutedEventArgs e)
    {
        if (_crew is null) return;
        var choices = new List<Choice>
        {
            new()
            {
                Name = "", Title = "Let the chief pick", On = true,
                Detail = "The chief matches the task's words against each bot's role and says which one it picked. If none fits, it keeps the task.",
            },
        };
        choices.AddRange(_crew.Bots.Select(b => new Choice
        {
            Name = b.Id, Title = b.Name,
            Detail = b.IsChief ? "The chief does this one itself." : $"{(b.Role.Length == 0 ? "no role yet" : b.Role)} · works one task at a time",
        }));
        NewTaskBots.ItemsSource = choices;
        NewTaskText.Clear();
        NewTaskError.Visibility = Visibility.Collapsed;
        AssignTaskButton.IsEnabled = false;
        ShowNew("New task", NewTaskForm);
        NewTaskText.Focus();
    }

    private void OnNewTaskChanged(object sender, TextChangedEventArgs e)
    {
        if (AssignTaskButton is not null) AssignTaskButton.IsEnabled = NewTaskText.Text.Trim().Length > 0 && !_working;
    }

    private async void OnAssignTask(object sender, RoutedEventArgs e)
    {
        if (_crew is null || _working || NewTaskText.Text.Trim().Length == 0) return;
        var picked = (NewTaskBots.ItemsSource as IEnumerable<Choice>)?.FirstOrDefault(c => c.On);
        var botId = string.IsNullOrEmpty(picked?.Name) ? null : picked!.Name;
        var text = NewTaskText.Text.Trim();
        if (botId is not null && _crew.Bot(botId) is { IsChief: false } targetBot)
        {
            int openCount = targetBot.ThreadCount;
            if (_crew.OpenBot?.Bot.Id == targetBot.Id) openCount = Math.Max(openCount, _crew.OpenBot.Threads.Count);
            else if (_client is not null)
            {
                try { openCount = (await _client.BotAsync(Token, targetBot.Id)).Threads.Count; }
                catch (ApiException) { /* fall back to summary count */ }
            }
            if (openCount >= _prefs.MaxOpenThreads)
            {
                NewOverlay.Visibility = Visibility.Collapsed;
                await CheckThreadCapAsync(targetBot, openCount);
                return;
            }
        }
        _working = true;
        AssignTaskButton.IsEnabled = false;
        NewTaskError.Visibility = Visibility.Collapsed;
        try
        {
            TaskAssigned? sent = null;
            var went = await WithConfirmationAsync(async confirmed => sent = await _crew.NewTaskAsync(botId, text, confirmed));
            if (!went || sent is null) return;
            NewOverlay.Visibility = Visibility.Collapsed;
            Go(View.Thread); // the task's own thread, with the bot the chief named
            ShowNotice(sent.Chief);
        }
        catch (Exception ex)
        {
            NewTaskError.Text = Describe(ex);
            NewTaskError.Visibility = Visibility.Visible;
        }
        finally
        {
            _working = false;
            AssignTaskButton.IsEnabled = NewTaskText.Text.Trim().Length > 0;
        }
    }
}
