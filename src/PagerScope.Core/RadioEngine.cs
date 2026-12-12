// Produced by MrBungle
// 2026-12-10

using System.Collections.Concurrent;

namespace PagerScope.Core;

// Everything between the SDR's raw IQ and decoded pages: the waterfall spectrum and one demodulator
// plus FLEX decoder per watched channel. Runs on its own thread so slow processing never stalls USB.
public sealed class RadioEngine : IDisposable
{
    public sealed class Channel
    {
        internal Channel(double frequencyHz, IqChannel iq, DecoderHub hub)
        {
            FrequencyHz = frequencyHz;
            Iq = iq;
            Hub = hub;
        }

        public double FrequencyHz { get; }
        internal IqChannel Iq { get; }
        public DecoderHub Hub { get; }

        // Channel power in dB relative to full scale, updated a few times a second.
        public double PowerDb { get; internal set; } = -120;
        public double PeakPowerDb { get; internal set; } = -120;
        public double NoiseBandwidthHz => Iq.NoiseBandwidthHz;

        public bool Synced => Hub.Synced;
    }

    private readonly BlockingCollection<(byte[] Data, int Count)> _queue = new(boundedCapacity: 64);
    private readonly Thread _thread;
    private readonly Spectrum _spectrum;
    private volatile Channel[] _channels = Array.Empty<Channel>();
    private readonly object _edit = new();
    private float[] _iq = Array.Empty<float>();
    private double _centerHz;
    private long _samples;
    private long _lastPowerSample;

    public RadioEngine(double sampleRate, bool signedSamples = false, int fftSize = 4096)
    {
        SampleRate = sampleRate;
        SignedSamples = signedSamples;
        _spectrum = new Spectrum(fftSize);
        // About 20 waterfall rows a second without analysing every sample.
        int blocksPerSecond = (int)(sampleRate / fftSize);
        _spectrum.BlocksPerRow = 3;
        _spectrum.Skip = Math.Max(1, blocksPerSecond / (20 * _spectrum.BlocksPerRow));
        _thread = new Thread(Run) { IsBackground = true, Name = "PagerScope radio" };
        _thread.Start();
    }

    public double SampleRate { get; }

    // Channel filter width for channels added from now on.
    public double BandwidthHz { get; set; } = 25_000;

    // Also decode POCSAG on every channel (FLEX is always decoded).
    public bool DecodePocsag
    {
        get => _decodePocsag;
        set
        {
            _decodePocsag = value;
            foreach (Channel c in _channels)
            {
                c.Hub.DecodePocsag = value;
            }
        }
    }

    private bool _decodePocsag;

    public bool SignedSamples { get; }

    public int FftSize => _spectrum.Size;
    public int SpectrumBlocksPerRow => _spectrum.BlocksPerRow;

    public double CenterHz
    {
        get => _centerHz;
        set
        {
            lock (_edit)
            {
                _centerHz = value;
                foreach (Channel c in _channels)
                {
                    c.Iq.OffsetHz = c.FrequencyHz - value;
                }
            }
        }
    }

    public IReadOnlyList<Channel> Channels => _channels;

    // ADC use over the last fraction of a second: RMS level and peak (0..1 of full scale), and the share
    // of samples at the very ends of the 8-bit range (overload).
    public double AdcRms { get; private set; }

    public double AdcPeak { get; private set; }

    public double AdcClipped { get; private set; }

    private double _adcSq;
    private double _adcPeak;
    private long _adcClip;
    private long _adcCount;

    // Blocks dropped because processing fell behind.
    public int Dropped { get; private set; }

    public event Action<PagerMessage>? MessageDecoded;

    public event Action<float[]>? SpectrumRow;

    // Demodulated audio of the monitored channel (for the signal monitor), on the radio thread.
    public event AudioHandler? MonitorAudio;

    public double MonitorFrequencyHz { get; set; }

    // Usable span either side of the centre (the outer edges of the RTL-SDR's band roll off).
    public double UsableHalfSpanHz => SampleRate * 0.45;

    public bool AddChannel(double frequencyHz)
    {
        lock (_edit)
        {
            if (_channels.Any(c => Math.Abs(c.FrequencyHz - frequencyHz) < 1000))
            {
                return false;
            }
            var iq = new IqChannel(SampleRate, frequencyHz - _centerHz, BandwidthHz);
            var hub = new DecoderHub(iq.OutputRate, fromIq: true) { DecodePocsag = _decodePocsag };
            double f = frequencyHz;
            hub.MessageDecoded += m =>
            {
                m.FrequencyHz = f;
                MessageDecoded?.Invoke(m);
            };
            _channels = _channels.Append(new Channel(frequencyHz, iq, hub)).OrderBy(c => c.FrequencyHz).ToArray();
            return true;
        }
    }

