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
        internal Channel(double frequencyHz, IqChannel iq, DecoderHub hub, bool isScan)
        {
            FrequencyHz = frequencyHz;
            Iq = iq;
            Hub = hub;
            IsScan = isScan;
        }

        public double FrequencyHz { get; }

        // Added by "Decode everything in the window", not one of the user's ticked channels.
        public bool IsScan { get; }

        // Strongest recent burst, fading 0.5 dB every fifth of a second (used to pick which of two
        // neighbouring scan channels really carries a page).
        public double RecentPeakDb { get; internal set; } = -120;

        // Scan channels only: decoded until this block (something was heard recently), skipped after.
        internal long ActiveUntil = -1;
        internal double BlockPower;

        // True while a scan channel has signal on it and is being decoded (user channels: always).
        public bool Active => !IsScan || ActiveUntil > LastBlock;
        internal long LastBlock;
        internal IqChannel Iq { get; }
        public DecoderHub Hub { get; }

        // Channel power in dB relative to full scale, updated a few times a second.
        public double PowerDb { get; internal set; } = -120;
        public double PeakPowerDb { get; internal set; } = -120;
        public double NoiseBandwidthHz => Iq.NoiseBandwidthHz;

        public bool Synced => Hub.Synced;
    }

    private readonly BlockingCollection<(byte[] Data, int Count)> _queue = new(boundedCapacity: 64);
    private int _dropped;
    private long _lastDropUtcTicks;
    private readonly Thread _thread;
    private readonly Spectrum _spectrum;
    private volatile Channel[] _channels = Array.Empty<Channel>();
    private volatile Channel[] _ticked = Array.Empty<Channel>();
    private volatile Channel[] _scan = Array.Empty<Channel>();
    private readonly Channelizer _channelizer;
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
        _channelizer = new Channelizer(sampleRate);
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
                RebuildScan();
            }
        }
    }

    // The user's channels (scan channels are listed separately).
    public IReadOnlyList<Channel> Channels => _ticked;

    public IReadOnlyList<Channel> ScanChannels => _scan;

    // Shared front end (0.10.2): one FFT slices the window for all channels instead of each channel
    // filtering the full sample stream itself. Same pages, far less CPU with many channels.
    public bool SharedFrontEnd
    {
        get => _shared;
        set
        {
            lock (_edit)
            {
                if (_shared == value)
                {
                    return;
                }
                _shared = value;
                _ticked = _ticked.Select(c => MakeChannel(c.FrequencyHz, BandwidthHz, false)).ToArray();
                Publish();
            }
        }
    }

    private bool _shared;

    // Sample rate of a user channel's demodulated audio (what the monitor, scope and recorder get).
    public double ChannelAudioRate => _shared
        ? SampleRate / Channelizer.Slice.DecimationFor(SampleRate, BandwidthHz)
        : new IqChannel(SampleRate, 0, BandwidthHz).OutputRate;

    // "Decode everything in the window": a channel on every 12.5 kHz step the dongle covers.
    public bool ScanAll
    {
        get => _scanAll;
        set
        {
            lock (_edit)
            {
                _scanAll = value;
                RebuildScan();
            }
        }
    }

    private bool _scanAll;

    // Scan channels use a 16 kHz filter: enough for FLEX and POCSAG, and it keeps a strong neighbour
    // 12.5 kHz away mostly out.
    public double ScanBandwidthHz { get; set; } = 16_000;

    public const double ScanStepHz = 12_500;

    // Scan channels run at about half the usual rate (a 16 kHz channel needs ~29 kHz) to halve their CPU.
    public static double ScanMinRate = double.Parse(Environment.GetEnvironmentVariable("PV_SCANRATE") ?? "29000", System.Globalization.CultureInfo.InvariantCulture);

    // Leaves out the dongle's centre spike and the rolled-off band edges.
    public const double ScanCentreGuardHz = 15_000;

    public double ScanHalfSpanHz => SampleRate * 0.42 - ScanBandwidthHz / 2;

    private Channel MakeChannel(double frequencyHz, double bandwidthHz, bool isScan)
    {
        IqChannel iq = _shared || isScan
            ? new IqChannel(new Channelizer.Slice(_channelizer, frequencyHz - _centerHz, bandwidthHz, isScan ? ScanMinRate : 50_000))
            : new IqChannel(SampleRate, frequencyHz - _centerHz, bandwidthHz);
        var hub = new DecoderHub(iq.OutputRate, fromIq: true) { DecodePocsag = _decodePocsag };
        Channel? self = null;
        hub.MessageDecoded += m =>
        {
            m.FrequencyHz = frequencyHz;
            Heard(self!, m);
        };
        self = new Channel(frequencyHz, iq, hub, isScan);
        return self;
    }

    // A channel 12.5 kHz from a busy channel catches the edge of its signal and can decode the same page
    // (or a damaged copy, or junk), mostly with "Decode everything" on. So every page waits two seconds; then a page is dropped when a louder
    // channel within 13 kHz decoded the same capcode, or when the signal it came from sat well off centre
    // towards a louder neighbour (0.10.4; replaces 0.10.2's "damaged next to a louder channel" rule, which
    // also threw away real tone-only pages).
    private sealed class HeardPage
    {
        public required Channel From;
        public required PagerMessage Message;
        public double Db;
        public double LoudestNeighbourDb;
        public bool PulledToLouderNeighbour;
        public long At;
        public bool Done;
    }

    private readonly List<HeardPage> _heard = new();
    private const double NeighbourHz = 13_000;

    private void Heard(Channel from, PagerMessage m)
    {
        double loudest = -200;
        // Where the signal really sits in this channel: a strong neighbour's edge shows up 3.5+ kHz off
        // centre, towards that neighbour; a real signal on this channel sits within about 2 kHz.
        double offset = from.Iq.RecentOffsetHz;
        bool pulled = false;
        foreach (Channel c in _channels)
        {
            if (!ReferenceEquals(c, from) && Math.Abs(c.FrequencyHz - from.FrequencyHz) <= NeighbourHz)
            {
                loudest = Math.Max(loudest, c.RecentPeakDb);
                if (Math.Abs(offset) > 3_000 && Math.Sign(c.FrequencyHz - from.FrequencyHz) == Math.Sign(offset) && c.RecentPeakDb > from.RecentPeakDb)
                {
                    pulled = true;
                }
            }
        }
        var h = new HeardPage { From = from, Message = m, Db = from.RecentPeakDb, LoudestNeighbourDb = loudest, PulledToLouderNeighbour = pulled, At = _samples };
        lock (_heard)
        {
            _heard.Add(h);
        }
    }

    private void ReleaseHeard(bool all)
    {
        var send = new List<PagerMessage>();
        lock (_heard)
        {
            foreach (HeardPage h in _heard)
            {
                if (h.Done || (!all && _samples - h.At < SampleRate * 2))
                {
                    continue;
                }
                h.Done = true;
                bool copy = _heard.Any(o => !ReferenceEquals(o, h) && o.Message.Capcode == h.Message.Capcode
                                            && Math.Abs(o.From.FrequencyHz - h.From.FrequencyHz) <= NeighbourHz
                                            && Math.Abs(o.At - h.At) < SampleRate * 5
                                            && (o.Db > h.Db || (o.Db == h.Db && o.From.FrequencyHz < h.From.FrequencyHz)));
                if (!copy && !h.PulledToLouderNeighbour)
                {
                    send.Add(h.Message);
                }
            }
            _heard.RemoveAll(h => h.Done && _samples - h.At > SampleRate * 8);
        }
        foreach (PagerMessage m in send)
        {
            MessageDecoded?.Invoke(m);
        }
    }

    private void RebuildScan()
    {
        var keep = new List<Channel>();
        if (_scanAll)
        {
            double half = ScanHalfSpanHz;
            long first = (long)Math.Ceiling((_centerHz - half) / ScanStepHz);
            long last = (long)Math.Floor((_centerHz + half) / ScanStepHz);
            for (long k = first; k <= last; k++)
            {
                double f = k * ScanStepHz;
                if (Math.Abs(f - _centerHz) < ScanCentreGuardHz || _ticked.Any(c => Math.Abs(c.FrequencyHz - f) < 6_000))
                {
                    continue;
                }
                Channel? old = _scan.FirstOrDefault(c => Math.Abs(c.FrequencyHz - f) < 1);
                keep.Add(old ?? MakeChannel(f, ScanBandwidthHz, true));
            }
        }
        _scan = keep.ToArray();
        Publish();
    }

    private void Publish() => _channels = _ticked.Concat(_scan).OrderBy(c => c.FrequencyHz).ToArray();

    // ADC use over the last fraction of a second: RMS level and peak (0..1 of full scale), and the share
    // of samples at the very ends of the 8-bit range (overload).
    public double AdcRms { get; private set; }

    public double AdcPeak { get; private set; }

    public double AdcClipped { get; private set; }

    private double _adcSq;
    private double _adcPeak;
    private long _adcClip;
    private long _adcCount;

    // Blocks dropped because processing fell behind. The counter is cumulative; LastDropUtc is the
    // time of the newest drop so the app can put a timestamp on each logged batch (MrBungle, 2026-12-27).
    public int Dropped => Volatile.Read(ref _dropped);

    public DateTime LastDropUtc
    {
        get
        {
            long ticks = Interlocked.Read(ref _lastDropUtcTicks);
            return ticks == 0 ? DateTime.MinValue : new DateTime(ticks, DateTimeKind.Utc);
        }
    }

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
            if (_ticked.Any(c => Math.Abs(c.FrequencyHz - frequencyHz) < 1000))
            {
                return false;
            }
            _ticked = _ticked.Append(MakeChannel(frequencyHz, BandwidthHz, false)).OrderBy(c => c.FrequencyHz).ToArray();
            RebuildScan();
            return true;
        }
    }

    public void RemoveChannel(double frequencyHz)
    {
        lock (_edit)
        {
            _ticked = _ticked.Where(c => Math.Abs(c.FrequencyHz - frequencyHz) >= 1000).ToArray();
            RebuildScan();
        }
    }

    // Raw 8-bit I/Q from the SDR (unsigned for RTL-SDR). Called from the USB thread.
    public void Enqueue(byte[] data, int count)
    {
        if (!_queue.TryAdd((data, count)))
        {
            Interlocked.Increment(ref _dropped);
            Interlocked.Exchange(ref _lastDropUtcTicks, DateTime.UtcNow.Ticks);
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
        Channel[] own = channels.Where(c => c.Iq.Slice == null).ToArray();
        Channel[] sliced = channels.Where(c => c.Iq.Slice != null).ToArray();
        if (!Parallel || channels.Length <= 1)
        {
            _spectrum.Process(iq, row => SpectrumRow?.Invoke(row));
            foreach (Channel c in own)
            {
                ProcessChannel(c, iq, monitor);
            }
            if (sliced.Length > 0)
            {
                _channelizer.Push(iq, block => ProcessBlock(sliced, block, monitor, parallel: false));
            }
        }
        else
        {
            // Since 0.10.0 (MrBungle, 2026-12-11): the waterfall and every channel run side by side on separate
            // CPU cores. Each channel has its own filter and decoders, so they share nothing but the input.
            // Since 0.10.2 the shared front end is one more job here, and spreads its channels over the cores too.
            if (_parallelBuffer.Length < iq.Length)
            {
                _parallelBuffer = new float[iq.Length];
            }
            iq.CopyTo(_parallelBuffer);
            float[] buffer = _parallelBuffer;
            int length = iq.Length;
            System.Threading.Tasks.Parallel.For(-2, own.Length, i =>
            {
                if (i == -2)
                {
                    if (sliced.Length > 0)
                    {
                        _channelizer.Push(buffer.AsSpan(0, length), block => ProcessBlock(sliced, block, monitor, parallel: true));
                    }
                }
                else if (i == -1)
                {
                    _spectrum.Process(buffer.AsSpan(0, length), row => SpectrumRow?.Invoke(row));
                }
                else
                {
                    ProcessChannel(own[i], buffer.AsSpan(0, length), monitor);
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
                c.RecentPeakDb = Math.Max(c.PeakPowerDb, c.RecentPeakDb - 0.5);
            }
            ReleaseHeard(all: false);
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

    // "Decode everything" (0.10.2): most of the ~150 scan channels are empty, so each block first measures every
    // scan channel's power straight from the shared FFT (cheap), and only channels clearly above the
    // typical (median) channel - 3 dB or more - are demodulated and decoded, for 3 s after the last time
    // they were. User channels are always decoded.
    private double[] _powers = Array.Empty<double>();

    private void ProcessBlock(Channel[] sliced, long block, double monitor, bool parallel)
    {
        Channel[] scan = sliced.Where(c => c.IsScan).ToArray();
        if (scan.Length > 0)
        {
            if (parallel)
            {
                System.Threading.Tasks.Parallel.ForEach(scan, c => c.BlockPower = c.Iq.Slice!.BlockPower());
            }
            else
            {
                foreach (Channel c in scan)
                {
                    c.BlockPower = c.Iq.Slice!.BlockPower();
                }
            }
            if (_powers.Length != scan.Length)
            {
                _powers = new double[scan.Length];
            }
            for (int i = 0; i < scan.Length; i++)
            {
                _powers[i] = scan[i].BlockPower;
            }
            Array.Sort(_powers);
            double median = _powers[_powers.Length / 2];
            long hang = (long)(3 * SampleRate / _channelizer.Hop) + 1;
            foreach (Channel c in scan)
            {
                c.LastBlock = block;
                if (c.BlockPower > 2 * median)
                {
                    c.ActiveUntil = block + hang;
                }
            }
        }
        var run = new List<Channel>(sliced.Length);
        foreach (Channel c in sliced)
        {
            if (!c.IsScan || block < c.ActiveUntil)
            {
                run.Add(c);
            }
            else
            {
                c.Iq.Slice!.Skip();
            }
        }
        if (parallel && run.Count > 1)
        {
            System.Threading.Tasks.Parallel.ForEach(run, c => ProcessSlice(c, block, monitor));
        }
        else
        {
            foreach (Channel c in run)
            {
                ProcessSlice(c, block, monitor);
            }
        }
    }

    private void ProcessSlice(Channel c, long block, double monitor)
    {
        bool isMonitor = Math.Abs(c.FrequencyHz - monitor) < 1000;
        c.Iq.Slice!.Extract(block, (re, im, count) => c.Iq.ProcessBaseband(re, im, count, audio =>
        {
            c.Hub.Process(audio);
            if (isMonitor)
            {
                MonitorAudio?.Invoke(audio);
            }
        }));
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
        ReleaseHeard(all: true);
    }

    public void Dispose()
    {
        _queue.CompleteAdding();
        _thread.Join(2000);
    }
}
