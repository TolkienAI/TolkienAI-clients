using TolkienAI.Client;

namespace TolkienAI.Windows;

/// <summary>
/// Resolves the local Fable motion video assets copied beside TolkienAI.exe (Assets/video/*.mp4).
/// Never uses remote URLs or walks into source trees; returns false so callers fall back silently.
/// </summary>
internal static class MotionVideoAssets
{
    /// <summary>Test seam: lets UI tests simulate a missing-assets install without touching real files.</summary>
    internal static string? BaseDirectoryOverrideForTest { get; set; }

    internal static string EffectiveBaseDirectory => BaseDirectoryOverrideForTest ?? AppContext.BaseDirectory;

    internal static bool TryGetLaunchUri(bool firstRun, out Uri? uri) =>
        MotionVideos.TryResolveLocalFileUri(EffectiveBaseDirectory, MotionVideos.LaunchFileName(firstRun), out uri);

    internal static bool TryGetSplashUri(out Uri? uri) =>
        MotionVideos.TryResolveLocalFileUri(EffectiveBaseDirectory, MotionVideos.SplashFileName, out uri);

    internal static bool TryGetOnboardingUri(out Uri? uri) =>
        MotionVideos.TryResolveLocalFileUri(EffectiveBaseDirectory, MotionVideos.OnboardingFileName, out uri);
}
