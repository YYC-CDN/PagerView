// Produced by MrBungle
// 2026-12-10

namespace PagerScope.Core;

public delegate void AudioHandler(ReadOnlySpan<float> audio);

// Picks one narrow FM channel out of wideband IQ from an SDR and turns it into FM discriminator audio
// for the FLEX decoder: mix the channel to 0 Hz, low-pass and decimate in two stages (to about 250 kHz,
// then to about 50 kHz), then FM-demodulate. The output is scaled so FLEX's +/-4.8 kHz deviation is +/-1.
public sealed class IqChannel
{
    private const double Deviation = 4800;

    // Output limit, in units of the data deviation (room for tuning error).
    public static double Limit = double.Parse(Environment.GetEnvironmentVariable("PAGERSCOPE_LIMIT") ?? "1.6", System.Globalization.CultureInfo.InvariantCulture);

    private readonly Decimator _stage1 = null!;
    private readonly Decimator _stage2 = null!;
    // Set when this channel takes its samples from the shared front end instead of its own mixer and filters.
    internal Channelizer.Slice? Slice { get; }
    private readonly double _outRate;
    private double _rotRe, _rotIm;
    private double _oscRe = 1, _oscIm;
    private int _renorm;
    private double _prevRe = 1, _prevIm;
    private readonly float[] _buffer = new float[8192];
    private int _bufferCount;
    private double _powerSum;
    private int _powerCount;
    // Short-block power (about 5 ms) so a burst is measured at full strength, not diluted by the silence around it.
    private double _blockSum;
    private int _blockCount;
    private readonly int _blockLength;
    private double _peakBlock;
    private double _offSum, _offWeight;
    private double _offDecay = 1;

    // Where the signal in this channel really sits, relative to its centre (see Demodulate).
    public double RecentOffsetHz => _offWeight > 0 ? _offSum / _offWeight : 0;

    // bandwidthHz: total channel filter width (default 25 kHz; FLEX itself needs about 15 kHz).
    public IqChannel(double inputRate, double offsetHz, double bandwidthHz = 25_000)
    {
        BandwidthHz = bandwidthHz = Math.Clamp(bandwidthHz, 10_000, 40_000);
        InputRate = inputRate;
        int d1 = Math.Max(1, (int)Math.Round(inputRate / 250_000));
        double rate1 = inputRate / d1;
        // Keep the output rate comfortably above the filter width.
        int d2 = Math.Max(1, (int)Math.Floor(rate1 / Math.Max(50_000, bandwidthHz * 1.8)));
        _outRate = rate1 / d2;
        // Stage 1 only has to stop what would fold onto the wanted band; stage 2 does the real channel filtering.
        _stage1 = d1 > 1 ? new Decimator(Design(inputRate, 45_000, rate1 - 45_000), d1) : new Decimator(new[] { 1.0 }, 1);
        double[] channelTaps = d2 > 1 ? Design(rate1, bandwidthHz / 2 - 1_500, bandwidthHz / 2 + 3_500) : Design(inputRate, 45_000, rate1 - 45_000);
        _stage2 = d2 > 1 ? new Decimator(channelTaps, d2) : new Decimator(new[] { 1.0 }, 1);
        // Noise-equivalent bandwidth of the channel filter (taps are normalised to unity gain at 0 Hz).
        NoiseBandwidthHz = (d2 > 1 ? rate1 : inputRate) * channelTaps.Sum(h => h * h);
        _blockLength = Math.Max(16, (int)(_outRate * 0.005));
        _offDecay = Math.Exp(-1 / (_outRate * 2.0));
        OffsetHz = offsetHz;
    }

    // Shared front end (0.10.2): the slice does the mixing, filtering and decimating; this only demodulates.
    internal IqChannel(Channelizer.Slice slice)
    {
        Slice = slice;
        InputRate = slice.OutputRate * slice.Decimation;
        BandwidthHz = slice.BandwidthHz;
        NoiseBandwidthHz = slice.NoiseBandwidthHz;
        _outRate = slice.OutputRate;
        _blockLength = Math.Max(16, (int)(_outRate * 0.005));
        _offDecay = Math.Exp(-1 / (_outRate * 2.0));
        _offset = slice.OffsetHz;
    }

    public double InputRate { get; }

    public double BandwidthHz { get; }

    public double NoiseBandwidthHz { get; }

    public double OutputRate => _outRate;

    // Channel frequency relative to the SDR's centre frequency.
    public double OffsetHz
    {
        get => _offset;
        set
        {
            _offset = value;
            if (Slice != null)
            {
                Slice.OffsetHz = value;
                return;
            }
            double w = -2 * Math.PI * value / InputRate;
            _rotRe = Math.Cos(w);
            _rotIm = Math.Sin(w);
        }
    }

    private double _offset;

    // Average channel power since the last read, in dB (full scale = 0 dB). Used for a signal meter.
    public double ReadPowerDb()
    {
        double p = _powerCount > 0 ? _powerSum / _powerCount : 0;
        _powerSum = 0;
        _powerCount = 0;
        return 10 * Math.Log10(p + 1e-12);
    }

    // Strongest ~5 ms of channel power since the last read, in dB (full scale = 0 dB).
    public double ReadPeakPowerDb()
    {
        double p = _peakBlock;
        if (_blockCount > 0)
        {
            p = Math.Max(p, _blockSum / _blockCount);
        }
        _peakBlock = 0;
        return 10 * Math.Log10(p + 1e-12);
    }

