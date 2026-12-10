// Produced by MrBungle
// 2026-12-10

namespace PagerScope.Core;

// Signal-to-noise for the signal bar: channel power (strongest ~5 ms) against the background noise
// taken from a spectrum row and scaled to the channel filter's noise bandwidth.
public static class SignalMeter
{
    // Blackman-Harris (4-term) equivalent noise bandwidth: 2.0044 bins, so noise per bin reads 3.02 dB high.
    private const double WindowEnbwDb = 3.02;

    // Median of a k-block average of noise power sits below its mean: k=3 -> -0.50 dB (Gamma(3) median 2.674/3).
    public static double MedianBiasDb(int blocks) => blocks switch
    {
        1 => -1.59,
        2 => -0.73,
        3 => -0.50,
        4 => -0.37,
        _ => -1.5 / Math.Max(1, blocks),
    };

    // Noise power inside the channel, in dB on the same full-scale reference as IqChannel power.
    public static double NoiseInChannelDb(float[] row, double sampleRate, double noiseBandwidthHz, int blocksPerRow)
    {
        // Middle 70 % of the row: the dongle's filter rolls off at the edges.
        int from = row.Length * 15 / 100, to = row.Length * 85 / 100;
        var mid = new float[to - from];
        Array.Copy(row, from, mid, 0, mid.Length);
        Array.Sort(mid);
        double median = mid[mid.Length / 2];
        double perBin = median - MedianBiasDb(blocksPerRow) - WindowEnbwDb;
        double binHz = sampleRate / row.Length;
        return perBin + 10 * Math.Log10(noiseBandwidthHz / binHz);
    }

    // SNR in dB (0 when there is nothing above the noise).
    public static double SnrDb(double channelPowerDb, double noiseDb)
    {
        double p = Math.Pow(10, channelPowerDb / 10), n = Math.Pow(10, noiseDb / 10);
        return p <= n ? 0 : 10 * Math.Log10((p - n) / n);
    }
}
