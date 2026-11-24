using System.Text;

namespace TolkienAI.Client;

public enum FileRefSource
{
    WorkspaceLibrary,
    UserLocal,
}

/// <summary>One selectable file candidate offered when the user types @ in the chat composer.</summary>
public sealed record FileRefCandidate(
    string DisplayName,
    string RelativePath,
    FileRefSource Source,
    long SizeBytes,
    string? LocalFullPath = null,
    string? LocalRootDir = null)
{
    public string SourceBadge => Source == FileRefSource.WorkspaceLibrary ? "workspace" : "your file";
    public string MentionToken => "@" + DisplayName;
    public string SuggestionLabel => $"{SourceBadge} · {RelativePath}";
}

/// <summary>
/// Security guard & matcher for @file context references.
/// Invariants:
///   - Only workspace library files (from GET /api/v1/library) and explicitly user-picked local files/roots are allowed.
///   - Real-path containment rejects '..', UNC paths, drive escapes, and symlink/junction escapes outside the root.
///   - Reuses Batch 1 AttachmentRules caps (max 4 attachments, 10 MB/file, 20 MB total) and text/media allowlist.
/// </summary>
public static class FileReferenceGuard
{
    public const int MaxSuggestions = 8;

    /// <summary>Extracts the active @query token at the end of the draft (start of text or after whitespace), or null.</summary>
    public static (int StartIndex, string Query)? ExtractActiveAtQuery(string? draft)
    {
        if (string.IsNullOrEmpty(draft)) return null;
        var i = draft.Length - 1;
        while (i >= 0 && !char.IsWhiteSpace(draft[i])) i--;
        var tokenStart = i + 1;
        if (tokenStart >= draft.Length || draft[tokenStart] != '@') return null;
        var query = draft[(tokenStart + 1)..];
        if (query.Contains('\r') || query.Contains('\n')) return null;
        return (tokenStart, query);
    }

