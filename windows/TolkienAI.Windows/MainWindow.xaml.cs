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
    //   MainWindow.Team.cs      the sidebar inbox, a bot's threads, the team map, "To review", "+ New"
    //   MainWindow.Panel.cs     the bot detail panel on the right, the "more" menu and find
    //   MainWindow.Settings.cs  the panel's settings sections (identity … custom commands)
    private enum View { Chief, Threads, Thread, Team, History, Status, Templates, Private, Dispatch, LiveWork, WorkBoard, Vault, PairDevice, CrewInbox }

    private readonly ITokenStore _store = new CredentialTokenStore(InstallRuntimeConfig.Current.EffectiveCredentialTarget);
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
    private string _playingVoiceNoteKey = "";    // chat item Key of the voice note currently playing, if any
    private string _chatSignature = "";
    private string _pinnedSignature = "";
    private LocalPrefs _prefs = LocalPrefs.Load();
    private BotDetail? _chiefDetail;                 // the chief's settings: the brain list (with what is missing) for the picker
    private readonly Dictionary<string, VoiceSection> _alertPrefs = new();
    private HashSet<string> _seenReview = new();
    private Dictionary<string, (int Done, int Failed)> _seenTasks = new();
    private bool _alertsPrimed;

    public MainWindow()
    {
        InitializeComponent();
        InitPanel();
        _voiceRecordingTimer.Tick += OnVoiceRecordingTick;
        // Contract: poll every 5 s while the app is open (bots, what is waiting for review, the open bot).
        _poll.Tick += async (_, _) => await PollAsync();
        _clock.Tick += (_, _) =>
        {
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;
            foreach (var card in _pinned) card.Tick(now);
            TickLiveWork();
            TickDispatch();
            foreach (var card in _rows.OfType<ApprovalCard>()) card.Tick(now);
            if (ReviewOverlay.Visibility == Visibility.Visible && ReviewList.ItemsSource is IEnumerable<ApprovalCard> waiting)
                foreach (var card in waiting) card.Tick(now);
            VaultIdleTick();
            PairDeviceTick();
            FirstRunSetupTick();
        };
    }

    /// <summary>This PC's conversation with the chief: windows-&lt;node id&gt;, or the newer one "Start fresh" made.</summary>
    private string SessionId => _prefs.ChiefSession is { Length: > 0 } fresh && _pairing is not null && fresh.StartsWith("windows-" + _pairing.NodeId, StringComparison.Ordinal)
        ? fresh : "windows-" + (string.IsNullOrEmpty(_pairing?.NodeId) ? "unpaired" : _pairing!.NodeId);

    // ----- window chrome: a dark title bar to match -----

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        var on = 1;
        _ = DwmSetWindowAttribute(hwnd, 20, ref on, sizeof(int));          // DWMWA_USE_IMMERSIVE_DARK_MODE
        var chrome = ((System.Windows.Media.SolidColorBrush)FindResource("Chrome")).Color;
        var caption = chrome.R | (chrome.G << 8) | (chrome.B << 16);         // COLORREF is 0x00BBGGRR
        _ = DwmSetWindowAttribute(hwnd, 35, ref caption, sizeof(int));     // DWMWA_CAPTION_COLOR (Windows 11)
        InitOsNotifierHook();
    }

    // ----- start-up, pairing -----

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_crew is not null) return; // started by a test with its own client
        BeginSplash();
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
        ApplyMode(UiModes.IsAdvanced(_prefs.UiMode), save: false);   // a fresh install has no choice saved: Simple
        AvatarsFor.Picks = _prefs.AvatarPicks;
        var paired = _pairing is not null && _client is not null;
        if (paired)
        {
            _crew = new CrewSession(_client!, () => _pairing!.Token, SessionId)
            {
                ChiefBrain = _prefs.ChiefBrain,
            };
            RestoreReasoningPrefs();
            _crew.Changed += Render;
        }
        ShowPaired(paired);
        InitAutoUpdateToggle();
        _ = CheckForUpdatesOnLaunchAsync();
        if (!paired) { SplashReady(); return; }
        if (!_skipWalkthroughCheckForTest)
        {
            if (!_prefs.FirstRunSetupCompleted)
                await ShowFirstRunSetupAsync();
            else
                await MaybeShowWalkthroughAsync();
        }
        await RefreshChiefAsync();
        try { await _crew!.LoadChiefHistoryAsync(); } catch (ApiException) { /* an empty chat is fine */ }
        try { await _crew!.RefreshTeamAsync(); } catch (ApiException ex) { ShowError(ex); }
        try { await _crew!.RefreshCommandsAsync(); } catch (ApiException) { /* an older service has no commands */ }
        _ = RefreshDispatchBadgeQuietAsync();
        Render();
        SplashReady();                                 // the team is drawn: the opening can go
        EnsurePictures();
        await LoadSettingsForAlertsAsync();
    }

    /// <summary>
    /// The chief's settings (its brain list, with what each brain is missing) and every bot's alert switches,
    /// read once at start-up and again whenever a panel saves. Quiet on failure: alerts then default to on.
    /// </summary>
    private async Task LoadSettingsForAlertsAsync()
    {
        if (_client is null || _crew is null) return;
        foreach (var bot in _crew.Bots)
        {
            try
            {
                var detail = await _client.BotAsync(Token, bot.Id);
                if (detail.Voice is { } voice) _alertPrefs[bot.Id] = voice;
                CacheBotReasoning(detail);
                if (bot.IsChief) _chiefDetail = detail;
            }
            catch (ApiException) { }
        }
        UpdateChiefLine();
        UpdateReasoningChip();
        UpdateBrowserChip();
        if (_chiefDetail is { HasSettings: false } && _crew is not null)
        {
            // The service ignores "private" until it is on the new version: never show a tab that would not keep its word.
            NavPrivate.IsEnabled = false;
            NavPrivate.ToolTip = "Private needs the updated service (restart it on the new version).";
            ToolTipService.SetShowOnDisabled(NavPrivate, true);
        }
    }

    /// <summary>For the headless self-test: run the window against a given client, with no Credential Manager and no timers.</summary>
    internal async Task StartForTestAsync(ApiClient client, Pairing pairing)
    {
        LocalPrefs.InMemoryOnly = true;                // never the owner's own preferences file
        DisableUpdateCheckForTest = true;              // never phones GitHub for a real check
        _skipWalkthroughCheckForTest = true;           // the rig predates service job #53; the UI test opens the tour deliberately
        _prefs = new LocalPrefs();
        BeginSplash();                                 // the window is never shown here, so Loaded never runs
        _client = client;
        _pairing = pairing;
        await StartAsync();
        StopMascotReactions();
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
            RefreshUnpairedWelcomeSurface();
            if (LocalSetupBox?.Visibility == Visibility.Visible)
                LocalStartSetupButton.Focus();
            else
                PairUrl.Focus();
        }
    }

    private static string Describe(Exception ex) => VaultErrorSanitizer.Clean(ex is ApiException api
        ? string.Join(Environment.NewLine, new[] { api.Message, api.OwnerAction }.Where(s => !string.IsNullOrEmpty(s)))
        : ex is NeedsConfirmationException ? ex.Message
        : $"Unexpected error: {ex.GetType().Name}");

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
        try { _store.Clear();
        _connectorSecrets.ClearAll();
        ClearStagedAttachments(); } catch (Exception ex) { ShowError(ex); }
        _client?.Dispose();
        _client = null;
        _pairing = null;
        _prefs.ChiefSession = null;
        _prefs.Save();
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
        CloseAllPopOuts();
        ClearError();
        ShowPaired(false);
    }

    // ----- in-app dialog -----

    /// <summary>
    /// Shows the dark dialog. With no <paramref name="no"/> label it is a notice with one button. With
    /// <paramref name="checkbox"/> given, it also shows that as an unchecked box above the buttons — read
    /// <c>DialogCheckbox.IsChecked</c> right after the returned task completes with true.
    /// </summary>
    private Task<bool> AskAsync(string title, string text, string yes, string? no = null, string? checkbox = null)
    {
        _dialog?.TrySetResult(false);
        _dialog = new TaskCompletionSource<bool>();
        DialogTitle.Text = title;
        DialogText.Text = text;
        DialogYes.Content = yes;
        DialogNo.Content = no ?? "";
        DialogNo.Visibility = no is null ? Visibility.Collapsed : Visibility.Visible;
        DialogCheckbox.Content = checkbox ?? "";
        DialogCheckbox.IsChecked = false;
        DialogCheckbox.Visibility = checkbox is null ? Visibility.Collapsed : Visibility.Visible;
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
            if (!await AskAsync("Before this goes to that LLM (brain)", blocked.Message, "Send it anyway", "Do not send"))
            {
                notSent?.Invoke(blocked.Message);
                return false;
            }
            await send(true);
            return true;
        }
    }

    // ----- getting around -----

    private void Go(View view, bool returning = false)
    {
        var leaving = _view;
        _view = view;
        if (leaving == View.Vault && view != View.Vault) ClearTransientVaultSecrets();
        if (leaving == View.PairDevice && view != View.PairDevice) ClearActivePairingCode();
        if (ChatView is null || StatusView is null) return; // still loading the XAML
        var chat = view is View.Chief or View.Thread or View.Private;
        ChatView.Visibility = chat ? Visibility.Visible : Visibility.Collapsed;
        ThreadsView.Visibility = view == View.Threads ? Visibility.Visible : Visibility.Collapsed;
        TeamView.Visibility = view == View.Team ? Visibility.Visible : Visibility.Collapsed;
        HistoryView.Visibility = view == View.History ? Visibility.Visible : Visibility.Collapsed;
        StatusView.Visibility = view == View.Status ? Visibility.Visible : Visibility.Collapsed;
        TemplatesView.Visibility = view == View.Templates ? Visibility.Visible : Visibility.Collapsed;
        if (DispatchView is not null) DispatchView.Visibility = view == View.Dispatch ? Visibility.Visible : Visibility.Collapsed;
        LiveWorkView.Visibility = view == View.LiveWork ? Visibility.Visible : Visibility.Collapsed;
        if (WorkBoardView is not null) WorkBoardView.Visibility = view == View.WorkBoard ? Visibility.Visible : Visibility.Collapsed;
        VaultView.Visibility = view == View.Vault ? Visibility.Visible : Visibility.Collapsed;
        if (PairDeviceView is not null) PairDeviceView.Visibility = view == View.PairDevice ? Visibility.Visible : Visibility.Collapsed;
        if (InboxView is not null) InboxView.Visibility = view == View.CrewInbox ? Visibility.Visible : Visibility.Collapsed;
        UpdateDispatchDrawerPollState();
        if (view is not (View.Team or View.History or View.Status or View.Templates or View.Dispatch or View.LiveWork or View.WorkBoard or View.Vault or View.PairDevice or View.CrewInbox))
        {
            // A bot's thread is open: no tool is. The chief's own inbox is NavInbox itself.
            NavInbox.IsChecked = view == View.Chief;
            NavPrivate.IsChecked = view == View.Private;
            NavTeam.IsChecked = false;
            NavHistory.IsChecked = false;
            NavStatus.IsChecked = false;
            NavTemplates.IsChecked = false;
            if (NavDispatch is not null) NavDispatch.IsChecked = false;
            NavLiveWork.IsChecked = false;
            if (NavWorkBoard is not null) NavWorkBoard.IsChecked = false;
            NavVault.IsChecked = false;
            if (NavPairDevice is not null) NavPairDevice.IsChecked = false;
            if (NavCrewInbox is not null) NavCrewInbox.IsChecked = false;
        }
        if (FindBar.Visibility == Visibility.Visible && !chat) CloseFind();
        NoticeBar.Visibility = Visibility.Collapsed; // a notice belongs to the chat it was shown in
        var privateHere = view == View.Private;
        PrivateBar.Visibility = privateHere ? Visibility.Visible : Visibility.Collapsed;
        ComposerBox.BorderBrush = (System.Windows.Media.Brush)FindResource(privateHere ? "Gold" : "Edge");
        _chatSignature = "";
        Render();
        AnimateNavigation(leaving, view, returning);
    }

    private FrameworkElement? PanelFor(View view) => view switch
    {
        View.Chief or View.Thread or View.Private => ChatView,
        View.Threads => ThreadsView,
        View.Team => TeamView,
        View.History => HistoryView,
        View.Status => StatusView,
        View.Templates => TemplatesView,
        View.Dispatch => DispatchView,
        View.LiveWork => LiveWorkView,
        View.WorkBoard => WorkBoardView,
        View.Vault => VaultView,
        View.PairDevice => PairDeviceView,
        View.CrewInbox => InboxView,
        _ => null,
    };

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
        if (NavInbox.IsChecked == true) Go(View.Chief);
        else if (NavPrivate.IsChecked == true) Go(View.Private);
        else if (NavDispatch is not null && NavDispatch.IsChecked == true) { Go(View.Dispatch); await RefreshDispatchAsync(); }
        else if (NavTeam.IsChecked == true) Go(View.Team);
        else if (NavHistory.IsChecked == true) { Go(View.History); await RefreshHistoryAsync(); }
        else if (NavStatus.IsChecked == true) { Go(View.Status); await RefreshStatusAsync(); }
        else if (NavTemplates.IsChecked == true) { Go(View.Templates); await RefreshTemplatesAsync(); }
        else if (NavLiveWork.IsChecked == true) { Go(View.LiveWork); if (_crew is not null) await _crew.RefreshLiveWorkAsync(extraBotIds: _popOuts.Keys, allBots: true); RenderLiveWork(); }
        else if (NavWorkBoard is not null && NavWorkBoard.IsChecked == true) { Go(View.WorkBoard); await RefreshWorkBoardAsync(); }
        else if (NavVault.IsChecked == true) { Go(View.Vault); await RefreshVaultAsync(); }
        else if (NavPairDevice is not null && NavPairDevice.IsChecked == true) { Go(View.PairDevice); await RefreshPairDevicesListAsync(); }
        else if (NavCrewInbox is not null && NavCrewInbox.IsChecked == true) { Go(View.CrewInbox); await RefreshInboxAsync(); }
    }

    /// <summary>Jumps straight to the Vault from a not-ready brain row's "Add key" link.</summary>
    private async void OnGoToVault(object sender, RoutedEventArgs e)
    {
        NavVault.IsChecked = true;
        Go(View.Vault);
        await RefreshVaultAsync();
    }

    private async Task PollAsync()
    {
        if (_crew is null || _polling) return;
        _polling = true;
        try
        {
            await _crew.RefreshTeamAsync();
            if (_view is View.Threads or View.Thread || DetailPanel.Visibility == Visibility.Visible) await _crew.RefreshOpenBotAsync();
            await _crew.RefreshLiveWorkAsync(extraBotIds: _popOuts.Keys, allBots: _view is View.LiveWork or View.WorkBoard);
            if (_view == View.Dispatch) await RefreshDispatchAsync(quiet: true);
            else await RefreshDispatchBadgeQuietAsync();
            try { await _crew.RefreshInboxAsync(); } catch (ApiException) { /* quiet: badge just stays as last known */ }
            RenderInbox(force: _view == View.CrewInbox);
            CheckAlerts();
            EnsurePictures();
        }
        catch (ApiException) { /* quiet: the next poll tries again */ }
        finally { _polling = false; }
    }

    private void UpdateChiefLine()
    {
        if (_crew is null || _view != View.Chief) return;
        var waiting = _pinned.Count;
        var brain = _crew.ChiefBrain ?? _crew.Chief?.BrainEffective ?? _lastStatus?.DefaultBrain ?? "—";
        var statePart = waiting > 0 ? $"waiting for your yes ({waiting})" : _crew.Sending ? "thinking…" : _readyLine;
        ChatSubtitle.Text = $"chief · LLM (brain): {brain} · {statePart}";
        ChatBusyText.Text = waiting > 0 ? "waiting for your answer below…" : "thinking…";
        ChatBusy.Visibility = _crew.Sending ? Visibility.Visible : Visibility.Collapsed;
        var turns = _crew.SessionTurns > 0 ? _crew.SessionTurnsKnown + _crew.SessionTurns : _crew.SessionTurnsKnown;
        TokenText.Text = $"{_crew.SessionTokens:N0} tokens" + (_crew.LastTurnTokens > 0 ? $" · last {_crew.LastTurnTokens:N0}" : "");
        TokenChip.ToolTip = $"This conversation: {_crew.SessionTokens:N0} tokens over {turns:N0} turn(s), as the service's token counter has them"
                            + (_crew.LastTurnTokens > 0 ? $"; the last reply used {_crew.LastTurnTokens:N0}." : ".");
        BrainChip.Text = _crew.ChiefBrain is null ? $"LLM (brain): {brain} (default)" : $"LLM (brain): {brain}";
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
        _readyLine = s.Brains.TryGetValue(s.DefaultBrain, out var brain) ? $"{brain.State} · {s.DefaultBrain}" : "paired";
        if (_crew is not null && s.Usage.Sessions.TryGetValue(_crew.ChiefSession, out var total)) _crew.SetSessionTotal(total);
        UpdateChiefLine();
        UpdateBrowserChip();
        if (_stagedAttachments.Count > 0) RefreshAttachmentStrip();
        if (DetailPanel.Visibility == Visibility.Visible) RenderPanel(refill: false);
    }

    // ----- drawing: everything on screen comes from the session's state -----

    private void Render()
    {
        if (_crew is null || MainPanel.Visibility != Visibility.Visible) return;
        // While the chief is answering in the open chat, it wears its thinking face.
        AvatarsFor.Busy.Clear();
        if (_crew.Sending) AvatarsFor.Busy.Add(_crew.Chief?.Id ?? "chief");
        RenderSidebar();
        RenderReview();
        RenderLiveWork();
        RenderWorkBoard();
        RenderInbox();
        switch (_view)
        {
            case View.Chief or View.Thread or View.Private: RenderChat(); break;
            case View.Threads: RenderThreads(); break;
            case View.Team: RenderTeamMap(); break;
            case View.History: RenderHistory(); break;
            case View.Dispatch: RenderDispatch(); break;
            case View.LiveWork: RenderLiveWork(); break;
            case View.WorkBoard: RenderWorkBoard(); break;
            case View.CrewInbox: RenderInbox(force: true); break;
        }
        if (DetailPanel.Visibility == Visibility.Visible) RenderPanel(refill: false);
    }

    private ApprovalCard Card(Approval a, string who = "")
    {
        var bot = _crew?.Bot(a.BotId.Length == 0 ? "chief" : a.BotId);
        var card = new ApprovalCard(a, who) { Avatar = bot is not null ? AvatarsFor.Bot(bot) : Avatars.For(a.BotAvatar, "T") };
        card.Tick(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0);
        return card;
    }

    private void RenderChat()
    {
        if (_crew is null) return;
        var chief = _view == View.Chief;
        var isPrivate = _view == View.Private;
        var bot = chief ? _crew.Chief : isPrivate ? null : _crew.OpenBot?.Bot;
        var avatar = isPrivate ? Avatars.Private : AvatarsFor.Bot(bot);
        var chiefAvatar = AvatarsFor.Bot(_crew.Chief);
        var items = chief ? _crew.ChiefItems : isPrivate ? _crew.PrivateItems : _crew.ThreadItems;
        var pinned = isPrivate ? new List<Approval>() : _crew.Pinned(chief);

        // Header and composer: whoever this chat is with.
        ChatAvatar.Source = avatar;
        ChatBusyAvatar.Source = avatar;
        BackToThreads.Visibility = !chief && !isPrivate ? Visibility.Visible : Visibility.Collapsed;
        BrainChipBox.Visibility = (chief || isPrivate) && DetailPanel.Visibility != Visibility.Visible ? Visibility.Visible : Visibility.Collapsed;
        UpdateBrowserChip();
        PanelButton.Visibility = isPrivate ? Visibility.Collapsed : Visibility.Visible;
        MoreButton.Visibility = isPrivate ? Visibility.Collapsed : Visibility.Visible;
        ClosePrivateButton.Visibility = isPrivate ? Visibility.Visible : Visibility.Collapsed;
        if (chief)
        {
            ChatTitle.Text = _crew.Chief?.Name is { Length: > 0 } chiefName ? chiefName : "TolkienAI";
            Draft.Tag = "Message the chief — tag a bot with @, or type / for a command";
            ComposerHint.Text = "Tag with @ — one bot, a department, or @everyone. Type / for your commands.  ·  Enter sends, Shift+Enter adds a line.";
            ChatEmptyTitle.Text = "Say something to the chief.";
            ChatEmptyText.Text = "The chief answers you itself, or hands the work to a bot when you tag one. Anything that needs your yes shows up right here.";
        }
        else if (isPrivate)
        {
            ChatTitle.Text = "Private";
            ChatSubtitle.Text = _crew.SendingPrivate ? "answering alone…" : "this PC only · nothing kept";
            ChatBusy.Visibility = _crew.SendingPrivate ? Visibility.Visible : Visibility.Collapsed;
            ChatBusyText.Text = "thinking (private)…";
            Draft.Tag = "A private question — answered alone, kept nowhere";
            ComposerHint.Text = "Only a one-line TolkienAI identity — no history, no notes, no tools, nothing kept. No @tags here.  ·  Enter sends.";
            ChatEmptyTitle.Text = "Ask something privately.";
            ChatEmptyText.Text = "Only a one-line TolkienAI identity goes with each message — no history, no notes, no tools, nothing kept. Close (above) clears this tab too.";
        }
        else if (bot is not null)
        {
            var thread = _crew.OpenBot!.Threads.FirstOrDefault(t => t.Id == _crew.OpenThreadId);
            var brainLine = bot.BrainEffective is { Length: > 0 } eff ? $" · LLM (brain): {eff}" : "";
            ChatTitle.Text = bot.Name;
            ChatSubtitle.Text = (thread?.Title ?? "new thread") + brainLine;
            ChatBusy.Visibility = Visibility.Collapsed;
            Draft.Tag = $"Message {bot.Name} — or type / for a command";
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
        var activeFace = (_crew.Sending && chief) || (_crew.SendingPrivate && isPrivate)
            ? AvatarState.Working
            : pinned.Count > 0 || string.Equals(bot?.Status, "waiting-review", StringComparison.OrdinalIgnoreCase)
                ? AvatarState.NeedsYou
                : string.Equals(bot?.Status, "working", StringComparison.OrdinalIgnoreCase)
                    ? AvatarState.Working
                    : string.Equals(bot?.Status, "failed", StringComparison.OrdinalIgnoreCase)
                        ? AvatarState.Failed
                        : (items.Count > 0 && items[^1].Kind == ChatItemKind.Message && !items[^1].FromOwner && items[^1].IsError)
                            ? AvatarState.Failed
                            : AvatarState.Idle;
        UpdateMascotReactions(activeFace, isStuck: false, hasError: activeFace == AvatarState.Failed);
        if (isPrivate)
        {
            TokenText.Text = $"{_crew.SessionTokens:N0} " + (_crew.SessionTokens == 1 ? "token" : "tokens") + (_crew.LastTurnTokens > 0 ? $" · last {_crew.LastTurnTokens:N0}" : "");
            TokenChip.ToolTip = "This conversation's tokens, as the service's token counter has them (a private turn is counted too, though nothing about it is kept).";
            var brain = _crew.ChiefBrain ?? _crew.Chief?.BrainEffective ?? _lastStatus?.DefaultBrain ?? "—";
            BrainChip.Text = _crew.ChiefBrain is null ? $"LLM (brain): {brain} (default)" : $"LLM (brain): {brain}";
            ChatSubtitle.Text = $"nothing saved · LLM (brain): {brain}";
        }
        RenderFirstRunCard(bot);
        RenderPinnedMessagesBar();

        // The thread itself. Redrawn only when something in it changed, so reading and selecting are not disturbed.
        var signature = (chief ? "chief" : isPrivate ? "private" : _crew.OpenThreadId) + "#" + string.Join("|", items.Select(i =>
            $"{i.Key}:{i.Text.Length}:{i.Status}:{i.Approval?.Status}:{i.Footer.Length}:{i.Attachments.Count}"));
        if (signature == _chatSignature) return;
        _chatSignature = signature;
        _rows = items.Select(i => (object)(i.Kind switch
        {
            ChatItemKind.Ask => Card(i.Approval!),
            ChatItemKind.Note => new ChatNote { Text = i.Text },
            ChatItemKind.Deliverable => new DeliverableCard { Path = i.DeliverablePath },
            ChatItemKind.Working => new WorkingRow { Avatar = avatar, Status = Transcript.StatusWord(i.Status), Note = i.Text },
            ChatItemKind.VoiceNote => new VoiceNoteRow
            {
                Id = i.Key,
                FilePath = i.VoiceNotePath,
                DurationText = VoiceNotes.FormatDuration(i.VoiceNoteDurationSeconds),
                Time = Times.Short(i.At),
                IsPlaying = i.Key == _playingVoiceNoteKey,
            },
            _ => BuildChatMessageRow(i, chief, chiefAvatar, avatar),
        })).ToList();
        ChatList.ItemsSource = _rows;
        ChatEmpty.Visibility = _rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        RenderPinnedMessagesBar();
        Dispatcher.BeginInvoke(ChatScroll.ScrollToEnd, DispatcherPriority.Background);
    }


    private ChatMessage BuildChatMessageRow(ChatItem i, bool chief, System.Windows.Media.ImageSource chiefAvatar, System.Windows.Media.ImageSource avatar)
    {
        var parsed = ChatWidgetParser.Parse(i.Text, allowWidgets: !i.FromOwner);
        return new ChatMessage
        {
            Id = i.Key,
            IsMine = i.FromOwner,
            Text = parsed.DisplayText,
            Widgets = BuildWidgetViewModels(i.Key, parsed.Widgets),
            Meta = i.Footer,
            Time = Times.Short(i.At),
            Avatar = i.IsReport || chief ? chiefAvatar : avatar,
            IsPrivate = i.FromOwner && i.Footer == "private",
            Tag = i.IsReport ? (i.Speaker.Contains("· ") ? i.Speaker[(i.Speaker.IndexOf("· ", StringComparison.Ordinal) + 2)..] : "report") : "",
            IsError = i.IsError,
            IsPinned = IsMessagePinned(i.Key),
            Reactions = BuildReactionChips(i.Key),
            Attachments = i.Attachments.Select(a => new AttachmentChipRow
            {
                Id = a.Id,
                Name = a.Name,
                SizeLabel = a.SizeLabel,
                KindBadge = a.KindBadge,
                Base64Data = a.Base64Data,
            }).ToList(),
        };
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
        if (MentionHints is null || _crew is null) return; // still loading the XAML
        var draft = Draft.Text;
        if (draft.StartsWith('/'))
        {
            var hints = SlashCommands.Hints(draft, _crew.Commands).Select(c => new HintRow("/" + c.Name, c.Description.Length > 0 ? c.Description : c.Prompt)).ToList();
            if (hints.Count == 0 && !draft.Any(char.IsWhiteSpace))
                hints.Add(new HintRow("/", _crew.Commands.Count == 0 ? "no commands yet — make one under Custom commands in a bot's panel" : "no command starts like that"));
            MentionHints.ItemsSource = hints;
            RefreshFileRefHints("");
            return;
        }
        MentionHints.ItemsSource = _view == View.Chief
            ? Mentions.Hints(draft, _crew.Bots).Select(h => new HintRow(h.Tag, h.Label)).ToList()
            : null;
        RefreshFileRefHints(draft);
    }

    private void OnHintClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: HintRow hint } || hint.Tag == "/") return;
        Draft.Text = hint.Tag + " ";
        Draft.CaretIndex = Draft.Text.Length;
        Draft.Focus();
    }

    private async void OnSend(object sender, RoutedEventArgs e)
    {
        var typed = Draft.Text.Trim();
        var attachments = _stagedAttachments.ToList();
        if ((typed.Length == 0 && attachments.Count == 0) || _crew is null) return;
        if (!CheckVisionBeforeSend(attachments, out var visionBrain)) return;
        if (_view == View.Thread) { await SendToBotAsync(typed, attachments); return; }
        if (_view == View.Private) { await SendPrivateTabAsync(typed, attachments, visionBrain); return; }
        if (_view != View.Chief || _crew.Sending) return;
        if (typed.Length > 0 && _crew.RejectUnknownCommand(typed)) { Draft.Focus(); return; } // not sent: the chat says why, the draft stays
        var outgoing = (typed.Length == 0 || typed.StartsWith('/')) ? typed : DecorateOutgoingMessage(typed);
        Draft.Clear();
        ClearStagedAttachments();
        ClearError();
        SendButton.IsEnabled = false;
        try
        {
            await WithConfirmationAsync(
                confirmed => _crew.SendToChiefAsync(outgoing, confirmed, attachments, visionBrain),
                reason => _crew.NotSent(reason));
        }
        catch (Exception ex)
        {
            ShowError(ex);
            if (_stagedAttachments.Count == 0 && attachments.Count > 0)
            {
                _stagedAttachments.AddRange(attachments);
                RefreshAttachmentStrip();
            }
        }
        finally
        {
            SendButton.IsEnabled = true;
            Render();
            MaybeAutoSpeakLatestChiefReply();
            Draft.Focus();
        }
    }

    /// <summary>A message in a bot's chat: a task for that bot, continuing the open thread or starting one.</summary>
    private async Task SendToBotAsync(string typed, List<ChatAttachment>? attachments = null)
    {
        if (_crew is null || _working) return;
        attachments ??= new List<ChatAttachment>();
        _working = true;
        Draft.Clear();
        ClearStagedAttachments();
        ClearError();
        SendButton.IsEnabled = false;
        try
        {
            var outgoing = (typed.Length == 0 || typed.StartsWith('/')) ? typed : DecorateOutgoingMessage(typed);
            TaskAssigned? sent = null;
            await WithConfirmationAsync(async confirmed => sent = await _crew.SendToBotAsync(outgoing, confirmed, attachments));
            if (sent is not null) ShowNotice(sent.Chief);
        }
        catch (Exception ex)
        {
            ShowError(ex);
            Draft.Text = typed;
            if (_stagedAttachments.Count == 0 && attachments.Count > 0)
            {
                _stagedAttachments.AddRange(attachments);
                RefreshAttachmentStrip();
            }
        }
        finally
        {
            _working = false;
            SendButton.IsEnabled = true;
            Render();
            Draft.Focus();
        }
    }

    /// <summary>A message in the private tab: answered alone, kept nowhere, never mixed with the chief's chat.</summary>
    private async Task SendPrivateTabAsync(string typed, List<ChatAttachment>? attachments = null, string? visionBrain = null)
    {
        if (_crew is null || _crew.SendingPrivate) return;
        attachments ??= new List<ChatAttachment>();
        if (typed.Length > 0 && _crew.RejectUnknownCommand(typed, privateTab: true)) { Draft.Focus(); return; }
        Draft.Clear();
        ClearStagedAttachments();
        ClearError();
        SendButton.IsEnabled = false;
        try
        {
            var outgoing = (typed.Length == 0 || typed.StartsWith('/')) ? typed : DecorateOutgoingMessage(typed);
            await WithConfirmationAsync(confirmed => _crew.SendPrivateTabAsync(outgoing, confirmed, attachments, visionBrain));
        }
        catch (Exception ex)
        {
            ShowError(ex);
            if (_stagedAttachments.Count == 0 && attachments.Count > 0)
            {
                _stagedAttachments.AddRange(attachments);
                RefreshAttachmentStrip();
            }
        }
        finally
        {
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
                Detail = BrainStatusSanitizer.Sanitize(b.Value.Detail ?? ""),
                OwnerAction = BrainStatusSanitizer.Sanitize(b.Value.OwnerAction ?? ""),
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
        StopDispatchTimers();
        StopSpeaking();
        StopVoiceNoteRecordingAndPlayback();
        StopSplashVideo();
        ClearTransientVaultSecrets();
        ClearActivePairingCode();
        CloseAllPopOuts();
        _client?.Dispose();
        DisposeOsNotifier();
        base.OnClosed(e);
    }
}

