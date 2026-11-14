using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using TolkienAI.Client;

namespace TolkienAI.Windows;

// The right-hand side: the bot detail panel (collapsible sections: Overview, Identity, Soul, Skills,
// Model, Access, History, Usage), the "more" menu on the chat header, and find. What the panel shows
// is read from the service; what it saves goes through PATCH /api/v1/bots/{id}.
// Memory, Library, Routines, Permissions and Voice & alerts are later slices and are not here.
public partial class MainWindow
{
    private ServiceStatus? _lastStatus;
    private List<ChatMessage> _findHits = new();
    private int _findIndex;
    private string _panelBotId = "";
    private string _panelColor = "";
    private bool _filling;                      // the forms are being filled from the bot: not the owner typing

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
                if (FindBar.Visibility == Visibility.Visible) { e.Handled = true; CloseFind(); }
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
        RenderPanel(refill: true);
    }

    private void OnClosePanel(object sender, RoutedEventArgs e)
    {
        DetailPanel.Visibility = Visibility.Collapsed;
        BrainChipBox.Visibility = _view == View.Chief ? Visibility.Visible : Visibility.Collapsed;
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
        if (bot.Id != _panelBotId) refill = true;
        _panelBotId = bot.Id;
        var chief = bot.IsChief;

        PanelAvatar.Source = Avatars.For(bot.Avatar, bot.Name);
        PanelTitle.Text = bot.Name;
        PanelSubtitle.Text = chief ? "the chief" : bot.Role.Length == 0 ? "no role yet" : bot.Role;

        // Overview
        var facts = new List<Fact>
        {
            new("Status", Transcript.StatusWord(bot.Status)),
            new("Role", chief ? "talks with you, hands out the work, reports back" : bot.Role.Length == 0 ? "—" : bot.Role),
            new("Group", bot.Group.Length > 0 ? bot.Group : chief ? Departments.Headquarters : "none yet"),
            new("Brain", (string.IsNullOrEmpty(bot.BrainEffective) ? "—" : bot.BrainEffective!) + (bot.Brain is null ? " (the chief's default)" : "")),
            new("Tools", bot.Tools.Count == 0 ? "chat-only" : $"{bot.Tools.Count} allowed"),
            new("Tasks", $"{bot.Tasks.Open} open · {bot.Tasks.Done} done · {bot.Tasks.Failed} failed"),
            new("Threads", bot.ThreadCount.ToString()),
        };
        if (bot.LastActivity is { } last) facts.Add(new Fact("Last activity", $"{Times.Short(last.At)} — {last.Preview}"));
        if (!string.IsNullOrEmpty(bot.CreatedAt)) facts.Add(new Fact("Made", Times.Short(bot.CreatedAt)));
        PanelOverview.ItemsSource = facts;

        // History: this bot's chats and tasks
        PanelHistory.ItemsSource = detail.Threads.Take(30).Select(t => new ThreadRow(t)).ToList();
        PanelHistoryLine.Text = detail.Threads.Count == 0 ? "No chats or tasks yet."
            : $"{detail.Tasks.Count} task(s) in the last 100: {detail.Tasks.Count(t => t.Status == "done")} done, "
              + $"{detail.Tasks.Count(t => t.Status == "failed")} failed, {detail.Tasks.Count(t => t.IsOpen)} open. Click a thread to open it.";

        // Usage: the bot's own bucket in the token counter
        PanelUsage.ItemsSource = new[] { Tile("Since reset", bot.Usage.SinceReset), Tile("All time", bot.Usage.AllTime) };
        PanelUsageNote.Text = chief ? "The chief's bucket is everything no bot spent."
            : "Cost is only meaningful on metered brains; subscription and free-tier brains read $0.";

        DevicesLine.Text = chief && _lastStatus is { } st
            ? $"{st.PairedNodes} device(s) are paired with the chief, this PC included. Pair or remove devices on the server; this PC is under Status."
            : "";

        if (!refill) return;
        _filling = true;
        try
        {
            // Identity
            PanelName.Text = bot.Name;
            PanelRole.Text = bot.Role;
            PanelGlyph.Text = bot.Avatar.Glyph;
            PanelGroup.Text = bot.Group;
            _panelColor = bot.Avatar.Color;
            PanelNameRole.Visibility = chief ? Visibility.Collapsed : Visibility.Visible;
            PanelChiefIdentity.Visibility = chief ? Visibility.Visible : Visibility.Collapsed;
            PanelGroups.ItemsSource = Departments.GroupNames(_crew.Bots);
            SavedIdentity.Visibility = Visibility.Collapsed;

            // Soul
            PanelSoul.Text = bot.Personality ?? "";
            PanelSoulForm.Visibility = chief ? Visibility.Collapsed : Visibility.Visible;
            PanelChiefSoul.Visibility = chief ? Visibility.Visible : Visibility.Collapsed;
            SavedSoul.Visibility = Visibility.Collapsed;

            // Model: the bot's preferred brain, or the chief's default
            var status = _lastStatus;
            if (chief)
            {
                PanelBrains.ItemsSource = null;
                PanelModelNote.Text = $"The chief runs on the default brain ({(string.IsNullOrEmpty(bot.BrainEffective) ? status?.DefaultBrain ?? "—" : bot.BrainEffective)}). "
                                      + "Change it in the service's settings; every bot set to \"the chief's default\" follows.";
            }
            else
            {
                var brains = new List<Choice>
                {
                    new() { Name = "", Title = "The chief's default" + (string.IsNullOrEmpty(status?.DefaultBrain) ? "" : $" ({status!.DefaultBrain})"), On = bot.Brain is null },
                };
                foreach (var (name, b) in status?.Brains ?? new Dictionary<string, BrainStatus>())
                    brains.Add(new Choice
                    {
                        Name = name, Title = name, On = bot.Brain == name,
                        Detail = string.Join(" · ", new[] { b.Label, b.Model, b.Kind == "standard" ? "" : b.Kind, b.State == "ready" ? "" : b.State }.Where(x => !string.IsNullOrEmpty(x))),
                    });
                PanelBrains.ItemsSource = brains;
                PanelModelNote.Text = status is null ? "The list of brains has not been read yet." : "Which brain this bot's tasks run on.";
            }
            PanelModelSave.Visibility = chief ? Visibility.Collapsed : Visibility.Visible;
            SavedModel.Visibility = Visibility.Collapsed;

            // Access: which of the chief's tools this bot may use
            var all = status?.Tools.Select(ToolName).Where(n => n.Length > 0).ToList() ?? new List<string>();
            if (all.Count == 0) all = bot.Tools.ToList();
            if (chief)
            {
                PanelTools.ItemsSource = null;
                ToolChips.ItemsSource = all;
                ToolsLine.Text = "The chief has every tool; each bot's tools are cut from these. Every use still goes through the command policy and your approvals.";
                PolicyLine.Text = status is null ? "" : $"Command policy {status.Policy.CommandPolicy} · command execution {(status.Policy.CommandExecutionEnabled ? "on" : "off")}. "
                    + $"{status.Policy.AllowlistedForms} exact command form(s) run without asking; everything else asks you first, in the chat.";
            }
            else
            {
                ToolChips.ItemsSource = null;
                PanelTools.ItemsSource = all.Select(t => new Choice { Name = t, On = bot.Tools.Contains(t) }).ToList();
                ToolsLine.Text = "Tick the tools this bot may use. None ticked is chat-only, the default.";
                PolicyLine.Text = "A tool here never loosens its leash: the allowlist, your approvals and the file jail still apply.";
            }
            PanelAccessSave.Visibility = chief ? Visibility.Collapsed : Visibility.Visible;
            SavedAccess.Visibility = Visibility.Collapsed;
        }
        finally { _filling = false; }
        RenderIdentity();
        OnSoulChanged(this, null!);
        OnBrainPicked(this, null!);
        OnToolTicked(this, null!);
    }

    private Bot? PanelBot => _crew?.OpenBot?.Bot;

    // -- Identity --

    private BotFields IdentityChanges(Bot bot)
    {
        var name = PanelName.Text.Trim();
        var role = PanelRole.Text.Trim();
        var glyph = PanelGlyph.Text.Trim();
        var group = PanelGroup.Text.Trim();
        return new BotFields(
            Name: !bot.IsChief && name.Length > 0 && name != bot.Name ? name : null,
            Role: !bot.IsChief && role != bot.Role ? role : null,
            AvatarGlyph: glyph.Length > 0 && glyph != bot.Avatar.Glyph ? glyph : null,
            AvatarColor: !string.Equals(_panelColor, bot.Avatar.Color, StringComparison.OrdinalIgnoreCase) ? _panelColor : null,
            Group: group != bot.Group ? group : null);
    }

    private void RenderIdentity()
    {
        if (PanelBot is not { } bot || PanelSwatches is null || SaveIdentity is null) return;
        PanelSwatches.ItemsSource = Departments.AvatarPalette
            .Select(hex => new Swatch { Hex = hex, Selected = string.Equals(hex, _panelColor, StringComparison.OrdinalIgnoreCase) }).ToList();
        var glyph = PanelGlyph.Text.Trim();
        PanelAvatarPreview.Source = Avatars.For(_panelColor, glyph.Length > 0 ? glyph : bot.Avatar.Glyph);
        SaveIdentity.IsEnabled = !IdentityChanges(bot).IsEmpty && !_working;
    }

    private void OnIdentityChanged(object sender, TextChangedEventArgs e)
    {
        if (_filling) return;
        if (SavedIdentity is not null) SavedIdentity.Visibility = Visibility.Collapsed;
        RenderIdentity();
    }

    private void OnSwatchClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: Swatch swatch }) return;
        _panelColor = swatch.Hex;
        SavedIdentity.Visibility = Visibility.Collapsed;
        RenderIdentity();
    }

    private void OnPanelGroupPick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: string group }) PanelGroup.Text = group;
    }

    private async void OnSaveIdentity(object sender, RoutedEventArgs e)
    {
        if (PanelBot is { } bot) await SaveAsync(bot.Id, IdentityChanges(bot), SavedIdentity);
    }

    // -- Soul --

    private void OnSoulChanged(object sender, TextChangedEventArgs e)
    {
        if (_filling || PanelBot is not { } bot || SaveSoul is null) return;
        PanelSoulCount.Text = $"{PanelSoul.Text.Length:N0} / 2,000 · added to {bot.Name}'s prompt on every task.";
        SaveSoul.IsEnabled = PanelSoul.Text.Trim() != (bot.Personality ?? "").Trim() && !_working;
        if (e is not null) SavedSoul.Visibility = Visibility.Collapsed;
    }

    private async void OnSaveSoul(object sender, RoutedEventArgs e)
    {
        if (PanelBot is { } bot) await SaveAsync(bot.Id, new BotFields(Personality: PanelSoul.Text.Trim()), SavedSoul);
    }

    // -- Model --

    private string PickedBrain => (PanelBrains.ItemsSource as IEnumerable<Choice>)?.FirstOrDefault(c => c.On)?.Name ?? "";

    private void OnBrainPicked(object sender, RoutedEventArgs e)
    {
        if (_filling || PanelBot is not { } bot || SaveModel is null || PanelBrains.ItemsSource is null) return;
        var picked = PickedBrain;
        SaveModel.IsEnabled = picked != (bot.Brain ?? "") && !_working;
        var abliterated = picked.Length > 0 && _lastStatus?.Brains.TryGetValue(picked, out var b) == true && b.Kind == "abliterated";
        PanelBrainWarning.Text = abliterated
            ? $"An abliterated brain: every task for {bot.Name} will show the warning and ask you to confirm first. Short jobs only."
            : "";
        PanelBrainWarning.Visibility = abliterated ? Visibility.Visible : Visibility.Collapsed;
        if (e is not null) SavedModel.Visibility = Visibility.Collapsed;
    }

    private async void OnSaveModel(object sender, RoutedEventArgs e)
    {
        if (PanelBot is { } bot) await SaveAsync(bot.Id, new BotFields(Brain: PickedBrain), SavedModel);
    }

    // -- Access --

    private List<string> TickedTools => (PanelTools.ItemsSource as IEnumerable<Choice>)?.Where(c => c.On).Select(c => c.Name).ToList() ?? new List<string>();

    private void OnToolTicked(object sender, RoutedEventArgs e)
    {
        if (_filling || PanelBot is not { } bot || SaveAccess is null || PanelTools.ItemsSource is null) return;
        SaveAccess.IsEnabled = !TickedTools.ToHashSet().SetEquals(bot.Tools) && !_working;
        if (e is not null) SavedAccess.Visibility = Visibility.Collapsed;
    }

    private async void OnSaveAccess(object sender, RoutedEventArgs e)
    {
        if (PanelBot is { } bot) await SaveAsync(bot.Id, new BotFields(Tools: TickedTools), SavedAccess);
    }

    /// <summary>One section's Save: send only what changed, then refill the forms from the server's answer.</summary>
    private async Task SaveAsync(string botId, BotFields changes, TextBlock saved)
    {
        if (_crew is null || _working || changes.IsEmpty) return;
        _working = true;
        ClearError();
        try
        {
            await _crew.EditBotAsync(botId, changes);
            _working = false;
            RenderPanel(refill: true);
            saved.Visibility = Visibility.Visible;
        }
        catch (Exception ex) { ShowError(ex); } // the server's own words: a name taken, a glyph too long, an unknown brain
        finally
        {
            _working = false;
            RenderIdentity();
        }
    }

    // -- History --

    private async void OnPanelThreadClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ThreadRow row } && PanelBot is { } bot) await OpenThreadAsync(row.Id, bot.Id);
    }

    // ----- the "more" menu -----

    private void OnMore(object sender, RoutedEventArgs e)
    {
        MenuUsage.Text = _view != View.Chief ? "see this bot's panel"
            : _crew is null || _crew.SessionTurns == 0 ? "no turns yet"
            : $"{_crew.SessionTokens:N0} tok this conversation";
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
                    md.AppendLine($"**{(m.IsMine ? "You" : m.HasTag ? $"TolkienAI ({m.Tag})" : who)}**{(m.HasTime ? " · " + m.Time : "")}").AppendLine();
                    md.AppendLine(m.Text).AppendLine();
                    if (m.HasMeta)
                    {
                        foreach (var line in m.Meta.Split('\n')) md.AppendLine("> " + line.TrimEnd('\r'));
                        md.AppendLine();
                    }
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
}
