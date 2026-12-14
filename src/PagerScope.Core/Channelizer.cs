// Produced by MrBungle
// 2026-12-12

namespace PagerScope.Core;

// Shared front end (0.10.2, MrBungle 2026-12-12). Instead of every channel mixing, filtering and decimating the
// dongle's full sample stream on its own, one big FFT per block slices the whole window into frequency bins
// and each channel just picks the few hundred bins around its frequency, applies its filter there and turns
// them back into a narrow, already decimated I/Q stream with a small inverse FFT (an overlap-save
// "fast convolution" filter bank). The big FFT costs the same for 1 channel or 150; each extra channel
// only adds one small inverse FFT per block.
public sealed class Channelizer
{
    // Filter transition band, the same 5 kHz as the per-channel chain's channel filter.
    private const double TransitionHz = 5_000;
    // Largest decimation used by any channel; the hop is a multiple of it so every channel's samples line up.
    private const int MaxDecimation = 64;

    private readonly Fft _fft;
    private readonly double[] _re, _im;       // input block: the last (N - Hop) samples of the previous block, then Hop new ones
    private readonly double[] _xr, _xi;       // its spectrum
    private int _fill;
    private long _blocks;

    public Channelizer(double inputRate)
    {
        InputRate = inputRate;
        int taps = FilterLength(inputRate);
        int n = 4096;
        while (n < taps * 6)
        {
            n *= 2;
        }
        Size = n;
        Hop = (n - taps + 1) / MaxDecimation * MaxDecimation;
        _fft = Fft.Get(n);
        _re = new double[n];
        _im = new double[n];
        _xr = new double[n];
        _xi = new double[n];
        _fill = n - Hop;
    }

    public double InputRate { get; }

    // FFT size and the number of new input samples per block.
    public int Size { get; }

    public int Hop { get; }

    public double BinHz => InputRate / Size;

    internal static int FilterLength(double rate) => Math.Clamp((int)Math.Ceiling(3.6 * rate / TransitionHz) | 1, 15, 8191) | 1;

    // Feeds interleaved I/Q (scaled to +/-1). Calls block() each time a block's spectrum is ready, with the block number.
    public void Push(ReadOnlySpan<float> iq, Action<long> block)
    {
        int n = Size;
        for (int k = 0; k + 1 < iq.Length; k += 2)
        {
            _re[_fill] = iq[k];
            _im[_fill] = iq[k + 1];
            if (++_fill < n)
            {
                continue;
            }
            Array.Copy(_re, _xr, n);
            Array.Copy(_im, _xi, n);
            _fft.Transform(_xr, _xi, inverse: false);
            block(_blocks++);
            // Keep the overlap for the next block.
            int keep = n - Hop;
            Array.Copy(_re, Hop, _re, 0, keep);
            Array.Copy(_im, Hop, _im, 0, keep);
            _fill = keep;
        }
    }

    // One channel's view of the shared spectrum.
    public sealed class Slice
    {
        private readonly Channelizer _owner;
        private readonly double[] _hr, _hi;      // filter response on this slice's bins (FFT order)
        private readonly double[] _yr, _yi;      // scratch for the small inverse FFT
        private readonly Fft _ifft;
        private readonly int _skip;              // leading outputs of each block spoiled by the circular wrap
        private int _bin;                        // channel centre, in whole bins
        private double _fineStep;                // what's left of the offset after whole bins, per output sample
        private double _oscRe = 1, _oscIm;
        private double _blockPhase;
        private readonly double[] _outRe, _outIm;
        private readonly double[] _h2;           // |filter|^2 per bin, for the quick power check

