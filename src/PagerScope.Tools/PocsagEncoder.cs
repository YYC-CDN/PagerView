// Produced by MrBungle
// 2026-12-10

using PagerScope.Core;

namespace PagerScope.Tools;

// Builds POCSAG transmissions for tests: preamble, batches of sync + 16 codewords, idle fill.
public static class PocsagEncoder
{
    public sealed record Page(long Capcode, int Function, PageType Type, string Text);

    public static List<uint> Codewords(IEnumerable<Page> pages)
    {
        var words = new List<uint>();
        int slot = 0; // position within the current batch (0..15)
        void Put(uint w)
        {
            if (slot == 16)
            {
                slot = 0;
            }
            if (slot == 0)
            {
                words.Add(PocsagDecoder.Sync);
            }
            words.Add(w);
            slot++;
        }
        foreach (Page p in pages)
        {
            int frame = (int)(p.Capcode & 7);
            // Idle until the page's frame comes round.
            while ((slot % 16) / 2 != frame || slot % 2 != 0)
            {
                Put(PocsagDecoder.Idle);
            }
            uint addr = (uint)(p.Capcode >> 3) & 0x3FFFF;
            Put(Bch3121.Encode((addr << 2) | (uint)p.Function));
            foreach (uint data in DataWords(p))
            {
                Put(Bch3121.Encode((1u << 20) | data));
            }
            Put(PocsagDecoder.Idle);
        }
        while (slot != 16)
        {
            Put(PocsagDecoder.Idle);
        }
        return words;
    }

    private static IEnumerable<uint> DataWords(Page p)
    {
        var bits = new List<bool>();
        if (p.Type == PageType.Numeric)
        {
            const string map = "0123456789*U -][";
            foreach (char ch in p.Text)
            {
                int d = map.IndexOf(ch);
                for (int k = 0; k < 4; k++)
                {
                    bits.Add(((d >> k) & 1) != 0);
                }
            }
            while (bits.Count % 20 != 0)
            {
                bits.AddRange(new[] { false, false, true, true }); // pad with spaces (0xC)
            }
        }
        else if (p.Type == PageType.Alpha)
        {
            foreach (char ch in p.Text + "\u0004")
            {
                for (int k = 0; k < 7; k++)
                {
                    bits.Add(((ch >> k) & 1) != 0);
                }
            }
            while (bits.Count % 20 != 0)
            {
                bits.Add(false);
            }
        }
        for (int i = 0; i < bits.Count; i += 20)
        {
            uint w = 0;
            for (int k = 0; k < 20; k++)
            {
                w = (w << 1) | (bits[i + k] ? 1u : 0u);
            }
            yield return w;
        }
    }

    // Sends the words MSB first after a 576-bit preamble; a 1 is the low frequency.
    public static void Modulate(Modulator mod, IEnumerable<uint> words, int baud)
    {
        var levels = new List<double>();
        for (int i = 0; i < 576; i++)
        {
            levels.Add(i % 2 == 0 ? 1 : -1);
        }
        foreach (uint w in words)
        {
            for (int b = 31; b >= 0; b--)
            {
                levels.Add(((w >> b) & 1) != 0 ? -1 : 1);
            }
        }
        mod.Silence(0.2);
        mod.Symbols(levels, baud);
        mod.Silence(0.2);
    }
}
