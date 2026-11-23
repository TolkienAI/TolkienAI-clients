using System.Windows;
using System.Windows.Controls;
using TolkienAI.Client;

namespace TolkienAI.Windows;

// The team: the sidebar inbox (bots grouped the owner's way), a bot's threads, the team map,
// the "To review" pill and "+ New". Every call to the service goes through the CrewSession.
public partial class MainWindow
{
    private string _newColor = "";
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
            Bots = d.Bots.Select(b => new BotRow(cards[b.Id], b.Id == openId, AvatarsFor.Bot(b), _crew.LiveSnapshotFor(b.Id))).ToList(),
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

    private void OnNewThread(object sender, RoutedEventArgs e) => StartNewThread();

    /// <summary>The one place a thread is started client-side: enforces the open-threads cap (Settings) first.
    /// CrewSession.StartThread only flips local state — the thread itself is made server-side by the first
    /// message or task sent in it.</summary>
    private void StartNewThread()
    {
        if (_crew?.OpenBot is not { } open) return;
        if (open.Threads.Count >= _prefs.MaxOpenThreads)
        {
            ShowToast($"{open.Bot.Name} already has {open.Threads.Count} threads open — the limit set in Settings. Close one first, or raise the limit there.");
            Go(View.Threads);
            return;
        }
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
        MapChiefModel.Text = string.IsNullOrEmpty(chief?.BrainEffective) ? "default brain" : chief!.BrainEffective!;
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
        NewBotSoul.Clear();
        NewBotGroup.Text = group;
        NewBotGroups.ItemsSource = Departments.GroupNames(_crew.Bots);
        NewBotError.Visibility = Visibility.Collapsed;
        NewFromTemplateNote.Text = "";
        NewFromTemplateNote.Visibility = Visibility.Collapsed;
        _newColor = "";
        RenderNewBot();
        ShowNew("New bot", NewBotForm);
        NewBotName.Focus();
    }

    private void RenderNewBot()
    {
        if (NewBotSwatches is null || CreateBotButton is null) return; // still loading the XAML
        // Sage is the chief's; a new bot is offered the rest. No pick = the service chooses a free one.
        NewBotSwatches.ItemsSource = Departments.AvatarPalette.Skip(1).Select(hex => new Swatch { Hex = hex, Selected = hex == _newColor }).ToList();
        var name = NewBotName.Text.Trim();
        var glyph = NewBotGlyph.Text.Trim();
        NewBotPreview.Source = Avatars.For(_newColor.Length == 0 ? Departments.AvatarPalette[1] : _newColor,
            glyph.Length > 0 ? glyph : name.Length > 0 ? name[..1].ToUpperInvariant() : "?");
        CreateBotButton.IsEnabled = name.Length > 0 && !_working;
    }

    private void OnNewBotChanged(object sender, TextChangedEventArgs e) => RenderNewBot();

    private void OnNewSwatchClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: Swatch swatch }) return;
        _newColor = _newColor == swatch.Hex ? "" : swatch.Hex;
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
            var bot = await _crew.CreateBotAsync(new BotFields(Name: NewBotName.Text.Trim(), Role: Given(NewBotRole.Text),
                AvatarColor: Given(_newColor), AvatarGlyph: Given(NewBotGlyph.Text), Personality: Given(NewBotSoul.Text), Group: Given(NewBotGroup.Text)));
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