        // minOutputRate: lowest sample rate wanted out (the decoders get this rate or a little more).
        public Slice(Channelizer owner, double offsetHz, double bandwidthHz, double minOutputRate = 50_000)
        {
            _owner = owner;
            BandwidthHz = bandwidthHz = Math.Clamp(bandwidthHz, 10_000, 40_000);
            double fs = owner.InputRate;
            int d = DecimationFor(fs, bandwidthHz, minOutputRate);
            Decimation = d;
            OutputRate = fs / d;
            int m = owner.Size / d;
            _skip = (owner.Size - owner.Hop) / d;
            _ifft = Fft.Get(m);
            _yr = new double[m];
            _yi = new double[m];
            _outRe = new double[owner.Hop / d];
            _outIm = new double[owner.Hop / d];

            // Same channel filter as the per-channel chain (pass to bw/2 - 1.5 kHz, stop from bw/2 + 3.5 kHz),
            // designed once at the full input rate and moved to the frequency domain.
            double[] h = LowPass(fs, bandwidthHz / 2 - 1_500, bandwidthHz / 2 + 3_500, FilterLength(fs));
            NoiseBandwidthHz = fs * h.Sum(x => x * x);
            int n = owner.Size;
            var fr = new double[n];
            var fi = new double[n];
            Array.Copy(h, fr, h.Length);
            Fft.Get(n).Transform(fr, fi, inverse: false);
            _hr = new double[m];
            _hi = new double[m];
            _h2 = new double[m];
            for (int j = 0; j < m; j++)
            {
                int bin = j < m / 2 ? j : n - (m - j);
                // 1/N here makes the inverse FFT come out at the input's scale (unity gain in the passband).
                _hr[j] = fr[bin] / n;
                _hi[j] = fi[bin] / n;
                _h2[j] = _hr[j] * _hr[j] + _hi[j] * _hi[j];
            }
            OffsetHz = offsetHz;
        }

        public double BandwidthHz { get; }

        public static int DecimationFor(double inputRate, double bandwidthHz, double minOutputRate = 50_000)
        {
            bandwidthHz = Math.Clamp(bandwidthHz, 10_000, 40_000);
            int d = 1;
            while (d * 2 <= MaxDecimation && inputRate / (d * 2) >= Math.Max(minOutputRate, bandwidthHz * 1.8))
            {
                d *= 2;
            }
            return d;
        }

        public int Decimation { get; }

        public double OutputRate { get; }

        public double NoiseBandwidthHz { get; }

        public double OffsetHz
        {
            get => _offset;
            set
            {
                _offset = value;
                double binHz = _owner.BinHz;
                _bin = (int)Math.Round(value / binHz);
                double fine = value - _bin * binHz;
                _fineStep = -2 * Math.PI * fine * Decimation / _owner.InputRate;
            }
        }

        private double _offset;

        // Channel power in the block just transformed, straight from the bins (no inverse FFT). Only for
        // comparing channels with each other: "Decode everything" uses it to skip channels with nothing on them.
        public double BlockPower()
        {
            int n = _owner.Size;
            int m = _h2.Length;
            double[] xr = _owner._xr, xi = _owner._xi;
            int start = ((_bin % n) + n) % n;
            double sum = 0;
            for (int j = 0; j < m; j++)
            {
                double w = _h2[j];
                if (w < 1e-14)
                {
                    continue;
                }
                int src = start + (j < m / 2 ? j : j - m);
                if (src >= n)
                {
                    src -= n;
                }
                else if (src < 0)
                {
                    src += n;
                }
                sum += (xr[src] * xr[src] + xi[src] * xi[src]) * w;
            }
            return sum;
        }

        // Keeps the block-to-block phase in step for a block that was skipped.
        public void Skip()
        {
            int n = _owner.Size;
            double hopTurns = (double)_bin * _owner.Hop / n;
            _blockPhase = (_blockPhase - 2 * Math.PI * (hopTurns - Math.Floor(hopTurns))) % (2 * Math.PI);
        }