public partial class MainWindow
{
    // ----- the private tab, the brain picker -----

    /// <summary>
    /// Closing the private tab: warn once (everything in it is gone for good), unless the owner already
    /// said not to ask again. Either way the tab itself is wiped and the chief's chat is shown next.
    /// </summary>
    private async void OnClosePrivateTab(object sender, RoutedEventArgs e)
    {
        if (_crew is null) return;
        if (!_prefs.PrivateTabSkipCloseWarning)
        {
            var ok = await AskAsync("Close the private tab?",
                "Everything said here is gone for good once this closes — it was never kept anywhere else either.",
                "Close", "Keep it open", checkbox: "Don't ask again");
            if (!ok) return;
            if (DialogCheckbox.IsChecked == true) { _prefs.PrivateTabSkipCloseWarning = true; _prefs.Save(); }
        }
        _crew.ClosePrivateTab();
        Go(View.Chief, returning: true);
        NavInbox.Focus();
    }

    private void OnBrainButton(object sender, RoutedEventArgs e)
    {
        if (_crew is null) return;
        var picked = _crew.ChiefBrain;
        var def = _lastStatus?.DefaultBrain ?? "";
        var options = new List<Choice>
        {
            new() { Name = "", Title = "The service's default" + (def.Length > 0 ? $" ({def})" : ""), On = picked is null, Detail = "Whatever the service's settings say." },
        };
        if (_chiefDetail?.Model?.Choices is { Count: > 0 } choices)
            options.AddRange(choices.Select(c => new Choice
            {
                Name = c.Name, On = picked == c.Name, Enabled = c.Available,
                Title = c.Label.Length > 0 && c.Label != c.Name ? $"{c.Name} — {c.Label}" : c.Name,
                Detail = c.Model, Warn = c.Available ? "" : (c.Configured ? "Not ready: " : "Unavailable: ") + BrainStatusSanitizer.Sanitize(c.Missing),
            }));
        else
            options.AddRange((_lastStatus?.Brains ?? new Dictionary<string, BrainStatus>()).Select(b => new Choice
            {
                Name = b.Key, On = picked == b.Key, Enabled = b.Value.State == "ready",
                Title = $"{b.Key} — {b.Value.Label}", Detail = b.Value.Model,
                Warn = b.Value.State == "ready" ? "" : $"Not ready: {BrainStatusSanitizer.Sanitize(b.Value.OwnerAction ?? b.Value.Detail ?? b.Value.State)}",
            }));
        BrainOptions.ItemsSource = options;
        BrainMenu.IsOpen = true;
    }

