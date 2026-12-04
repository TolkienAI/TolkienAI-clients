using System.IO;
using System.Windows;
using Microsoft.Win32;
using TolkienAI.Client;

namespace TolkienAI.Windows;

public partial class MainWindow
{
    private readonly List<ChatAttachment> _stagedAttachments = new();
    private VisionDecision? _lastVisionDecision;

    private void OnAttachFile(object sender, RoutedEventArgs e)
    {
        if (_crew is null) return;
        var dlg = new OpenFileDialog
        {
            Title = "Attach files or images",
            Multiselect = true,
            CheckFileExists = true,
            Filter = "All supported files|*.png;*.jpg;*.jpeg;*.gif;*.webp;*.bmp;*.pdf;*.txt;*.md;*.json;*.yaml;*.yml;*.xml;*.csv;*.log;*.cs;*.py;*.kt;*.js;*.ts;*.html;*.css;*.sql;*.ps1;*.sh;*.zip|Images|*.png;*.jpg;*.jpeg;*.gif;*.webp;*.bmp|Text & code|*.txt;*.md;*.json;*.yaml;*.yml;*.xml;*.csv;*.log;*.cs;*.py;*.kt;*.js;*.ts;*.html;*.css;*.sql|All files (*.*)|*.*",
        };
        if (dlg.ShowDialog(this) != true || dlg.FileNames.Length == 0) return;
        AddUserPickedFiles(dlg.FileNames);
    }

    /// <summary>
    /// Stages files explicitly chosen by the owner via OpenFileDialog (also callable by SelfTest with explicit test files).
    /// </summary>
    internal void AddUserPickedFiles(IEnumerable<string> paths)
    {
        var errors = new List<string>();
        foreach (var path in paths)
        {
            var (att, err) = AttachmentRules.ReadUserPickedFile(path, _stagedAttachments);
            if (att is not null)
                _stagedAttachments.Add(att);
            else if (!string.IsNullOrEmpty(err))
                errors.Add(err);
        }
        RefreshAttachmentStrip();
        if (errors.Count > 0)
            ShowNotice(string.Join(" ", errors));
        else if (_stagedAttachments.Count > 0)
            ClearError();
    }

    /// <summary>Files dragged onto the compose box go through the same picker validation as OpenFileDialog.</summary>
    private void OnDraftDrop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths || paths.Length == 0) return;
        AddUserPickedFiles(paths);
        e.Handled = true;
    }

    private void OnDraftDragEnter(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    /// <summary>A sent attachment's chip: it was never written to disk under its own name, so this is always Save As.</summary>
    private void OnOpenAttachmentChip(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: AttachmentChipRow chip }) return;
        chip.Error = null;
        var dlg = new SaveFileDialog { FileName = chip.Name, Title = $"Save {chip.Name}" };
        if (dlg.ShowDialog(this) != true) return;
        chip.IsSaving = true;
        try
        {
            var bytes = Convert.FromBase64String(chip.Base64Data);
            File.WriteAllBytes(dlg.FileName, bytes);
            ShowNotice($"Saved {chip.Name}.");
        }
        catch (Exception ex)
        {
            chip.Error = ex.Message;
        }
        finally
        {
            chip.IsSaving = false;
        }
    }

    private void OnRemoveAttachment(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ChatAttachment att }) return;
        _stagedAttachments.RemoveAll(a => a.Id == att.Id);
        RefreshAttachmentStrip();
    }

    private void OnClearAttachments(object sender, RoutedEventArgs e)
    {
        ClearStagedAttachments();
    }

    private void ClearStagedAttachments()
    {
        _stagedAttachments.Clear();
        _lastVisionDecision = null;
        RefreshAttachmentStrip();
    }

    private void RefreshAttachmentStrip()
    {
        if (AttachmentStrip is null) return;
        if (_stagedAttachments.Count == 0)
        {
            AttachmentStrip.Visibility = Visibility.Collapsed;
            AttachmentList.ItemsSource = null;
            VisionNoticeBar.Visibility = Visibility.Collapsed;
            _lastVisionDecision = null;
            return;
        }

        AttachmentList.ItemsSource = _stagedAttachments.ToList();
        AttachmentStrip.Visibility = Visibility.Visible;

        var selectedBrain = _crew?.ChiefBrain;
        var decision = VisionModelResolver.Resolve(
            _stagedAttachments,
            selectedBrain,
            _lastStatus?.DefaultBrain,
            _lastStatus?.Brains);
        _lastVisionDecision = decision;

        if (decision.Needed)
        {
            VisionNoticeBadge.Text = decision.Badge;
            VisionNoticeText.Text = decision.Message;
            VisionNoticeBar.Visibility = Visibility.Visible;
        }
        else
        {
            VisionNoticeBar.Visibility = Visibility.Collapsed;
        }
    }

    /// <summary>
    /// Checks whether staged images require a vision brain that is missing. Returns true if send can proceed.
    /// </summary>
    private bool CheckVisionBeforeSend(IReadOnlyList<ChatAttachment> attachments, out string? visionBrainOverride)
    {
        visionBrainOverride = null;
        if (attachments.Count == 0 || !attachments.Any(a => a.IsImage)) return true;

        // If /api/status hasn't loaded brains yet, allow sending to the service without false blocking.
        if (_lastStatus is null || _lastStatus.Brains.Count == 0) return true;

        var decision = VisionModelResolver.Resolve(
            attachments,
            _crew?.ChiefBrain,
            _lastStatus.DefaultBrain,
            _lastStatus.Brains);
        _lastVisionDecision = decision;

        if (decision.State == VisionState.MissingVisionModel)
        {
            ShowNotice(decision.Message);
            return false;
        }
        if (decision.State == VisionState.AutoSwitched && !string.IsNullOrEmpty(decision.EffectiveBrain))
        {
            visionBrainOverride = decision.EffectiveBrain;
        }
        return true;
    }
}
