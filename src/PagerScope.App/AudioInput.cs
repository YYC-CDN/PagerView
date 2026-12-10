// Produced by MrBungle
// 2026-12-10

using NAudio.Wave;

namespace PagerScope.App;

// Captures mono 16-bit audio from a Windows recording device (for example a virtual audio cable fed by SDR#).
public sealed class AudioInput : IDisposable
{
    private WaveInEvent? _waveIn;
    private float[] _buffer = Array.Empty<float>();

    public event Action<float[], int>? SamplesAvailable;

    public event Action<string>? Stopped;

    public static List<string> DeviceNames()
    {
        var names = new List<string>();
        for (int i = 0; i < WaveInEvent.DeviceCount; i++)
        {
            names.Add(WaveInEvent.GetCapabilities(i).ProductName);
        }
        return names;
    }

    public void Start(int deviceIndex, int sampleRate)
    {
        Stop();
        _waveIn = new WaveInEvent
        {
            DeviceNumber = deviceIndex,
            WaveFormat = new WaveFormat(sampleRate, 16, 1),
            BufferMilliseconds = 50,
            NumberOfBuffers = 4
        };
        _waveIn.DataAvailable += OnData;
        _waveIn.RecordingStopped += (_, e) => Stopped?.Invoke(e.Exception?.Message ?? "");
        _waveIn.StartRecording();
    }

    public void Stop()
    {
        if (_waveIn != null)
        {
            _waveIn.DataAvailable -= OnData;
            _waveIn.StopRecording();
            _waveIn.Dispose();
            _waveIn = null;
        }
    }

    private void OnData(object? sender, WaveInEventArgs e)
    {
        int n = e.BytesRecorded / 2;
        if (_buffer.Length < n)
        {
            _buffer = new float[n];
        }
        for (int i = 0; i < n; i++)
        {
            _buffer[i] = BitConverter.ToInt16(e.Buffer, i * 2) / 32768f;
        }
        SamplesAvailable?.Invoke(_buffer, n);
    }

    public void Dispose()
    {
        Stop();
    }
}