    private void OnBrainOption(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: Choice choice } || _crew is null) return;
        BrainMenu.IsOpen = false;
        _crew.ChiefBrain = choice.Name.Length == 0 ? null : choice.Name;
        _prefs.ChiefBrain = _crew.ChiefBrain;
        _prefs.Save();
        UpdateChiefLine();
    }

    // ----- the "more" menu: start fresh, activity -----

    private async void OnStartFresh(object sender, RoutedEventArgs e)
    {
        MoreMenu.IsOpen = false;
        await StartFreshAsync();
    }

    /// <summary>A new conversation with the chief (from its chat's ... menu, or its row's right-click menu).</summary>
    private async Task StartFreshAsync()
    {
        if (_crew is null || _client is null || _pairing is null) return;
        if (_view != View.Chief)
        {
            await AskAsync("Start fresh", "A bot's chat is a thread: start a new one with New thread on its page. Start fresh is for the chief's chat.", "OK");
            return;
        }
        if (!await AskAsync("Start a new conversation with the chief?",
                "This conversation stays on the service: open the chief's panel and find it under History. The chief starts the new one with no memory of this chat (its Soul and MEMORY.md still apply).",
                "Start fresh", "Keep this one"))
            return;
        _prefs.ChiefSession = $"windows-{_pairing.NodeId}-{DateTime.Now:yyyyMMddHHmmss}";
        _prefs.Save();
        var old = _crew;
        old.Changed -= Render;
        _crew = new CrewSession(_client, () => _pairing!.Token, SessionId) { ChiefBrain = old.ChiefBrain };
        _crew.Changed += Render;
        _chatSignature = _pinnedSignature = "";
        try
        {
            await _crew.RefreshTeamAsync();
            await _crew.RefreshCommandsAsync();
        }
        catch (ApiException ex) { ShowError(ex); }
        Go(View.Chief);
    }

    private async void OnActivity(object sender, RoutedEventArgs e)
    {
        MoreMenu.IsOpen = false;
        if (_client is null) return;
        try
        {
            var records = await _client.AuditAsync(Token, 200);
            var lines = records.AsEnumerable().Reverse().Select(r =>
            {
                string Get(string key) => r.TryGetProperty(key, out var v) ? v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString() ?? "" : v.ToString() : "";
                var at = Times.Short(Get("at") is { Length: > 0 } a ? a : Get("ts"));
                var extra = string.Join(" · ", new[] { "action", "bot", "decided_by", "status", "door", "approval_id", "task_id", "tool" }
                    .Select(k => (k, v: Get(k))).Where(p => p.v.Length > 0 && p.v != "null").Select(p => $"{p.k} {p.v}"));
                return $"{at}  {Get("event")}" + (extra.Length > 0 ? "\n      " + extra : "");
            });
            ShowViewer("Activity — the audit log", $"The latest {records.Count} records, newest first. Every tool call, approval and settings change is written here; nothing can run unlogged.",
                records.Count == 0 ? "(no records yet)" : string.Join("\n", lines));
        }
        catch (ApiException ex) when (ex.HttpCode == 403)
        {
            await AskAsync("Activity", "This PC was not given the status capability, so it cannot read the audit log. Pair it again with that capability to see it.", "OK");
        }
        catch (ApiException ex) { ShowError(ex); }
    }

    // ----- alerts: a sound and a taskbar flash, by each bot's own switches -----

    [StructLayout(LayoutKind.Sequential)]
    private struct FlashInfo
    {
        public uint Size;
        public IntPtr Window;
        public uint Flags;
        public uint Count;
        public uint Timeout;
    }

    [DllImport("user32.dll")]
    private static extern bool FlashWindowEx(ref FlashInfo info);

    private bool AlertOn(string botId, string alert) => !_alertPrefs.TryGetValue(botId, out var voice) || voice.Alert(alert);

    /// <summary>After a poll: a new approval waiting, a task done, a task failed — each alerts if that bot's switch is on.</summary>
    private void CheckAlerts()
    {
        if (_crew is null) return;
        var reviewIds = _crew.Review.Select(a => a.Id).ToHashSet();
        var tasks = _crew.Bots.ToDictionary(b => b.Id, b => (b.Tasks.Done, b.Tasks.Failed));
        if (_alertsPrimed)
        {
            var notes = AlertEvaluator.Evaluate(_crew.Review, _crew.Bots, _seenReview, _seenTasks, AlertOn);
            if (notes.Count > 0)
            {
                Alert();
                // Show the most urgent notification (or the latest one) as a native Windows OS banner.
                var lead = notes.FirstOrDefault(n => n.Kind == OsNotificationKind.ApprovalNeeded)
                    ?? notes.FirstOrDefault(n => n.Kind == OsNotificationKind.TaskFailed)
                    ?? notes[0];
                if (notes.Count > 1)
                {
                    lead = new OsNotification(
                        lead.Kind,
                        lead.Title,
                        $"{lead.Body} (+{notes.Count - 1} more update{(notes.Count - 1 == 1 ? "" : "s")})",
                        lead.BotId,
                        lead.TargetId);
                }
                ShowOsToast(lead);
            }
        }
        _seenReview = reviewIds;
        _seenTasks = tasks;
        _alertsPrimed = true;
    }

    /// <summary>Every alert sound this PC can offer, by the name <see cref="LocalPrefs.AlertSound"/> stores.</summary>
    internal static readonly Dictionary<string, System.Media.SystemSound> AlertSounds = new()
    {
        ["Asterisk"] = System.Media.SystemSounds.Asterisk,
        ["Beep"] = System.Media.SystemSounds.Beep,
        ["Exclamation"] = System.Media.SystemSounds.Exclamation,
        ["Hand"] = System.Media.SystemSounds.Hand,
        ["Question"] = System.Media.SystemSounds.Question,
    };

    private void Alert(bool force = false)
    {
        (AlertSounds.TryGetValue(_prefs.AlertSound ?? "", out var sound) ? sound : System.Media.SystemSounds.Asterisk).Play();
        if (IsActive && !force) return;
        var info = new FlashInfo
        {
            Size = (uint)Marshal.SizeOf<FlashInfo>(), Window = new WindowInteropHelper(this).Handle,
            Flags = 0x3 | 0xC, // the caption and the taskbar button, until the window comes to the front
            Count = 3, Timeout = 0,
        };
        if (info.Window != IntPtr.Zero) FlashWindowEx(ref info);
    }
}
