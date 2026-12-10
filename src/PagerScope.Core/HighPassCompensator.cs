// Produced by MrBungle
// 2026-12-10

namespace PagerScope.Core;

// Undoes a first-order high-pass (a DC-blocking audio stage) with corner frequency cornerHz.
// A high-pass output x relates to its input s by s = x + w * integral(x), so adding back the
// scaled running sum restores the flat tops of the data. The sum leaks slowly so noise and
// any remaining offset cannot make it drift without bound.
public sealed class HighPassCompensator
{
    private const double LeakSeconds = 0.05;
    private readonly double _gain;
    private readonly double _leak;
    private double _sum;

    public HighPassCompensator(double sampleRate, double cornerHz)
    {
        CornerHz = cornerHz;
        _gain = 2 * Math.PI * cornerHz / sampleRate;
        _leak = 1.0 - 1.0 / (LeakSeconds * sampleRate);
    }

    public double CornerHz { get; }

    // A negative corner turns this into a plain first-order high-pass at -cornerHz instead: weak FM audio
    // often carries low-frequency noise and drift from tuning error, and taking it off can help.
    private double _hpIn;
    private double _hpOut;

    public float Process(float x)
    {
        if (_gain == 0)
        {
            return x;
        }
        if (_gain < 0)
        {
            double a = Math.Exp(_gain);
            _hpOut = a * (_hpOut + x - _hpIn);
            _hpIn = x;
            return (float)_hpOut;
        }
        _sum = _sum * _leak + x;
        return (float)(x + _gain * _sum);
    }
}
