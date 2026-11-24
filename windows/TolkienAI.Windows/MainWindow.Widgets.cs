using System.Windows;
using System.Windows.Controls;
using TolkienAI.Client;

namespace TolkienAI.Windows;

/// <summary>
/// Native WPF interaction handlers for interactive chat widgets (Buttons, Pickers, Forms).
/// Security invariants:
///   - Native WPF controls only (no WebView, no HTML, no JavaScript).
///   - Actions fire ONLY on explicit user click/submit and send a visible plain-text chat reply.
/// </summary>
public partial class MainWindow
{
    private readonly Dictionary<string, string> _submittedWidgets = new(StringComparer.Ordinal);

    private List<ChatWidgetVm> BuildWidgetViewModels(string messageKey, IReadOnlyList<ChatWidget> widgets)
    {
        var list = new List<ChatWidgetVm>(widgets.Count);
        foreach (var w in widgets)
        {
            var stateKey = $"{messageKey}::{w.Id}";
            var vm = new ChatWidgetVm(messageKey, w);
            if (_submittedWidgets.TryGetValue(stateKey, out var summary))
                vm.MarkSubmitted(summary);
            list.Add(vm);
        }
        return list;
    }

    private async void OnWidgetButtonClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ChatWidgetOptionVm opt }) return;
        var widget = opt.Parent;
        if (widget.IsSubmitted) return;
        var reply = ChatWidgetParser.FormatButtonReply(widget.Model, opt.Model);
        if (string.IsNullOrWhiteSpace(reply)) return;
        await SubmitWidgetReplyAsync(widget, reply, $"Sent: {opt.Label}");
    }

    private void OnWidgetPickerOptionClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ChatWidgetOptionVm opt }) return;
        var widget = opt.Parent;
        if (widget.IsSubmitted) return;
        widget.ValidationError = "";
        if (!widget.Model.MultiSelect)
        {
            foreach (var other in widget.Options)
            {
                if (!ReferenceEquals(other, opt) && other.IsSelected)
                    other.IsSelected = false;
            }
        }
    }

    private async void OnWidgetPickerSubmit(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ChatWidgetVm widget }) return;
        if (widget.IsSubmitted) return;
        var selected = widget.Options.Where(o => o.IsSelected).Select(o => o.Model).ToList();
        if (selected.Count == 0)
        {
            widget.ValidationError = "Choose an option first.";
            return;
        }
        widget.ValidationError = "";
        var reply = ChatWidgetParser.FormatPickerReply(widget.Model, selected);
        var labelList = string.Join(", ", selected.Select(o => o.Label));
        await SubmitWidgetReplyAsync(widget, reply, $"Sent: {labelList}");
    }

    private async void OnWidgetFormSubmit(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ChatWidgetVm widget }) return;
        if (widget.IsSubmitted) return;
        var values = widget.Fields.ToDictionary(f => f.Model.Id, f => f.Value, StringComparer.Ordinal);
        if (!ChatWidgetParser.TryFormatFormReply(widget.Model, values, out var reply, out var err))
        {
            widget.ValidationError = err;
            return;
        }
        widget.ValidationError = "";
        await SubmitWidgetReplyAsync(widget, reply, "Form submitted.");
    }

    private async Task SubmitWidgetReplyAsync(ChatWidgetVm widget, string reply, string summary)
    {
        if (_crew is null || string.IsNullOrWhiteSpace(reply)) return;
        var stateKey = $"{widget.MessageKey}::{widget.Model.Id}";
        _submittedWidgets[stateKey] = summary;
        widget.MarkSubmitted(summary);

        if (_view == View.Thread)
        {
            await SendToBotAsync(reply);
            return;
        }
        if (_view == View.Private)
        {
            await SendPrivateTabAsync(reply);
            return;
        }
        if (_view != View.Chief || _crew.Sending) return;

        ClearError();
        SendButton.IsEnabled = false;
        try
        {
            await WithConfirmationAsync(
                confirmed => _crew.SendToChiefAsync(reply, confirmed),
                reason => _crew.NotSent(reason));
        }
        catch (Exception ex)
        {
            ShowError(ex);
        }
        finally
        {
            SendButton.IsEnabled = true;
            Render();
            MaybeAutoSpeakLatestChiefReply();
        }
    }
}
