// Produced by MrBungle
// 2026-12-10

namespace PagerScope.Core;

// Recovers symbols from FM discriminator audio (2- or 4-level FSK, NRZ).
// Symbols are reported as 0..3 from the lowest level to the highest; a 2-level signal gives 0 or 3.
//
// Levels: the outer levels are learnt from symbols decided as outer; the zero line sits midway and
// the inner/outer decision lines at 2/3 of the outer level (inner levels are nominally at 1/3).
// Timing: a phase accumulator (0..1 per symbol, boundary at 0) is pulled toward the moments where
// the signal crosses a decision line. A crossing is used only when the transition it belongs to is
// symmetric about that line (2-1, 3-0 for the zero line; 3-2 and 1-0 for the outer lines), because
// only then does it happen at the symbol boundary.
public sealed class SymbolSlicer
{
    private const double TimingGain = 0.05; // fraction of the timing error removed per boundary
    private const double FourLevelThreshold = 2.0 / 3.0; // of the outer level
    private const double LevelGain = 0.04; // per outer symbol

    private readonly double _sampleRate;
    private double _baud;
    private double _increment;
    private double _phase;
    private double _hi = 0.01;
    private double _lo = -0.01;
    private double _innerHigh;
    private double _innerLow;
    private double _sum;
    private int _count;
    private readonly float[] _box = new float[64];
    private readonly int _boxLength;
    private int _boxIndex;
    private double _boxSum;
    private double _previousX;
    private int _quietSymbols = 1000;
    private int _lastSymbol;

    // Decision feedback: audio paths that block DC (a high-pass in the sound card or SDR software) make
    // each symbol leave a slowly decaying offset on the ones after it. The offset is a linear function of
    // past symbols, so it is estimated from past decisions with adaptive weights and subtracted.
    private const int FeedbackTaps = 32;
    private const double FeedbackStep = 0.002; // LMS step size per symbol
    private readonly double[] _taps = new double[FeedbackTaps];
    private readonly double[] _pastLevels = new double[FeedbackTaps]; // ring of past decided levels (-1, -1/3, 1/3, 1)
    private int _pastIndex;
    private double _baseline; // estimated offset for the current symbol, in signal units

    // Adaptive high-pass correction: the audio path's DC-blocking filter is undone by adding back
    // w * (leaky running sum of the input), as in HighPassCompensator, but w is learnt from the decisions:
    // after each symbol, the error between the sampled value and its ideal level is regressed on the
    // running sum sampled over the same window (normalised LMS), so w settles on the real corner.
    private const double AdaptLeakSeconds = 0.05;
    private const double AdaptStep = 0.02;
    private double _adaptLeak;
    private double _integ;
    private double _integSum;
    private double _integPower = 1e-6;
    private double _w;
    private double _wMax;

    // Last crossing error per decision line (0 = lower, 1 = zero, 2 = upper); NaN = none.
    private readonly double[] _thisBoundary = { double.NaN, double.NaN, double.NaN };
    private readonly double[] _nextBoundary = { double.NaN, double.NaN, double.NaN };

    // filterBaud sets the smoothing filter; give the highest symbol rate the slicer will be switched to.
    public SymbolSlicer(double sampleRate, double baud, double filterBaud = 0)
    {
        _sampleRate = sampleRate;
        int length = (int)Math.Round(sampleRate / (filterBaud > 0 ? filterBaud : baud) / 3.0);
        _boxLength = Math.Clamp(length, 1, _box.Length);
        _adaptLeak = 1.0 - 1.0 / (AdaptLeakSeconds * sampleRate);
        _wMax = 2 * Math.PI * 700 / sampleRate;
        Baud = baud;
    }

    // Baseline restoration: after each decision, part of the remaining error (decided level vs. measured)
    // is treated as low-frequency wander and taken off the next symbols. Covers DC loss and any filter
    // shape the corrections above do not model.
    public double BaselineGain { get; set; }

    // Learn and undo a first-order high-pass in the audio path (see the fields above).
    public bool AdaptHighPass { get; set; }

    // Starting point for the adaptive correction, as a corner frequency in Hz.
    public double InitialCornerHz
    {
        set => _w = Math.Clamp(2 * Math.PI * value / _sampleRate, 0, _wMax);
    }

