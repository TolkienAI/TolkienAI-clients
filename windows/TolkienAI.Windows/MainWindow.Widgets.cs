using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using TolkienAI.Client;

namespace TolkienAI.Windows;

/// <summary>
/// Native WPF interaction handlers for interactive chat widgets
/// (Buttons, Pickers, Forms, and Secure Credential Requests).
/// Security invariants:
///   - Native WPF controls only (no WebView, no HTML, no JavaScript).
///   - Actions fire ONLY on explicit user click/submit.
///   - Credential secrets are read transiently from PasswordBox, saved directly to the vault
///     or Windows Credential Manager, immediately cleared, and NEVER placed in chat history,
///     logs, notifications, LocalPrefs, clipboard, or ViewModel properties.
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

    private async void OnWidgetCredentialSubmit(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: ChatWidgetVm widget } btn) return;
        if (widget.IsSubmitted || widget.Model.Kind != ChatWidgetKind.CredentialRequest) return;
        if (btn.Tag is not PasswordBox pb)
        {
            widget.ValidationError = "Secure input field unavailable.";
            return;
        }

        string secret = pb.Password;
        try
        {
            // Clear the PasswordBox immediately before any async await.
            pb.Password = "";

            if (string.IsNullOrWhiteSpace(secret))
            {
                widget.ValidationError = "Enter a value first, or choose Decline.";
                return;
            }

            widget.ValidationError = "";
            btn.IsEnabled = false;

            var keyName = ChatWidgetParser.SanitizeSecretKeyName(widget.Model.SecretKeyName);
            if (keyName.Length == 0)
            {
                widget.ValidationError = "Invalid credential key name.";
                return;
            }

            var storedInVault = false;
            if (_client is not null && !string.IsNullOrEmpty(Token))
            {
                try
                {
                    var useProvider = !string.IsNullOrWhiteSpace(widget.Model.ProviderId)
                        && string.Equals(widget.Model.ProviderId, keyName, StringComparison.OrdinalIgnoreCase);
                    await _client.SaveVaultKeyAsync(
                        Token,
                        useProvider ? widget.Model.ProviderId : "",
                        secret,
                        useProvider ? null : keyName);
                    storedInVault = true;
                }
                catch (ApiException ex) when (ex.IsMissingEndpoint())
                {
                    storedInVault = false;
                }
                catch (Exception)
                {
                    // Fall back to Windows Credential Manager rather than losing or exposing the secret.
                    storedInVault = false;
                }
            }

            if (!storedInVault)
            {
                var account = string.IsNullOrWhiteSpace(widget.Model.BotName) ? keyName : widget.Model.BotName;
                _connectorSecrets.Save(new ConnectorSecret("vault_" + keyName, account, secret));
            }

            // Never include the secret in chat history, logs, or UI status text.
            var reply = ChatWidgetParser.FormatCredentialSavedReply(widget.Model, storedInVault);
            var summary = storedInVault
                ? $"Saved {keyName} securely in your vault (never shown in chat)."
                : $"Saved {keyName} securely in Windows Credential Manager (never shown in chat).";
            await SubmitWidgetReplyAsync(widget, reply, summary);
        }
        catch (Exception)
        {
            // Intentionally avoid displaying raw exception messages that could reflect input.
            widget.ValidationError = "Could not save that credential securely. Check vault unlock status and try again.";
        }
        finally
        {
            secret = "";
            pb.Password = "";
            if (!widget.IsSubmitted) btn.IsEnabled = true;
        }
    }

    private async void OnWidgetCredentialDecline(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ChatWidgetVm widget }) return;
        if (widget.IsSubmitted || widget.Model.Kind != ChatWidgetKind.CredentialRequest) return;
        if (sender is Button { Tag: PasswordBox pb }) pb.Password = "";
        widget.ValidationError = "";
        var reply = ChatWidgetParser.FormatCredentialDeclinedReply(widget.Model);
        await SubmitWidgetReplyAsync(widget, reply, "Declined — nothing was saved.");
    }

    private void OnWidgetSignInOpenUrl(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ChatWidgetVm widget }) return;
        if (widget.IsSubmitted || widget.Model.Kind != ChatWidgetKind.SignInHandoff) return;
        var url = widget.Model.ActionUrl;
        if (!ConnectorSignInGuard.IsSafeAuthUrl(url, allowLoopback: false))
        {
            widget.ValidationError = "Refused to open an unsafe sign-in link.";
            return;
        }
        widget.ValidationError = "";
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception)
        {
            widget.ValidationError = "Could not open your browser for that sign-in link.";
        }
    }

    private async void OnWidgetSignInConfirm(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ChatWidgetVm widget }) return;
        if (widget.IsSubmitted || widget.Model.Kind != ChatWidgetKind.SignInHandoff) return;
        widget.ValidationError = "";
        var reply = ChatWidgetParser.FormatSignInConfirmedReply(widget.Model);
        await SubmitWidgetReplyAsync(widget, reply, "Confirmed sign-in (no secret shared).");
    }

    private async void OnWidgetSignInCancel(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ChatWidgetVm widget }) return;
        if (widget.IsSubmitted || widget.Model.Kind != ChatWidgetKind.SignInHandoff) return;
        widget.ValidationError = "";
        var reply = ChatWidgetParser.FormatSignInCancelledReply(widget.Model);
        await SubmitWidgetReplyAsync(widget, reply, "Sign-in cancelled.");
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
