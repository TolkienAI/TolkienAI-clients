using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using TolkienAI.Client;

namespace TolkienAI.Windows;

public partial class MainWindow : Window
{
    private readonly ITokenStore _store = new CredentialTokenStore();
    private readonly DispatcherTimer _poll = new() { Interval = TimeSpan.FromSeconds(5) };
    private ApiClient? _client;
    private Pairing? _pairing;
    private bool _sending;

    public MainWindow()
    {
        InitializeComponent();
        // Contract: poll approvals every 5 s while the inbox is open or a turn is in flight.
        _poll.Tick += async (_, _) =>
        {
            if (_sending || Tabs.SelectedItem == ApprovalsTab) await RefreshApprovalsAsync(quiet: true);
        };
    }

    private string SessionId => "windows-" + (string.IsNullOrEmpty(_pairing?.NodeId) ? "unpaired" : _pairing!.NodeId);

    private void OnLoaded(object sender, RoutedEventArgs e)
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
    }

    private void ShowPaired(bool paired)
    {
        PairPanel.Visibility = paired ? Visibility.Collapsed : Visibility.Visible;
        MainPanel.Visibility = paired ? Visibility.Visible : Visibility.Collapsed;
        if (paired) _poll.Start(); else _poll.Stop();
        if (paired) Draft.Focus(); else PairUrl.Focus();
    }

    private void ShowError(Exception ex)
    {
        var text = ex is ApiException api
            ? string.Join(Environment.NewLine, new[] { api.Message, api.OwnerAction }.Where(s => !string.IsNullOrEmpty(s)))
            : $"Unexpected error: {ex.GetType().Name}";
        if (ex is ApiException { Code: "unauthorized" } && _pairing is not null)
            text += Environment.NewLine + "This PC's pairing is no longer accepted. Use \"Unpair this PC\" on the Status tab, then pair again with a new code.";
        if (MainPanel.Visibility == Visibility.Visible)
        {
            ErrorBar.Text = text;
            ErrorBar.Visibility = Visibility.Visible;
        }
        else
        {
            MessageBox.Show(this, text, "TolkienAI", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ClearError() => ErrorBar.Visibility = Visibility.Collapsed;

    private async void OnPair(object sender, RoutedEventArgs e)
    {
        PairButton.IsEnabled = false;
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
        if (MessageBox.Show(this, "Unpair this PC from TolkienAI?", "TolkienAI", MessageBoxButton.YesNo) != MessageBoxResult.Yes)
            return;
        // Best effort: forget locally even if the server cannot be told.
        try { if (_client is not null && _pairing is not null) await _client.UnpairAsync(_pairing.Token); }
        catch (ApiException) { }
        try { _store.Clear(); } catch (Exception ex) { ShowError(ex); }
        _client?.Dispose();
        _client = null;
        _pairing = null;
        Transcript.Clear();
        StatusText.Clear();
        ApprovalsList.ItemsSource = null;
        ClearError();
        ShowPaired(false);
    }

    private void OnDraftKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0)
        {
            e.Handled = true;
            OnSend(sender, e);
        }
    }

    private async void OnSend(object sender, RoutedEventArgs e)
    {
        var text = Draft.Text.Trim();
        if (text.Length == 0 || _sending || _client is null || _pairing is null) return;
        Draft.Clear();
        ClearError();
        Append("You", text);
        _sending = true;
        SendButton.IsEnabled = false;
        ChatBusy.Visibility = Visibility.Visible;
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
                if (MessageBox.Show(this, warning + Environment.NewLine + Environment.NewLine + "Send this message anyway?",
                        "TolkienAI — warning", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                {
                    Append("TolkienAI", "[not sent] " + warning);
                    return;
                }
                reply = await _client.ChatAsync(_pairing.Token, SessionId, text, confirmWarning: true);
            }
            var body = new StringBuilder(reply.Text);
            if (!string.IsNullOrEmpty(reply.Status) && reply.Status != "complete")
                body.AppendLine().Append("[status] ").Append(reply.Status);
            if (!string.IsNullOrEmpty(reply.Note)) body.AppendLine().Append("[note] ").Append(reply.Note);
            foreach (var tool in reply.ToolsUsed)
                body.AppendLine().Append($"[tool] {tool.Tool} {tool.Status}: {tool.Action}");
            if (!string.IsNullOrEmpty(reply.SwitchedTo)) body.AppendLine().Append("[switched to] ").Append(reply.SwitchedTo);
            if (reply.Reminder is { Text.Length: > 0 } r)
            {
                body.AppendLine().Append("[reminder] ").Append(r.Text);
                if (r.SwitchOptions.Count > 0) body.Append(" (switch to: ").Append(string.Join(", ", r.SwitchOptions)).Append(')');
            }
            var model = string.IsNullOrEmpty(reply.Model) ? "" : $" {reply.Model}";
            body.AppendLine().Append($"[{reply.Brain}{model} · turn {reply.Counter.Turn.TotalTokens} tok · session {reply.Counter.Session.TotalTokens} tok]");
            Append("TolkienAI", body.ToString());
        }
        catch (Exception ex) { ShowError(ex); }
        finally
        {
            _sending = false;
            SendButton.IsEnabled = true;
            ChatBusy.Visibility = Visibility.Collapsed;
            Draft.Focus();
        }
    }

    private void Append(string who, string text)
    {
        Transcript.AppendText($"{who}:{Environment.NewLine}{text}{Environment.NewLine}{Environment.NewLine}");
        Transcript.ScrollToEnd();
    }

    private async void OnTabChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource, Tabs) || _client is null) return;
        if (Tabs.SelectedItem == ApprovalsTab) await RefreshApprovalsAsync(quiet: false);
        else if (Tabs.SelectedIndex == 2) await RefreshStatusAsync();
    }

    private async Task RefreshApprovalsAsync(bool quiet)
    {
        if (_client is null || _pairing is null) return;
        try
        {
            var list = await _client.ApprovalsAsync(_pairing.Token);
            ApprovalsList.ItemsSource = list;
            ApprovalsEmpty.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            ApprovalsTab.Header = list.Count > 0 ? $"Approvals ({list.Count})" : "Approvals";
        }
        catch (Exception ex) { if (!quiet) ShowError(ex); }
    }

    private void OnApprove(object sender, RoutedEventArgs e) => Decide(sender, approve: true);

    private void OnDeny(object sender, RoutedEventArgs e) => Decide(sender, approve: false);

    private async void Decide(object sender, bool approve)
    {
        if (sender is not Button { Tag: string id } button || _client is null || _pairing is null) return;
        button.IsEnabled = false;
        ClearError();
        try
        {
            var decision = await _client.DecideAsync(_pairing.Token, id, approve);
            // build_merge: the server says whether the merge was handed over. Show it as is.
            if (decision.Merge is { } merge)
            {
                var lines = new[] { merge.Note, merge.Error }.Where(s => !string.IsNullOrEmpty(s));
                MessageBox.Show(this, string.Join(Environment.NewLine + Environment.NewLine, lines),
                    merge.Started ? "Merge started" : "Merge NOT started", MessageBoxButton.OK,
                    merge.Started ? MessageBoxImage.Information : MessageBoxImage.Warning);
            }
        }
        catch (Exception ex) { ShowError(ex); }
        await RefreshApprovalsAsync(quiet: true);
    }

    private async void OnRefreshStatus(object sender, RoutedEventArgs e) => await RefreshStatusAsync();

    private async Task RefreshStatusAsync()
    {
        if (_client is null) return;
        ClearError();
        try
        {
            var s = await _client.StatusAsync(_pairing?.Token);
            var sb = new StringBuilder();
            sb.AppendLine($"Connected to {_client.BaseAddress}");
            if (_pairing is not null)
            {
                try
                {
                    var me = await _client.MeAsync(_pairing.Token);
                    sb.AppendLine($"This PC: {me.Name} ({me.Id}) · can: {string.Join(", ", me.Capabilities)} · last seen {me.LastSeenAt}");
                }
                catch (ApiException) { sb.AppendLine($"This PC: {_pairing.NodeId}"); }
            }
            sb.AppendLine();
            sb.AppendLine("SERVICE");
            sb.AppendLine($"Version {s.Version} · up since {s.StartedAt}");
            sb.AppendLine($"Command policy {s.Policy.CommandPolicy} · {s.ApprovalsPending} approval(s) waiting · {s.PairedNodes} paired device(s)");
            sb.AppendLine().AppendLine("BRAINS");
            foreach (var (name, b) in s.Brains)
            {
                sb.AppendLine($"{name}{(name == s.DefaultBrain ? " (default)" : "")}: {b.State} — {b.Label} {b.Model}");
                if (!string.IsNullOrEmpty(b.Detail)) sb.AppendLine($"    {b.Detail}");
                if (!string.IsNullOrEmpty(b.OwnerAction)) sb.AppendLine($"    What to do: {b.OwnerAction}");
            }
            sb.AppendLine().AppendLine("TOKEN COUNTER");
            sb.AppendLine($"Since reset: {s.Usage.SinceReset.Total}");
            sb.AppendLine($"All time: {s.Usage.AllTime.Total}");
            sb.AppendLine().AppendLine("DOORS");
            sb.AppendLine(string.Join(", ", s.Doors.Select(d => $"{d.Key}: {(d.Value ? "on" : "off")}")));
            StatusText.Text = sb.ToString();
        }
        catch (Exception ex) { ShowError(ex); }
    }

    protected override void OnClosed(EventArgs e)
    {
        _poll.Stop();
        _client?.Dispose();
        base.OnClosed(e);
    }
}
