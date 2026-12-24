// Produced by MrBungle
// 2026-12-23

namespace PagerScope.Core;

// FLEX alphanumeric pages carry two checksums the radio never needs but we can use:
//  K (10 bits, in the message header word) covers the header and every word of the fragment, and
//  S (7 bits, the first character of a first fragment) covers the characters of the whole message.
// When one to three words of a page are damaged, every nearby codeword for each damaged word is tried,
// and a repair is only accepted when exactly one combination satisfies the checksums and reads as text.
// (Method after TI SPRA193 section 2.4 and the 2026 PDW fork's fragment checks; written from scratch.)
public static class AlphaCheck
{
    public static long Matched, Repaired, RepairedTwoBit, Failed, Ambiguous, Skipped;

    public static int MaxUnsure = int.Parse(Environment.GetEnvironmentVariable("PAGERSCOPE_KMAX") ?? "4");
    public static int TopPerWord = int.Parse(Environment.GetEnvironmentVariable("PAGERSCOPE_KTOP") ?? "5");

    // idx = word positions of the fragment, header first. tx/rel = received words and bit reliabilities;
    // value/ok/repaired = what the word decoders made of them, updated in place when a repair is accepted.
    // Returns true when the fragment passes K (as received or after the repair).
    public static bool DemoteSoft = Environment.GetEnvironmentVariable("PAGERSCOPE_KDEMOTE") != "0";
    public static bool TryTwoBit = Environment.GetEnvironmentVariable("PAGERSCOPE_KTWO") != "0";

    public static bool Repair(IReadOnlyList<int> idx, uint[] tx, float[][] rel, uint[] value, bool[] ok, bool[] repaired, int[]? fixedBits = null)
    {
        if (TryRepair(idx, tx, rel, value, ok, repaired, null))
        {
            return true;
        }
        // Four bad bits can look like a two-bit hard correction that went the wrong way: try again with
        // those words in doubt too.
        if (TryTwoBit && fixedBits != null && idx.Any(i => ok[i] && !repaired[i] && fixedBits[i] >= 2) && TryRepair(idx, tx, rel, value, ok, repaired, fixedBits))
        {
            return true;
        }
        // K disagrees and nothing fits: soft (Chase) guesses in this fragment can't be trusted.
        if (DemoteSoft)
        {
            foreach (int i in idx)
            {
                if (repaired[i])
                {
                    ok[i] = false;
                    repaired[i] = false;
                }
            }
        }
        return false;
    }

    private static bool TryRepair(IReadOnlyList<int> idx, uint[] tx, float[][] rel, uint[] value, bool[] ok, bool[] repaired, int[]? fixedBits)
    {
        bool second = fixedBits != null;
        var values = idx.Select(i => value[i]).ToArray();
        if (!second && idx.All(i => ok[i]) && KMatches(values))
        {
            Matched++;
            return true;
        }
        // Words that may be wrong: failed ones and soft (Chase) repairs; on the second try also two-bit corrections.
        var unsure = Enumerable.Range(0, idx.Count).Where(k => !ok[idx[k]] || repaired[idx[k]] || (second && fixedBits![idx[k]] >= 2)).ToList();
        if (unsure.Count == 0 || unsure.Count > MaxUnsure)
        {
            if (!second) Skipped++;
            return false;
        }
        int maxDistance = unsure.Count == 1 ? 4 : 3;
        var lists = unsure.Select(k => Candidates(tx[idx[k]], rel[idx[k]], maxDistance)
            .Where(cd => k == 0 || LooksLikeText(cd.Value)).Take(unsure.Count >= 4 ? TopPerWord : 64).ToList()).ToList();
        long combos = lists.Aggregate(1L, (n, l) => n * l.Count);
        if (combos == 0 || combos > 1000)
        {
            Skipped++;
            return false;
        }
        uint fixedSum = 0;
        for (int k = 0; k < idx.Count; k++)
        {
            if (!unsure.Contains(k))
            {
                fixedSum += Contribution(values[k], k == 0);
            }
        }
        var hits = new List<uint[]>();
        var pick = new uint[unsure.Count];
        void Walk(int u, uint sum)
        {
            if (u == unsure.Count)
            {
                if ((sum & 1023u) == 1023u)
                {
                    hits.Add((uint[])pick.Clone());
                }
                return;
            }
            foreach (Candidate cd in lists[u])
            {
                pick[u] = cd.Value;
                Walk(u + 1, sum + Contribution(cd.Value, unsure[u] == 0));
            }
        }
        Walk(0, fixedSum);
        // A whole message in one fragment also has to pass S.
        if (hits.Count > 1)
        {
            var sHits = hits.Where(h =>
            {
                var v = (uint[])values.Clone();
                for (int u = 0; u < unsure.Count; u++)
                {
                    v[unsure[u]] = h[u];
                }
                bool single = ((v[0] >> 11) & 3) == 3 && ((v[0] >> 10) & 1) == 0;
                return single && SMatches(v.Skip(1).ToList());
            }).ToList();
            if (sHits.Count >= 1)
            {
                hits = sHits;
            }
        }
        if (hits.Count != 1)
        {
            if (second)
            {
                return false;
            }
            if (hits.Count == 0)
            {
                Failed++;
            }
            else
            {
                Ambiguous++;
            }
            return false;
        }
        for (int u = 0; u < unsure.Count; u++)
        {
            int i = idx[unsure[u]];
            if (!ok[i] || value[i] != hits[0][u])
            {
                repaired[i] = true;
            }
            value[i] = hits[0][u];
            ok[i] = true;
        }
        Repaired++;
        if (second)
        {
            RepairedTwoBit++;
        }
        return true;
    }

