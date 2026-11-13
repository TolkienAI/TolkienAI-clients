using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using TolkienAI.Client;

namespace TolkienAI.Windows;

// The right-hand side: the chief's panel, the "more" menu on the chat header, and find.
// Nothing here calls the service except the same GET /api/status the rest of the app uses.
public partial class MainWindow
{
    private ServiceStatus? _lastStatus;
    private long _sessionTokens;
    private int _sessionTurns;
    private List<ChatMessage> _findHits = new();
    private int _findIndex;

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
            else if (e.Key == Key.Escape && FindBar.Visibility == Visibility.Visible)
            {
                e.Handled = true;
                CloseFind();
            }
        };
    }

    // ----- the chief's panel -----

    private async void OnTogglePanel(object sender, RoutedEventArgs e)
    {
        var open = DetailPanel.Visibility != Visibility.Visible;
        DetailPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        BrainChipBox.Visibility = open ? Visibility.Collapsed : Visibility.Visible; // make room for the title
        if (!open) return;
        RenderPanel();
        await RefreshChiefAsync(); // fresh numbers; quiet if the service is away
    }

    private void OnClosePanel(object sender, RoutedEventArgs e)
    {
        DetailPanel.Visibility = Visibility.Collapsed;
        BrainChipBox.Visibility = Visibility.Visible;
    }

    private void OnDetailTab(object sender, RoutedEventArgs e)
    {
        if (DetailSettings is null || DetailEmpty is null) return; // still loading the XAML
        var settings = TabSettings.IsChecked == true;
        DetailSettings.Visibility = settings ? Visibility.Visible : Visibility.Collapsed;
        DetailEmpty.Visibility = settings ? Visibility.Collapsed : Visibility.Visible;
        if (settings) return;
        (DetailEmptyTitle.Text, DetailEmptyText.Text) =
            TabScreen.IsChecked == true ? ("No live screen yet",
                "A live view of what the chief is doing will show here. Today you see its work in the chat and in Approvals History.")
            : TabRoutines.IsChecked == true ? ("No routines yet",
                "Work the chief does on a schedule will be listed here once scheduling exists.")
            : TabBrowser.IsChecked == true ? ("No browser yet",
                "When the chief gets a browser of its own, you will be able to watch it and take over here.")
            : ("No data view yet",
                "Files and notes the chief keeps will be browsable here once that is built.");
    }

    /// <summary>Fills the Settings cards from the last status read. Only what the service reports.</summary>
    private void RenderPanel()
    {
        if (ToolChips is null) return;
        if (_lastStatus is not { } s)
        {
            ToolChips.ItemsSource = null;
            PolicyLine.Text = "Not read yet.";
            DevicesLine.Text = "Not read yet.";
            return;
        }
        var tools = s.Tools.Select(ToolName).Where(n => n.Length > 0).ToList();
        ToolChips.ItemsSource = tools;
        ToolsLine.Text = tools.Count == 0
            ? "The service reports no tools."
            : $"{tools.Count} tool(s) the chief can use. Every use still goes through the command policy and your approvals.";
        PolicyLine.Text = $"Command policy {s.Policy.CommandPolicy} · command execution {(s.Policy.CommandExecutionEnabled ? "on" : "off")}. "
                          + $"{s.Policy.AllowlistedForms} exact command form(s) run without asking.";
        DevicesLine.Text = $"{s.PairedNodes} device(s) paired with the chief, this PC included.";
    }

    private static string ToolName(JsonElement tool) => tool.ValueKind switch
    {
        JsonValueKind.String => tool.GetString() ?? "",
        JsonValueKind.Object when tool.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String
            => name.GetString() ?? "",
        _ => "",
    };

    // ----- the "more" menu -----

    private void OnMore(object sender, RoutedEventArgs e)
    {
        MenuUsage.Text = _sessionTurns == 0
            ? "no turns yet"
            : $"{_sessionTokens:N0} tok this conversation";
        var any = _thread.Count > 0;
        MenuFind.IsEnabled = any;
        MenuCopy.IsEnabled = any;
        MenuDownload.IsEnabled = any;
        MoreMenu.IsOpen = true;
    }

    /// <summary>The thread as Markdown: your messages, the chief's, and how each approval ended.</summary>
    private string ThreadAsMarkdown()
    {
        var md = new StringBuilder();
        md.AppendLine("# TolkienAI — conversation with the chief").AppendLine();
        md.AppendLine($"Exported {DateTime.Now:yyyy-MM-dd HH:mm} · session `{SessionId}`").AppendLine();
        foreach (var item in _thread)
        {
            switch (item)
            {
                case ChatMessage m:
                    md.AppendLine($"**{(m.IsMine ? "You" : "TolkienAI")}** · {m.At:yyyy-MM-dd HH:mm}").AppendLine();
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

    private void OnFindChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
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
            : _thread.OfType<ChatMessage>().Where(m => m.Text.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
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