    /// <summary>Validates a relative workspace library path from GET /api/v1/library.</summary>
    public static bool IsSafeWorkspaceRelativePath(string? relPath)
    {
        if (string.IsNullOrWhiteSpace(relPath)) return false;
        var p = relPath.Trim();
        if (p.Length > 260) return false;
        if (p.StartsWith('/') || p.StartsWith('\\') || p.Contains('\0')) return false;
        if (p.Contains(':')) return false; // reject drive letters or URI schemes
        var segments = p.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0) return false;
        foreach (var seg in segments)
        {
            if (seg == "." || seg == "..") return false;
            if (seg.Any(c => char.IsControl(c))) return false;
        }
        return true;
    }

    /// <summary>
    /// Verifies that <paramref name="candidatePath"/> resolves to an existing regular file strictly contained
    /// inside <paramref name="allowedRootDir"/> after resolving symlinks/junctions on both file and parent directories.
    /// </summary>
    public static bool TryResolveContainedLocalPath(string allowedRootDir, string candidatePath, out string resolvedPath, out string error)
    {
        resolvedPath = "";
        error = "";
        if (string.IsNullOrWhiteSpace(allowedRootDir) || string.IsNullOrWhiteSpace(candidatePath))
        {
            error = "Pick a file inside your chosen folder.";
            return false;
        }
        if (candidatePath.Contains('\0') || candidatePath.StartsWith(@"\\", StringComparison.Ordinal))
        {
            error = "Network and invalid paths cannot be referenced.";
            return false;
        }

        try
        {
            var rootCanonical = ResolveRealDirectory(allowedRootDir);
            if (rootCanonical is null || !Directory.Exists(rootCanonical))
            {
                error = "The selected folder is no longer available.";
                return false;
            }

            // Reject explicit '..' traversal segments in relative inputs before joining.
            if (!Path.IsPathRooted(candidatePath))
            {
                var norm = candidatePath.Replace('\\', '/');
                if (norm.Split('/').Any(s => s == ".."))
                {
                    error = "Parent directory traversal ('..') is not allowed.";
                    return false;
                }
            }

            var combined = Path.IsPathRooted(candidatePath)
                ? Path.GetFullPath(candidatePath)
                : Path.GetFullPath(Path.Combine(rootCanonical, candidatePath));

            if (!File.Exists(combined))
            {
                error = "That file does not exist.";
                return false;
            }

            var realFile = ResolveRealFile(combined);
            if (realFile is null)
            {
                error = "Could not verify the real path of that file.";
                return false;
            }

            var rootWithSep = rootCanonical.EndsWith(Path.DirectorySeparatorChar)
                ? rootCanonical
                : rootCanonical + Path.DirectorySeparatorChar;
            var cmp = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (!realFile.StartsWith(rootWithSep, cmp))
            {
                error = "That file points outside the allowed folder (symlink or path escape blocked).";
                return false;
            }

            resolvedPath = realFile;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            error = "That file path could not be verified safely.";
            return false;
        }
    }

    private static string? ResolveRealDirectory(string dir)
    {
        var full = Path.GetFullPath(dir);
        var info = new DirectoryInfo(full);
        if (!info.Exists) return null;
        try
        {
            var target = info.ResolveLinkTarget(returnFinalTarget: true);
            if (target is not null) full = Path.GetFullPath(target.FullName);
        }
        catch (Exception) { }
        return full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    private static string? ResolveRealFile(string filePath)
    {
        var info = new FileInfo(filePath);
        if (!info.Exists) return null;
        // Reject file-level symlinks/reparse points that redirect outside.
        var currentPath = info.FullName;
        try
        {
            var target = info.ResolveLinkTarget(returnFinalTarget: true);
            if (target is not null) currentPath = Path.GetFullPath(target.FullName);
        }
        catch (Exception) { return null; }

        // Also walk ancestor directories to catch directory junction/symlink escapes.
        var dir = Path.GetDirectoryName(currentPath);
        if (string.IsNullOrEmpty(dir)) return null;
        var resolvedDir = ResolveRealDirectoryChain(dir);
        if (resolvedDir is null) return null;
        return Path.Combine(resolvedDir, Path.GetFileName(currentPath));
    }

    private static string? ResolveRealDirectoryChain(string dir)
    {
        var full = Path.GetFullPath(dir);
        var root = Path.GetPathRoot(full);
        if (string.IsNullOrEmpty(root)) return null;
        var rel = Path.GetRelativePath(root, full);
        if (rel == ".") return root.TrimEnd(Path.DirectorySeparatorChar);
        var acc = root;
        foreach (var part in rel.Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries))
        {
            acc = Path.Combine(acc, part);
            var di = new DirectoryInfo(acc);
            if (!di.Exists) return null;
            try
            {
                var target = di.ResolveLinkTarget(returnFinalTarget: true);
                if (target is not null) acc = Path.GetFullPath(target.FullName);
            }
            catch (Exception) { return null; }
        }
        return acc.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    /// <summary>Matches workspace library files and user-picked local files against the active @query.</summary>
    public static List<FileRefCandidate> Match(
        string query,
        IReadOnlyList<LibraryFile> workspaceFiles,
        IReadOnlyList<FileRefCandidate> userFiles,
        int maxResults = MaxSuggestions)
    {
        var q = (query ?? "").Trim();
        var results = new List<FileRefCandidate>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void TryAdd(FileRefCandidate c)
        {
            if (results.Count >= maxResults) return;
            var key = $"{c.Source}:{c.RelativePath}";
            if (!seen.Add(key)) return;
            if (q.Length == 0
                || c.DisplayName.Contains(q, StringComparison.OrdinalIgnoreCase)
                || c.RelativePath.Contains(q, StringComparison.OrdinalIgnoreCase))
            {
                results.Add(c);
            }
        }

        // Prioritize user-picked files first, then workspace library files.
        foreach (var u in userFiles) TryAdd(u);
        foreach (var w in workspaceFiles)
        {
            if (!IsSafeWorkspaceRelativePath(w.Path)) continue;
            var name = Path.GetFileName(w.Path.Replace('\\', '/'));
            if (string.IsNullOrWhiteSpace(name)) name = w.Path;
            TryAdd(new FileRefCandidate(name, w.Path, FileRefSource.WorkspaceLibrary, w.Bytes ?? 0));
        }
        return results;
    }

    /// <summary>Creates a ChatAttachment from workspace library file text (enforcing Batch 1 caps).</summary>
    public static (ChatAttachment? Attachment, string? Error) BuildWorkspaceAttachment(
        string relativePath, string content, IReadOnlyList<ChatAttachment> existing)
    {
        if (!IsSafeWorkspaceRelativePath(relativePath))
            return (null, "That workspace file path is not valid.");

        var bytes = Encoding.UTF8.GetBytes(content ?? "");
        if (bytes.Length == 0)
            return (null, $"{relativePath} is empty.");
        if (bytes.Length > AttachmentRules.MaxInlineTextBytes)
        {
            var clipped = Encoding.UTF8.GetString(bytes, 0, AttachmentRules.MaxInlineTextBytes) + "\n…[truncated at 64 KB]";
            bytes = Encoding.UTF8.GetBytes(clipped);
        }

        var mime = AttachmentRules.GuessMimeType(relativePath);
        if (mime == "application/octet-stream") mime = "text/plain";
        var err = AttachmentRules.ValidateAdd(existing, relativePath, mime, bytes.Length);
        if (err is not null) return (null, err);

        var preview = Encoding.UTF8.GetString(bytes);
        var att = new ChatAttachment(
            Id: Guid.NewGuid().ToString("N")[..10],
            Name: relativePath,
            MimeType: mime,
            SizeBytes: bytes.Length,
            Base64Data: Convert.ToBase64String(bytes),
            TextPreview: preview);
        return (att, null);
    }

    /// <summary>Lists regular files inside an explicitly user-picked local folder (non-recursive depth 2, capped, skipping symlinks).</summary>
    public static List<FileRefCandidate> ScanUserFolder(string folderPath, int maxFiles = 60)
    {
        var results = new List<FileRefCandidate>();
        var root = ResolveRealDirectory(folderPath);
        if (root is null || !Directory.Exists(root)) return results;

        void Walk(string dir, int depth)
        {
            if (results.Count >= maxFiles || depth > 2) return;
            try
            {
                foreach (var file in Directory.EnumerateFiles(dir))
                {
                    if (results.Count >= maxFiles) break;
                    var fi = new FileInfo(file);
                    if (fi.LinkTarget is not null || (fi.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    if (fi.Length <= 0 || fi.Length > AttachmentRules.MaxFileBytes) continue;
                    var mime = AttachmentRules.GuessMimeType(fi.Name);
                    if (mime == "application/octet-stream" && !AttachmentRules.IsTextLike(fi.Name, mime)) continue;
                    if (!TryResolveContainedLocalPath(root, fi.FullName, out var real, out _)) continue;
                    var rel = Path.GetRelativePath(root, real).Replace('\\', '/');
                    results.Add(new FileRefCandidate(fi.Name, rel, FileRefSource.UserLocal, fi.Length, real, root));
                }
                if (depth < 2)
                {
                    foreach (var sub in Directory.EnumerateDirectories(dir))
                    {
                        if (results.Count >= maxFiles) break;
                        var di = new DirectoryInfo(sub);
                        var name = di.Name;
                        if (name.StartsWith('.') || name is "bin" or "obj" or "node_modules" or ".git") continue;
                        if (di.LinkTarget is not null || (di.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        Walk(di.FullName, depth + 1);
                    }
                }
            }
            catch (Exception) { /* skip unreadable subdirs cleanly */ }
        }

        Walk(root, 0);
        return results;
    }

    /// <summary>Replaces the active @query token at the end of draft with a clean @DisplayName mention.</summary>
    public static string ApplyFileReferenceToDraft(string draft, FileRefCandidate candidate)
    {
        var active = ExtractActiveAtQuery(draft);
        if (active is null) return string.IsNullOrWhiteSpace(draft) ? candidate.MentionToken + " " : draft + " " + candidate.MentionToken + " ";
        var prefix = draft[..active.Value.StartIndex];
        return prefix + candidate.MentionToken + " ";
    }
}
