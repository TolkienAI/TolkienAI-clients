namespace TolkienAI.Client;

/// <summary>
/// Local-only resolution rules for the bundled TolkienAI motion videos (splash + onboarding).
/// Enforces the standing security boundary: local files bundled beside the app only, never URLs,
/// never network paths (UNC), and never parent-directory traversal.
/// </summary>
public static class MotionVideos
{
    public const string SplashFileName = "tolkienai-splash.mp4";
    public const string OnboardingFileName = "tolkienai-onboarding.mp4";
    public const string RelativeVideoFolder = "Assets/video";

    /// <summary>
    /// Picks the single launch video for this start: on first run, the 11.8 s onboarding video
    /// serves as both the launch graphic and the onboarding; on returning launches, the short
    /// 4.0 s splash video plays. Never queues two videos back-to-back.
    /// </summary>
    public static string LaunchFileName(bool firstRun) =>
        firstRun ? OnboardingFileName : SplashFileName;

    /// <summary>
    /// Resolves a bundled video file under <paramref name="baseDirectory"/>/Assets/video/ and returns a local file URI.
    /// Returns false (never throws) when the directory is empty, the filename is invalid, or the file is missing/empty.
    /// </summary>
    public static bool TryResolveLocalFileUri(string? baseDirectory, string fileName, out Uri? fileUri)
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
            var folder = Path.GetFullPath(Path.Combine(root, "Assets", "video"));
            var fullPath = Path.GetFullPath(Path.Combine(folder, fileName));

            // Ensure the resolved path stays strictly inside <baseDirectory>/Assets/video.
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