    public static uint Contribution(uint value, bool header)
    {
        uint k = header ? value & 1023u : 0u;
        value -= k;
        return k + (value & 255u) + ((value >> 8) & 255u) + ((value >> 16) & 31u);
    }

    public static bool KMatches(IReadOnlyList<uint> values)
    {
        uint sum = 0;
        for (int i = 0; i < values.Count; i++)
        {
            sum += Contribution(values[i], i == 0);
        }
        return (sum & 1023u) == 1023u;
    }

    public readonly record struct Candidate(uint Value, double Cost, int Distance);

    // Every codeword within maxDistance bits of the received word (transmission order), with how much
    // bit reliability the changes cost. maxDistance is 3 or 4: patterns of up to maxDistance-2 flips are
    // tried and the hard decoder fixes the last two.
    public static List<Candidate> Candidates(uint received, float[] rel, int maxDistance)
    {
        var found = new Dictionary<uint, Candidate>();
        int pre = Math.Max(0, maxDistance - 2);
        void Try(uint flip)
        {
            if (!Bch3121.TryCorrect(received ^ flip, out uint c, out _))
            {
                return;
            }
            uint diff = c ^ received;
            int d = Bch3121.PopCount(diff);
            if (d > maxDistance || found.ContainsKey(c))
            {
                return;
            }
            double cost = 0;
            for (uint x = diff; x != 0; x &= x - 1)
            {
                cost += rel[System.Numerics.BitOperations.TrailingZeroCount(x)];
            }
            found[c] = new Candidate(FlexDecoder.ReverseData(c >> 11), cost, d);
        }
        Try(0);
        if (pre >= 1)
        {
            for (int a = 0; a < 32; a++)
            {
                Try(1u << a);
                if (pre >= 2)
                {
                    for (int b = a + 1; b < 32; b++)
                    {
                        Try((1u << a) | (1u << b));
                    }
                }
            }
        }
        return found.Values.OrderBy(c => c.Cost).ToList();
    }

    // Characters of a body word, in sending order.
    private static IEnumerable<int> Chars(uint w)
    {
        yield return (int)(w & 0x7F);
        yield return (int)((w >> 7) & 0x7F);
        yield return (int)((w >> 14) & 0x7F);
    }

    // Reads as pager text: printable ASCII, line breaks, or fill (NUL / ETX, and whole idle words).
    public static bool LooksLikeText(uint w)
    {
        if (w == 0 || w == 0x1FFFFF)
        {
            return true;
        }
        foreach (int ch in Chars(w))
        {
            if (!(ch >= 32 && ch <= 126) && ch != 10 && ch != 13 && ch != 0 && ch != 3)
            {
                return false;
            }
        }
        return true;
    }

    // S check for a whole message in one fragment: the 7-bit sum of every character, the signature included,
    // with fill left out, comes to 127.
    public static bool SMatches(IReadOnlyList<uint> body)
    {
        int sum = 0;
        foreach (uint w in body)
        {
            if (w == 0 || w == 0x1FFFFF)
            {
                continue;
            }
            foreach (int ch in Chars(w))
            {
                if (ch != 0 && ch != 3)
                {
                    sum += ch;
                }
            }
        }
        return (sum & 127) == 127;
    }
}
