using TolkienAI.Client;

namespace TolkienAI.Windows;

/// <summary>
/// Resolves the local Murmur letter-avatar video assets copied beside TolkienAI.exe
/// (Assets/avatars/murmur-letter/*.mp4). Never uses remote URLs or walks into source trees;
/// returns false so callers fall back silently to the still letter tile.
/// </summary>
internal static class MurmurLetterVideoAssets
{
    /// <summary>Test seam: lets UI tests simulate a missing-assets install without touching real files.</summary>
    internal static string? BaseDirectoryOverrideForTest { get; set; }

    internal static string EffectiveBaseDirectory => BaseDirectoryOverrideForTest ?? AppContext.BaseDirectory;

    /// <summary>The ambient clip for a bot's letter and live state, or false when the letter has
    /// no clip (only M, E, T do), the state is Failed, or the file is missing.</summary>
    internal static bool TryGetLetterUri(char letter, AvatarState state, out Uri? uri) =>
        MurmurLetterVideos.TryResolveLocalFileUri(EffectiveBaseDirectory, letter, state, out uri);
}