        // Pulls this channel's samples out of the block just transformed and hands them to output (re, im, count).
        public void Extract(long block, Action<double[], double[], int> output)
        {
            int n = _owner.Size;
            int m = _yr.Length;
            double[] xr = _owner._xr, xi = _owner._xi;
            int start = ((_bin % n) + n) % n;
            for (int j = 0; j < m; j++)
            {
                int rel = j < m / 2 ? j : j - m;
                int src = start + rel;
                if (src >= n)
                {
                    src -= n;
                }
                else if (src < 0)
                {
                    src += n;
                }
                double ar = xr[src], ai = xi[src], br = _hr[j], bi = _hi[j];
                _yr[j] = ar * br - ai * bi;
                _yi[j] = ar * bi + ai * br;
            }
            _ifft.Transform(_yr, _yi, inverse: true);

            // Taking whole bins mixes each block from its own start; this lines the blocks up into one
            // continuous mix (phase of bin * blockStart / N), then the fine rotator removes the last part-bin.
            double hopTurns = (double)_bin * _owner.Hop / n;
            _blockPhase = (_blockPhase - 2 * Math.PI * (hopTurns - Math.Floor(hopTurns))) % (2 * Math.PI);
            double pr = Math.Cos(_blockPhase), pi = Math.Sin(_blockPhase);
            double sr = Math.Cos(_fineStep), si = Math.Sin(_fineStep);
            int count = 0;
            for (int j = _skip; j < m; j++)
            {
                double r = _yr[j], i = _yi[j];
                double r1 = r * pr - i * pi;
                double i1 = r * pi + i * pr;
                _outRe[count] = r1 * _oscRe - i1 * _oscIm;
                _outIm[count] = r1 * _oscIm + i1 * _oscRe;
                count++;
                double nr = _oscRe * sr - _oscIm * si;
                _oscIm = _oscRe * si + _oscIm * sr;
                _oscRe = nr;
            }
            double mag = Math.Sqrt(_oscRe * _oscRe + _oscIm * _oscIm);
            _oscRe /= mag;
            _oscIm /= mag;
            output(_outRe, _outIm, count);
        }
    }

    // Windowed-sinc (Blackman) low-pass with unity gain at 0 Hz.
    internal static double[] LowPass(double rate, double passHz, double stopHz, int taps)
    {
        double cutoff = (passHz + stopHz) / 2 / rate;
        var h = new double[taps];
        double sum = 0;
        int last = taps - 1;
        for (int k = 0; k < taps; k++)
        {
            double t = k - last / 2.0;
            double sinc = t == 0 ? 2 * cutoff : Math.Sin(2 * Math.PI * cutoff * t) / (Math.PI * t);
            double window = 0.42 - 0.5 * Math.Cos(2 * Math.PI * k / last) + 0.08 * Math.Cos(4 * Math.PI * k / last);
            h[k] = sinc * window;
            sum += h[k];
        }
        for (int k = 0; k < taps; k++)
        {
            h[k] /= sum;
        }
        return h;
    }
}

// Plain radix-2 complex FFT (power-of-two sizes), tables shared per size. Transform is thread-safe for
// different arrays: it only reads the tables.
internal sealed class Fft
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, Fft> Cache = new();
    private readonly int _n;
    private readonly int[] _rev;
    private readonly double[] _cos, _sin;

    public static Fft Get(int n) => Cache.GetOrAdd(n, k => new Fft(k));

    private Fft(int n)
    {
        if (n < 2 || (n & (n - 1)) != 0)
        {
            throw new ArgumentException("FFT size must be a power of two", nameof(n));
        }
        _n = n;
        int bits = 0;
        while ((1 << bits) < n)
        {
            bits++;
        }
        _rev = new int[n];
        for (int i = 0; i < n; i++)
        {
            int r = 0;
            for (int b = 0; b < bits; b++)
            {
                r |= ((i >> b) & 1) << (bits - 1 - b);
            }
            _rev[i] = r;
        }
        _cos = new double[n / 2];
        _sin = new double[n / 2];
        for (int i = 0; i < n / 2; i++)
        {
            _cos[i] = Math.Cos(2 * Math.PI * i / n);
            _sin[i] = Math.Sin(2 * Math.PI * i / n);
        }
    }

    // Unnormalised: forward uses e^-j, inverse e^+j.
    public void Transform(double[] re, double[] im, bool inverse)
    {
        int n = _n;
        for (int i = 0; i < n; i++)
        {
            int j = _rev[i];
            if (j > i)
            {
                (re[i], re[j]) = (re[j], re[i]);
                (im[i], im[j]) = (im[j], im[i]);
            }
        }
        double sign = inverse ? 1 : -1;
        for (int size = 2; size <= n; size <<= 1)
        {
            int half = size >> 1;
            int step = n / size;
            for (int start = 0; start < n; start += size)
            {
                for (int k = 0, t = 0; k < half; k++, t += step)
                {
                    double wr = _cos[t], wi = sign * _sin[t];
                    int a = start + k, b = a + half;
                    double xr = re[b] * wr - im[b] * wi;
                    double xi = re[b] * wi + im[b] * wr;
                    re[b] = re[a] - xr;
                    im[b] = im[a] - xi;
                    re[a] += xr;
                    im[a] += xi;
                }
            }
        }
    }
}
