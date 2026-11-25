using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

public static class RobotEmotionVideosTests
{
    public static void Run(T t)
    {
        Console.WriteLine("--- robot emotion videos: faces-robot-only state clips, typing clip, Failed has none, silent fallback ---");
        var temp = Path.Combine(Path.GetTempPath(), "tolkienai-robot-emotion-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var videoDir = Path.Combine(temp, "Assets", "avatars", "faces-robot");
            Directory.CreateDirectory(videoDir);
            var fakeBytes = new byte[] { 0x00, 0x00, 0x00, 0x18, 0x66, 0x74, 0x79, 0x70 };
            // "thinking.mp4" is deliberately left out (missing-file case); "needs-you.mp4" is written empty (empty-file case).
            foreach (var name in new[] { "idle.mp4", "working.mp4", "done.mp4", "typing.mp4" })
                File.WriteAllBytes(Path.Combine(videoDir, name), fakeBytes);
            File.WriteAllBytes(Path.Combine(videoDir, "needs-you.mp4"), Array.Empty<byte>());

            foreach (var (state, fileName) in new[]
            {
                (AvatarState.Idle, "idle.mp4"), (AvatarState.Working, "working.mp4"), (AvatarState.Done, "done.mp4"),
            })
            {
                t.Check($"resolves the {state} clip for faces-robot",
                    RobotEmotionVideos.TryResolveLocalFileUri(temp, "faces-robot", state, out var uri)
                    && uri is not null && uri.IsFile && !uri.IsUnc
                    && uri.LocalPath.Equals(Path.Combine(videoDir, fileName), StringComparison.OrdinalIgnoreCase));
            }

            t.Check("resolves the typing clip for faces-robot",
                RobotEmotionVideos.TryResolveTypingFileUri(temp, "faces-robot", out var typingUri)
                && typingUri is not null && typingUri.IsFile && !typingUri.IsUnc
                && typingUri.LocalPath.Equals(Path.Combine(videoDir, "typing.mp4"), StringComparison.OrdinalIgnoreCase));

            t.Check("Failed has no clip on purpose: FileNameFor is null and resolution returns false",
                RobotEmotionVideos.FileNameFor(AvatarState.Failed) is null
                && !RobotEmotionVideos.TryResolveLocalFileUri(temp, "faces-robot", AvatarState.Failed, out var failedUri)
                && failedUri is null);

            t.Check("missing file (thinking.mp4 was never written) returns false cleanly (silent fallback)",
                !RobotEmotionVideos.TryResolveLocalFileUri(temp, "faces-robot", AvatarState.Thinking, out var missingUri) && missingUri is null);

            t.Check("empty 0-byte file (needs-you.mp4) returns false cleanly (silent fallback)",
                !RobotEmotionVideos.TryResolveLocalFileUri(temp, "faces-robot", AvatarState.NeedsYou, out var emptyUri) && emptyUri is null);

            t.Check("any other avatar template never gets a video, whatever the state",
                !RobotEmotionVideos.TryResolveLocalFileUri(temp, "faces-hollow", AvatarState.Idle, out var otherUri) && otherUri is null
                && !RobotEmotionVideos.TryResolveTypingFileUri(temp, "faces-hollow", out var otherTypingUri) && otherTypingUri is null);

            t.Check("missing base directory returns false cleanly",
                !RobotEmotionVideos.TryResolveLocalFileUri(Path.Combine(temp, "nonexistent"), "faces-robot", AvatarState.Idle, out _)
                && !RobotEmotionVideos.TryResolveTypingFileUri(Path.Combine(temp, "nonexistent"), "faces-robot", out _));
        }
        finally
        {
            try { Directory.Delete(temp, recursive: true); } catch (IOException) { }
        }
    }
}
