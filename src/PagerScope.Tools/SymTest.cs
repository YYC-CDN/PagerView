// Produced by MrBungle
// 2026-12-10

using PagerScope.Core;

namespace PagerScope.Tools;

public static class SymTest
{
    public static void Run(int rate, double baud, int levels, double noise, double filterBaud = 0)
    {
        var rng = new Random(5);
        var tx = new List<int>();
        for (int i = 0; i < 400; i++) tx.Add((i & 1) == 0 ? 3 : 0);
        for (int i = 0; i < 20000; i++) tx.Add(levels == 4 ? rng.Next(4) : rng.Next(2) * 3);
        var mod = new Modulator(rate) { Noise = noise, DcOffset = 0.05, ClockPpm = 150, HighPassHz = double.Parse(Environment.GetEnvironmentVariable("HP") ?? "0") };
        mod.Symbols(tx.Select(s => (s * 2 - 3) / 3.0), baud);
        var rx = new List<int>();
        var slicer = new SymbolSlicer(rate, baud, filterBaud) { SymbolReceived = rx.Add, AllowShrink = Environment.GetEnvironmentVariable("SHRINK") != "0" };
        var comp = new HighPassCompensator(rate, double.Parse(Environment.GetEnvironmentVariable("COMP") ?? "0"));
        foreach (float x in mod.Samples)
        {
            slicer.Process(comp.Process(x));
        }
        int best = int.MaxValue, bestOff = 0;
        for (int off = -5; off <= 5; off++)
        {
            int err = 0;
            for (int i = 1000; i < 19000; i++)
            {
                int j = i + off;
                if (j < 0 || j >= rx.Count) { err++; continue; }
                if (levels == 2 ? (rx[j] > 1) != (tx[i] > 1) : rx[j] != tx[i]) err++;
            }
            if (err < best) { best = err; bestOff = off; }
        }
        Console.WriteLine($"rate {rate} baud {baud} levels {levels} noise {noise}: rx {rx.Count} tx {tx.Count} offset {bestOff} SER {best / 18000.0:P3}");
        var hist = new int[4, 4];
        for (int i = 1000; i < 19000; i++) { int j = i + bestOff; if (j >= 0 && j < rx.Count) hist[tx[i], rx[j]]++; }
        for (int a = 0; a < 4; a++) Console.WriteLine($"  tx {a}: {hist[a,0],6} {hist[a,1],6} {hist[a,2],6} {hist[a,3],6}");
    }
}