    // The high-pass corner the adaptive correction currently undoes, in Hz.
    public double CornerHz => _w * _sampleRate / (2 * Math.PI);

    public Action<int>? SymbolReceived { get; set; }

    public double Level => (_hi - _lo) / 2;

    // The last symbol's sampled value relative to the levels: about -1, -1/3, +1/3, +1 for symbols 0..3.
    // How far it sits from a decision line says how sure the decision was (used for soft-decision decoding).
    public double LastSoft { get; private set; }

    public bool HasSignal => _quietSymbols < 64;

    // When true, the levels shrink if almost every symbol on both sides decides as inner (a weaker signal).
    // Turn it off while receiving 4-level data, where long inner-only stretches are legitimate.
    public bool AllowShrink { get; set; } = true;

    // When false the learnt levels are held. FLEX turns this off for the data part of a frame: the levels
    // are learnt on the frame's 2-level header, and data where one phase is idle can sit on one side of zero
    // for a long time, which would otherwise pull the zero line off.
    public bool TrackLevels { get; set; } = true;

    // Decision feedback against low-frequency loss (see the fields above).
    public bool UseFeedback { get; set; }

    public double Baud
    {
        get => _baud;
        set
        {
            _baud = value;
            _increment = value / _sampleRate;
        }
    }

    public void Process(ReadOnlySpan<float> samples)
    {
        for (int i = 0; i < samples.Length; i++)
        {
            Process(samples[i]);
        }
    }

    public void Process(float sample)
    {
        if (AdaptHighPass)
        {
            _integ = _integ * _adaptLeak + sample;
            sample = (float)(sample + _w * _integ);
        }
        _boxSum += sample - _box[_boxIndex];
        _box[_boxIndex] = sample;
        _boxIndex = _boxIndex + 1 < _boxLength ? _boxIndex + 1 : 0;
        double x = _boxSum / _boxLength - _baseline;

        double zero = (_hi + _lo) * 0.5;
        double t = (_hi - _lo) * 0.5 * FourLevelThreshold;
        CheckCrossing(0, _previousX, x, zero - t);
        CheckCrossing(1, _previousX, x, zero);
        CheckCrossing(2, _previousX, x, zero + t);
        _previousX = x;

        if (_phase > 0.3 && _phase < 0.85)
        {
            _sum += x - zero;
            _integSum += _integ;
            _count++;
        }

        _phase += _increment;
        if (_phase >= 1.0)
        {
            _phase -= 1.0;
            EmitSymbol();
        }
    }

    private void CheckCrossing(int line, double a, double b, double level)
    {
        double da = a - level;
        double db = b - level;
        if ((da < 0) == (db < 0))
        {
            return;
        }
        double fraction = da / (da - db);
        // The phase may sit slightly below 0 just after a timing correction; that is still this symbol.
        double crossing = _phase - (1.0 - fraction) * _increment;
        // Noise can add extra crossings; keep the one nearest the expected boundary.
        if (crossing < 0.5)
        {
            if (double.IsNaN(_thisBoundary[line]) || Math.Abs(crossing) < Math.Abs(_thisBoundary[line]))
            {
                _thisBoundary[line] = crossing;
            }
        }
        else
        {
            double e = crossing - 1.0;
            if (double.IsNaN(_nextBoundary[line]) || Math.Abs(e) < Math.Abs(_nextBoundary[line]))
            {
                _nextBoundary[line] = e;
            }
        }
        if (line == 1)
        {
            _quietSymbols = 0;
        }
    }

