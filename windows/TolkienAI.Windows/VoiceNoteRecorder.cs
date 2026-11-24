using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using TolkienAI.Client;

namespace TolkienAI.Windows;

/// <summary>Where a finished recording landed, and how long it runs.</summary>
public sealed record VoiceNoteRecording(string FilePath, int DurationSeconds);

/// <summary>
/// Records a local-only voice note to a 16-bit PCM mono .wav file, straight through WinMM (ships with
/// Windows; no NuGet package). <see cref="LocalPrefs.InMemoryOnly"/> skips the real microphone during the
/// headless self-test, the same way <c>MainWindow.Voice.cs</c> skips real dictation and speech there.
/// </summary>
public sealed class VoiceNoteRecorder
{
    private const int SampleRate = 16000;
    private const short Channels = 1;
    private const short BitsPerSample = 16;
    private const int BufferSize = 8000; // ~0.25s at 16 kHz mono 16-bit
    private const int BufferCount = 4;
    private const uint CallbackFunction = 0x00030000;
    private const uint WimData = 0x3C0;

    private readonly object _lock = new();
    private readonly List<(IntPtr DataPtr, IntPtr HeaderPtr)> _buffers = new();
    private readonly Stopwatch _stopwatch = new();
    private WaveInProc? _callback;
    private IntPtr _handle;
    private MemoryStream? _pcm;
    private string _filePath = "";
    private bool _recording;
    private bool _keepCapturing;

    public bool IsRecording => _recording;

    /// <summary>Opens the default microphone and starts capturing. False (no device, or busy) leaves nothing to stop.</summary>
    public bool Start(string filePath)
    {
        if (_recording) return false;
        _filePath = filePath;
        _pcm = new MemoryStream();
        _stopwatch.Restart();
        _recording = true;

        if (LocalPrefs.InMemoryOnly) return true; // headless self-test verifies UI state without opening a real microphone

        var format = new WaveFormatEx
        {
            FormatTag = 1, // WAVE_FORMAT_PCM
            Channels = Channels,
            SamplesPerSec = SampleRate,
            BitsPerSample = BitsPerSample,
            BlockAlign = (short)(Channels * BitsPerSample / 8),
            AvgBytesPerSec = SampleRate * Channels * BitsPerSample / 8,
            Size = 0,
        };
        _callback = WaveInCallback;
        if (waveInOpen(out _handle, (IntPtr)(-1), ref format, _callback, IntPtr.Zero, CallbackFunction) != 0)
        {
            _recording = false;
            _handle = IntPtr.Zero;
            return false;
        }

        _keepCapturing = true;
        var headerSize = Marshal.SizeOf<WaveHdr>();
        for (var i = 0; i < BufferCount; i++)
        {
            var dataPtr = Marshal.AllocHGlobal(BufferSize);
            var headerPtr = Marshal.AllocHGlobal(headerSize);
            Marshal.StructureToPtr(new WaveHdr { Data = dataPtr, BufferLength = BufferSize }, headerPtr, false);
            waveInPrepareHeader(_handle, headerPtr, headerSize);
            waveInAddBuffer(_handle, headerPtr, headerSize);
            _buffers.Add((dataPtr, headerPtr));
        }
        waveInStart(_handle);
        return true;
    }

    /// <summary>Stops capture, writes the .wav file, and reports where it landed and how long it runs. Null if nothing was recording.</summary>
    public VoiceNoteRecording? Stop()
    {
        lock (_lock)
        {
            if (!_recording) return null;
            _recording = false;
            _keepCapturing = false;
        }
        _stopwatch.Stop();

        if (_handle != IntPtr.Zero)
        {
            waveInStop(_handle);
            waveInReset(_handle); // flushes every pending buffer through one last WIM_DATA callback each
            Thread.Sleep(50); // the flush above runs on WinMM's callback thread; give it a moment to land
            var headerSize = Marshal.SizeOf<WaveHdr>();
            lock (_lock)
            {
                foreach (var (dataPtr, headerPtr) in _buffers)
                {
                    waveInUnprepareHeader(_handle, headerPtr, headerSize);
                    Marshal.FreeHGlobal(dataPtr);
                    Marshal.FreeHGlobal(headerPtr);
                }
                _buffers.Clear();
            }
            waveInClose(_handle);
            _handle = IntPtr.Zero;
            _callback = null;
        }

        var pcm = _pcm?.ToArray() ?? Array.Empty<byte>();
        _pcm = null;
        WriteWavFile(_filePath, pcm);
        var durationSeconds = Math.Clamp((int)Math.Round(_stopwatch.Elapsed.TotalSeconds), 0, VoiceNotes.MaxDurationSeconds);
        return new VoiceNoteRecording(_filePath, durationSeconds);
    }

