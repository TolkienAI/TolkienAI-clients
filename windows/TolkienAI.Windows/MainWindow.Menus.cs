using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using TolkienAI.Client;

namespace TolkienAI.Windows;

// The ways into a bot's settings panel and the right-click menus. The panel itself is MainWindow.Panel.cs
// and MainWindow.Settings.cs; this file only gets the owner to it, and gives each row and bubble a menu whose
// every item does something. Close/reopen/delete a thread, and delete a bot, call a service contract this
// client builds against but has not confirmed is live (docs/SESSIONS-API-ASSUMED.md) — IsMissingEndpoint()
// says so plainly instead of pretending the action worked.
public partial class MainWindow
{
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(2.4) };

    /// <summary>A short line over the chat that goes away by itself ("Copied").</summary>
    private void ShowToast(string text)
    {
        if (Toast is null) return;
        ToastText.Text = text;
        Toast.Visibility = Visibility.Visible;
        _toastTimer.Stop();
        _toastTimer.Tick -= OnToastTick;
        _toastTimer.Tick += OnToastTick;
        _toastTimer.Start();
    }

    private void OnToastTick(object? sender, EventArgs e)
    {
        _toastTimer.Stop();
        Toast.Visibility = Visibility.Collapsed;
        ToastText.Text = "";
    }

    /// <summary>
    /// What a menu item was opened on: the data behind the row or bubble that was right-clicked. Read from the
    /// menu's PlacementTarget (set by WPF when the menu opens), so it does not depend on binding inheritance.
    /// </summary>
    private static (object? Data, FrameworkElement? Target) MenuTarget(object sender)
    {
        if (sender is MenuItem { Parent: ContextMenu { PlacementTarget: FrameworkElement target } })
            return (target.DataContext, target);
        return ((sender as FrameworkElement)?.DataContext, sender as FrameworkElement);
    }

    private static string? BotIdOf(object? data) => data switch { BotRow row => row.Id, MapBot bot => bot.Id, LiveBotRow live => live.BotId, _ => null };
    private static string? BotNameOf(object? data) => data switch { BotRow row => row.Name, MapBot bot => bot.Name, LiveBotRow live => live.BotName, _ => null };

    // ----- the ways into the settings panel -----

    /// <summary>Opens a bot (its chat for the chief, its threads for any other) with its settings panel beside it.</summary>
    private async Task OpenSettingsAsync(string id)
    {
        if (_crew is null) return;
        await OpenBotAsync(id);
        if (id != "chief" && _crew.OpenBot?.Bot.Id != id) return;      // it did not open: the error is on screen
        if (DetailPanel.Visibility != Visibility.Visible || _panelBotId != id) await ShowPanelAsync(id);
    }

    /// <summary>Opens the bot's customization (Identity) settings directly when clicking its avatar/icon.</summary>
    private async Task OpenCustomizationAsync(string id)
    {
        await OpenSettingsAsync(id);
        if (DetailPanel.Visibility != Visibility.Visible || _panelBotId != id) return;
        SecOverview.IsChecked = false;
        SecIdentity.IsChecked = true;
    }

    private async void OnBotAvatarClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (BotIdOf((sender as FrameworkElement)?.DataContext) is { } id)
            await OpenCustomizationAsync(id);
    }

    private async void OnChatAvatarClick(object sender, RoutedEventArgs e)
    {
        if (_view == View.Private) return;
        await OpenCustomizationAsync(CurrentBotId);
    }

    private async void OnMapChiefAvatarClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        await OpenCustomizationAsync("chief");
    }

    private void OnInboxLabelClick(object sender, RoutedEventArgs e)
    {
        NavInbox.IsChecked = true;
        Go(View.Chief);
    }

    private async void OnPanelDeleteBot(object sender, RoutedEventArgs e)
    {
        if (_crew is null || PanelBot is not { } bot || bot.IsChief) return;
        await DeleteBotWithConfirmAsync(bot.Id, bot.Name, e);
    }

    private async Task DeleteBotWithConfirmAsync(string id, string name, RoutedEventArgs e)
    {
        if (_crew is null) return;
        if (!await AskAsync($"Delete {name} for good?",
                "Its threads, settings and memory go with it — this cannot be undone.",
                "Delete", "Keep it"))
            return;
        var wasOpen = _crew.OpenBot?.Bot.Id == id;
        try
        {
            await _crew.DeleteBotAsync(id);
            if (_panelBotId == id) OnClosePanel(this, e);
            if (wasOpen && _view is View.Threads or View.Thread) Go(View.Chief);
            ShowToast($"{name} deleted.");
        }
        catch (ApiException ex) when (ex.IsMissingEndpoint()) { ShowToast("This service cannot delete bots yet."); }
        catch (ApiException ex) { ShowError(ex); }
    }

    /// <summary>The gear on a row in the sidebar.</summary>
    private async void OnBotSettingsClick(object sender, RoutedEventArgs e)
    {
        if (BotIdOf((sender as FrameworkElement)?.DataContext) is { } id) await OpenSettingsAsync(id);
    }

    /// <summary>"Bot settings" in the ... menu: shows the panel for the bot on screen (and leaves it open if it is).</summary>
    private async void OnMoreSettings(object sender, RoutedEventArgs e)
    {
        MoreMenu.IsOpen = false;
        var id = CurrentBotId;
        if (DetailPanel.Visibility != Visibility.Visible || _panelBotId != id) await ShowPanelAsync(id);
    }

    // ----- right-click: a bot's row in the sidebar -----

    private async void OnMenuOpenSettings(object sender, RoutedEventArgs e)
    {
        if (BotIdOf(MenuTarget(sender).Data) is { } id) await OpenSettingsAsync(id);
    }

    private async void OnMenuNewThread(object sender, RoutedEventArgs e)
    {
        if (_crew is null || BotIdOf(MenuTarget(sender).Data) is not { } id) return;
        await OpenBotAsync(id);
        if (_crew.OpenBot?.Bot.Id == id) OnNewThread(this, e);
    }

    /// <summary>The chief's row: a new conversation with the chief (the same as Start fresh in its chat).</summary>
    private async void OnMenuNewConversation(object sender, RoutedEventArgs e)
    {
        if (_crew is null) return;
        Go(View.Chief);
        await StartFreshAsync();
    }

    /// <summary>Destroys the bot for good — the owner confirms first. The chief has no such item (ChiefRowMenu, not this one).</summary>
    private async void OnMenuDeleteBot(object sender, RoutedEventArgs e)
    {
        var data = MenuTarget(sender).Data;
        if (_crew is null || BotIdOf(data) is not { } id) return;
        var name = BotNameOf(data) ?? id;
        await DeleteBotWithConfirmAsync(id, name, e);
    }

    // ----- right-click: a thread -----

    /// <summary>Open/Close show only on an open thread, Reopen only on a closed one; Copy and Delete always do.</summary>
    private void OnThreadRowMenuOpened(object sender, RoutedEventArgs e)
    {
        if (sender is not ContextMenu { PlacementTarget: FrameworkElement { DataContext: ThreadRow row } } menu) return;
        foreach (var item in menu.Items.OfType<MenuItem>())
            item.Visibility = item.Tag switch
            {
                "open" => row.Closed ? Visibility.Collapsed : Visibility.Visible,
                "closed" => row.Closed ? Visibility.Visible : Visibility.Collapsed,
                _ => Visibility.Visible,
            };
    }

    private async void OnMenuOpenThread(object sender, RoutedEventArgs e)
    {
        if (_crew is null || MenuTarget(sender).Data is not ThreadRow row) return;
        await OpenThreadAsync(row.Id, _crew.OpenBot?.Bot.Id);
    }

    private async void OnMenuCopyThread(object sender, RoutedEventArgs e)
    {
        if (_crew is null || _client is null || _pairing is null || MenuTarget(sender).Data is not ThreadRow row) return;
        var bot = _crew.OpenBot?.Bot;
        try
        {
            var history = await _client.HistoryAsync(Token, row.Id, 200);
            if (history.Count == 0) { ShowToast("Nothing to copy: that thread has no messages yet."); return; }
            CopyText(Exports.ThreadMarkdown(bot?.Name ?? "bot", row.Title, row.Id, history, DateTime.Now), "Thread copied as Markdown.");
        }
        catch (ApiException ex) { ShowError(ex); }
    }

    /// <summary>Close keeps history and is restorable from the Closed view — it must never destroy anything.</summary>
    private async void OnMenuCloseThread(object sender, RoutedEventArgs e)
    {
        var (data, target) = MenuTarget(sender);
        if (_crew is null || data is not ThreadRow row) return;
        try
        {
            await _crew.CloseThreadAsync(row.Id);
            var leaving = _view == View.Threads ? target : null;
            await CollapseRowAsync(leaving);
            RenderThreads();
            RestoreRow(leaving);
            if (DetailPanel.Visibility == Visibility.Visible) RenderPanel(refill: true);
            ShowToast("Thread closed. Find it again under Closed.");
        }
        catch (ApiException ex) when (ex.IsMissingEndpoint()) { ShowToast("This service cannot close threads yet."); }
        catch (ApiException ex) { ShowError(ex); }
    }

    /// <summary>The row being closed shrinks and fades on its own; the rest of the list stays still.</summary>
    private static Task CollapseRowAsync(FrameworkElement? row)
    {
        if (row is null || !UiMotion.Enabled || row.ActualHeight <= 0) return Task.CompletedTask;
        var done = new TaskCompletionSource();
        row.IsHitTestVisible = false;
        var shrink = new DoubleAnimation(row.ActualHeight, 0, UiMotion.Exit) { EasingFunction = UiMotion.In };
        shrink.Completed += (_, _) => done.TrySetResult();
        row.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, UiMotion.Exit) { EasingFunction = UiMotion.In });
        row.BeginAnimation(MaxHeightProperty, shrink);
        return done.Task;
    }

    private static void RestoreRow(FrameworkElement? row)
    {
        if (row is null) return;
        row.BeginAnimation(MaxHeightProperty, null);
        row.BeginAnimation(OpacityProperty, null);
        row.IsHitTestVisible = true;
    }

    private async void OnMenuReopenThread(object sender, RoutedEventArgs e)
    {
        if (_crew is null || MenuTarget(sender).Data is not ThreadRow row) return;
        try
        {
            await _crew.ReopenThreadAsync(row.Id);
            RenderThreads();
            if (DetailPanel.Visibility == Visibility.Visible) RenderPanel(refill: true);
            ShowToast("Thread reopened.");
        }
        catch (ApiException ex) when (ex.IsMissingEndpoint()) { ShowToast("This service cannot reopen threads yet."); }
        catch (ApiException ex) { ShowError(ex); }
    }

    /// <summary>Destroys the thread's history for good — the owner confirms first; Close is the safe alternative.</summary>
    private async void OnMenuDeleteThread(object sender, RoutedEventArgs e)
    {
        if (_crew is null || MenuTarget(sender).Data is not ThreadRow row) return;
        if (!await AskAsync("Delete this thread for good?",
                $"“{row.Title}” and everything said in it will be gone — this cannot be undone. Close it instead if you might want it back.",
                "Delete", "Keep it"))
            return;
        try
        {
            await _crew.DeleteThreadAsync(row.Id);
            RenderThreads();
            if (DetailPanel.Visibility == Visibility.Visible) RenderPanel(refill: true);
            ShowToast("Thread deleted.");
        }
        catch (ApiException ex) when (ex.IsMissingEndpoint()) { ShowToast("This service cannot delete threads yet."); }
        catch (ApiException ex) { ShowError(ex); }
    }

    // ----- right-click: a chat message -----

    /// <summary>Who a bubble is from, as it reads in an export.</summary>
    private string WhoSaid(ChatMessage m) =>
        m.IsMine ? "You" : m.HasTag ? $"TolkienAI ({m.Tag})" : ChatTitle.Text;

    private void OnMenuCopyMessage(object sender, RoutedEventArgs e)
    {
        var (data, target) = MenuTarget(sender);
        if (data is not ChatMessage m) return;
        // Text selected inside the bubble is what was meant; with nothing selected, the whole message.
        var text = target is TextBox { SelectionLength: > 0 } box ? box.SelectedText : m.Text;
        CopyText(text, "Copied.");
    }

    private void OnMenuCopyMessageMarkdown(object sender, RoutedEventArgs e)
    {
        if (MenuTarget(sender).Data is not ChatMessage m) return;
        CopyText(Exports.MessageMarkdown(WhoSaid(m), m.Time, m.Text, m.Meta), "Copied as Markdown.");
    }

    private void CopyText(string text, string done)
    {
        for (int attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                Clipboard.SetText(text);
                ShowToast(done);
                return;
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                if (attempt < 4) System.Threading.Thread.Sleep(25);
            }
        }
        ShowToast("Windows would not open the clipboard just now. Try again.");
    }
}
