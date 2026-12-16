using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using TolkienAI.Client;

namespace TolkienAI.Windows;

public sealed record ChatSearchRow(string Title, string Location, string Snippet, string Id, bool IsRoom);

public partial class ChatSearchWindow : Window
{
    private readonly ApiClient _api;
    private readonly string _token;
    private CancellationTokenSource? _request;
    public ChatSearchRow? Selected { get; private set; }

    public ChatSearchWindow(ApiClient api, string token)
    {
        _api = api;
        _token = token;
        InitializeComponent();
        Loaded += (_, _) => Query.Focus();
        Closed += (_, _) => _request?.Cancel();
    }

    private async void OnRetry(object sender, RoutedEventArgs e) => await SearchAsync();
    private async void OnQueryChanged(object sender, TextChangedEventArgs e) => await SearchAsync();

    private async Task SearchAsync()
    {
        _request?.Cancel();
        using var request = new CancellationTokenSource();
        _request = request;
        var term = Query.Text.Trim();
        try
        {
            Results.ItemsSource = null;
            Retry.Visibility = Visibility.Collapsed;
            Status.Text = term.Length == 0 ? "" : "Searching…";
            if (term.Length == 0) return;
            await Task.Delay(275, request.Token);
            var hits = await _api.SearchChatsAsync(_token, term, request.Token);
            List<Room> rooms;
            var roomsUnavailable = false;
            try { rooms = await _api.RoomsAsync(_token, request.Token); }
            catch (ApiException e) when (e.HttpCode == 403 || e.IsMissingEndpoint())
            {
                rooms = new();
                roomsUnavailable = true;
            }
            request.Token.ThrowIfCancellationRequested();
            var rows = hits.Select(h => new ChatSearchRow(string.IsNullOrWhiteSpace(h.Title) ? h.SessionId : h.Title,
                string.IsNullOrWhiteSpace(h.Bot) ? "Chat" : $"Chat · {h.Bot}", h.Snippet ?? "", h.SessionId, false)).ToList();
            foreach (var room in rooms)
            {
                var matches = RoomHistoryStore.ForRoom(room.Id).Reverse()
                    .Select(e => new[] { e.Prompt, e.Text }.FirstOrDefault(s => s.Contains(term, StringComparison.OrdinalIgnoreCase)))
                    .Where(s => s != null).ToList();
                if (matches.Count == 0 && room.Name.Contains(term, StringComparison.OrdinalIgnoreCase)) matches.Add("");
                rows.AddRange(matches.Select(s => new ChatSearchRow(room.Name, "Room · on this device", s!, room.Id, true)));
            }
            Results.ItemsSource = rows;
            Status.Text = rows.Count switch { 0 => $"No results for “{term}”.", 1 => "1 result", _ => $"{rows.Count} results" };
            if (roomsUnavailable) Status.Text += " Rooms are unavailable.";
        }
        catch (Exception) when (request.IsCancellationRequested) { }
        catch (Exception) when (!request.IsCancellationRequested)
        {
            Status.Text = "Couldn’t load search results.";
            Retry.Visibility = Visibility.Visible;
        }
        finally
        {
            if (_request == request)
            {
                _request = null;
                UIElementAutomationPeer.FromElement(Status)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            }
        }
    }

    private void OnOpen(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: ChatSearchRow row })
        {
            Selected = row;
            DialogResult = true;
        }
    }
}
