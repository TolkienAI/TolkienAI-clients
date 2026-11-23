using System.Runtime.InteropServices;
using System.Windows;
using TolkienAI.Client;

namespace TolkienAI.Windows;

// §2 Voice UI — free engines only (Windows Built-in SAPI, Edge TTS, Piper, Kokoro; zero keys/spending).
public partial class MainWindow
{
    private dynamic? _activeSpVoice;
    private string? _lastAutoSpokenText;

    private void FillFreeVoiceEngines()
    {
        if (FreeVoiceEngineList is null) return;
        var selectedId = FreeVoiceCatalog.ResolveTts(_prefs.FreeTtsEngine).Id;
        var rows = FreeVoiceCatalog.TtsEngines.Select(engine =>
        {
            var ready = FreeVoiceCatalog.IsInstalled(engine);
            return new FreeVoiceEngineRow
            {
                Id = engine.Id,
                Title = engine.Title,
                CostNote = engine.CostNote,
                Summary = engine.Summary,
                Ready = ready,
                StatusBadge = FreeVoiceCatalog.StatusBadge(ready),
                On = string.Equals(engine.Id, selectedId, StringComparison.OrdinalIgnoreCase),
            };
        }).ToList();
        FreeVoiceEngineList.ItemsSource = rows;
    }

    private void OnFreeVoiceEngineChanged(object sender, RoutedEventArgs e)
    {
        if (_filling || sender is not FrameworkElement { DataContext: FreeVoiceEngineRow row }) return;
        _prefs.FreeTtsEngine = row.Id;
        _prefs.Save();
        if (!row.Ready)
            ShowToast($"{row.Title} is not on PATH yet — TolkienAI will use Windows Built-in (SAPI) automatically until it is installed.");
    }

    private void OnMenuReadAloud(object sender, RoutedEventArgs e)
    {
        if (MenuTarget(sender).Data is not ChatMessage m) return;
        SpeakReplyText(m.Text, PickedVoice);
    }

    private void OnStopSpeaking(object sender, RoutedEventArgs e) => StopSpeaking();

    internal void StopSpeaking()
    {
        try
        {
            if (_activeSpVoice is not null)
                _activeSpVoice.Speak("", 2); // 2 = SVSFPurgeBeforeSpeak
        }
        catch (Exception) { }
        if (VoiceSpeakingBar is not null) VoiceSpeakingBar.Visibility = Visibility.Collapsed;
    }

    internal string? SpeakReplyText(string? rawText, string? voiceName = null)
    {
        var clean = FreeVoiceCatalog.StripForSpeech(rawText);
        if (clean.Length == 0)
        {
            ShowToast("Nothing to read aloud in that message.");
            return null;
        }
        var engine = FreeVoiceCatalog.ResolveTts(_prefs.FreeTtsEngine);
        var engineReady = FreeVoiceCatalog.IsInstalled(engine);
        var label = engine.BuiltIn || !engineReady ? "Windows Built-in (SAPI)" : $"{engine.Title} (via Windows SAPI fallback)";

        if (VoiceSpeakingLabel is not null)
            VoiceSpeakingLabel.Text = $"Speaking reply · {label}";
        if (VoiceSpeakingBar is not null)
            VoiceSpeakingBar.Visibility = Visibility.Visible;

        if (LocalPrefs.InMemoryOnly) return null; // headless self-tests verify UI state without audio output

        try
        {
            var voiceType = Type.GetTypeFromProgID("SAPI.SpVoice");
            if (voiceType is null)
            {
                StopSpeaking();
                return "Windows speech is not available on this PC.";
            }
            _activeSpVoice ??= Activator.CreateInstance(voiceType)!;
            if (!string.IsNullOrWhiteSpace(voiceName))
            {
                dynamic tokens = _activeSpVoice.GetVoices("", "");
                int count = tokens.Count;
                for (int i = 0; i < count; i++)
                {
                    dynamic token = tokens.Item(i);
                    string desc = (string)token.GetDescription(0);
                    if (string.Equals(desc, voiceName, StringComparison.OrdinalIgnoreCase))
                    {
                        _activeSpVoice.Voice = token;
                        break;
                    }
                }
            }
            _activeSpVoice.Speak(clean, 3); // 1 = SVSFlagsAsync | 2 = SVSFPurgeBeforeSpeak
            return null;
        }
        catch (Exception ex)
        {
            StopSpeaking();
            var msg = $"Could not speak reply on this PC ({ex.GetType().Name}). Try Windows' default voice in Settings.";
            ShowToast(msg);
            return msg;
        }
    }

    private void MaybeAutoSpeakLatestChiefReply()
    {
        if (LocalPrefs.InMemoryOnly || !_prefs.LocalReadAloud || ChatList is null) return;
        var latest = (ChatList.ItemsSource as System.Collections.IEnumerable)?.OfType<ChatMessage>()
            .LastOrDefault(m => !m.IsMine && !string.IsNullOrWhiteSpace(m.Text));
        if (latest is null || string.Equals(latest.Text, _lastAutoSpokenText, StringComparison.Ordinal)) return;
        _lastAutoSpokenText = latest.Text;
        SpeakReplyText(latest.Text, PickedVoice);
    }

    private void OnComposerMic(object sender, RoutedEventArgs e)
    {
        Draft.Focus();
        if (LocalPrefs.InMemoryOnly)
        {
            ShowToast("Voice input ready: use Windows Dictation (Win+H) — free & built into Windows.");
            return;
        }
        try
        {
            TriggerWindowsDictationShortcut();
            ShowToast("Windows voice typing opened (Win+H) — speak to dictate into your message.");
        }
        catch (Exception)
        {
            ShowToast("Press Win+H with the message box focused to use Windows' built-in free voice typing.");
        }
    }

    private static void TriggerWindowsDictationShortcut()
    {
        const byte vkLWin = 0x5B;
        const byte vkH = 0x48;
        const uint keyUp = 0x0002;
        keybd_event(vkLWin, 0, 0, UIntPtr.Zero);
        keybd_event(vkH, 0, 0, UIntPtr.Zero);
        keybd_event(vkH, 0, keyUp, UIntPtr.Zero);
        keybd_event(vkLWin, 0, keyUp, UIntPtr.Zero);
    }

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
}