    // Takes interleaved I/Q pairs scaled to +/-1; calls output with blocks of demodulated audio.
    public void Process(ReadOnlySpan<float> iq, AudioHandler output)
    {
        for (int n = 0; n + 1 < iq.Length; n += 2)
        {
            double i = iq[n], q = iq[n + 1];
            // Mix down: multiply by the oscillator, then advance it.
            double re = i * _oscRe - q * _oscIm;
            double im = i * _oscIm + q * _oscRe;
            double nr = _oscRe * _rotRe - _oscIm * _rotIm;
            _oscIm = _oscRe * _rotIm + _oscIm * _rotRe;
            _oscRe = nr;
            if (++_renorm >= 4096)
            {
                _renorm = 0;
                double mag = Math.Sqrt(_oscRe * _oscRe + _oscIm * _oscIm);
                _oscRe /= mag;
                _oscIm /= mag;
            }
            if (!_stage1.Push(re, im, out double r1, out double i1))
            {
                continue;
            }
            if (!_stage2.Push(r1, i1, out double r2, out double i2))
            {
                continue;
            }
            Demodulate(r2, i2, output);
        }
        if (_bufferCount > 0)
        {
            output(_buffer.AsSpan(0, _bufferCount));
            _bufferCount = 0;
        }
    }

    // Baseband I/Q from the shared front end (already at OutputRate).
    internal void ProcessBaseband(double[] re, double[] im, int count, AudioHandler output)
    {
        for (int k = 0; k < count; k++)
        {
            Demodulate(re[k], im[k], output);
        }
        if (_bufferCount > 0)
        {
            output(_buffer.AsSpan(0, _bufferCount));
            _bufferCount = 0;
        }
    }

    private void Demodulate(double r2, double i2, AudioHandler output)
    {
        double pw = r2 * r2 + i2 * i2;
        _powerSum += pw;
        _powerCount++;
        _blockSum += pw;
        if (++_blockCount >= _blockLength)
        {
            _peakBlock = Math.Max(_peakBlock, _blockSum / _blockCount);
            _blockSum = 0;
            _blockCount = 0;
        }
        // FM discriminator: phase step between successive samples.
        double dr = r2 * _prevRe + i2 * _prevIm;
        double di = i2 * _prevRe - r2 * _prevIm;
        _prevRe = r2;
        _prevIm = i2;
        double hz = Math.Atan2(di, dr) * _outRate / (2 * Math.PI);
        // Power-weighted average frequency over roughly the last two seconds: near 0 for a signal on this
        // channel, several kHz off for the edge of a strong neighbour leaking in.
        _offSum = _offSum * _offDecay + pw * hz;
        _offWeight = _offWeight * _offDecay + pw;
        // Limit FM clicks: at low signal levels the discriminator throws spikes many times the data
        // deviation, and a single spike can flip a whole symbol. Data never goes much past +/-1.
        double v = hz / Deviation;
        _buffer[_bufferCount++] = (float)Math.Clamp(v, -Limit, Limit);
        if (_bufferCount == _buffer.Length)
        {
            output(_buffer.AsSpan(0, _bufferCount));
            _bufferCount = 0;
        }
    }

    // Windowed-sinc low-pass: pass up to passHz, stop from stopHz.
    private static double[] Design(double rate, double passHz, double stopHz)
    {
        double transition = Math.Max(1000, stopHz - passHz);
        int taps = (int)Math.Ceiling(3.6 * rate / transition) | 1;
        taps = Math.Clamp(taps, 15, 1023) | 1;
        double cutoff = (passHz + stopHz) / 2 / rate;
        var h = new double[taps];
        double sum = 0;
        int m = taps - 1;
        for (int k = 0; k < taps; k++)
        {
            double t = k - m / 2.0;
            double sinc = t == 0 ? 2 * cutoff : Math.Sin(2 * Math.PI * cutoff * t) / (Math.PI * t);
            double window = 0.42 - 0.5 * Math.Cos(2 * Math.PI * k / m) + 0.08 * Math.Cos(4 * Math.PI * k / m); // Blackman
            h[k] = sinc * window;
            sum += h[k];
        }
        for (int k = 0; k < taps; k++)
        {
            h[k] /= sum;
        }
        return h;
    }

    // Complex FIR that only computes the outputs it keeps.
    private sealed class Decimator
    {
        private readonly double[] _taps;
        private readonly double[] _re;
        private readonly double[] _im;
        private readonly int _factor;
        private int _pos;
        private int _phase;

        public Decimator(double[] taps, int factor)
        {
            _taps = taps;
            _factor = factor;
            // Doubled delay line so the newest samples are always a contiguous run.
            _re = new double[taps.Length * 2];
            _im = new double[taps.Length * 2];
        }

        public bool Push(double re, double im, out double outRe, out double outIm)
        {
            int n = _taps.Length;
            _re[_pos] = re;
            _re[_pos + n] = re;
            _im[_pos] = im;
            _im[_pos + n] = im;
            _pos = _pos + 1 < n ? _pos + 1 : 0;
            if (++_phase < _factor)
            {
                outRe = outIm = 0;
                return false;
            }
            _phase = 0;
            double sr = 0, si = 0;
            // Oldest sample is at _pos, newest at _pos + n - 1.
            for (int k = 0; k < n; k++)
            {
                double t = _taps[k];
                sr += t * _re[_pos + k];
                si += t * _im[_pos + k];
            }
            outRe = sr;
            outIm = si;
            return true;
        }
    }
}
