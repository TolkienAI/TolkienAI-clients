using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using TolkienAI.Client;

namespace TolkienAI.Windows;

// Voice notes (parity batch 2 item 8): a quick, local-only memo attached to the chief's chat. Captured
// through WinMM (VoiceNoteRecorder.cs — ships with Windows, no NuGet package) and played back through
// WPF's own MediaPlayer. Never uploaded: there is no audio endpoint on the service, so a voice note never
// becomes a chat turn (contrast MainWindow.Attachments.cs, which stages files to send).
public partial class MainWindow
{
    private readonly VoiceNoteRecorder _voiceRecorder = new();
    private readonly DispatcherTimer _voiceRecordingTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private MediaPlayer? _voiceNotePlayer;
    private DateTime _voiceRecordingStartedAt;

    private static string VoiceNotesFolder
    {
        get
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TolkienAI", "voice-notes");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    private void OnRecordVoiceNote(object sender, RoutedEventArgs e)
    {
        if (_voiceRecorder.IsRecording)
        {
            StopRecordingVoiceNote();
            return;
        }
        if (_crew is null) return;
        var path = Path.Combine(VoiceNotesFolder, VoiceNotes.FileName(DateTimeOffset.UtcNow.ToUnixTimeSeconds()));
        if (!_voiceRecorder.Start(path))
        {
            ShowToast("Couldn't start recording — check that a microphone is connected.");
            return;
        }
        _voiceRecordingStartedAt = DateTime.UtcNow;
        if (VoiceRecordingBar is not null) VoiceRecordingBar.Visibility = Visibility.Visible;
        if (VoiceRecordingElapsed is not null) VoiceRecordingElapsed.Text = VoiceNotes.FormatDuration(0);
        if (RecordVoiceNoteIcon is not null) RecordVoiceNoteIcon.Data = (Geometry)Application.Current.Resources["IcoSimple"];
        _voiceRecordingTimer.Start();
    }

    private void OnVoiceRecordingTick(object? sender, EventArgs e)
    {
        var elapsed = (int)(DateTime.UtcNow - _voiceRecordingStartedAt).TotalSeconds;
        if (VoiceRecordingElapsed is not null) VoiceRecordingElapsed.Text = VoiceNotes.FormatDuration(elapsed);
        if (elapsed >= VoiceNotes.MaxDurationSeconds) StopRecordingVoiceNote(); // the recording stops itself at the cap
    }

    private void StopRecordingVoiceNote()
    {
        _voiceRecordingTimer.Stop();
        var recording = _voiceRecorder.Stop();
        if (VoiceRecordingBar is not null) VoiceRecordingBar.Visibility = Visibility.Collapsed;
        if (RecordVoiceNoteIcon is not null) RecordVoiceNoteIcon.Data = (Geometry)Application.Current.Resources["IcoDot"];
        if (recording is null || _crew is null) return;
        _crew.AddVoiceNote(recording.FilePath, recording.DurationSeconds); // raises Changed, which re-renders the chat
    }

    private void OnPlayVoiceNote(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: VoiceNoteRow row }) return;
        var wasPlayingThis = _playingVoiceNoteKey == row.Id;
        StopVoiceNotePlayback();
        if (wasPlayingThis) return;
        if (!File.Exists(row.FilePath))
        {
            ShowToast("That recording is no longer on this PC.");
            return;
        }
        _playingVoiceNoteKey = row.Id;
        row.IsPlaying = true;
        if (LocalPrefs.InMemoryOnly) return; // headless self-test verifies UI state without opening a real audio device
        _voiceNotePlayer = new MediaPlayer();
        _voiceNotePlayer.MediaEnded += (_, _) => Dispatcher.BeginInvoke(StopVoiceNotePlayback);
        _voiceNotePlayer.Open(new Uri(row.FilePath));
        _voiceNotePlayer.Play();
    }

    private void StopVoiceNotePlayback()
    {
        _voiceNotePlayer?.Stop();
        _voiceNotePlayer?.Close();
        _voiceNotePlayer = null;
        if (_playingVoiceNoteKey.Length == 0) return;
        var key = _playingVoiceNoteKey;
        _playingVoiceNoteKey = "";
        if (_rows.OfType<VoiceNoteRow>().FirstOrDefault(r => r.Id == key) is { } row) row.IsPlaying = false;
    }

    private void StopVoiceNoteRecordingAndPlayback()
    {
        if (_voiceRecorder.IsRecording) StopRecordingVoiceNote();
        StopVoiceNotePlayback();
    }
}
