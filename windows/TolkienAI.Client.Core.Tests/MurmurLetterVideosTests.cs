using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

public static class MurmurLetterVideosTests
{
    public static void Run(T t)
    {
        Console.WriteLine("--- murmur letter videos: M/E/T-only ambient clips, every other letter and Failed has none, silent fallback ---");
        var temp = Path.Combine(Path.GetTempPath(), "tolkienai-murmur-letter-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var videoDir = Path.Combine(temp, "Assets", "avatars", "murmur-letter");
            Directory.CreateDirectory(videoDir);
            var fakeBytes = new byte[] { 0x00, 0x00, 0x00, 0x18, 0x66, 0x74, 0x79, 0x70 };
            // "e.mp4" is deliberately left out (missing-file case); "t.mp4" is written empty (empty-file case).
            File.WriteAllBytes(Path.Combine(videoDir, "m.mp4"), fakeBytes);
            File.WriteAllBytes(Path.Combine(videoDir, "t.mp4"), Array.Empty<byte>());

            t.Check("resolves the m clip for a bot starting with M (any state but Failed)",
                MurmurLetterVideos.TryResolveLocalFileUri(temp, 'M', AvatarState.Idle, out var uri)
                && uri is not null && uri.IsFile && !uri.IsUnc
                && uri.LocalPath.Equals(Path.Combine(videoDir, "m.mp4"), StringComparison.OrdinalIgnoreCase));

            t.Check("letter matching is case-insensitive",
                MurmurLetterVideos.TryResolveLocalFileUri(temp, 'm', AvatarState.Working, out var lowerUri)
                && lowerUri is not null
                && lowerUri.LocalPath.Equals(Path.Combine(videoDir, "m.mp4"), StringComparison.OrdinalIgnoreCase));

            t.Check("Failed has no clip on purpose, even for a lettered bot with a real clip: FileNameFor is null",
                MurmurLetterVideos.FileNameFor('M', AvatarState.Failed) is null
                && !MurmurLetterVideos.TryResolveLocalFileUri(temp, 'M', AvatarState.Failed, out var failedUri)
                && failedUri is null);

            t.Check("missing file (e.mp4 was never written) returns false cleanly (silent fallback)",
                !MurmurLetterVideos.TryResolveLocalFileUri(temp, 'E', AvatarState.Idle, out var missingUri) && missingUri is null);

            t.Check("empty 0-byte file (t.mp4) returns false cleanly (silent fallback)",
                !MurmurLetterVideos.TryResolveLocalFileUri(temp, 'T', AvatarState.Idle, out var emptyUri) && emptyUri is null);

            t.Check("any letter without a burned clip never gets a video, whatever the state",
                MurmurLetterVideos.FileNameFor('H', AvatarState.Idle) is null
                && !MurmurLetterVideos.TryResolveLocalFileUri(temp, 'H', AvatarState.Idle, out var otherUri) && otherUri is null);

            t.Check("missing base directory returns false cleanly",
                !MurmurLetterVideos.TryResolveLocalFileUri(Path.Combine(temp, "nonexistent"), 'M', AvatarState.Idle, out _));
        }
        finally
        {
            try { Directory.Delete(temp, recursive: true); } catch (IOException) { }
        }
    }
}