    private void EmitSymbol()
    {
        double zero = (_hi + _lo) * 0.5;
        double half = (_hi - _lo) * 0.5;
        double mean = _count > 0 ? _sum / _count : _previousX - zero;
        double integMean = _count > 0 ? _integSum / _count : _integ;
        _integSum = 0;
        _sum = 0;
        _count = 0;
        if (_quietSymbols < 1000)
        {
            _quietSymbols++;
        }

        LastSoft = half > 0 ? mean / half : 0;
        double threshold = half * FourLevelThreshold;
        int symbol;
        if (mean >= 0)
        {
            symbol = mean > threshold ? 3 : 2;
        }
        else
        {
            symbol = mean < -threshold ? 0 : 1;
        }

        AdjustTiming(_lastSymbol, symbol);
        _lastSymbol = symbol;
        UpdateFeedback(symbol, mean, half);
        UpdateHighPass(symbol, mean, half, integMean);
        if (BaselineGain > 0 && half > 0)
        {
            double residual = mean - IdealLevel(symbol) * half;
            _baseline += BaselineGain * Math.Clamp(residual, -half, half);
        }

        double m = mean + zero;
        if (!TrackLevels)
        {
            SymbolReceived?.Invoke(symbol);
            return;
        }
        if (symbol == 3)
        {
            _hi += (m - _hi) * LevelGain;
        }
        else if (symbol == 0)
        {
            _lo += (m - _lo) * LevelGain;
        }

        // A signal that got weaker gives inner decisions on both sides of zero; a run of one inner level
        // (legitimate in 4-level data) only affects one side, so it does not shrink the levels.
        if (symbol >= 2)
        {
            _innerHigh += ((symbol == 2 ? 1.0 : 0.0) - _innerHigh) * (1.0 / 64);
        }
        else
        {
            _innerLow += ((symbol == 1 ? 1.0 : 0.0) - _innerLow) * (1.0 / 64);
        }
        if (AllowShrink && _innerHigh > 0.9 && _innerLow > 0.9)
        {
            _hi -= (_hi - zero) * LevelGain;
            _lo -= (_lo - zero) * LevelGain;
        }

        SymbolReceived?.Invoke(symbol);
    }

    private static double IdealLevel(int symbol)
    {
        return (symbol * 2 - 3) / 3.0;
    }

    private void UpdateFeedback(int symbol, double mean, double half)
    {
        if (!UseFeedback || half <= 0)
        {
            return;
        }
        // mean already had the baseline removed; the error is what is left after the decision.
        double error = mean / half - IdealLevel(symbol);
        for (int j = 0; j < FeedbackTaps; j++)
        {
            int k = _pastIndex - 1 - j;
            if (k < 0)
            {
                k += FeedbackTaps;
            }
            double t = _taps[j] + FeedbackStep * error * _pastLevels[k];
            _taps[j] = Math.Clamp(t, -0.5, 0.5);
        }
        _pastLevels[_pastIndex] = IdealLevel(symbol);
        _pastIndex = _pastIndex + 1 < FeedbackTaps ? _pastIndex + 1 : 0;

        double next = 0;
        for (int j = 0; j < FeedbackTaps; j++)
        {
            int k = _pastIndex - 1 - j;
            if (k < 0)
            {
                k += FeedbackTaps;
            }
            next += _taps[j] * _pastLevels[k];
        }
        _baseline += next * half - _baseline;
    }

    private void UpdateHighPass(int symbol, double mean, double half, double integMean)
    {
        if (!AdaptHighPass || half <= 0 || _quietSymbols >= 64)
        {
            return;
        }
        double error = mean / half - IdealLevel(symbol);
        double g = integMean / half;
        _integPower += (g * g - _integPower) * 0.01;
        _w -= AdaptStep * error * g / (_integPower + 1e-9);
        _w = Math.Clamp(_w, 0, _wMax);
    }

    // Called at the end of symbol k, when the crossings around the boundary between k-1 and k
    // (from mid k-1 to mid k) are complete.
    private void AdjustTiming(int previous, int current)
    {
        int low = Math.Min(previous, current);
        int high = Math.Max(previous, current);
        double sum = 0;
        int n = 0;
        if (high - low == 1)
        {
            // Adjacent levels: the line between them is line 'low'.
            double e = _thisBoundary[low];
            if (!double.IsNaN(e))
            {
                sum += e;
                n++;
            }
        }
        else if (low == 0 && high == 3)
        {
            double e = _thisBoundary[1];
            if (!double.IsNaN(e))
            {
                sum += e;
                n++;
            }
        }
        if (n > 0)
        {
            _phase -= (sum / n) * TimingGain;
        }
        for (int i = 0; i < 3; i++)
        {
            _thisBoundary[i] = _nextBoundary[i];
            _nextBoundary[i] = double.NaN;
        }
    }
}
