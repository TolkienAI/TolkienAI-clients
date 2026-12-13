using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using TolkienAI.Client;

namespace TolkienAI.Windows;

/// <summary>
/// Rooms: a named group chat the Chief always leads. List, create, edit, delete, and send a message to see
/// who answers and why (named, /task, Auto pick, or the lead falling back).
/// </summary>
public partial class RoomsWindow : Window
{
    private readonly ApiClient _client;
    private readonly string _token;
    private readonly List<Bot> _members;
    private List<Room> _rooms = new();
    private Room? _selected;
    private bool _saving;
    private bool _sending;
    private readonly Dictionary<string, CheckBox> _memberBoxes = new(StringComparer.OrdinalIgnoreCase);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private string? _requestedRoom;
    public void SelectRoom(string id)
    {
        _requestedRoom = id;
        if (_rooms.FirstOrDefault(r => r.Id == id) is { } room)
        {
            RoomsList.SelectedItem = room;
            _requestedRoom = null;
        }
    }

    public RoomsWindow(ApiClient client, string token, IReadOnlyList<Bot> bots)
    {
        InitializeComponent();
        _client = client;
        _token = token;
        _members = bots.Where(b => !b.IsChief).ToList();
        Loaded += async (_, _) => await LoadRoomsAsync();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var dark = 1;
        var handle = new WindowInteropHelper(this).Handle;
        DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int));
        DwmSetWindowAttribute(handle, 19, ref dark, sizeof(int));
    }

    private async Task LoadRoomsAsync()
    {
        ListLoadingText.Visibility = Visibility.Visible;
        ListErrorText.Visibility = Visibility.Collapsed;
        ListEmptyText.Visibility = Visibility.Collapsed;
        try
        {
            _rooms = await _client.RoomsAsync(_token);
            RoomsList.ItemsSource = _rooms;
            if (_requestedRoom is { } id) SelectRoom(id);
            ListEmptyText.Visibility = _rooms.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        catch (ApiException ex)
        {
            ListErrorText.Text = "Couldn't load rooms — " + ex.Message;
            ListErrorText.Visibility = Visibility.Visible;
        }
        finally { ListLoadingText.Visibility = Visibility.Collapsed; }
    }

    private void OnNewRoom(object sender, RoutedEventArgs e)
    {
        RoomsList.SelectedItem = null;
        _selected = null;
        ShowEditor(isNew: true);
        NameBox.Focus();
    }

    private void OnRoomSelected(object sender, SelectionChangedEventArgs e)
    {
        if (RoomsList.SelectedItem is Room room)
        {
            _selected = room;
            ShowEditor(isNew: false, room);
        }
        else if (_selected is null)
        {
            NoSelectionText.Visibility = Visibility.Visible;
            EditorPanel.Visibility = Visibility.Collapsed;
        }
    }

    private void ShowEditor(bool isNew, Room? room = null)
    {
        NoSelectionText.Visibility = Visibility.Collapsed;
        EditorPanel.Visibility = Visibility.Visible;
        EditorErrorBar.Visibility = Visibility.Collapsed;
        EditorHeader.Text = isNew ? "New room" : $"Editing {room!.Name}";
        NameBox.Text = isNew ? "" : room!.Name;
        var auto = !isNew && room!.IsAuto;
        ModeManual.IsChecked = !auto;
        ModeAuto.IsChecked = auto;
        DeleteBtn.Visibility = isNew ? Visibility.Collapsed : Visibility.Visible;
        SaveBtn.Content = isNew ? "Create room" : "Save changes";
        ChatPanel.Visibility = isNew ? Visibility.Collapsed : Visibility.Visible;
        BuildMemberCheckboxes(isNew ? Array.Empty<string>() : room!.Members);
        ResultCard.Visibility = Visibility.Collapsed;
        MessageBox.Text = "";
        SendErrorBar.Visibility = Visibility.Collapsed;
        if (!isNew) LoadHistory(room!.Id);
        UpdateSaveEnabled();
    }

    private void LoadHistory(string roomId)
    {
        var history = RoomHistoryStore.ForRoom(roomId);
        RoomHistoryList.ItemsSource = history;
        HistoryEmptyText.Visibility = history.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BuildMemberCheckboxes(IReadOnlyList<string> selected)
    {
        MembersList.Items.Clear();
        _memberBoxes.Clear();
        if (_members.Count == 0)
        {
            MembersList.Items.Add(new TextBlock
            {
                Text = "No other bots on the team yet — this room would only have the Chief.",
                Foreground = (System.Windows.Media.Brush)FindResource("TextFaint"),
                FontSize = 11.5, TextWrapping = TextWrapping.Wrap,
            });
            return;
        }
        foreach (var bot in _members)
        {
            var box = new CheckBox
            {
                Content = bot.Name,
                IsChecked = selected.Contains(bot.Id, StringComparer.OrdinalIgnoreCase),
                Foreground = (System.Windows.Media.Brush)FindResource("Text"),
                Margin = new Thickness(0, 0, 0, 4),
                Tag = bot.Id,
            };
            box.Checked += (_, _) => UpdateSaveEnabled();
            box.Unchecked += (_, _) => UpdateSaveEnabled();
            _memberBoxes[bot.Id] = box;
            MembersList.Items.Add(box);
        }
    }

    private List<string> CheckedMemberIds() =>
        _memberBoxes.Where(kv => kv.Value.IsChecked == true).Select(kv => kv.Key).ToList();

    private void OnNameChanged(object sender, TextChangedEventArgs e) => UpdateSaveEnabled();
    private void OnFieldChanged(object sender, RoutedEventArgs e) => UpdateSaveEnabled();

    private void UpdateSaveEnabled()
    {
        // ModeManual's IsChecked="True" in XAML fires Checked -> OnFieldChanged during
        // InitializeComponent, before SaveBtn (declared later in the XAML) is wired up.
        if (SaveBtn is null) return;
        SaveBtn.IsEnabled = !_saving && NameBox.Text.Trim().Length > 0;
    }

    private async void OnSave(object sender, RoutedEventArgs e)
    {
        var name = NameBox.Text.Trim();
        if (name.Length == 0 || _saving) return;
        var members = CheckedMemberIds();
        var mode = ModeAuto.IsChecked == true ? "auto" : "manual";
        _saving = true;
        SaveBtn.IsEnabled = false;
        DeleteBtn.IsEnabled = false;
        SavingText.Visibility = Visibility.Visible;
        EditorErrorBar.Visibility = Visibility.Collapsed;
        try
        {
            var room = _selected is null
                ? await _client.CreateRoomAsync(_token, name, members, mode)
                : await _client.EditRoomAsync(_token, _selected.Id, name: name, members: members, mode: mode);
            if (_selected is null) _rooms.Add(room);
            else
            {
                var i = _rooms.FindIndex(r => r.Id == room.Id);
                if (i >= 0) _rooms[i] = room;
            }
            RefreshList();
            _selected = room;
            RoomsList.SelectedItem = _rooms.FirstOrDefault(r => r.Id == room.Id);
            ShowEditor(isNew: false, room);
        }
        catch (ApiException ex)
        {
            EditorErrorText.Text = ex.Message;
            EditorErrorBar.Visibility = Visibility.Visible;
        }
        finally
        {
            _saving = false;
            DeleteBtn.IsEnabled = true;
            SavingText.Visibility = Visibility.Collapsed;
            UpdateSaveEnabled();
        }
    }

    private async void OnDelete(object sender, RoutedEventArgs e)
    {
        if (_selected is not { } room || _saving) return;
        var confirm = System.Windows.MessageBox.Show(this, $"Delete \"{room.Name}\"? This cannot be undone.",
            "Delete room", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (confirm != MessageBoxResult.Yes) return;
        _saving = true;
        SaveBtn.IsEnabled = false;
        DeleteBtn.IsEnabled = false;
        SavingText.Visibility = Visibility.Visible;
        EditorErrorBar.Visibility = Visibility.Collapsed;
        try
        {
            await _client.DeleteRoomAsync(_token, room.Id);
            RoomHistoryStore.Forget(room.Id);
            _rooms.RemoveAll(r => r.Id == room.Id);
            RefreshList();
            _selected = null;
            RoomsList.SelectedItem = null;
            NoSelectionText.Visibility = Visibility.Visible;
            EditorPanel.Visibility = Visibility.Collapsed;
        }
        catch (ApiException ex)
        {
            EditorErrorText.Text = ex.Message;
            EditorErrorBar.Visibility = Visibility.Visible;
        }
        finally
        {
            _saving = false;
            DeleteBtn.IsEnabled = true;
            SavingText.Visibility = Visibility.Collapsed;
            UpdateSaveEnabled();
        }
    }

    private void RefreshList()
    {
        RoomsList.ItemsSource = null;
        RoomsList.ItemsSource = _rooms;
        ListEmptyText.Visibility = _rooms.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnMessageChanged(object sender, TextChangedEventArgs e) =>
        SendBtn.IsEnabled = !_sending && MessageBox.Text.Trim().Length > 0;

    private void OnMessageKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        OnSend(sender, new RoutedEventArgs());
    }

    private async void OnSend(object sender, RoutedEventArgs e)
    {
        if (_selected is not { } room || _sending) return;
        var text = MessageBox.Text.Trim();
        if (text.Length == 0) return;
        _sending = true;
        SendBtn.IsEnabled = false;
        SendingText.Visibility = Visibility.Visible;
        SendErrorBar.Visibility = Visibility.Collapsed;
        ResultCard.Visibility = Visibility.Collapsed;
        try
        {
            var result = await _client.SendRoomMessageAsync(_token, room.Id, text);
            ResultWho.Text = $"{result.Name} answered — {FormatHow(result.How)}";
            ResultWhy.Text = result.Why ?? (result.Confidence is { } c ? $"confidence {c:P0}" : "");
            ResultWhy.Visibility = string.IsNullOrEmpty(ResultWhy.Text) ? Visibility.Collapsed : Visibility.Visible;
            ResultText.Text = result.Text;
            if (result.Task is { } task)
            {
                ResultTask.Text = $"Queued as a task for {task.BotName ?? result.Name} — status: {task.Status}";
                ResultTask.Visibility = Visibility.Visible;
            }
            else ResultTask.Visibility = Visibility.Collapsed;
            ResultCard.Visibility = Visibility.Visible;
            RoomHistoryStore.Append(room.Id, new RoomHistoryEntry
            {
                Prompt = $"You: {text}",
                Who = $"{result.Name} answered — {FormatHow(result.How)}",
                Why = ResultWhy.Text,
                Text = result.Text,
                TaskNote = result.Task is { } t ? $"Queued as a task for {t.BotName ?? result.Name} — status: {t.Status}" : null,
                SentAt = DateTimeOffset.Now,
            });
            LoadHistory(room.Id);
            MessageBox.Text = "";
        }
        catch (ApiException ex)
        {
            SendErrorText.Text = ex.Message;
            SendErrorBar.Visibility = Visibility.Visible;
        }
        finally
        {
            _sending = false;
            SendBtn.IsEnabled = MessageBox.Text.Trim().Length > 0;
            SendingText.Visibility = Visibility.Collapsed;
        }
    }

    private static string FormatHow(string how) => how switch
    {
        "mention" => "named",
        "task" => "/task",
        "auto" => "auto pick",
        "lead" => "the lead",
        _ => how,
    };
}
