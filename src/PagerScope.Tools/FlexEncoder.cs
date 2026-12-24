// Produced by MrBungle
// 2026-12-10

using PagerScope.Core;

namespace PagerScope.Tools;

public static class FlexEncoder
{
    private const string NumericChars = "0123456789 U -][";

    private static readonly Dictionary<(int, int), uint> ModeCodes = new()
    {
        [(1600, 2)] = 0x870C,
        [(1600, 4)] = 0xB068,
        [(3200, 2)] = 0x7B18,
        [(3200, 4)] = 0xDEA0
    };

    // Adds the 4-bit check to a 21-bit word so the sum of its nibbles (and bit 20) is 0xF.
    private static uint WithChecksum(uint v)
    {
        v &= 0x1FFFF0;
        uint sum = ((v >> 4) & 0xF) + ((v >> 8) & 0xF) + ((v >> 12) & 0xF) + ((v >> 16) & 0xF) + ((v >> 20) & 1);
        uint check = (0xF - (sum & 0xF)) & 0xF;
        return v | check;
    }

    public static uint[] BuildPhase(IReadOnlyList<TestPage> pages)
    {
        var words = new uint[88];
        if (pages.Count == 0)
        {
            return words;
        }
        int n = pages.Count;
        int voffset = 1 + n;
        words[0] = WithChecksum((uint)voffset << 10); // address field starts at word 1
        int next = voffset + n;
        for (int i = 0; i < n; i++)
        {
            TestPage p = pages[i];
            words[1 + i] = (uint)(p.Capcode + 0x8000);
            uint vector;
            if (p.Type == PageType.Alpha)
            {
                var chars = new List<int> { 0 }; // first slot of the first fragment is not text
                foreach (char c in p.Text)
                {
                    chars.Add(c & 0x7F);
                }
                while (chars.Count % 3 != 0)
                {
                    chars.Add(0x03);
                }
                // S: the characters (fill left out) add up to 127. K: header and body add up to 1023.
                chars[0] = (127 - chars.Skip(1).Where(ch => ch != 0 && ch != 3).Sum()) & 127;
                int start = next;
                words[next++] = (3u << 11); // header: fragment 3 (complete), not continued
                for (int k = 0; k < chars.Count; k += 3)
                {
                    words[next++] = (uint)(chars[k] | chars[k + 1] << 7 | chars[k + 2] << 14);
                }
                uint rest = 0;
                for (int w = start; w < next; w++)
                {
                    rest += AlphaCheck.Contribution(words[w], w == start);
                }
                words[start] |= (1023u - rest) & 1023u;
                int length = next - start;
                vector = WithChecksum((5u << 4) | ((uint)start << 7) | ((uint)length << 14));
            }
            else if (p.Type == PageType.Numeric)
            {
                var bits = new List<int> { 0, 0 };
                foreach (char c in p.Text)
                {
                    int d = NumericChars.IndexOf(c);
                    for (int b = 0; b < 4; b++)
                    {
                        bits.Add((d >> b) & 1);
                    }
                }
                int target = (bits.Count + 20) / 21 * 21;
                while (bits.Count + 4 <= target)
                {
                    bits.AddRange(new[] { 0, 0, 1, 1 }); // 0xC fill digit, least significant bit first
                }
                while (bits.Count < target)
                {
                    bits.Add(0);
                }
                int start = next;
                for (int k = 0; k < bits.Count; k += 21)
                {
                    uint w = 0;
                    for (int b = 0; b < 21; b++)
                    {
                        w |= (uint)bits[k + b] << b;
                    }
                    words[next++] = w;
                }
                int extra = next - start - 1;
                vector = WithChecksum((3u << 4) | ((uint)start << 7) | ((uint)extra << 14));
            }
            else
            {
                vector = WithChecksum((2u << 4) | (1u << 7));
            }
            words[voffset + i] = vector;
        }
        for (int i = next; i < 88; i++)
        {
            words[i] = 0x1FFFFF;
        }
        return words;
    }

    // Returns symbol levels (-1, -1/3, +1/3, +1) and their rates as (level, baud) runs.
    public static List<(double Level, int Baud)> Frame(int cycle, int frame, int baud, int levels, uint[][] phases)
    {
        var s = new List<(double, int)>();
        void SyncBit(int bit)
        {
            s.Add((bit == 1 ? -1.0 : 1.0, 1600));
        }
        void SyncWord(uint w, int nbits)
        {
            for (int b = nbits - 1; b >= 0; b--)
            {
                SyncBit((int)((w >> b) & 1));
            }
        }
        for (int i = 0; i < 32; i++)
        {
            SyncBit((i & 1) == 0 ? 1 : 0);
        }
        uint code = ModeCodes[(baud, levels)];
        uint a = (code << 16) | 0xA6C6;
        SyncWord(a, 32);
        SyncWord(0xAAAA, 16);
        SyncWord(~a, 32);

        uint fiw = WithChecksum(((uint)cycle << 4) | ((uint)frame << 8));
        uint fiwTx = Bch3121.Encode(FlexDecoder.ReverseData(fiw));
        for (int b = 31; b >= 0; b--)
        {
            s.Add((((fiwTx >> b) & 1) == 1 ? 1.0 : -1.0, 1600));
        }

        for (int i = 0; i < baud * 25 / 1000; i++)
        {
            s.Add(((i & 1) == 0 ? 1.0 : -1.0, baud));
        }

        var tx = new uint[4][];
        for (int p = 0; p < 4; p++)
        {
            tx[p] = new uint[88];
            for (int w = 0; w < 88; w++)
            {
                tx[p][w] = Bch3121.Encode(FlexDecoder.ReverseData(phases[p][w]));
            }
        }

        int total = baud * 1760 / 1000;
        for (int sym = 0; sym < total; sym++)
        {
            int counter = baud == 3200 ? sym / 2 : sym;
            int first = baud == 3200 && (sym & 1) == 1 ? 2 : 0;
            int word = ((counter >> 8) << 3) | (counter & 7);
            int position = (counter >> 3) & 31;
            int bitA = (int)((tx[first][word] >> (31 - position)) & 1);
            int bitB = (int)((tx[first + 1][word] >> (31 - position)) & 1);
            double level;
            if (levels == 2)
            {
                level = bitA == 1 ? 1.0 : -1.0;
            }
            else
            {
                int symbol = (bitA, bitB) switch
                {
                    (1, 0) => 3,
                    (1, 1) => 2,
                    (0, 1) => 1,
                    _ => 0
                };
                level = (symbol * 2 - 3) / 3.0;
            }
            s.Add((level, baud));
        }
        return s;
    }
}
