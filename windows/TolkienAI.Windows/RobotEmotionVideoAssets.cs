using TolkienAI.Client;

namespace TolkienAI.Windows;

/// <summary>
/// Resolves the local robot-emotion video assets copied beside TolkienAI.exe (Assets/avatars/faces-robot/*.mp4).
/// Never uses remote URLs or walks into source trees; returns false so callers fall back silently to the still face.
/// </summary>
internal static class RobotEmotionVideoAssets
{
    /// <summary>Test seam: lets UI tests simulate a missing-assets install without touching real files.</summary>
    internal static string? BaseDirectoryOverrideForTest { get; set; }

    internal static string EffectiveBaseDirectory => BaseDirectoryOverrideForTest ?? AppContext.BaseDirectory;

    /// <summary>The live-state clip for faces-robot, or false when templateId isn't faces-robot, the state has
    /// no clip (Failed), or the file is missing.</summary>
    internal static bool TryGetStateUri(string templateId, AvatarState state, out Uri? uri) =>
        RobotEmotionVideos.TryResolveLocalFileUri(EffectiveBaseDirectory, templateId, state, out uri);

    internal static bool TryGetTypingUri(string templateId, out Uri? uri) =>
        RobotEmotionVideos.TryResolveTypingFileUri(EffectiveBaseDirectory, templateId, out uri);
}
