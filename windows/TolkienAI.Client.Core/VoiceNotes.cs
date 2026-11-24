namespace TolkienAI.Client;

/// <summary>
/// Pure, platform-independent rules for voice notes: a quick, local-only memo attached to the chief's
/// chat, played back on this device only. There is no service endpoint for audio, and the brief is
/// explicit that these recordings are local-only, so a voice note is never sent as a chat turn -- unlike
/// <see cref="ChatAttachment"/>, which is built to be uploaded.
/// </summary>
public static class VoiceNotes
{
    /// <summary>Recording stops itself at this length so a voice note stays a quick note, not a monologue.</summary>
    public const int MaxDurationSeconds = 120;

    /// <summary>"0:00", "0:59", "1:00", "2:05" -- minutes:seconds, no leading zero on the minutes.</summary>
    public static string FormatDuration(int seconds)
    {
        var clamped = Math.Max(0, seconds);
        var minutes = clamped / 60;
        var secs = clamped % 60;
        return $"{minutes}:{secs:D2}";
    }

    /// <summary>
    /// A file name unique to the moment it was recorded. Windows captures 16-bit PCM via WinMM (no NuGet
    /// package ships with this app), hence .wav -- Android's MediaRecorder produces .m4a instead; the two
    /// platforms' own recordings are never exchanged, so this difference is not a parity gap.
    /// </summary>
    public static string FileName(double epochSeconds) => $"voice-note-{(long)epochSeconds}.wav";
}
