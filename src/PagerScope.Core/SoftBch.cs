// Produced by MrBungle
// 2026-12-10

namespace PagerScope.Core;

// Chase-II soft-decision decoding for FLEX's BCH(31,21)+parity words. The hard decoder fixes up to two
// bad bits. Here the least reliable bits are flipped in every combination and each attempt goes through
// the hard decoder; the codeword whose changes cost the least reliability wins. Because a 32-bit word is
// always within a few bits of SOME codeword, an answer is only accepted when it is clearly better than
// the next-best different codeword and does not need too many changes.
public static class SoftBch
{
    public static int TestBits = int.Parse(Environment.GetEnvironmentVariable("PAGERSCOPE_CHASE_L") ?? "5");
    public static int MaxFlips = int.Parse(Environment.GetEnvironmentVariable("PAGERSCOPE_CHASE_MAXFLIPS") ?? "3");
    public static double Margin = double.Parse(Environment.GetEnvironmentVariable("PAGERSCOPE_CHASE_MARGIN") ?? "0.8", System.Globalization.CultureInfo.InvariantCulture);
    // The changed bits together may cost at most this many "average bits" of reliability.
    public static double MaxCost = double.Parse(Environment.GetEnvironmentVariable("PAGERSCOPE_CHASE_MAXCOST") ?? "0.7", System.Globalization.CultureInfo.InvariantCulture);

    // rel[k] = reliability of bit k of the received word (bit 31 sent first). Returns the corrected word.
    public static bool TryChase(uint received, float[] rel, out uint corrected, out int flips)
    {
        corrected = 0;
        flips = 0;
        // Least reliable bits first.
        var order = new int[32];
        for (int k = 0; k < 32; k++)
        {
            order[k] = k;
        }
        Array.Sort(order, (a, b) => rel[a].CompareTo(rel[b]));
        double mean = 0;
        for (int k = 0; k < 32; k++)
        {
            mean += rel[k];
        }
        mean /= 32;
        if (mean <= 1e-6)
        {
            return false;
        }

        int l = Math.Clamp(TestBits, 1, 10);
        double best = double.MaxValue, second = double.MaxValue;
        uint bestWord = 0;
        for (int pattern = 1; pattern < (1 << l); pattern++)
        {
            uint flip = 0;
            for (int b = 0; b < l; b++)
            {
                if ((pattern & (1 << b)) != 0)
                {
                    flip |= 1u << order[b];
                }
            }
            if (!Bch3121.TryCorrect(received ^ flip, out uint c, out _))
            {
                continue;
            }
            if (c == 0 || c == 0xFFFFFFFF)
            {
                continue; // idle words: what noise and a stuck slicer produce
            }
            uint diff = c ^ received;
            double cost = 0;
            for (uint d = diff; d != 0; d &= d - 1)
            {
                cost += rel[System.Numerics.BitOperations.TrailingZeroCount(d)];
            }
            if (c == bestWord && best < double.MaxValue)
            {
                best = Math.Min(best, cost);
                continue;
            }
            if (cost < best)
            {
                if (best < double.MaxValue)
                {
                    second = best;
                }
                best = cost;
                bestWord = c;
            }
            else if (cost < second)
            {
                second = cost;
            }
        }
        if (best == double.MaxValue)
        {
            return false;
        }
        int n = Bch3121.PopCount(bestWord ^ received);
        if (n > MaxFlips || best > MaxCost * mean || (second < double.MaxValue && second - best < Margin * mean))
        {
            return false;
        }
        corrected = bestWord;
        flips = n;
        return true;
    }
}
