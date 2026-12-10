// Produced by MrBungle
// 2026-12-10

using System.Text;

namespace PagerScope.Core;

// POCSAG (512, 1200 or 2400 bit/s, 2-level FSK) from FM discriminator audio.
// A transmission is a preamble, then batches: a sync codeword and 16 codewords (8 frames of 2).
// Codewords are BCH(31,21) + even parity, the same code as FLEX (Bch3121), sent most significant bit first.
// Address codeword: bit 31 = 0, bits 30..13 = upper 18 address bits, bits 12..11 = function;
// the frame it sits in gives the low 3 address bits. Message codeword: bit 31 = 1, bits 30..11 = 20 data bits.
public sealed class PocsagDecoder
{
    public const uint Sync = 0x7CD215D8;
    public const uint Idle = 0x7A89C197;
    private const int SyncTolerance = 2;

    private readonly SymbolSlicer _slicer;
    private readonly int _baud;
    private uint _shift;
    private int _bitCount;      // bits into the current codeword (or 0..31 while hunting)
    private int _wordIndex;     // 0..15 within the batch
    private bool _synced;
    private bool _inverted;
    private int _missedSyncs;
    private readonly uint[] _batch = new uint[16];

    // The page being collected.
    private bool _open;
    private long _capcode;
    private int _function;
    private readonly List<bool> _bits = new();
    private bool _errors;
    private int _fixed;

    public PocsagDecoder(double sampleRate, int baud)
    {
        _baud = baud;
        _slicer = new SymbolSlicer(sampleRate, baud, baud) { SymbolReceived = OnSymbol };
    }

    public Action<PagerMessage>? MessageDecoded { get; set; }

    public bool Synced => _synced;

    public int Baud => _baud;

    public void Process(float sample) => _slicer.Process(sample);

    public void Flush() => FinishPage();

    // High deviation = symbol 3. On air a POCSAG "1" is usually the low frequency; both polarities are
    // accepted by matching the sync word either way round.
    private void OnSymbol(int symbol)
    {
        uint bit = symbol > 1 ? 0u : 1u;
        if (!_synced)
        {
            _shift = (_shift << 1) | bit;
            if (Bch3121.PopCount(_shift ^ Sync) <= SyncTolerance)
            {
                StartBatch(inverted: false);
            }
            else if (Bch3121.PopCount(~_shift ^ Sync) <= SyncTolerance)
            {
                StartBatch(inverted: true);
            }
            return;
        }
        _shift = (_shift << 1) | (_inverted ? bit ^ 1 : bit);
        if (++_bitCount < 32)
        {
            return;
        }
        _bitCount = 0;
        uint word = _shift;
        if (_wordIndex == 16)
        {
            // Expecting the next batch's sync word.
            if (Bch3121.PopCount(word ^ Sync) <= SyncTolerance + 2)
            {
                _wordIndex = 0;
                _missedSyncs = 0;
                return;
            }
            // Transmission over (or lost): finish what we have and hunt again.
            FinishPage();
            _synced = false;
            _shift = 0;
            return;
        }
        _batch[_wordIndex++] = word;
        if (_wordIndex == 16)
        {
            ProcessBatch();
        }
    }

    // A whole batch is checked before any of it is used: a sync word that turned up by chance in other data
    // (FLEX, noise) is followed by words that mostly fail the BCH check, and must not produce pages.
    private void ProcessBatch()
    {
        int good = 0;
        foreach (uint w in _batch)
        {
            if (Bch3121.TryCorrect(w, out _, out int e) && e <= 1)
            {
                good++;
            }
        }
        if (good < 10)
        {
            _open = false;
            _bits.Clear();
            _synced = false;
            _shift = 0;
            return;
        }
        for (int i = 0; i < 16; i++)
        {
            Codeword(_batch[i], i);
        }
    }

    private void StartBatch(bool inverted)
    {
        _synced = true;
        _inverted = inverted;
        _bitCount = 0;
        _wordIndex = 0;
        _missedSyncs = 0;
        _shift = 0;
    }

