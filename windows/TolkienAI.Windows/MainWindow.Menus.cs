using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using TolkienAI.Client;

namespace TolkienAI.Windows;

// The ways into a bot's settings panel and the right-click menus. The panel itself is MainWindow.Panel.cs
// and MainWindow.Settings.cs; this file only gets the owner to it, and gives each row and bubble a menu whose
// every item does something. What the service cannot do is not offered: it has no call to remove a bot
// (that is terminal-only) or to delete a thread, so neither has a menu item.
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

    private static string? BotIdOf(object? data) => data switch { BotRow row => row.Id, MapBot bot => bot.Id, _ => null };

    // ----- the ways into the settings panel -----

    /// <summary>Opens a bot (its chat for the chief, its threads for any other) with its settings panel beside it.</summary>
    private async Task OpenSettingsAsync(string id)
    {
        if (_crew is null) return;
        await OpenBotAsync(id);
        if (id != "chief" && _crew.OpenBot?.Bot.Id != id) return;      // it did not open: the error is on screen
        if (DetailPanel.Visibility != Visibility.Visible || _panelBotId != id) await ShowPanelAsync(id);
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

    // ----- right-click: a thread -----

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
        try
        {
            Clipboard.SetText(text);
            ShowToast(done);
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            ShowToast("Windows would not open the clipboard just now. Try again.");
        }
    }
}
