// Produced by MrBungle
// 2026-12-10

namespace PagerScope.Core;

// BCH(31,21) with an even parity bit, as used by FLEX.
// Codewords are held in transmission order: the first bit sent is bit 31 (FlexDecoder converts to FLEX bit order).
// Bits 31..11 = 21 data bits, bits 10..1 = 10 BCH check bits, bit 0 = even parity over all 32 bits.
// Generator polynomial g(x) = x^10 + x^9 + x^8 + x^6 + x^5 + x^3 + 1.
public static class Bch3121
{
    private const uint Generator = 0x769;
    private static readonly Dictionary<uint, uint> ErrorTable = BuildErrorTable();

    public static uint Encode(uint data21)
    {
        uint cw = (data21 & 0x1FFFFF) << 11;
        uint rem = Remainder(cw >> 1);
        cw |= rem << 1;
        if (Parity(cw) != 0)
        {
            cw |= 1;
        }
        return cw;
    }

    // Corrects up to two bit errors. Returns false when the word cannot be corrected.
    public static bool TryCorrect(uint received, out uint corrected, out int bitErrors)
    {
        uint syndrome = Remainder(received >> 1);
        corrected = received;
        bitErrors = 0;
        if (syndrome != 0)
        {
            if (!ErrorTable.TryGetValue(syndrome, out uint mask))
            {
                return false;
            }
            corrected ^= mask << 1;
            bitErrors = PopCount(mask);
        }
        if (Parity(corrected) != 0)
        {
            if (bitErrors >= 2)
            {
                return false;
            }
            corrected ^= 1;
            bitErrors++;
        }
        return true;
    }

    public static int PopCount(uint x)
    {
        return System.Numerics.BitOperations.PopCount(x);
    }

    public static int PopCount(ulong x)
    {
        return System.Numerics.BitOperations.PopCount(x);
    }

    private static uint Parity(uint x)
    {
        return (uint)(PopCount(x) & 1);
    }

    // Remainder of a 31-bit polynomial (bit k = coefficient of x^k) divided by g(x).
    private static uint Remainder(uint poly31)
    {
        uint r = poly31 & 0x7FFFFFFF;
        for (int bit = 30; bit >= 10; bit--)
        {
            if ((r & (1u << bit)) != 0)
            {
                r ^= Generator << (bit - 10);
            }
        }
        return r;
    }

    private static Dictionary<uint, uint> BuildErrorTable()
    {
        var table = new Dictionary<uint, uint>(31 + 465);
        for (int i = 0; i < 31; i++)
        {
            uint m1 = 1u << i;
            table[Remainder(m1)] = m1;
            for (int j = i + 1; j < 31; j++)
            {
                uint m2 = m1 | (1u << j);
                table[Remainder(m2)] = m2;
            }
        }
        return table;
    }
}