    private void WaveInCallback(IntPtr hWaveIn, uint uMsg, IntPtr dwInstance, IntPtr waveHdrPtr, IntPtr dwParam2)
    {
        if (uMsg != WimData) return;
        lock (_lock)
        {
            var header = Marshal.PtrToStructure<WaveHdr>(waveHdrPtr);
            if (header.BytesRecorded > 0 && _pcm is not null)
            {
                var bytes = new byte[header.BytesRecorded];
                Marshal.Copy(header.Data, bytes, 0, header.BytesRecorded);
                _pcm.Write(bytes, 0, bytes.Length);
            }
            if (_keepCapturing) waveInAddBuffer(hWaveIn, waveHdrPtr, Marshal.SizeOf<WaveHdr>());
        }
    }

    private static void WriteWavFile(string path, byte[] pcm)
    {
        const short blockAlign = Channels * BitsPerSample / 8;
        const int byteRate = SampleRate * Channels * BitsPerSample / 8;
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write);
        using var writer = new BinaryWriter(stream);
        writer.Write(Encoding.ASCII.GetBytes("RIFF"));
        writer.Write(36 + pcm.Length);
        writer.Write(Encoding.ASCII.GetBytes("WAVE"));
        writer.Write(Encoding.ASCII.GetBytes("fmt "));
        writer.Write(16);
        writer.Write((short)1); // WAVE_FORMAT_PCM
        writer.Write(Channels);
        writer.Write(SampleRate);
        writer.Write(byteRate);
        writer.Write(blockAlign);
        writer.Write(BitsPerSample);
        writer.Write(Encoding.ASCII.GetBytes("data"));
        writer.Write(pcm.Length);
        writer.Write(pcm);
    }

    private delegate void WaveInProc(IntPtr hWaveIn, uint uMsg, IntPtr dwInstance, IntPtr dwParam1, IntPtr dwParam2);

    [StructLayout(LayoutKind.Sequential)]
    private struct WaveFormatEx
    {
        public short FormatTag;
        public short Channels;
        public int SamplesPerSec;
        public int AvgBytesPerSec;
        public short BlockAlign;
        public short BitsPerSample;
        public short Size;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WaveHdr
    {
        public IntPtr Data;
        public int BufferLength;
        public int BytesRecorded;
        public IntPtr User;
        public int Flags;
        public int Loops;
        public IntPtr Next;
        public IntPtr Reserved;
    }

    [DllImport("winmm.dll")]
    private static extern int waveInOpen(out IntPtr hWaveIn, IntPtr uDeviceID, ref WaveFormatEx lpFormat, WaveInProc dwCallback, IntPtr dwInstance, uint dwFlags);
    [DllImport("winmm.dll")]
    private static extern int waveInPrepareHeader(IntPtr hWaveIn, IntPtr lpWaveInHdr, int uSize);
    [DllImport("winmm.dll")]
    private static extern int waveInUnprepareHeader(IntPtr hWaveIn, IntPtr lpWaveInHdr, int uSize);
    [DllImport("winmm.dll")]
    private static extern int waveInAddBuffer(IntPtr hWaveIn, IntPtr lpWaveInHdr, int uSize);
    [DllImport("winmm.dll")]
    private static extern int waveInStart(IntPtr hWaveIn);
    [DllImport("winmm.dll")]
    private static extern int waveInStop(IntPtr hWaveIn);
    [DllImport("winmm.dll")]
    private static extern int waveInReset(IntPtr hWaveIn);
    [DllImport("winmm.dll")]
    private static extern int waveInClose(IntPtr hWaveIn);
}