    public void RemoveChannel(double frequencyHz)
    {
        lock (_edit)
        {
            _channels = _channels.Where(c => Math.Abs(c.FrequencyHz - frequencyHz) >= 1000).ToArray();
        }
    }

    // Raw 8-bit I/Q from the SDR (unsigned for RTL-SDR). Called from the USB thread.
    public void Enqueue(byte[] data, int count)
    {
        if (!_queue.TryAdd((data, count)))
        {
            Dropped++;
        }
    }

    private void Run()
    {
        foreach (var (data, count) in _queue.GetConsumingEnumerable())
        {
            int n = count & ~1;
            if (_iq.Length < n)
            {
                _iq = new float[n];
            }
            if (SignedSamples)
            {
                for (int k = 0; k < n; k++)
                {
                    _iq[k] = (sbyte)data[k] / 128f;
                }
            }
            else
            {
                for (int k = 0; k < n; k++)
                {
                    byte b = data[k];
                    _iq[k] = (b - 127.4f) / 128f;
                    if (b <= 1 || b >= 254)
                    {
                        _adcClip++;
                    }
                }
            }
            ProcessIq(_iq.AsSpan(0, n));
        }
    }

    // Interleaved I/Q scaled to +/-1; also used directly when replaying recordings.
    public void ProcessIq(ReadOnlySpan<float> iq)
    {
        for (int k = 0; k < iq.Length; k += 8)
        {
            float v = iq[k];
            _adcSq += v * v;
            if (Math.Abs(v) > _adcPeak)
            {
                _adcPeak = Math.Abs(v);
            }
        }
        _adcCount += (iq.Length + 7) / 8;
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        Channel[] channels = _channels;
        double monitor = MonitorFrequencyHz;
        if (channels.Length <= 1 || !Parallel)
        {
            _spectrum.Process(iq, row => SpectrumRow?.Invoke(row));
            foreach (Channel c in channels)
            {
                ProcessChannel(c, iq, monitor);
            }
        }
        else
        {
            // Since 0.10.0 (Rob, 2026-12-11): the waterfall and every channel run side by side on separate
            // CPU cores. Each channel has its own filter and decoders, so they share nothing but the input.
            if (_parallelBuffer.Length < iq.Length)
            {
                _parallelBuffer = new float[iq.Length];
            }
            iq.CopyTo(_parallelBuffer);
            float[] buffer = _parallelBuffer;
            int length = iq.Length;
            System.Threading.Tasks.Parallel.For(-1, channels.Length, i =>
            {
                if (i < 0)
                {
                    _spectrum.Process(buffer.AsSpan(0, length), row => SpectrumRow?.Invoke(row));
                }
                else
                {
                    ProcessChannel(channels[i], buffer.AsSpan(0, length), monitor);
                }
            });
        }
        _busyTicks += System.Diagnostics.Stopwatch.GetTimestamp() - started;
        _loadSamples += iq.Length / 2;
        if (_loadSamples >= SampleRate)
        {
            // Share of real time spent processing: above 1.0 the engine can't keep up and data is skipped.
            double busySeconds = (double)_busyTicks / System.Diagnostics.Stopwatch.Frequency;
            Load = busySeconds / (_loadSamples / SampleRate);
            _busyTicks = 0;
            _loadSamples = 0;
        }
        _samples += iq.Length / 2;
        if (_samples - _lastPowerSample > SampleRate / 5)
        {
            _lastPowerSample = _samples;
            AdcRms = _adcCount > 0 ? Math.Sqrt(_adcSq / _adcCount) : 0;
            AdcPeak = Math.Min(1, _adcPeak);
            AdcClipped = _adcCount > 0 ? _adcClip / (_adcCount * 8.0) : 0;
            _adcSq = 0;
            _adcPeak = 0;
            _adcClip = 0;
            _adcCount = 0;
            foreach (Channel c in channels)
            {
                c.PowerDb = c.Iq.ReadPowerDb();
                c.PeakPowerDb = c.Iq.ReadPeakPowerDb();
            }
        }
    }

    private void ProcessChannel(Channel c, ReadOnlySpan<float> iq, double monitor)
    {
        bool isMonitor = Math.Abs(c.FrequencyHz - monitor) < 1000;
        c.Iq.Process(iq, audio =>
        {
            c.Hub.Process(audio);
            if (isMonitor)
            {
                MonitorAudio?.Invoke(audio);
            }
        });
    }

    // Process channels on several CPU cores (on by default).
    public bool Parallel { get; set; } = true;

    // Share of real time this engine spends processing (0.25 = a quarter); measured each second of signal.
    public double Load { get; private set; }

    private float[] _parallelBuffer = Array.Empty<float>();
    private long _busyTicks;
    private long _loadSamples;

    public void Flush()
    {
        foreach (Channel c in _channels)
        {
            c.Hub.Flush();
        }
    }

    public void Dispose()
    {
        _queue.CompleteAdding();
        _thread.Join(2000);
    }
}
