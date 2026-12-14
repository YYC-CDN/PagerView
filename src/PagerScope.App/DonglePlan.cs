// Produced by MrBungle
// 2026-12-11

namespace PagerScope.App;

// Splits the channels to decode into groups that each fit in one dongle's band, and picks each
// dongle's centre so no channel sits on the RTL-SDR's centre spike (MrBungle, 2026-12-11: 3 dongles).
public static class DonglePlan
{
    public const double DcGuardHz = 30_000;

    // Half of the clean part of the band either side of the centre.
    public static double HalfSpan(int sampleRate) => sampleRate * 0.42;

    // Widest group of channels one dongle takes, leaving room to step off the centre spike.
    public static double GroupSpan(int sampleRate) => 2 * HalfSpan(sampleRate) - 100_000;

    public static List<List<double>> Groups(IEnumerable<double> channels, int sampleRate)
    {
        var groups = new List<List<double>>();
        double span = GroupSpan(sampleRate);
        foreach (double hz in channels.Distinct().OrderBy(h => h))
        {
            if (groups.Count == 0 || hz - groups[^1][0] > span)
            {
                groups.Add(new List<double>());
            }
            groups[^1].Add(hz);
        }
        return groups;
    }

    public static bool Covers(double centre, IEnumerable<double> channels, int sampleRate)
    {
        double half = HalfSpan(sampleRate);
        return channels.All(c => Math.Abs(c - centre) < half && Math.Abs(c - centre) > DcGuardHz);
    }

    public static double CentreFor(IReadOnlyCollection<double> channels)
    {
        double centre = (channels.Min() + channels.Max()) / 2;
        for (int i = 0; i < 20 && channels.Any(c => Math.Abs(c - centre) <= DcGuardHz); i++)
        {
            centre += (i % 2 == 0 ? 1 : -1) * 40_000 * (i / 2 + 1);
        }
        return centre;
    }
}
