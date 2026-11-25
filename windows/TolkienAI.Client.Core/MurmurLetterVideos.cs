namespace TolkienAI.Client;

/// <summary>
/// Local-only resolution rules for the bundled Murmur letter-avatar videos: one quiet ambient
/// loop per lettered bot, for the letters M, E and T only (the only clips burned so far). Every
/// other letter, and Failed on any letter, always shows the still letter tile. Enforces the same
/// security boundary as <see cref="RobotEmotionVideos"/>: local files bundled beside the app
/// only, never URLs, never network paths (UNC), and never parent-directory traversal.
/// </summary>
public static class MurmurLetterVideos
{
    public const string RelativeVideoFolder = "Assets/avatars/murmur-letter";

    /// <summary>The clip file for a bot's letter, or null when that letter has no clip, or the
    /// state is Failed (always the still tile, never a guessed clip).</summary>
    public static string? FileNameFor(char letter, AvatarState state)
    {
        if (state == AvatarState.Failed) return null;
        return char.ToUpperInvariant(letter) switch
        {
            'M' => "m.mp4",
            'E' => "e.mp4",
            'T' => "t.mp4",
            _ => null, // no clip burned for this letter yet: stays a still tile
        };
    }

    /// <summary>
    /// Resolves a bundled clip under <paramref name="baseDirectory"/>/Assets/avatars/murmur-letter/
    /// and returns a local file URI. Returns false (never throws) when the letter has no clip,
    /// the state is Failed, the directory is empty, the filename is invalid, or the file is
    /// missing/empty.
    /// </summary>
    public static bool TryResolveLocalFileUri(string? baseDirectory, char letter, AvatarState state, out Uri? fileUri)
    {
        fileUri = null;
        var fileName = FileNameFor(letter, state);
        if (fileName is null) return false;
        return TryResolveFile(baseDirectory, fileName, out fileUri);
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
            var folder = Path.GetFullPath(Path.Combine(root, "Assets", "avatars", "murmur-letter"));
            var fullPath = Path.GetFullPath(Path.Combine(folder, fileName));

            // Ensure the resolved path stays strictly inside <baseDirectory>/Assets/avatars/murmur-letter.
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
