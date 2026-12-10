// Produced by MrBungle
// 2026-12-10

namespace PagerScope.App;

// Saves the audio PagerView receives to a 32-bit float mono WAV file (float, because demodulated radio
// audio can go well past full scale between transmissions), so a problem can be replayed later
// (File > Decode a recording) or sent for analysis.
public sealed class AudioRecorder : IDisposable
{
    private readonly object _lock = new();
    private FileStream? _file;
    private BinaryWriter? _writer;
    private long _dataBytes;

    public bool IsRecording => _file != null;

    public string? Path { get; private set; }

    public TimeSpan Length { get; private set; }

    private int _rate;

    public void Start(string path, int sampleRate)
    {
        lock (_lock)
        {
            StopLocked();
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            _file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read);
            _writer = new BinaryWriter(_file);
            _rate = sampleRate;
            _dataBytes = 0;
            Path = path;
            Length = TimeSpan.Zero;
            WriteHeader();
        }
    }

    // Called from the audio thread.
    public void Write(ReadOnlySpan<float> samples)
    {
        lock (_lock)
        {
            if (_writer == null)
            {
                return;
            }
            foreach (float s in samples)
            {
                _writer.Write(s);
            }
            _dataBytes += samples.Length * 4L;
            Length = TimeSpan.FromSeconds(_dataBytes / 4.0 / _rate);
        }
    }

    public void Stop()
    {
        lock (_lock)
        {
            StopLocked();
        }
    }

    private void StopLocked()
    {
        if (_file == null || _writer == null)
        {
            return;
        }
        _writer.Flush();
        _file.Seek(0, SeekOrigin.Begin);
        WriteHeader();
        _writer.Dispose();
        _file = null;
        _writer = null;
    }

    private void WriteHeader()
    {
        BinaryWriter w = _writer!;
        w.Write("RIFF"u8);
        w.Write((int)Math.Min(int.MaxValue, 36 + _dataBytes));
        w.Write("WAVE"u8);
        w.Write("fmt "u8);
        w.Write(16);
        w.Write((short)3); // IEEE float
        w.Write((short)1);
        w.Write(_rate);
        w.Write(_rate * 4);
        w.Write((short)4);
        w.Write((short)32);
        w.Write("data"u8);
        w.Write((int)Math.Min(int.MaxValue, _dataBytes));
    }

    public void Dispose()
    {
        Stop();
    }
}
