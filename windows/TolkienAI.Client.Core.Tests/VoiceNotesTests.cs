using TolkienAI.Client;

namespace TolkienAI.Client.Tests;

internal static class VoiceNotesTests
{
    public static void Run(T t)
    {
        t.Equal("voice notes: formats zero seconds", "0:00", VoiceNotes.FormatDuration(0));
        t.Equal("voice notes: formats under a minute", "0:59", VoiceNotes.FormatDuration(59));
        t.Equal("voice notes: formats exactly a minute", "1:00", VoiceNotes.FormatDuration(60));
        t.Equal("voice notes: formats minutes and seconds past the cap", "2:05", VoiceNotes.FormatDuration(125));
        t.Equal("voice notes: never goes negative", "0:00", VoiceNotes.FormatDuration(-5));
        t.Equal("voice notes: file name carries the recorded moment", "voice-note-1700000000.wav", VoiceNotes.FileName(1700000000.0));
        t.Equal("voice notes: duration cap formats as a round number", "2:00", VoiceNotes.FormatDuration(VoiceNotes.MaxDurationSeconds));
    }
}
