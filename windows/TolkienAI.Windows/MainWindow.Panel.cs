using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using TolkienAI.Client;

namespace TolkienAI.Windows;

// The right-hand side: the bot detail panel — Overview, then the settings sections (their forms are in
// MainWindow.Settings.cs) — the "more" menu on the chat header, and find. What the panel shows is read
// from the service; what it saves goes through PATCH and PUT /api/v1/bots/{id} and the section 10 calls.
public partial class MainWindow
{
    private ServiceStatus? _lastStatus;
    private List<ChatMessage> _findHits = new();
    private int _findIndex;
    private string _panelBotId = "";
    private bool _filling;                      // the forms are being filled from the bot: not the owner typing

    internal static readonly TimeSpan PanelAvatarVideoOpenTimeout = TimeSpan.FromMilliseconds(2000);
    private string? _panelAvatarVideoKey;        // "{templateId}/{state}" of the clip now playing, or null when showing the still face
    private readonly HashSet<string> _panelAvatarVideoFailed = new(); // clip keys that failed to open this session: never retried, straight to the still face
    private DispatcherTimer? _panelAvatarVideoWatchdog;
    private bool AnimatedAvatarsOn => _prefs.AnimatedAvatarsEnabled ?? true;

    private void InitPanel()
    {
        PreviewKeyDown += (_, e) =>
        {
            if (MainPanel.Visibility != Visibility.Visible || DialogOverlay.Visibility == Visibility.Visible) return;
            if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control && ChatView.Visibility == Visibility.Visible)
            {
                e.Handled = true;
                OpenFind();
            }
            else if (e.Key == Key.Escape)
            {
                if (ViewerOverlay.Visibility == Visibility.Visible) { e.Handled = true; ViewerOverlay.Visibility = Visibility.Collapsed; }
                else if (SettingsOverlay.Visibility == Visibility.Visible) { e.Handled = true; SettingsOverlay.Visibility = Visibility.Collapsed; }
                else if (FindBar.Visibility == Visibility.Visible) { e.Handled = true; CloseFind(); }
                else if (NewOverlay.Visibility == Visibility.Visible) { e.Handled = true; NewOverlay.Visibility = Visibility.Collapsed; }
                else if (ReviewOverlay.Visibility == Visibility.Visible) { e.Handled = true; OnReviewClose(this, e); }
            }
        };
    }

    // ----- the bot detail panel -----

    /// <summary>The bot the page on screen is about: the chief in its chat, otherwise the open bot.</summary>
    private string CurrentBotId => _view == View.Chief || _crew?.OpenBot is null ? "chief" : _crew.OpenBot.Bot.Id;

    private async void OnTogglePanel(object sender, RoutedEventArgs e)
    {
        if (DetailPanel.Visibility == Visibility.Visible) { OnClosePanel(sender, e); return; }
        await ShowPanelAsync(CurrentBotId);
    }

    private async Task ShowPanelAsync(string botId)
    {
        if (_crew is null) return;
        ClearError();
        try
        {
            // The panel shows the open bot. In the chief's chat no bot is open yet, so open the chief.
            if (_crew.OpenBot?.Bot.Id != botId) await _crew.OpenBotAsync(botId);
            if (_lastStatus is null) await RefreshChiefAsync(); // the brains and tools on offer
        }
        catch (Exception ex) { ShowError(ex); return; }
        DetailPanel.Visibility = Visibility.Visible;
        BrainChipBox.Visibility = Visibility.Collapsed; // make room for the title
        BrowserChipBox.Visibility = Visibility.Collapsed;
        RenderPanel(refill: true);                      // a bot the panel was not showing: its files load too
    }

    private void OnClosePanel(object sender, RoutedEventArgs e)
    {
        _panelBotId = "";                               // opening it again reads everything afresh
        _panelAvatarVideoKey = null;
        StopPanelAvatarVideo();
        DetailPanel.Visibility = Visibility.Collapsed;
        BrainChipBox.Visibility = _view == View.Chief ? Visibility.Visible : Visibility.Collapsed;
        UpdateBrowserChip();
    }

    private static string ToolName(JsonElement tool) => tool.ValueKind switch
    {
        JsonValueKind.String => tool.GetString() ?? "",
        JsonValueKind.Object when tool.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String
            => name.GetString() ?? "",
        _ => "",
    };

    /// <summary>
    /// Draws the panel for the open bot. The read-only parts (Overview, History, Usage) follow every
    /// refresh; the forms are filled only when the panel opens, the bot changes or a save lands
    /// (<paramref name="refill"/>), so a poll never overwrites what the owner is typing.
    /// </summary>
    private void RenderPanel(bool refill)
    {
        if (_crew?.OpenBot is not { } detail || PanelOverview is null) return;
        var bot = detail.Bot;
        var switched = bot.Id != _panelBotId;          // another bot (or the panel just opened): its own files, freshly read
        if (switched) refill = true;
        _panelBotId = bot.Id;
        var chief = bot.IsChief;

        PanelAvatar.Source = AvatarsFor.Bot(bot);
        UpdatePanelAvatarVideo(bot);
        PanelTitle.Text = bot.Name;
        PanelSubtitle.Text = chief ? "the chief" : bot.Role.Length == 0 ? "no blurb yet" : bot.Role;

        // Overview
        var facts = new List<Fact>
        {
            new("Status", Transcript.StatusWord(bot.Status)),
            new("Blurb", chief && (bot.Role.Length == 0 || bot.Role == "the chief") ? "talks with you, hands out the work, reports back" : bot.Role.Length == 0 ? "—" : bot.Role),
            new("Group", bot.Group.Length > 0 ? bot.Group : chief ? Departments.Headquarters : "none yet"),
            new("LLM (brain)", (string.IsNullOrEmpty(bot.BrainEffective) ? "—" : bot.BrainEffective!) + (bot.Brain is null ? " (the chief's default)" : "")),
            new("Tools", bot.Tools.Count == 0 ? "chat-only" : $"{bot.Tools.Count} allowed"),
            new("Tasks", $"{bot.Tasks.Open} open · {bot.Tasks.Done} done · {bot.Tasks.Failed} failed"),
            new("Threads", bot.ThreadCount.ToString()),
        };
        if (bot.LastActivity is { } last) facts.Add(new Fact("Last activity", $"{Times.Short(last.At)} — {last.Preview}"));
        if (!string.IsNullOrEmpty(bot.CreatedAt)) facts.Add(new Fact("Made", Times.Short(bot.CreatedAt)));
        PanelOverview.ItemsSource = facts;

        // History: this bot's chats and tasks
        PanelHistory.ItemsSource = detail.Threads.Take(30).Select(t => new ThreadRow(t)).ToList();
        PanelHistoryLine.Text = detail.Threads.Count == 0 ? (chief ? "Tasks the chief worked on itself show here." : "No tasks yet.")
            : $"{detail.Tasks.Count} task(s) in the last 100: {detail.Tasks.Count(t => t.Status == "done")} done, "
              + $"{detail.Tasks.Count(t => t.Status == "failed")} failed, {detail.Tasks.Count(t => t.IsOpen)} open. Click a thread to open it.";

        // Usage: the bot's own bucket in the token counter
        PanelUsage.ItemsSource = new[] { Tile("Since reset", bot.Usage.SinceReset), Tile("All time", bot.Usage.AllTime) };
        PanelUsageNote.Text = (chief ? "The chief's bucket is everything no bot spent. " : "")
            + "Cost is only meaningful on metered LLMs (brains); subscription and free-tier ones read $0.";

        DevicesLine.Text = chief && _lastStatus is { } st
            ? $"{st.PairedNodes} device(s) are paired with the chief, this PC included. Pair or remove devices on the machine running the service; this PC is under Status."
            : "";

        if (!refill) return;
        FillSettings(detail);
        if (switched)
        {
            ClearPanelData();
            _ = LoadPanelDataAsync(bot.Id);
        }
    }

    // ----- the "more" menu -----

    private void OnMore(object sender, RoutedEventArgs e)
    {
        MenuUsage.Text = _view != View.Chief ? "see this bot's panel"
            : _crew is null || _crew.SessionTurns == 0 ? "no turns yet"
            : $"{_crew.SessionTokens:N0} tokens this conversation";
        var any = _rows.Count > 0;
        MenuFind.IsEnabled = any;
        MenuCopy.IsEnabled = any;
        MenuDownload.IsEnabled = any;
        MoreMenu.IsOpen = true;
    }

    /// <summary>The chat on screen as Markdown: your messages, the answers, and how each approval ended.</summary>
    private string ThreadAsMarkdown()
    {
        var who = ChatTitle.Text;
        var md = new StringBuilder();
        md.AppendLine($"# TolkienAI — conversation with {(_view == View.Chief ? "the chief" : who)}").AppendLine();
        md.AppendLine($"Exported {DateTime.Now:yyyy-MM-dd HH:mm} · session `{(_view == View.Chief ? SessionId : _crew?.OpenThreadId)}`").AppendLine();
        foreach (var item in _rows)
        {
            switch (item)
            {
                case ChatMessage m:
                    md.Append(Exports.MessageMarkdown(WhoSaid(m), m.Time, m.Text, m.Meta));
                    break;
                case ApprovalCard c:
                    md.AppendLine($"> **{c.Heading}**");
                    md.AppendLine(">");
                    md.AppendLine("> ```");
                    foreach (var line in c.Action.Split('\n')) md.AppendLine("> " + line.TrimEnd('\r'));
                    md.AppendLine("> ```");
                    md.AppendLine("> Why you were asked: " + c.Why);
                    md.AppendLine("> " + (c.IsPending ? "Still waiting for an answer." : c.Outcome)).AppendLine();
                    break;
                case WorkingRow w:
                    md.AppendLine($"_{who}: {w.Status}{(w.HasNote ? " — " + w.Note : "")}_").AppendLine();
                    break;
                case ChatNote n:
                    md.AppendLine("_" + n.Text + "_").AppendLine();
                    break;
            }
        }
        return md.ToString();
    }

    private async void OnCopyMarkdown(object sender, RoutedEventArgs e)
    {
        MoreMenu.IsOpen = false;
        try
        {
            Clipboard.SetText(ThreadAsMarkdown());
            await AskAsync("Copied", "This conversation is on the clipboard as Markdown.", "OK");
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            await AskAsync("Not copied", "Windows would not open the clipboard just now. Try again.", "OK");
        }
    }

    private async void OnDownloadMarkdown(object sender, RoutedEventArgs e)
    {
        MoreMenu.IsOpen = false;
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Save this conversation",
            FileName = $"tolkienai-chat-{DateTime.Now:yyyyMMdd-HHmm}.md",
            Filter = "Markdown (*.md)|*.md",
            DefaultExt = ".md",
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, ThreadAsMarkdown(), new UTF8Encoding(false));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await AskAsync("Not saved", "The file could not be written there. Choose another folder.", "OK");
        }
    }

    // ----- find in conversation -----

    private void OnFind(object sender, RoutedEventArgs e)
    {
        MoreMenu.IsOpen = false;
        OpenFind();
    }

    private void OpenFind()
    {
        FindBar.Visibility = Visibility.Visible;
        FindBox.Focus();
        FindBox.SelectAll();
        RunFind();
    }

    private void CloseFind()
    {
        FindBar.Visibility = Visibility.Collapsed;
        FindBox.Clear();
        Draft.Focus();
    }

    private void OnCloseFind(object sender, RoutedEventArgs e) => CloseFind();

    private void OnFindChanged(object sender, TextChangedEventArgs e)
    {
        if (FindCount is not null) RunFind();
    }

    private void OnFindKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        OnFindNext(sender, e);
    }

    private void OnFindNext(object sender, RoutedEventArgs e)
    {
        if (_findHits.Count == 0) return;
        _findIndex = (_findIndex + 1) % _findHits.Count;
        ShowHit();
    }

    private void RunFind()
    {
        var q = FindBox.Text.Trim();
        _findHits = q.Length == 0
            ? new List<ChatMessage>()
            : _rows.OfType<ChatMessage>().Where(m => m.Text.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        _findIndex = Math.Max(0, _findHits.Count - 1); // start at the most recent
        FindNext.IsEnabled = _findHits.Count > 1;
        if (q.Length == 0) { FindCount.Text = ""; return; }
        ShowHit();
    }

    private void ShowHit()
    {
        if (_findHits.Count == 0) { FindCount.Text = "no messages match"; return; }
        FindCount.Text = $"{_findIndex + 1} of {_findHits.Count} message(s)";
        if (ChatList.ItemContainerGenerator.ContainerFromItem(_findHits[_findIndex]) is FrameworkElement row)
            row.BringIntoView();
    }

    // ----- the chat-header avatar's live-state video: faces-robot templates and Murmur (letter) bots only;
    // every other template, and every other letter, stays stills-only -----

    private void UpdatePanelAvatarVideo(Bot bot)
    {
        var picked = AvatarsFor.Picks.GetValueOrDefault(bot.Id);
        var picture = bot.Look.Style == "image" ? Pictures.Picture(bot.Id, bot.Look.ImageUpdatedAt) : null;
        var draw = AvatarTemplates.Resolve(bot.Look.Style, picture is not null, picked);
        var templateId = AvatarTemplates.For(bot.Id, bot.IsChief, picked).Id;
        var state = AvatarsFor.State(bot);
        var letter = AvatarsFor.Letter(bot);

        Uri? uri = null;
        var animationsAllowed = AnimatedAvatarsOn && SystemParameters.ClientAreaAnimation;
        var canAnimate = animationsAllowed && draw == AvatarDraw.Template
            && RobotEmotionVideoAssets.TryGetStateUri(templateId, state, out uri) && uri is not null;
        if (!canAnimate && animationsAllowed && draw == AvatarDraw.Letter
            && MurmurLetterVideoAssets.TryGetLetterUri(letter, state, out uri) && uri is not null)
        {
            canAnimate = true;
        }

        var key = canAnimate
            ? draw == AvatarDraw.Letter ? $"murmur/{letter}/{state}" : $"{templateId}/{state}"
            : null;
        if (key is not null && _panelAvatarVideoFailed.Contains(key)) { canAnimate = false; key = null; } // already failed to open this session: don't retry, go straight to the still face
        if (key == _panelAvatarVideoKey) return; // the same clip (or the same "no clip") as last refresh: leave it playing
        _panelAvatarVideoKey = key;

        StopPanelAvatarVideo();
        if (canAnimate) TryStartPanelAvatarVideo(uri!, key!);
    }

    private void TryStartPanelAvatarVideo(Uri uri, string key)
    {
        try
        {
            PanelAvatar.Visibility = Visibility.Collapsed;
            PanelAvatarVideo.Visibility = Visibility.Visible;
            PanelAvatarVideo.Source = uri;
            PanelAvatarVideo.Position = TimeSpan.Zero;
            PanelAvatarVideo.Play();

            _panelAvatarVideoWatchdog = new DispatcherTimer { Interval = PanelAvatarVideoOpenTimeout };
            _panelAvatarVideoWatchdog.Tick += (_, _) => FallbackPanelAvatarToStatic(key);
            _panelAvatarVideoWatchdog.Start();
        }
        catch (Exception)
        {
            // No-hard-no: any playback/codec/COM exception falls back silently to the still face, never a crash.
            FallbackPanelAvatarToStatic(key);
        }
    }

    private void OnPanelAvatarVideoOpened(object sender, RoutedEventArgs e)
    {
        _panelAvatarVideoWatchdog?.Stop();
        _panelAvatarVideoWatchdog = null;
    }

    private void OnPanelAvatarVideoEnded(object sender, RoutedEventArgs e)
    {
        // A quiet ambient loop: start again from the top rather than freezing on the last frame.
        try
        {
            PanelAvatarVideo.Position = TimeSpan.Zero;
            PanelAvatarVideo.Play();
        }
        catch (Exception)
        {
            // Same no-hard-no as opening it: a replay failure falls back silently to the still face.
            FallbackPanelAvatarToStatic(_panelAvatarVideoKey);
        }
    }

    private void OnPanelAvatarVideoFailed(object? sender, ExceptionRoutedEventArgs e) => FallbackPanelAvatarToStatic(_panelAvatarVideoKey);

    private void FallbackPanelAvatarToStatic(string? failedKey)
    {
        if (failedKey is not null) _panelAvatarVideoFailed.Add(failedKey); // remember it so the next refresh doesn't flicker retrying it
        _panelAvatarVideoKey = null; // so the next refresh re-evaluates rather than treating "still face" as already current
        StopPanelAvatarVideo();
    }

    private void StopPanelAvatarVideo()
    {
        _panelAvatarVideoWatchdog?.Stop();
        _panelAvatarVideoWatchdog = null;
        PanelAvatarVideo.Visibility = Visibility.Collapsed;
        PanelAvatar.Visibility = Visibility.Visible;
        try
        {
            PanelAvatarVideo.Stop();
            PanelAvatarVideo.Close();
            PanelAvatarVideo.Source = null;
        }
        catch (Exception) { /* closing an already-stopped player: nothing to fall back to */ }
    }

    private void OnAnimatedAvatarsToggled(object sender, RoutedEventArgs e)
    {
        if (_filling) return;
        _prefs.AnimatedAvatarsEnabled = AnimatedAvatarsToggle.IsChecked == true;
        _prefs.Save();
        _panelAvatarVideoKey = null; // force the next refresh to re-evaluate under the new setting
        if (_crew?.OpenBot is not null) RenderPanel(refill: false);
    }
}
