// Produced by MrBungle
// 2026-12-10

using PagerScope.Core;

namespace PagerScope.Tools;

public static class Signals
{
    public static readonly TestPage[] FlexPagesA =
    {
        new(1100100, PageType.Alpha, "FLEX alpha test: Medic 12 to County General, ETA 5 min"),
        new(123456, PageType.Numeric, "3035551212"),
        new(1933000, PageType.Tone, ""),
    };

    public static readonly TestPage[] FlexPagesB =
    {
        new(500000, PageType.Alpha, "Second phase message"),
    };

    public static void Generate(string kind, Modulator mod)
    {
        mod.Silence(0.3);
        {
            string[] parts = kind.Substring(4).Split('-');
            int baud = int.Parse(parts[0]);
            int levels = int.Parse(parts[1]);
            // Dotting so a receiver can lock before the first frame.
            mod.Symbols(Enumerable.Range(0, 200).Select(i => (i & 1) == 0 ? 1.0 : -1.0), 1600);
            for (int f = 0; f < 3; f++)
            {
                var phases = new uint[4][];
                phases[0] = FlexEncoder.BuildPhase(f == 1 ? Array.Empty<TestPage>() : FlexPagesA);
                phases[1] = FlexEncoder.BuildPhase(levels == 4 ? FlexPagesB : Array.Empty<TestPage>());
                phases[2] = FlexEncoder.BuildPhase(baud == 3200 ? FlexPagesB : Array.Empty<TestPage>());
                phases[3] = FlexEncoder.BuildPhase(Array.Empty<TestPage>());
                foreach (var run in FlexEncoder.Frame(3, 40 + f, baud, levels, phases).GroupBy(_ => 0))
                {
                    foreach (var (level, b) in run)
                    {
                        mod.Symbols(new[] { level }, b);
                    }
                }
            }
        }
        mod.Silence(0.3);
    }
}
