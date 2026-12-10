// Produced by MrBungle
// 2026-12-10

namespace PagerScope.Tools;

// Turns symbols (-1..+1 levels) into audio like an FM discriminator would give:
// a low-passed NRZ waveform with optional noise, DC offset and clock error.
public sealed class Modulator
{
    private readonly Random _rng;
    private readonly List<float> _out = new();
    private double _time;
    private double _filtered;
    private double _hpIn;
    private double _hpOut;
    private double _lp2;

    public Modulator(int sampleRate, int seed = 1)
    {
        SampleRate = sampleRate;
        _rng = new Random(seed);
    }

    public int SampleRate { get; }
    public double Amplitude { get; set; } = 0.5;
    public double Noise { get; set; } = 0.0;
    public double DcOffset { get; set; } = 0.0;
    public double ClockPpm { get; set; } = 0.0;
    public double FilterHz { get; set; } = 0; // 0 = choose from the symbol rate
    public bool Invert { get; set; }
    public double HighPassHz { get; set; } // 0 = off; models an audio chain that blocks DC (first-order)
    public double LowPassHz { get; set; } // 0 = off; extra audio low-pass after the channel filter
    public double Clip { get; set; } // 0 = off; hard clip level

    public float[] Samples => _out.ToArray();

    public void Silence(double seconds)
    {
        int n = (int)(seconds * SampleRate);
        for (int i = 0; i < n; i++)
        {
            Push(0, 1600);
        }
    }

    public void Symbols(IEnumerable<double> levels, double baud)
    {
        double rate = baud * (1 + ClockPpm * 1e-6);
        foreach (double level in levels)
        {
            _time += SampleRate / rate;
            while (_time >= 1)
            {
                Push(level, baud);
                _time -= 1;
            }
        }
    }

    private void Push(double level, double baud)
    {
        double cutoff = FilterHz > 0 ? FilterHz : baud * 0.75;
        double alpha = 1 - Math.Exp(-2 * Math.PI * cutoff / SampleRate);
        double target = (Invert ? -level : level) * Amplitude;
        _filtered += (target - _filtered) * alpha;
        double v = _filtered + DcOffset + Gaussian() * Noise;
        if (HighPassHz > 0)
        {
            double a = Math.Exp(-2 * Math.PI * HighPassHz / SampleRate);
            double y = a * (_hpOut + v - _hpIn);
            _hpIn = v;
            _hpOut = y;
            v = y;
        }
        if (LowPassHz > 0)
        {
            double b = 1 - Math.Exp(-2 * Math.PI * LowPassHz / SampleRate);
            _lp2 += (v - _lp2) * b;
            v = _lp2;
        }
        if (Clip > 0)
        {
            v = Math.Clamp(v, -Clip, Clip);
        }
        _out.Add((float)v);
    }

    private double Gaussian()
    {
        double u1 = 1.0 - _rng.NextDouble();
        double u2 = _rng.NextDouble();
        return Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2);
    }
}
