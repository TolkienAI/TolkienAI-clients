using System.Windows;
using System.Windows.Controls;
using TolkienAI.Client;

namespace TolkienAI.Windows;

// Chat message actions: Reply arrow + quote banner, quick React emoji picker + reaction pills,
// Pin / Unpin + Pinned bar, Copy message ID, and Fork conversation.
public partial class MainWindow
{
    private static readonly string[] QuickReactions = { "👍", "❤️", "😂", "👀", "🎉", "🔥" };

    private ChatMessage? _replyTarget;
    private ChatMessage? _reactTarget;
    private string? _forkContext;

    private string CurrentChatScope => _view == View.Chief ? "chief" : _view == View.Private ? "private" : (_crew?.OpenThreadId ?? "thread");

    private void OnMessageReply(object sender, RoutedEventArgs e)
    {
        if (MessageFromSender(sender) is { } m) SetReplyTarget(m);
    }

    private void OnMenuReplyMessage(object sender, RoutedEventArgs e)
    {
        if (MenuTarget(sender).Data is ChatMessage m) SetReplyTarget(m);
    }

    private void SetReplyTarget(ChatMessage m)
    {
        _replyTarget = m;
        var snippet = m.Text.Replace("\r", " ").Replace("\n", " ").Trim();
        if (snippet.Length > 90) snippet = snippet[..87] + "…";
        ReplyBannerWho.Text = $"↩ Replying to {WhoSaid(m)}";
        ReplyBannerSnippet.Text = snippet;
        ReplyBanner.Visibility = Visibility.Visible;
        Draft.Focus();
    }

    private void OnCancelReply(object sender, RoutedEventArgs e) => ClearReplyTarget();

    private void ClearReplyTarget()
    {
        _replyTarget = null;
        if (ReplyBanner is not null) ReplyBanner.Visibility = Visibility.Collapsed;
    }

    private void OnMessageReact(object sender, RoutedEventArgs e)
    {
        var m = MessageFromSender(sender);
        if (m is null) return;
        _reactTarget = m;
        ReactPopupChoices.ItemsSource = QuickReactions;
        ReactPopup.PlacementTarget = sender as UIElement;
        ReactPopup.IsOpen = true;
    }

    private void OnPickReaction(object sender, RoutedEventArgs e)
    {
        if (_reactTarget is null || sender is not FrameworkElement { Tag: string emoji }) return;
        ReactPopup.IsOpen = false;
        ToggleReaction(_reactTarget.Id, emoji);
        _reactTarget = null;
    }

