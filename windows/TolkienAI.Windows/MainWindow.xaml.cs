using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using TolkienAI.Client;

namespace TolkienAI.Windows;

public partial class MainWindow : Window
{
    // The right-side panel, the "more" menu and find live in MainWindow.Panel.cs.
    private readonly ITokenStore _store = new CredentialTokenStore();
    private readonly DispatcherTimer _poll = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly ObservableCollection<object> _thread = new();
    private readonly ObservableCollection<ApprovalCard> _pinned = new();
    private readonly Dictionary<string, ApprovalCard> _cards = new();
    private ApiClient? _client;
    private Pairing? _pairing;
    private bool _sending;
    private bool _polling;
    private string _readyLine = "paired";
    private TaskCompletionSource<bool>? _dialog;

    public MainWindow()
    {
        InitializeComponent();
        ChatList.ItemsSource = _thread;
        InitPanel();
        PinnedList.ItemsSource = _pinned;
        _thread.CollectionChanged += (_, _) =>
        {
            ChatEmpty.Visibility = _thread.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            Dispatcher.BeginInvoke(ChatScroll.ScrollToEnd, DispatcherPriority.Background);
        };
        // Contract: poll approvals every 5 s while the inbox is open or a turn is in flight.
        _poll.Tick += async (_, _) =>
        {
            if (_sending || ChatView.Visibility == Visibility.Visible) await RefreshApprovalsAsync();
        };
        _clock.Tick += (_, _) =>
        {
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;
            foreach (var card in _pinned) card.Tick(now);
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
        try
        {
            _pairing = _store.Load();
            if (_pairing is not null) _client = new ApiClient(_pairing.BaseUrl);
        }
        catch (Exception ex) when (ex is ArgumentException or System.ComponentModel.Win32Exception)
        {
            _pairing = null;
        }
        ShowPaired(_pairing is not null && _client is not null);
        if (_client is not null) await RefreshChiefAsync();
    }

    private void ShowPaired(bool paired)
    {
        PairPanel.Visibility = paired ? Visibility.Collapsed : Visibility.Visible;
        MainPanel.Visibility = paired ? Visibility.Visible : Visibility.Collapsed;
        if (paired) { _poll.Start(); _clock.Start(); } else { _poll.Stop(); _clock.Stop(); }
        if (paired)
        {
            OwnerLine.Text = string.IsNullOrEmpty(_pairing?.NodeId) ? "owner" : $"owner · this PC is {_pairing!.NodeId}";
            NavChief.IsChecked = true;
            Draft.Focus();
        }
        else
        {
            PairUrl.Focus();
        }
    }

    private static string Describe(Exception ex) => ex is ApiException api
        ? string.Join(Environment.NewLine, new[] { api.Message, api.OwnerAction }.Where(s => !string.IsNullOrEmpty(s)))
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
            ShowPaired(true);
            await RefreshChiefAsync();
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
        _thread.Clear();
        _pinned.Clear();
        _cards.Clear();
        HistoryList.ItemsSource = null;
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

    // ----- sidebar -----

    private void OnSearch(object sender, TextChangedEventArgs e)
    {
        if (NavChief is null) return;
        var q = Search.Text.Trim();
        var match = q.Length == 0 || "tolkienai chief".Contains(q, StringComparison.OrdinalIgnoreCase);
        NavChief.Visibility = match ? Visibility.Visible : Visibility.Collapsed;
        NoBotMatch.Visibility = match ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void OnNav(object sender, RoutedEventArgs e)
    {
        if (ChatView is null || StatusView is null) return; // still loading the XAML
        ChatView.Visibility = NavChief.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        TeamView.Visibility = NavTeam.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        HistoryView.Visibility = NavHistory.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        StatusView.Visibility = NavStatus.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (_client is null) return;
        if (NavChief.IsChecked == true) { Draft.Focus(); await RefreshApprovalsAsync(); }
        else if (NavHistory.IsChecked == true) await RefreshHistoryAsync();
        else if (NavStatus.IsChecked == true) await RefreshStatusAsync();
    }

    private void UpdateChiefLine()
    {
        ChiefStatus.Text = _pinned.Count > 0 ? $"waiting for your yes ({_pinned.Count})"
            : _sending ? "thinking…"
            : _readyLine;
        ChatBusyText.Text = _pinned.Count > 0 ? "waiting for your answer below…" : "thinking…";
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
        RenderPanel();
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

    /// <summary>
    /// "@chief hello" goes to the chief as "hello". Any other leading @name is not sent:
    /// only the chief exists until the crew slice.
    /// </summary>
    private static bool TryAddress(string typed, out string text, out string unknownTag)
    {
        text = typed;
        unknownTag = "";
        if (!typed.StartsWith('@')) return true;
        var end = typed.IndexOfAny(new[] { ' ', '\n', '\r', '\t' });
        var tag = (end < 0 ? typed : typed[..end]).TrimEnd(',', ':');
        if (tag.Equals("@chief", StringComparison.OrdinalIgnoreCase))
        {
            text = end < 0 ? "" : typed[end..].Trim();
            return true;
        }
        unknownTag = tag;
        return false;
    }

    private async void OnSend(object sender, RoutedEventArgs e)
    {
        var typed = Draft.Text.Trim();
        if (typed.Length == 0 || _sending || _client is null || _pairing is null) return;
        if (!TryAddress(typed, out var text, out var unknownTag))
        {
            _thread.Add(new ChatNote { Text = $"Not sent — {unknownTag} is not here yet. Only @chief answers for now; the rest arrive with the crew." });
            return;
        }
        if (text.Length == 0) return;
        Draft.Clear();
        ClearError();
        _thread.Add(new ChatMessage { IsMine = true, Text = typed });
        _sending = true;
        SendButton.IsEnabled = false;
        ChatBusy.Visibility = Visibility.Visible;
        UpdateChiefLine();
        try
        {
            ChatReply reply;
            try
            {
                reply = await _client.ChatAsync(_pairing.Token, SessionId, text);
            }
            catch (ApiException blocked) when (blocked.Code == "brain_blocked" && blocked.NeedsConfirmation)
            {
                // Served contract: nothing was sent to the brain. Show the warning; only a yes resends.
                var warning = string.IsNullOrEmpty(blocked.Warning) ? blocked.Message : blocked.Warning;
                if (!await AskAsync("Before this goes to that brain", warning, "Send it anyway", "Do not send"))
                {
                    _thread.Add(new ChatNote { Text = "Not sent — " + warning });
                    return;
                }
                reply = await _client.ChatAsync(_pairing.Token, SessionId, text, confirmWarning: true);
            }
            var meta = new StringBuilder();
            void Line(string s) { if (meta.Length > 0) meta.AppendLine(); meta.Append(s); }
            if (!string.IsNullOrEmpty(reply.Status) && reply.Status != "complete") Line("status: " + reply.Status);
            if (!string.IsNullOrEmpty(reply.Note)) Line("note: " + reply.Note);
            foreach (var tool in reply.ToolsUsed) Line($"tool: {tool.Tool} {tool.Status} — {tool.Action}");
            if (!string.IsNullOrEmpty(reply.SwitchedTo)) Line("switched to: " + reply.SwitchedTo);
            if (reply.Reminder is { Text.Length: > 0 } r)
                Line("reminder: " + r.Text + (r.SwitchOptions.Count > 0 ? $" (switch to: {string.Join(", ", r.SwitchOptions)})" : ""));
            var model = string.IsNullOrEmpty(reply.Model) ? "" : $" {reply.Model}";
            Line($"{reply.Brain}{model} · turn {reply.Counter.Turn.TotalTokens:N0} tok · session {reply.Counter.Session.TotalTokens:N0} tok");
            _sessionTokens = reply.Counter.Session.TotalTokens;
            _sessionTurns++;
            // Anything decided during the turn is settled before the answer is shown under it.
            await RefreshApprovalsAsync();
            _thread.Add(new ChatMessage { Text = reply.Text, Meta = meta.ToString() });
        }
        catch (Exception ex) { ShowError(ex); }
        finally
        {
            _sending = false;
            SendButton.IsEnabled = true;
            ChatBusy.Visibility = Visibility.Collapsed;
            UpdateChiefLine();
            Draft.Focus();
        }
    }

    // ----- approvals: inline in the thread, pinned while pending -----

    private async Task RefreshApprovalsAsync()
    {
        if (_client is null || _pairing is null || _polling) return;
        _polling = true;
        try
        {
            var pending = await _client.ApprovalsAsync(_pairing.Token);
            var ids = pending.Select(a => a.Id).ToHashSet();
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;
            foreach (var approval in pending)
            {
                if (_cards.ContainsKey(approval.Id)) continue;
                var card = new ApprovalCard(approval);
                card.Tick(now);
                _cards[approval.Id] = card;
                _thread.Add(card);   // inline, where the conversation is right now
                _pinned.Add(card);   // and in reach above the composer until it is answered
            }
            // Cards that left the pending list without an answer from here: expired, or decided at another door.
            var gone = _pinned.Where(c => !ids.Contains(c.Id) && !c.Busy).ToList();
            if (gone.Count > 0)
            {
                List<Approval> all;
                try { all = await _client.ApprovalsAsync(_pairing.Token, includeClosed: true); }
                catch (ApiException) { all = new List<Approval>(); }
                foreach (var card in gone)
                {
                    card.Close(all.FirstOrDefault(a => a.Id == card.Id), "No longer waiting — it expired or was decided somewhere else.");
                    _pinned.Remove(card);
                }
            }
            UpdateChiefLine();
        }
        catch (ApiException) { /* quiet: the next poll tries again */ }
        finally { _polling = false; }
    }

    private void OnApprove(object sender, RoutedEventArgs e) => Decide(sender, approve: true);

    private void OnDeny(object sender, RoutedEventArgs e) => Decide(sender, approve: false);

    private async void Decide(object sender, bool approve)
    {
        if (sender is not FrameworkElement { DataContext: ApprovalCard card } || _client is null || _pairing is null) return;
        if (!card.CanDecide) return;
        card.Busy = true;
        ClearError();
        try
        {
            var decision = await _client.DecideAsync(_pairing.Token, card.Id, approve);
            card.Close(decision.Approval, approve ? "Approved from this PC." : "Denied from this PC — nothing ran.");
            _pinned.Remove(card);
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
        UpdateChiefLine();
        await RefreshApprovalsAsync();
    }

    // ----- Approvals History: closed requests only -----

    private async void OnRefreshHistory(object sender, RoutedEventArgs e) => await RefreshHistoryAsync();

    private async Task RefreshHistoryAsync()
    {
        if (_client is null || _pairing is null) return;
        ClearError();
        try
        {
            var all = await _client.ApprovalsAsync(_pairing.Token, includeClosed: true);
            var rows = all.Where(a => a.Status != "pending")
                .OrderByDescending(a => string.IsNullOrEmpty(a.DecidedAt) ? a.CreatedAt : a.DecidedAt, StringComparer.Ordinal)
                .Select(a => new HistoryRow(a)).ToList();
            HistoryList.ItemsSource = rows;
            HistoryEmpty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        catch (Exception ex) { ShowError(ex); }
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

        static CounterTile Tile(string title, Bucket b) => new()
        {
            Title = title,
            Total = $"{b.TotalTokens:N0} tokens",
            Line1 = $"{b.Turns:N0} turns · {b.InputTokens:N0} in · {b.OutputTokens:N0} out",
            Line2 = $"est. cost ${b.EstCostUsd:0.0000}"
                    + (b.TurnsUsageUnknown > 0 ? $" · {b.TurnsUsageUnknown} turn(s) with unknown usage" : ""),
        };
    }

    protected override void OnClosed(EventArgs e)
    {
        _poll.Stop();
        _clock.Stop();
        _client?.Dispose();
        base.OnClosed(e);
    }
}
