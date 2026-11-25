namespace TolkienAI.Client;

/// <summary>
/// Local-only resolution rules for the bundled robot-emotion avatar videos: one quiet looping clip per
/// live state for the "faces-robot" avatar template only, plus a typing clip for a streaming reply.
/// Enforces the same security boundary as <see cref="MotionVideos"/>: local files bundled beside the
/// app only, never URLs, never network paths (UNC), and never parent-directory traversal. Failed has
/// no clip on purpose — a failed task always shows the still face, never a guessed emotion.
/// </summary>
public static class RobotEmotionVideos
{
    /// <summary>Only this avatar template has emotion videos. Every other template stays stills-only.</summary>
    public const string TemplateId = "faces-robot";

    public const string RelativeVideoFolder = "Assets/avatars/faces-robot";

    /// <summary>The clip file for a live state, or null when that state has no clip (Failed).</summary>
    public static string? FileNameFor(AvatarState state) => state switch
    {
        AvatarState.Idle => "idle.mp4",
        AvatarState.Working => "working.mp4",
        AvatarState.Thinking => "thinking.mp4",
        AvatarState.Done => "done.mp4",
        AvatarState.NeedsYou => "needs-you.mp4",
        _ => null, // AvatarState.Failed: always the still face
    };

    /// <summary>The clip that plays while a reply is streaming in, shown instead of the live-state clip
    /// when the client has a real streaming signal to hang it off (see the per-client caller).</summary>
    public const string TypingFileName = "typing.mp4";

    /// <summary>
    /// Resolves a bundled clip under <paramref name="baseDirectory"/>/Assets/avatars/faces-robot/ and
    /// returns a local file URI. Returns false (never throws) when templateId is anything but
    /// faces-robot, the state has no clip, the directory is empty, the filename is invalid, or the
    /// file is missing/empty.
    /// </summary>
    public static bool TryResolveLocalFileUri(string? baseDirectory, string templateId, AvatarState state, out Uri? fileUri)
    {
        fileUri = null;
        if (templateId != TemplateId) return false;
        var fileName = FileNameFor(state);
        if (fileName is null) return false;
        return TryResolveFile(baseDirectory, fileName, out fileUri);
    }

    /// <summary>The typing clip, under the same rules, only ever offered for faces-robot.</summary>
    public static bool TryResolveTypingFileUri(string? baseDirectory, string templateId, out Uri? fileUri)
    {
        fileUri = null;
        if (templateId != TemplateId) return false;
        return TryResolveFile(baseDirectory, TypingFileName, out fileUri);
    }

    private static bool TryResolveFile(string? baseDirectory, string fileName, out Uri? fileUri)
    {
        fileUri = null;
        if (string.IsNullOrWhiteSpace(baseDirectory) || string.IsNullOrWhiteSpace(fileName))
            return false;

        // Only allow plain filenames (no slashes, backslashes, drive prefixes, or traversal).
        if (fileName.Contains('/') || fileName.Contains('\\') || fileName.Contains("..") || Path.IsPathRooted(fileName))
            return false;

        try
        {
            var root = Path.GetFullPath(baseDirectory);
            var folder = Path.GetFullPath(Path.Combine(root, "Assets", "avatars", "faces-robot"));
            var fullPath = Path.GetFullPath(Path.Combine(folder, fileName));

            // Ensure the resolved path stays strictly inside <baseDirectory>/Assets/avatars/faces-robot.
            var prefix = folder.EndsWith(Path.DirectorySeparatorChar) ? folder : folder + Path.DirectorySeparatorChar;
            if (!fullPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return false;

            if (!File.Exists(fullPath))
                return false;

            var info = new FileInfo(fullPath);
            if (info.Length <= 0)
                return false;

            if (!Uri.TryCreate(fullPath, UriKind.Absolute, out var uri))
                return false;

            // Strictly local file URI only: no http/https, no UNC remote share.
            if (!uri.IsFile || uri.IsUnc || !string.Equals(uri.Scheme, Uri.UriSchemeFile, StringComparison.OrdinalIgnoreCase))
                return false;

            fileUri = uri;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }
}
