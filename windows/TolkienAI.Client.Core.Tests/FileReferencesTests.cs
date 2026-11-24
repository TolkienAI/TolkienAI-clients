using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

internal static class FileReferencesTests
{
    public static void Run(T t)
    {
        // 1. Active @query extraction
        var q1 = FileReferenceGuard.ExtractActiveAtQuery("review @read");
        t.Check("file refs: extracts mid-sentence @query", q1 is { StartIndex: 7, Query: "read" });
        var q2 = FileReferenceGuard.ExtractActiveAtQuery("hello world");
        t.Check("file refs: returns null when no active @ token", q2 is null);
        var q3 = FileReferenceGuard.ExtractActiveAtQuery("email user@example.com");
        t.Check("file refs: ignores email address with @ mid-word", q3 is null);

        // 2. Workspace relative path guard
        t.Check("file refs: accepts clean workspace relative path", FileReferenceGuard.IsSafeWorkspaceRelativePath("notes/plan.md"));
        t.Check("file refs: rejects parent traversal '..'", !FileReferenceGuard.IsSafeWorkspaceRelativePath("../secrets.env"));
        t.Check("file refs: rejects leading slash absolute path", !FileReferenceGuard.IsSafeWorkspaceRelativePath("/etc/passwd"));
        t.Check("file refs: rejects Windows drive path", !FileReferenceGuard.IsSafeWorkspaceRelativePath(@"C:\Users\tolki\secret.txt"));

        // 3. Real-path containment inside explicit root
        var tmpRoot = Path.Combine(Path.GetTempPath(), "tolkienai-fileref-" + Guid.NewGuid().ToString("N")[..8]);
        var outsideDir = Path.Combine(Path.GetTempPath(), "tolkienai-outside-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tmpRoot);
        Directory.CreateDirectory(outsideDir);
        try
        {
            var insideFile = Path.Combine(tmpRoot, "notes.md");
            var outsideFile = Path.Combine(outsideDir, "secret.txt");
            File.WriteAllText(insideFile, "# Plan\nShip batch 2.");
            File.WriteAllText(outsideFile, "do not read");

            t.Check("file refs: allows real file inside user-picked root",
                FileReferenceGuard.TryResolveContainedLocalPath(tmpRoot, "notes.md", out var resolved, out _)
                && string.Equals(Path.GetFileName(resolved), "notes.md", StringComparison.OrdinalIgnoreCase));

            t.Check("file refs: blocks '..' escape outside root",
                !FileReferenceGuard.TryResolveContainedLocalPath(tmpRoot, Path.Combine("..", Path.GetFileName(outsideDir), "secret.txt"), out _, out _));

            t.Check("file refs: blocks absolute path outside root",
                !FileReferenceGuard.TryResolveContainedLocalPath(tmpRoot, outsideFile, out _, out _));

            t.Check("file refs: blocks UNC path",
                !FileReferenceGuard.TryResolveContainedLocalPath(tmpRoot, @"\\server\share\file.txt", out _, out _));

            // Test directory junction / symlink escape if OS permits creating symlinks
            var linkPath = Path.Combine(tmpRoot, "escape-link.txt");
            var symlinkCreated = false;
            try
            {
                File.CreateSymbolicLink(linkPath, outsideFile);
                symlinkCreated = true;
            }
            catch (Exception) { /* non-admin Windows without developer mode may block symlink creation */ }
            if (symlinkCreated)
            {
                t.Check("file refs: blocks symlink pointing outside root",
                    !FileReferenceGuard.TryResolveContainedLocalPath(tmpRoot, linkPath, out _, out _));
            }

            // ScanUserFolder returns allowed file
            var scanned = FileReferenceGuard.ScanUserFolder(tmpRoot);
            t.Check("file refs: ScanUserFolder finds allowed markdown file", scanned.Any(c => c.DisplayName == "notes.md"));
        }
        finally
        {
            try { Directory.Delete(tmpRoot, true); } catch { }
            try { Directory.Delete(outsideDir, true); } catch { }
        }

        // 4. Matching workspace + user candidates & attachment caps reuse
        var workspace = new List<LibraryFile>
        {
            new() { Path = "docs/spec.md", Bytes = 1200 },
            new() { Path = "../evil.txt", Bytes = 100 },
        };
        var userFiles = new List<FileRefCandidate>
        {
            new("spec-local.md", "spec-local.md", FileRefSource.UserLocal, 500),
        };
        var matched = FileReferenceGuard.Match("spec", workspace, userFiles);
        t.Check("file refs: matches both user and safe workspace files while filtering unsafe paths",
            matched.Count == 2 && matched.All(m => !m.RelativePath.Contains("..")));

        var existing = new List<ChatAttachment>();
        var (att, err) = FileReferenceGuard.BuildWorkspaceAttachment("docs/spec.md", "Spec text", existing);
        t.Check("file refs: builds valid ChatAttachment from workspace content", att is not null && err is null && att.Name == "docs/spec.md");

        // Enforce max 4 attachments cap reused from Batch 1
        for (int i = 0; i < AttachmentRules.MaxCount; i++) existing.Add(att!);
        var (att5, err5) = FileReferenceGuard.BuildWorkspaceAttachment("docs/extra.md", "Extra", existing);
        t.Check("file refs: enforces Batch 1 max-4 attachment cap", att5 is null && err5 is not null);
    }
}
