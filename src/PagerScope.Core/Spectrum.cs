// Produced by MrBungle
// 2026-12-10

namespace PagerScope.Core;

// Power spectrum of wideband IQ for the waterfall: Blackman-Harris window, radix-2 FFT, averaged
// over a few blocks per output row, in dB with 0 Hz in the middle (negative frequencies on the left).
public sealed class Spectrum
{
    private readonly int _size;
    private readonly double[] _window;
    private readonly double[] _re;
    private readonly double[] _im;
    private readonly double[] _acc;
    private readonly float[] _iqHistory;
    private int _fill;
    private int _blocks;
    private readonly int _cosSize;
    private readonly double[] _cos;
    private readonly double[] _sin;
    private readonly int[] _rev;

    public Spectrum(int size)
    {
        if ((size & (size - 1)) != 0)
        {
            throw new ArgumentException("size must be a power of two");
        }
        _size = size;
        _window = new double[size];
        double norm = 0;
        for (int i = 0; i < size; i++)
        {
            double a = 2 * Math.PI * i / (size - 1);
            _window[i] = 0.35875 - 0.48829 * Math.Cos(a) + 0.14128 * Math.Cos(2 * a) - 0.01168 * Math.Cos(3 * a);
            norm += _window[i];
        }
        for (int i = 0; i < size; i++)
        {
            _window[i] /= norm;
        }
        _re = new double[size];
        _im = new double[size];
        _acc = new double[size];
        _iqHistory = new float[size * 2];
        _cosSize = size / 2;
        _cos = new double[_cosSize];
        _sin = new double[_cosSize];
        for (int i = 0; i < _cosSize; i++)
        {
            _cos[i] = Math.Cos(-2 * Math.PI * i / size);
            _sin[i] = Math.Sin(-2 * Math.PI * i / size);
        }
        _rev = new int[size];
        int bits = (int)Math.Log2(size);
        for (int i = 0; i < size; i++)
        {
            int r = 0;
            for (int b = 0; b < bits; b++)
            {
                r |= ((i >> b) & 1) << (bits - 1 - b);
            }
            _rev[i] = r;
        }
    }

    public int Size => _size;

    // Number of FFT blocks averaged into each row.
    public int BlocksPerRow { get; set; } = 4;

    // Only every Nth block of input is analysed, to keep the CPU cost low at high sample rates.
    public int Skip { get; set; } = 1;

    private int _skipCount;

    // Takes interleaved I/Q scaled to +/-1. Calls row with each finished row of dB values.
    public void Process(ReadOnlySpan<float> iq, Action<float[]> row)
    {
        int n = 0;
        while (n + 1 < iq.Length)
        {
            int take = Math.Min(iq.Length - n, _iqHistory.Length - _fill * 2) & ~1;
            iq.Slice(n, take).CopyTo(_iqHistory.AsSpan(_fill * 2));
            _fill += take / 2;
            n += take;
            if (_fill < _size)
            {
                continue;
            }
            _fill = 0;
            if (++_skipCount < Skip)
            {
                continue;
            }
            _skipCount = 0;
            Transform();
            if (++_blocks >= BlocksPerRow)
            {
                var db = new float[_size];
                for (int i = 0; i < _size; i++)
                {
                    // Shift so 0 Hz is in the middle.
                    int k = (i + _size / 2) & (_size - 1);
                    db[i] = (float)(10 * Math.Log10(_acc[k] / _blocks + 1e-20));
                    _acc[k] = 0;
                }
                _blocks = 0;
                row(db);
            }
        }
    }

    private void Transform()
    {
        for (int i = 0; i < _size; i++)
        {
            int r = _rev[i];
            _re[r] = _iqHistory[2 * i] * _window[i];
            _im[r] = _iqHistory[2 * i + 1] * _window[i];
        }
        for (int len = 2; len <= _size; len <<= 1)
        {
            int half = len >> 1;
            int step = _size / len;
            for (int start = 0; start < _size; start += len)
            {
                for (int k = 0; k < half; k++)
                {
                    double wr = _cos[k * step], wi = _sin[k * step];
                    int a = start + k, b = a + half;
                    double tr = _re[b] * wr - _im[b] * wi;
                    double ti = _re[b] * wi + _im[b] * wr;
                    _re[b] = _re[a] - tr;
                    _im[b] = _im[a] - ti;
                    _re[a] += tr;
                    _im[a] += ti;
                }
            }
        }
        for (int i = 0; i < _size; i++)
        {
            _acc[i] += _re[i] * _re[i] + _im[i] * _im[i];
        }
    }
}
