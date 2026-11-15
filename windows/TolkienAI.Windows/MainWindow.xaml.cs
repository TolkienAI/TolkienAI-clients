using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using TolkienAI.Client;

namespace TolkienAI.Windows;

public partial class MainWindow : Window
{
    // The team view. What is shown comes from one CrewSession (TolkienAI.Client.Core), the same class
    // the acceptance tests drive: this file draws its state and passes the owner's clicks to it.
    //   MainWindow.Team.cs   the sidebar inbox, a bot's threads, the team map, "To review", "+ New"
    //   MainWindow.Panel.cs  the bot detail panel on the right, the "more" menu and find
    private enum View { Chief, Threads, Thread, Team, History, Status }

    private readonly ITokenStore _store = new CredentialTokenStore();
    private readonly DispatcherTimer _poll = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private ApiClient? _client;
    private Pairing? _pairing;
    private CrewSession? _crew;
    private View _view = View.Chief;
    private bool _polling;
    private bool _working;                       // an assignment or a save is on its way
    private string _readyLine = "paired";
    private TaskCompletionSource<bool>? _dialog;
    private List<object> _rows = new();          // what the chat pane shows right now
    private List<ApprovalCard> _pinned = new();
    private string _chatSignature = "";
    private string _pinnedSignature = "";

    public MainWindow()
    {
        InitializeComponent();
        InitPanel();
        // Contract: poll every 5 s while the app is open (bots, what is waiting for review, the open bot).
        _poll.Tick += async (_, _) => await PollAsync();
        _clock.Tick += (_, _) =>
        {
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;
            foreach (var card in _pinned) card.Tick(now);
            foreach (var card in _rows.OfType<ApprovalCard>()) card.Tick(now);
            if (ReviewOverlay.Visibility == Visibility.Visible && ReviewList.ItemsSource is IEnumerable<ApprovalCard> waiting)
                foreach (var card in waiting) card.Tick(now);
        };
    }

    private string SessionId => "windows-" + (string.IsNullOrEmpty(_pairing?.NodeId) ? "unpaired" : _pairing!.NodeId);