    private void Codeword(uint received, int index)
    {
        if (!Bch3121.TryCorrect(received, out uint cw, out int fixedBits))
        {
            // Unreadable word: keep its data bits in place so the rest of the text stays aligned.
            if (_open)
            {
                AppendData(received);
                _errors = true;
            }
            return;
        }
        if (cw == Idle)
        {
            FinishPage();
            return;
        }
        if ((cw & 0x80000000) == 0)
        {
            FinishPage();
            _open = true;
            _capcode = ((long)((cw >> 13) & 0x3FFFF) << 3) | (uint)(index >> 1);
            _function = (int)((cw >> 11) & 3);
            _errors = false;
            _fixed = fixedBits;
            _bits.Clear();
            return;
        }
        if (_open)
        {
            AppendData(cw);
            _fixed += fixedBits;
        }
    }

    private void AppendData(uint cw)
    {
        for (int b = 30; b >= 11; b--)
        {
            _bits.Add(((cw >> b) & 1) != 0);
        }
    }

    private void FinishPage()
    {
        if (!_open)
        {
            return;
        }
        _open = false;
        PageType type;
        string text;
        if (_bits.Count == 0)
        {
            type = PageType.Tone;
            text = "";
        }
        else
        {
            string alpha = DecodeAlpha(_bits);
            string numeric = DecodeNumeric(_bits);
            // Function 0 is normally numeric and 3 alphanumeric, but networks differ, so the content decides
            // when the function bits do not: alpha that reads as text wins, otherwise numeric.
            bool numericLooksRight = numeric.Length > 0 && numeric.All(c => "0123456789 -()*[]U".Contains(c));
            bool alphaLooksRight = LooksLikeText(alpha);
            if (_function == 0 && numericLooksRight)
            {
                (type, text) = (PageType.Numeric, numeric);
            }
            else if (alphaLooksRight || _function == 3)
            {
                (type, text) = (PageType.Alpha, alpha);
            }
            else if (numericLooksRight)
            {
                (type, text) = (PageType.Numeric, numeric);
            }
            else
            {
                (type, text) = (PageType.Alpha, alpha);
            }
        }
        MessageDecoded?.Invoke(new PagerMessage
        {
            Time = DateTime.Now,
            Protocol = "POCSAG " + _baud,
            Capcode = _capcode,
            Function = _function,
            Type = type,
            Text = text.Trim(),
            HasErrors = _errors,
            CorrectedBits = _fixed,
            Detail = "func " + "ABCD"[_function],
        });
    }

    // 7-bit characters, least significant bit first.
    public static string DecodeAlpha(IReadOnlyList<bool> bits)
    {
        var sb = new StringBuilder();
        for (int i = 0; i + 7 <= bits.Count; i += 7)
        {
            int c = 0;
            for (int k = 0; k < 7; k++)
            {
                if (bits[i + k])
                {
                    c |= 1 << k;
                }
            }
            if (c == 0x03 || c == 0x04 || c == 0x00)
            {
                continue; // ETX/EOT/NUL end the text or pad it
            }
            TextUtil.AppendPagerChar(sb, (char)c);
        }
        return TextUtil.TrimTrailingControl(sb.ToString());
    }

    // 4-bit digits, least significant bit first.
    public static string DecodeNumeric(IReadOnlyList<bool> bits)
    {
        const string map = "0123456789*U -][";
        var sb = new StringBuilder();
        for (int i = 0; i + 4 <= bits.Count; i += 4)
        {
            int d = 0;
            for (int k = 0; k < 4; k++)
            {
                if (bits[i + k])
                {
                    d |= 1 << k;
                }
            }
            sb.Append(map[d]);
        }
        return sb.ToString().TrimEnd(' ');
    }

    private static bool LooksLikeText(string s)
    {
        if (s.Length == 0)
        {
            return false;
        }
        int good = s.Count(c => c >= ' ' && c < 0x7F);
        int letters = s.Count(char.IsLetter);
        return good >= s.Length * 0.9 && letters >= Math.Min(3, s.Length / 3);
    }
}
