// Produced by MrBungle
// 2026-12-23

using PagerScope.Core;

namespace PagerScope.Tools;

// Alpha fragments with real K and S checksums through a noisy channel with soft bit reliabilities.
// Counts, before and after the checksum repair, how many come out clean and right, still damaged,
// or clean but WRONG (the case that must stay at zero or very near it).
public static class KStress
{
    private static readonly string[] Words = ("pt in room 408 needs pain meds call back ext 4417 please MEDIC 12 to County General ETA 5 min " +
        "lab results ready for Dr Smith code blue 3rd floor nurse station patient fall bed alarm STAT CT head " +
        "pharmacy refill approved BP 142/88 HR 96 O2 sat 91% on 2L family at bedside discharge pending transport").Split(' ');

    public static int Run(int count, double sigma, int seed)
    {
        var rng = new Random(seed);
        int beforeOk = 0, beforeWrong = 0, afterOk = 0, afterWrong = 0, total = 0;
        for (int n = 0; n < count; n++)
        {
            var sb = new System.Text.StringBuilder();
            int len = rng.Next(20, 160);
            while (sb.Length < len)
            {
                sb.Append(Words[rng.Next(Words.Length)]).Append(' ');
            }
            string text = sb.ToString().TrimEnd();
            var chars = new List<int> { 0 };
            chars.AddRange(text.Select(ch => (int)ch & 0x7F));
            while (chars.Count % 3 != 0)
            {
                chars.Add(3);
            }
            chars[0] = (127 - chars.Skip(1).Where(ch => ch != 0 && ch != 3).Sum()) & 127;
            var vals = new List<uint> { 3u << 11 };
            for (int k = 0; k < chars.Count; k += 3)
            {
                vals.Add((uint)(chars[k] | chars[k + 1] << 7 | chars[k + 2] << 14));
            }
            uint rest = 0;
            for (int w = 0; w < vals.Count; w++)
            {
                rest += AlphaCheck.Contribution(vals[w], w == 0);
            }
            vals[0] |= (1023u - rest) & 1023u;

            int m = vals.Count;
            var tx = new uint[m];
            var rel = new float[m][];
            var value = new uint[m];
            var ok = new bool[m];
            var rep = new bool[m];
            var fb = new int[m];
            for (int w = 0; w < m; w++)
            {
                uint cw = Bch3121.Encode(FlexDecoder.ReverseData(vals[w]));
                rel[w] = new float[32];
                uint rx = 0;
                for (int b = 0; b < 32; b++)
                {
                    double s = (((cw >> b) & 1) == 1 ? 1.0 : -1.0) + sigma * Gauss(rng);
                    if (s > 0)
                    {
                        rx |= 1u << b;
                    }
                    rel[w][b] = (float)Math.Abs(s);
                }
                tx[w] = rx;
                ok[w] = FlexDecoder.TryWord(rx, out value[w], out fb[w]);
                if (!ok[w] && SoftBch.TryChase(rx, rel[w], out uint fixedWord, out _))
                {
                    ok[w] = true;
                    rep[w] = true;
                    value[w] = FlexDecoder.ReverseData(fixedWord >> 11);
                }
            }
            total++;
            Score(vals, value, ok, ref beforeOk, ref beforeWrong);
            AlphaCheck.Repair(Enumerable.Range(0, m).ToList(), tx, rel, value, ok, rep, fb);
            Score(vals, value, ok, ref afterOk, ref afterWrong);
        }
        Console.WriteLine($"sigma {sigma:0.00}: {total} pages. Before: {beforeOk} clean, {total - beforeOk - beforeWrong} damaged, {beforeWrong} WRONG. " +
            $"After: {afterOk} clean, {total - afterOk - afterWrong} damaged, {afterWrong} WRONG. " +
            $"(K matched {AlphaCheck.Matched}, repaired {AlphaCheck.Repaired} (2-bit {AlphaCheck.RepairedTwoBit}), failed {AlphaCheck.Failed}, ambiguous {AlphaCheck.Ambiguous}, skipped {AlphaCheck.Skipped})");
        return 0;
    }

    private static void Score(List<uint> want, uint[] got, bool[] ok, ref int clean, ref int wrong)
    {
        if (!ok.All(x => x))
        {
            return;
        }
        if (want.Select((v, i) => v == got[i]).All(x => x))
        {
            clean++;
        }
        else
        {
            wrong++;
        }
    }

    private static double Gauss(Random r) => Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble());
}