    // ----- window chrome: a dark title bar to match -----

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        var on = 1;
        _ = DwmSetWindowAttribute(hwnd, 20, ref on, sizeof(int));          // DWMWA_USE_IMMERSIVE_DARK_MODE
        var caption = 0x001A1715;                                          // #15171a as 0x00BBGGRR
        _ = DwmSetWindowAttribute(hwnd, 35, ref caption, sizeof(int));     // DWMWA_CAPTION_COLOR (Windows 11)
    }

    // ----- start-up, pairing -----

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_crew is not null) return; // started by a test with its own client
        try
        {
            _pairing = _store.Load();
            if (_pairing is not null) _client = new ApiClient(_pairing.BaseUrl);
        }
        catch (Exception ex) when (ex is ArgumentException or System.ComponentModel.Win32Exception)
        {
            _pairing = null;
        }
        await StartAsync();
    }

    /// <summary>Shows the pairing screen or the shell, and reads the team if this PC is paired.</summary>
    private async Task StartAsync()
    {
        var paired = _pairing is not null && _client is not null;
        if (paired)
        {
            _crew = new CrewSession(_client!, () => _pairing!.Token, SessionId);
            _crew.Changed += Render;
        }
        ShowPaired(paired);
        if (!paired) return;
        await RefreshChiefAsync();
        try { await _crew!.LoadChiefHistoryAsync(); } catch (ApiException) { /* an empty chat is fine */ }
        try { await _crew!.RefreshTeamAsync(); } catch (ApiException ex) { ShowError(ex); }
        Render();
    }

    /// <summary>For the headless self-test: run the window against a given client, with no Credential Manager and no timers.</summary>
    internal async Task StartForTestAsync(ApiClient client, Pairing pairing)
    {
        _client = client;
        _pairing = pairing;
        await StartAsync();
        _poll.Stop();
        _clock.Stop();
    }

    private void ShowPaired(bool paired)
    {
        PairPanel.Visibility = paired ? Visibility.Collapsed : Visibility.Visible;
        MainPanel.Visibility = paired ? Visibility.Visible : Visibility.Collapsed;
        if (paired) { _poll.Start(); _clock.Start(); } else { _poll.Stop(); _clock.Stop(); }
        if (paired)
        {
            OwnerLine.Text = string.IsNullOrEmpty(_pairing?.NodeId) ? "owner" : $"owner · this PC is {_pairing!.NodeId}";
            Go(View.Chief);
            Draft.Focus();
        }
        else
        {
            PairUrl.Focus();
        }
    }

    private static string Describe(Exception ex) => ex is ApiException api
        ? string.Join(Environment.NewLine, new[] { api.Message, api.OwnerAction }.Where(s => !string.IsNullOrEmpty(s)))
        : ex is NeedsConfirmationException ? ex.Message
        : $"Unexpected error: {ex.GetType().Name}";

    private void ShowError(Exception ex)
    {
        var text = Describe(ex);
        if (ex is ApiException { Code: "unauthorized" } && _pairing is not null)
            text += Environment.NewLine + "This PC's pairing is no longer accepted. Open Status, choose \"Unpair this PC\", then pair again with a new code.";
        if (MainPanel.Visibility == Visibility.Visible)
        {
            ErrorText.Text = text;
            ErrorBar.Visibility = Visibility.Visible;
        }
        else
        {
            PairError.Text = text;
            PairError.Visibility = Visibility.Visible;
        }
    }

    private void ClearError()
    {
        ErrorBar.Visibility = Visibility.Collapsed;
        PairError.Visibility = Visibility.Collapsed;
    }

    private void OnDismissError(object sender, RoutedEventArgs e) => ClearError();

    private async void OnPair(object sender, RoutedEventArgs e)
    {
        PairButton.IsEnabled = false;
        ClearError();
        try
        {
            ApiClient client;
            try { client = new ApiClient(PairUrl.Text); }
            catch (ArgumentException bad) { throw new ApiException(0, "bad_address", bad.Message); }
            var result = await client.PairAsync(PairCode.Text, Environment.MachineName);
            _pairing = new Pairing(client.BaseAddress.ToString().TrimEnd('/'), result.NodeId, result.Token);
            _store.Save(_pairing);
            _client?.Dispose();
            _client = client;
            await StartAsync();
        }
        catch (Exception ex) { ShowError(ex); }
        finally
        {
            PairCode.Clear(); // the one-time code never lingers on screen
            PairButton.IsEnabled = true;
        }
    }

    private async void OnUnpair(object sender, RoutedEventArgs e)
    {
        if (!await AskAsync("Unpair this PC from TolkienAI?",
                "Its token stops working at once and is removed from Windows Credential Manager. You will need a new one-time code to pair again.",
                "Unpair", "Keep it"))
            return;
        // Best effort: forget locally even if the server cannot be told.
        try { if (_client is not null && _pairing is not null) await _client.UnpairAsync(_pairing.Token); }
        catch (ApiException) { }
        try { _store.Clear(); } catch (Exception ex) { ShowError(ex); }
        _client?.Dispose();
        _client = null;
        _pairing = null;
        if (_crew is not null) _crew.Changed -= Render;
        _crew = null;
        _rows = new List<object>();
        _pinned = new List<ApprovalCard>();
        _chatSignature = _pinnedSignature = "";
        ChatList.ItemsSource = null;
        PinnedList.ItemsSource = null;
        BotGroups.ItemsSource = null;
        HistoryList.ItemsSource = null;
        DetailPanel.Visibility = Visibility.Collapsed;
        ReviewOverlay.Visibility = Visibility.Collapsed;
        NewOverlay.Visibility = Visibility.Collapsed;
        ClearError();
        ShowPaired(false);
    }

    // ----- in-app dialog -----

    /// <summary>Shows the dark dialog. With no <paramref name="no"/> label it is a notice with one button.</summary>
    private Task<bool> AskAsync(string title, string text, string yes, string? no = null)
    {
        _dialog?.TrySetResult(false);
        _dialog = new TaskCompletionSource<bool>();
        DialogTitle.Text = title;
        DialogText.Text = text;
        DialogYes.Content = yes;
        DialogNo.Content = no ?? "";
        DialogNo.Visibility = no is null ? Visibility.Collapsed : Visibility.Visible;
        DialogOverlay.Visibility = Visibility.Visible;
        DialogYes.Focus();
        return _dialog.Task;
    }

    private void CloseDialog(bool answer)
    {
        DialogOverlay.Visibility = Visibility.Collapsed;
        _dialog?.TrySetResult(answer);
        _dialog = null;
    }

    private void OnDialogYes(object sender, RoutedEventArgs e) => CloseDialog(true);

    private void OnDialogNo(object sender, RoutedEventArgs e) => CloseDialog(false);

    /// <summary>
    /// Runs something that may need the abliterated-brain confirmation: the warning is shown, and only
    /// a yes sends it again with the confirmation. Returns false if it was not sent.
    /// </summary>
    private async Task<bool> WithConfirmationAsync(Func<bool, Task> send, Action<string>? notSent = null)
    {
        try
        {
            await send(false);
            return true;
        }
        catch (NeedsConfirmationException blocked)
        {
            // Served contract: nothing was sent to the brain. Show the warning; only a yes resends.
            if (!await AskAsync("Before this goes to that brain", blocked.Message, "Send it anyway", "Do not send"))
            {
                notSent?.Invoke(blocked.Message);
                return false;
            }
            await send(true);
            return true;
        }
    }

    // ----- getting around -----

    private void Go(View view)
    {
        _view = view;
        if (ChatView is null || StatusView is null) return; // still loading the XAML
        var chat = view is View.Chief or View.Thread;
        ChatView.Visibility = chat ? Visibility.Visible : Visibility.Collapsed;
        ThreadsView.Visibility = view == View.Threads ? Visibility.Visible : Visibility.Collapsed;
        TeamView.Visibility = view == View.Team ? Visibility.Visible : Visibility.Collapsed;
        HistoryView.Visibility = view == View.History ? Visibility.Visible : Visibility.Collapsed;
        StatusView.Visibility = view == View.Status ? Visibility.Visible : Visibility.Collapsed;
        if (view is not (View.Team or View.History or View.Status))
        {
            // A bot is selected in the inbox: no tool is.
            NavTeam.IsChecked = false;
            NavHistory.IsChecked = false;
            NavStatus.IsChecked = false;
        }
        if (FindBar.Visibility == Visibility.Visible && !chat) CloseFind();
        NoticeBar.Visibility = Visibility.Collapsed; // a notice belongs to the chat it was shown in
        _chatSignature = "";
        Render();
    }

    /// <summary>The chief's words about a task just handed over, shown at the top of that task's chat until dismissed.</summary>
    private void ShowNotice(string said)
    {
        NoticeText.Text = said;
        NoticeBar.Visibility = said.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnDismissNotice(object sender, RoutedEventArgs e) => NoticeBar.Visibility = Visibility.Collapsed;

    private async void OnNav(object sender, RoutedEventArgs e)
    {
        if (ChatView is null || StatusView is null) return; // still loading the XAML
        if (NavTeam.IsChecked == true) Go(View.Team);
        else if (NavHistory.IsChecked == true) { Go(View.History); await RefreshHistoryAsync(); }
        else if (NavStatus.IsChecked == true) { Go(View.Status); await RefreshStatusAsync(); }
    }

    private async Task PollAsync()
    {
        if (_crew is null || _polling) return;
        _polling = true;
        try
        {
            await _crew.RefreshTeamAsync();
            if (_view is View.Threads or View.Thread || DetailPanel.Visibility == Visibility.Visible) await _crew.RefreshOpenBotAsync();
        }
        catch (ApiException) { /* quiet: the next poll tries again */ }
        finally { _polling = false; }
    }

    private void UpdateChiefLine()
    {
        if (_crew is null || _view != View.Chief) return;
        var waiting = _pinned.Count;
        ChatSubtitle.Text = "chief · " + (waiting > 0 ? $"waiting for your yes ({waiting})" : _crew.Sending ? "thinking…" : _readyLine);
        ChatBusyText.Text = waiting > 0 ? "waiting for your answer below…" : "thinking…";
        ChatBusy.Visibility = _crew.Sending ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Fills the chief's status line and the brain chip from /api/status. Quiet on failure.</summary>
    private async Task RefreshChiefAsync()
    {
        if (_client is null || _pairing is null) return;
        try
        {
            var s = await _client.StatusAsync(_pairing.Token);
            ApplyChief(s);
        }
        catch (ApiException) { _readyLine = "not reachable right now"; UpdateChiefLine(); }
    }

    private void ApplyChief(ServiceStatus s)
    {
        _lastStatus = s;
        if (s.Brains.TryGetValue(s.DefaultBrain, out var brain))
        {
            _readyLine = $"{brain.State} · {s.DefaultBrain}";
            BrainChip.Text = $"brain: {s.DefaultBrain} · {brain.Model}";
        }
        else
        {
            _readyLine = "paired";
        }
        UpdateChiefLine();
        if (DetailPanel.Visibility == Visibility.Visible) RenderPanel(refill: false);
    }

    // ----- drawing: everything on screen comes from the session's state -----

    private void Render()
    {
        if (_crew is null || MainPanel.Visibility != Visibility.Visible) return;
        RenderSidebar();
        RenderReview();
        switch (_view)
        {
            case View.Chief or View.Thread: RenderChat(); break;
            case View.Threads: RenderThreads(); break;
            case View.Team: RenderTeamMap(); break;
            case View.History: RenderHistory(); break;
        }
        if (DetailPanel.Visibility == Visibility.Visible) RenderPanel(refill: false);
    }

    private ApprovalCard Card(Approval a, string who = "")
    {
        var bot = _crew?.Bot(a.BotId.Length == 0 ? "chief" : a.BotId);
        var card = new ApprovalCard(a, who) { Avatar = Avatars.For(a.BotAvatar ?? bot?.Avatar, bot?.Name ?? "T") };
        card.Tick(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0);
        return card;
    }

    private void RenderChat()
    {
        if (_crew is null) return;
        var chief = _view == View.Chief;
        var bot = chief ? _crew.Chief : _crew.OpenBot?.Bot;
        var avatar = bot is null ? Avatars.Chief : Avatars.For(bot.Avatar, bot.Name);
        var items = chief ? _crew.ChiefItems : _crew.ThreadItems;
        var pinned = _crew.Pinned(chief);

        // Header and composer: whoever this chat is with.
        ChatAvatar.Source = avatar;
        ChatBusyAvatar.Source = avatar;
        BackToThreads.Visibility = chief ? Visibility.Collapsed : Visibility.Visible;
        BrainChipBox.Visibility = chief && DetailPanel.Visibility != Visibility.Visible ? Visibility.Visible : Visibility.Collapsed;
        if (chief)
        {
            ChatTitle.Text = "TolkienAI";
            Draft.Tag = "Message the chief — tag a bot with @";
            ComposerHint.Text = "Tag with @ — one bot, a department, or @everyone.  ·  Enter sends, Shift+Enter adds a line.";
            ChatEmptyTitle.Text = "Say something to the chief.";
            ChatEmptyText.Text = "The chief answers you itself, or hands the work to a bot when you tag one. Anything that needs your yes shows up right here.";
        }
        else if (bot is not null)
        {
            var thread = _crew.OpenBot!.Threads.FirstOrDefault(t => t.Id == _crew.OpenThreadId);
            ChatTitle.Text = bot.Name;
            ChatSubtitle.Text = thread?.Title ?? "new thread";
            ChatBusy.Visibility = Visibility.Collapsed;
            Draft.Tag = $"Message {bot.Name}";
            ComposerHint.Text = $"This goes to {bot.Name} as a task. To tag a department or @everyone, use the chief's chat.  ·  Enter sends.";
            ChatEmptyTitle.Text = $"A new thread with {bot.Name}";
            ChatEmptyText.Text = $"Say what you need done. {bot.Name} works one task at a time and the chief reports back when it is finished.";
        }

        // The pinned cards: still waiting on the owner, always in reach above the composer.
        var pinnedSignature = string.Join("|", pinned.Select(a => a.Id));
        if (pinnedSignature != _pinnedSignature)
        {
            _pinnedSignature = pinnedSignature;
            _pinned = pinned.Select(a => Card(a)).ToList();
            PinnedList.ItemsSource = _pinned;
        }
        UpdateChiefLine();

        // The thread itself. Redrawn only when something in it changed, so reading and selecting are not disturbed.
        var signature = (chief ? "chief" : _crew.OpenThreadId) + "#" + string.Join("|", items.Select(i =>
            $"{i.Key}:{i.Text.Length}:{i.Status}:{i.Approval?.Status}:{i.Footer.Length}"));
        if (signature == _chatSignature) return;
        _chatSignature = signature;
        _rows = items.Select(i => (object)(i.Kind switch
        {
            ChatItemKind.Ask => Card(i.Approval!),
            ChatItemKind.Note => new ChatNote { Text = i.Text },
            ChatItemKind.Working => new WorkingRow { Avatar = avatar, Status = Transcript.StatusWord(i.Status), Note = i.Text },
            _ => new ChatMessage
            {
                IsMine = i.FromOwner, Text = i.Text, Meta = i.Footer, Time = Times.Short(i.At), Avatar = i.IsReport || chief ? Avatars.Chief : avatar,
                Tag = i.IsReport ? (i.Speaker.Contains("· ") ? i.Speaker[(i.Speaker.IndexOf("· ", StringComparison.Ordinal) + 2)..] : "report") : "",
                IsError = i.IsError,
            },
        })).ToList();
        ChatList.ItemsSource = _rows;
        ChatEmpty.Visibility = _rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Dispatcher.BeginInvoke(ChatScroll.ScrollToEnd, DispatcherPriority.Background);
    }

    // ----- chat -----

    private void OnDraftKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0)
        {
            e.Handled = true;
            OnSend(sender, e);
        }
    }

    /// <summary>While a tag is being typed in the chief's chat: offer the bots, the departments and @everyone.</summary>
    private void OnDraftChanged(object sender, TextChangedEventArgs e)
    {
        if (MentionHints is null) return; // still loading the XAML
        MentionHints.ItemsSource = _crew is not null && _view == View.Chief
            ? Mentions.Hints(Draft.Text, _crew.Bots).Select(h => new HintRow(h.Tag, h.Label)).ToList()
            : null;
    }

    private void OnHintClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: HintRow hint }) return;
        Draft.Text = hint.Tag + " ";
        Draft.CaretIndex = Draft.Text.Length;
        Draft.Focus();
    }

    private async void OnSend(object sender, RoutedEventArgs e)
    {
        var typed = Draft.Text.Trim();
        if (typed.Length == 0 || _crew is null) return;
        if (_view == View.Thread) { await SendToBotAsync(typed); return; }
        if (_view != View.Chief || _crew.Sending) return;
        Draft.Clear();
        ClearError();
        SendButton.IsEnabled = false;
        try
        {
            await WithConfirmationAsync(confirmed => _crew.SendToChiefAsync(typed, confirmed), reason => _crew.NotSent(reason));
        }
        catch (Exception ex) { ShowError(ex); }
        finally
        {
            SendButton.IsEnabled = true;
            Render();
            Draft.Focus();
        }
    }

    /// <summary>A message in a bot's chat: a task for that bot, continuing the open thread or starting one.</summary>
    private async Task SendToBotAsync(string typed)
    {
        if (_crew is null || _working) return;
        _working = true;
        Draft.Clear();
        ClearError();
        SendButton.IsEnabled = false;
        try
        {
            TaskAssigned? sent = null;
            await WithConfirmationAsync(async confirmed => sent = await _crew.SendToBotAsync(typed, confirmed));
            if (sent is not null) ShowNotice(sent.Chief);
        }
        catch (Exception ex) { ShowError(ex); Draft.Text = typed; }
        finally
        {
            _working = false;
            SendButton.IsEnabled = true;
            Render();
            Draft.Focus();
        }
    }

    // ----- approvals: inline in the chat where they were asked, pinned while pending, and under "To review" -----

    private void OnApprove(object sender, RoutedEventArgs e) => Decide(sender, approve: true);

    private void OnDeny(object sender, RoutedEventArgs e) => Decide(sender, approve: false);

    private async void Decide(object sender, bool approve)
    {
        if (sender is not FrameworkElement { DataContext: ApprovalCard card } || _crew is null) return;
        if (!card.CanDecide) return;
        card.Busy = true;
        ClearError();
        try
        {
            var decision = await _crew.DecideAsync(card.Id, approve);
            // build_merge: the server says whether the merge was handed over. Show it as is.
            if (decision.Merge is { } merge)
            {
                var lines = new[] { merge.Note, merge.Error }.Where(s => !string.IsNullOrEmpty(s));
                await AskAsync(merge.Started ? "Merge started" : "Merge NOT started",
                    string.Join(Environment.NewLine + Environment.NewLine, lines), "OK");
            }
        }
        catch (Exception ex)
        {
            card.Busy = false;
            ShowError(ex);
        }
        _chatSignature = "";
        Render();
    }

    // ----- Approvals History: closed requests only -----

    private async void OnRefreshHistory(object sender, RoutedEventArgs e) => await RefreshHistoryAsync();

    private async Task RefreshHistoryAsync()
    {
        if (_crew is null) return;
        ClearError();
        try { await _crew.RefreshApprovalsAsync(); }
        catch (Exception ex) { ShowError(ex); }
        RenderHistory();
    }

    private void RenderHistory()
    {
        if (_crew is null) return;
        var rows = _crew.History.Select(a =>
        {
            var bot = _crew.Bot(a.BotId.Length == 0 ? "chief" : a.BotId);
            return new HistoryRow(a, bot is null ? "" : "asked by " + bot.Name);
        }).ToList();
        HistoryList.ItemsSource = rows;
        HistoryEmpty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // ----- Status dashboard -----

    private async void OnRefreshStatus(object sender, RoutedEventArgs e) => await RefreshStatusAsync();

    private async Task RefreshStatusAsync()
    {
        if (_client is null) return;
        ClearError();
        try
        {
            var s = await _client.StatusAsync(_pairing?.Token);
            ApplyChief(s);
            StatusLine.Text = $"Connected to {_client.BaseAddress} · read {DateTime.Now:h:mm:ss tt}";
            ServiceFacts.ItemsSource = new[]
            {
                new Fact("Version", s.Version),
                new Fact("Up since", ApprovalCard.ShortTime(s.StartedAt)),
                new Fact("Command policy", s.Policy.CommandPolicy + (s.Policy.CommandExecutionEnabled ? " · execution on" : " · execution off")),
                new Fact("Approvals waiting", s.ApprovalsPending.ToString()),
                new Fact("Paired devices", s.PairedNodes.ToString()),
            };

            var device = new List<Fact>();
            if (_pairing is not null)
            {
                try
                {
                    var me = await _client.MeAsync(_pairing.Token);
                    device.Add(new Fact("Name", me.Name));
                    device.Add(new Fact("Device id", me.Id));
                    device.Add(new Fact("Can", string.Join(", ", me.Capabilities)));
                    device.Add(new Fact("Last seen", ApprovalCard.ShortTime(me.LastSeenAt ?? "")));
                }
                catch (ApiException) { device.Add(new Fact("Device id", _pairing.NodeId)); }
                device.Add(new Fact("Token", "sealed in Credential Manager"));
            }
            DeviceFacts.ItemsSource = device;

            BrainList.ItemsSource = s.Brains.Select(b => new BrainRow
            {
                Name = b.Key,
                Label = $"{b.Value.Label} · {b.Value.Model}",
                State = b.Value.State,
                Detail = b.Value.Detail ?? "",
                OwnerAction = b.Value.OwnerAction ?? "",
                IsDefault = b.Key == s.DefaultBrain,
            }).ToList();

            CounterList.ItemsSource = new[] { Tile("Since reset", s.Usage.SinceReset.Total), Tile("All time", s.Usage.AllTime.Total) };
            DoorList.ItemsSource = s.Doors.Select(d => new DoorChip { Name = d.Key, On = d.Value }).ToList();
        }
        catch (Exception ex) { ShowError(ex); }
    }

    private static CounterTile Tile(string title, Bucket b) => new()
    {
        Title = title,
        Total = $"{b.TotalTokens:N0} tokens",
        Line1 = $"{b.Turns:N0} turns · {b.InputTokens:N0} in · {b.OutputTokens:N0} out",
        Line2 = $"est. cost ${b.EstCostUsd:0.0000}"
                + (b.TurnsUsageUnknown > 0 ? $" · {b.TurnsUsageUnknown} turn(s) with unknown usage" : ""),
    };

    protected override void OnClosed(EventArgs e)
    {
        _poll.Stop();
        _clock.Stop();
        _client?.Dispose();
        base.OnClosed(e);
    }
}