    private void OnToggleReactionChip(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ReactionChip chip })
            ToggleReaction(chip.MessageId, chip.Emoji);
    }

    internal void ToggleReaction(string messageId, string emoji)
    {
        if (string.IsNullOrEmpty(messageId) || string.IsNullOrEmpty(emoji)) return;
        if (!_prefs.MessageReactions.TryGetValue(messageId, out var list))
            _prefs.MessageReactions[messageId] = list = new List<string>();
        if (!list.Remove(emoji)) list.Add(emoji);
        if (list.Count == 0) _prefs.MessageReactions.Remove(messageId);
        _prefs.Save();

        if (_rows.OfType<ChatMessage>().FirstOrDefault(r => r.Id == messageId) is { } msg)
            msg.Reactions = BuildReactionChips(messageId);
    }

    private List<ReactionChip> BuildReactionChips(string messageId)
    {
        if (!_prefs.MessageReactions.TryGetValue(messageId, out var list) || list.Count == 0)
            return new List<ReactionChip>();
        return list.Select(em => new ReactionChip { MessageId = messageId, Emoji = em, Count = 1 }).ToList();
    }

    private void OnMessageMoreClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement btn || MessageFromSender(sender) is not { } m) return;
        var menu = (ContextMenu)FindResource("ChatMessageMenu");
        menu.DataContext = m;
        menu.PlacementTarget = btn;
        menu.IsOpen = true;
    }

    private void OnMessageMenuOpened(object sender, RoutedEventArgs e)
    {
        if (sender is not ContextMenu menu) return;
        var msg = (menu.PlacementTarget as FrameworkElement)?.DataContext as ChatMessage ?? menu.DataContext as ChatMessage;
        if (msg is null) return;
        foreach (var item in menu.Items.OfType<MenuItem>())
            if (Equals(item.Tag, "pin")) item.Header = msg.IsPinned ? "Unpin message" : "Pin message";
    }

    private void OnMenuPinMessage(object sender, RoutedEventArgs e)
    {
        if (MenuTarget(sender).Data is ChatMessage m) TogglePinMessage(m.Id);
    }

    private void OnUnpinBarMessage(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: PinnedRow row }) TogglePinMessage(row.MessageId);
    }

    private void OnJumpPinned(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: PinnedRow row }) return;
        if (_rows.OfType<ChatMessage>().FirstOrDefault(m => m.Id == row.MessageId) is { } msg
            && ChatList.ItemContainerGenerator.ContainerFromItem(msg) is FrameworkElement el)
            el.BringIntoView();
    }

    internal void TogglePinMessage(string messageId)
    {
        if (string.IsNullOrEmpty(messageId)) return;
        var scope = CurrentChatScope;
        if (!_prefs.PinnedMessages.TryGetValue(scope, out var pins))
            _prefs.PinnedMessages[scope] = pins = new List<string>();
        var pinnedNow = !pins.Remove(messageId);
        if (pinnedNow) pins.Add(messageId);
        if (pins.Count == 0) _prefs.PinnedMessages.Remove(scope);
        _prefs.Save();

        if (_rows.OfType<ChatMessage>().FirstOrDefault(r => r.Id == messageId) is { } msg)
            msg.IsPinned = pinnedNow;
        RenderPinnedMessagesBar();
        ShowToast(pinnedNow ? "Message pinned." : "Message unpinned.");
    }

    private bool IsMessagePinned(string messageId) =>
        _prefs.PinnedMessages.TryGetValue(CurrentChatScope, out var pins) && pins.Contains(messageId);

    private void RenderPinnedMessagesBar()
    {
        if (PinnedMessagesBar is null || PinnedMessagesList is null) return;
        var scope = CurrentChatScope;
        if (!_prefs.PinnedMessages.TryGetValue(scope, out var pins) || pins.Count == 0)
        {
            PinnedMessagesBar.Visibility = Visibility.Collapsed;
            PinnedMessagesList.ItemsSource = null;
            return;
        }
        var byId = _rows.OfType<ChatMessage>().ToDictionary(m => m.Id, m => m);
        var items = new List<PinnedRow>();
        foreach (var id in pins)
        {
            if (!byId.TryGetValue(id, out var m)) continue;
            var snippet = m.Text.Replace("\r", " ").Replace("\n", " ").Trim();
            if (snippet.Length > 80) snippet = snippet[..77] + "…";
            items.Add(new PinnedRow { MessageId = id, Who = WhoSaid(m), Preview = snippet });
        }
        PinnedMessagesList.ItemsSource = items;
        PinnedMessagesBar.Visibility = items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnMenuCopyMessageId(object sender, RoutedEventArgs e)
    {
        if (MenuTarget(sender).Data is not ChatMessage m) return;
        CopyText(m.Id, $"Message ID copied ({m.Id}).");
    }

    private async void OnMenuForkConversation(object sender, RoutedEventArgs e)
    {
        if (MenuTarget(sender).Data is not ChatMessage target || _crew is null) return;
        var msgs = _rows.OfType<ChatMessage>().ToList();
        var idx = msgs.FindIndex(x => x.Id == target.Id);
        if (idx < 0) return;
        var slice = msgs.Take(idx + 1).TakeLast(6)
            .Select(x => $"{WhoSaid(x)}: {(x.Text.Length > 240 ? x.Text[..237] + "…" : x.Text)}");
        var context = "Forked from earlier conversation:\n" + string.Join("\n", slice);
        var label = $"Forked from {WhoSaid(target)}'s message";

        if (_view == View.Chief)
        {
            if (_pairing is null || _client is null) return;
            _prefs.ChiefSession = $"windows-{_pairing.NodeId}-{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
            _prefs.Save();
            var old = _crew;
            old.Changed -= Render;
            _crew = new CrewSession(_client, () => _pairing!.Token, SessionId) { ChiefBrain = old.ChiefBrain };
            _crew.Changed += Render;
            _chatSignature = _pinnedSignature = "";
            try { await _crew.RefreshTeamAsync(); await _crew.RefreshCommandsAsync(); } catch (ApiException) { }
            Go(View.Chief);
        }
        else if (_view == View.Thread && _crew.OpenBot is not null)
        {
            _crew.StartThread();
            _chatSignature = "";
            Go(View.Thread);
        }
        else if (_view == View.Private)
        {
            _crew.ClosePrivateTab();
            _chatSignature = "";
            Go(View.Private);
        }
        SetForkContext(context, label);
        ShowToast("Conversation forked — send your next message to continue from that point.");
    }

    private void SetForkContext(string context, string label)
    {
        _forkContext = context;
        ForkBannerText.Text = $"⑂ {label} (included with your next message)";
        ForkBanner.Visibility = Visibility.Visible;
        Draft.Focus();
    }

    private void OnCancelFork(object sender, RoutedEventArgs e) => ClearForkContext();

    private void ClearForkContext()
    {
        _forkContext = null;
        if (ForkBanner is not null) ForkBanner.Visibility = Visibility.Collapsed;
    }

    private string DecorateOutgoingMessage(string typed)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(_forkContext))
        {
            parts.Add(_forkContext!);
            ClearForkContext();
        }
        if (_replyTarget is not null)
        {
            var snippet = _replyTarget.Text.Replace("\r", " ").Replace("\n", " ").Trim();
            if (snippet.Length > 140) snippet = snippet[..137] + "…";
            parts.Add($"> Replying to {WhoSaid(_replyTarget)}: {snippet}");
            ClearReplyTarget();
        }
        parts.Add(typed);
        return string.Join("\n\n", parts);
    }

    private static ChatMessage? MessageFromSender(object sender) =>
        (sender as FrameworkElement)?.DataContext as ChatMessage
        ?? (sender as FrameworkElement)?.Tag as ChatMessage;
}