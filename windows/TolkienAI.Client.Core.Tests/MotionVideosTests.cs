using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

public static class MotionVideosTests
{
    public static void Run(T t)
    {
        Console.WriteLine("--- motion videos: local-only asset resolution, first-run vs returning selection, silent fallback ---");
        var temp = Path.Combine(Path.GetTempPath(), "tolkienai-motion-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var videoDir = Path.Combine(temp, "Assets", "video");
            Directory.CreateDirectory(videoDir);
            var splashPath = Path.Combine(videoDir, MotionVideos.SplashFileName);
            var onboardingPath = Path.Combine(videoDir, MotionVideos.OnboardingFileName);
            File.WriteAllBytes(splashPath, new byte[] { 0x00, 0x00, 0x00, 0x18, 0x66, 0x74, 0x79, 0x70 });
            File.WriteAllBytes(onboardingPath, new byte[] { 0x00, 0x00, 0x00, 0x18, 0x66, 0x74, 0x79, 0x70 });
            var emptyPath = Path.Combine(videoDir, "empty.mp4");
            File.WriteAllBytes(emptyPath, Array.Empty<byte>());

            t.Check("first run selects the 11.8 s onboarding video as the launch video",
                MotionVideos.LaunchFileName(firstRun: true) == MotionVideos.OnboardingFileName);

            t.Check("returning launch selects the 4.0 s splash video as the launch video",
                MotionVideos.LaunchFileName(firstRun: false) == MotionVideos.SplashFileName);

            t.Check("resolves bundled splash mp4 as a local file URI",
                MotionVideos.TryResolveLocalFileUri(temp, MotionVideos.SplashFileName, out var splashUri)
                && splashUri is not null && splashUri.IsFile && !splashUri.IsUnc
                && splashUri.LocalPath.Equals(splashPath, StringComparison.OrdinalIgnoreCase));

            t.Check("resolves bundled onboarding mp4 as a local file URI",
                MotionVideos.TryResolveLocalFileUri(temp, MotionVideos.OnboardingFileName, out var onboardingUri)
                && onboardingUri is not null && onboardingUri.IsFile && !onboardingUri.IsUnc
                && onboardingUri.LocalPath.Equals(onboardingPath, StringComparison.OrdinalIgnoreCase));

            t.Check("missing video returns false cleanly (silent fallback)",
                !MotionVideos.TryResolveLocalFileUri(temp, "missing.mp4", out var missingUri) && missingUri is null);

            t.Check("empty 0-byte video returns false cleanly (silent fallback)",
                !MotionVideos.TryResolveLocalFileUri(temp, "empty.mp4", out var emptyUri) && emptyUri is null);

            t.Check("rejects remote URLs",
                !MotionVideos.TryResolveLocalFileUri(temp, "https://example.com/splash.mp4", out _));

            t.Check("rejects directory traversal",
                !MotionVideos.TryResolveLocalFileUri(temp, "..\\tolkienai-splash.mp4", out _)
                && !MotionVideos.TryResolveLocalFileUri(temp, "../tolkienai-splash.mp4", out _));

            t.Check("rejects rooted or UNC paths",
                !MotionVideos.TryResolveLocalFileUri(temp, @"\\server\share\splash.mp4", out _)
                && !MotionVideos.TryResolveLocalFileUri(temp, splashPath, out _));

            t.Check("missing base directory returns false cleanly",
                !MotionVideos.TryResolveLocalFileUri(Path.Combine(temp, "nonexistent"), MotionVideos.SplashFileName, out _));
        }
        finally
        {
            try { Directory.Delete(temp, recursive: true); } catch (IOException) { }
        }
    }
}
