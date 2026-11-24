using System.IO;
using System.Windows;
using Microsoft.Win32;
using TolkienAI.Client;

namespace TolkienAI.Windows;

public sealed record FileRefHintRow(FileRefCandidate Candidate)
{
    public string Tag => Candidate.MentionToken;
    public string Label => Candidate.SuggestionLabel;
    public string AutomationName => $"Reference file {Candidate.RelativePath}";
}

// @file context references in the chat composer:
//   - Offers workspace library files (GET /api/v1/library) and user-picked local files/folder.
//   - Enforces real-path containment via FileReferenceGuard and reuses Batch 1 AttachmentRules caps.
public partial class MainWindow
{
    private List<LibraryFile> _workspaceLibraryCache = new();
    private bool _workspaceLibraryLoaded;
    private bool _workspaceLibraryLoading;
    private string? _userWorkspaceRoot;
    private List<FileRefCandidate> _userFileCandidates = new();

    private void RefreshFileRefHints(string draft)
    {
        if (FileRefHintsPanel is null || FileRefHints is null) return;
        var active = FileReferenceGuard.ExtractActiveAtQuery(draft);
        if (active is null)
        {
            FileRefHintsPanel.Visibility = Visibility.Collapsed;
            FileRefHints.ItemsSource = null;
            return;
        }

        // Lazy-load workspace library listing once when user first types @ (skip in Private mode).
        if (_view != View.Private && !_workspaceLibraryLoaded && !_workspaceLibraryLoading && _client is not null && _pairing is not null)
        {
            _ = LoadWorkspaceLibraryForHintsAsync();
        }

        var workspaceList = _view == View.Private ? (IReadOnlyList<LibraryFile>)Array.Empty<LibraryFile>() : _workspaceLibraryCache;
        var matches = FileReferenceGuard.Match(active.Value.Query, workspaceList, _userFileCandidates);
        if (matches.Count == 0 && active.Value.Query.Length > 0)
        {
            FileRefHintsPanel.Visibility = Visibility.Collapsed;
            FileRefHints.ItemsSource = null;
            return;
        }

        FileRefHints.ItemsSource = matches.Select(m => new FileRefHintRow(m)).ToList();
        FileRefHintsEmpty.Visibility = matches.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        FileRefHintsPanel.Visibility = matches.Count > 0 || active.Value.Query.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private async Task LoadWorkspaceLibraryForHintsAsync()
    {
        if (_client is null || _pairing is null || _workspaceLibraryLoading) return;
        _workspaceLibraryLoading = true;
        try
        {
            var listing = await _client.LibraryAsync(Token);
            _workspaceLibraryCache = listing.Files.Where(f => FileReferenceGuard.IsSafeWorkspaceRelativePath(f.Path)).ToList();
            _workspaceLibraryLoaded = true;
            if (Draft is not null && FileReferenceGuard.ExtractActiveAtQuery(Draft.Text) is not null)
                RefreshFileRefHints(Draft.Text);
        }
        catch (ApiException)
        {
            // Degrade cleanly if service has no library endpoint or is temporarily unreachable.
            _workspaceLibraryLoaded = true;
        }
        finally
        {
            _workspaceLibraryLoading = false;
        }
    }

    private void OnPickUserFilesForMention(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose files to reference with @",
            Multiselect = true,
            CheckFileExists = true,
            Filter = "Supported files|*.png;*.jpg;*.jpeg;*.gif;*.webp;*.bmp;*.pdf;*.txt;*.md;*.json;*.yaml;*.yml;*.xml;*.csv;*.log;*.cs;*.kt;*.py;*.js;*.ts;*.html;*.css;*.sql;*.ps1;*.sh|All files|*.*",
        };
        if (dialog.ShowDialog(this) != true || dialog.FileNames.Length == 0) return;

        foreach (var path in dialog.FileNames)
        {
            var dir = Path.GetDirectoryName(path);
            if (string.IsNullOrEmpty(dir)) continue;
            if (!FileReferenceGuard.TryResolveContainedLocalPath(dir, path, out var real, out var err))
            {
                ShowNotice(err);
                continue;
            }
            var fi = new FileInfo(real);
            _userWorkspaceRoot ??= dir;
            if (!_userFileCandidates.Any(c => string.Equals(c.LocalFullPath, real, StringComparison.OrdinalIgnoreCase)))
            {
                _userFileCandidates.Add(new FileRefCandidate(fi.Name, fi.Name, FileRefSource.UserLocal, fi.Length, real, dir));
            }
        }
        RefreshFileRefHints(Draft.Text);
        Draft.Focus();
    }

    private void OnPickUserFolderForMention(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Choose a workspace folder for @file references",
            Multiselect = false,
        };
        if (dialog.ShowDialog(this) != true || string.IsNullOrWhiteSpace(dialog.FolderName)) return;

        _userWorkspaceRoot = dialog.FolderName;
        _userFileCandidates = FileReferenceGuard.ScanUserFolder(_userWorkspaceRoot);
        ShowNotice($"Indexed {_userFileCandidates.Count} file(s) from {Path.GetFileName(_userWorkspaceRoot)} for @file references.");
        RefreshFileRefHints(Draft.Text);
        Draft.Focus();
    }

    private async void OnFileRefHintClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: FileRefHintRow row }) return;
        var candidate = row.Candidate;

        if (candidate.Source == FileRefSource.UserLocal)
        {
            var root = candidate.LocalRootDir ?? _userWorkspaceRoot ?? "";
            var target = candidate.LocalFullPath ?? candidate.RelativePath;
            if (!FileReferenceGuard.TryResolveContainedLocalPath(root, target, out var realPath, out var guardErr))
            {
                ShowNotice(guardErr);
                return;
            }
            var (att, err) = AttachmentRules.ReadUserPickedFile(realPath, _stagedAttachments);
            if (att is null)
            {
                if (!string.IsNullOrEmpty(err)) ShowNotice(err);
                return;
            }
            _stagedAttachments.Add(att);
            RefreshAttachmentStrip();
        }
        else
        {
            if (_client is null || _pairing is null) return;
            if (!FileReferenceGuard.IsSafeWorkspaceRelativePath(candidate.RelativePath))
            {
                ShowNotice("That workspace file path is not valid.");
                return;
            }
            try
            {
                var file = await _client.LibraryFileAsync(Token, candidate.RelativePath);
                var (att, err) = FileReferenceGuard.BuildWorkspaceAttachment(candidate.RelativePath, file.Text ?? "", _stagedAttachments);
                if (att is null)
                {
                    if (!string.IsNullOrEmpty(err)) ShowNotice(err);
                    return;
                }
                _stagedAttachments.Add(att);
                RefreshAttachmentStrip();
            }
            catch (ApiException ex)
            {
                ShowNotice($"Could not read workspace file {candidate.RelativePath}: {ex.Message}");
                return;
            }
        }

        Draft.Text = FileReferenceGuard.ApplyFileReferenceToDraft(Draft.Text, candidate);
        Draft.CaretIndex = Draft.Text.Length;
        FileRefHintsPanel.Visibility = Visibility.Collapsed;
        Draft.Focus();
    }

    /// <summary>Seeds a workspace file cache for headless UI tests without touching real disk paths.</summary>
    internal void SeedWorkspaceFileHintsForTest(IReadOnlyList<LibraryFile> files)
    {
        _workspaceLibraryCache = files.Where(f => FileReferenceGuard.IsSafeWorkspaceRelativePath(f.Path)).ToList();
        _workspaceLibraryLoaded = true;
    }
}
