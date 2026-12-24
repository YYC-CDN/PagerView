// Produced by MrBungle
// 2026-12-10

using System.Text;

namespace PagerScope.Core;

// FLEX paging: 1600/2, 1600/4 (3200 bps), 3200/2 and 3200/4 (6400 bps).
// Owns its symbol slicer because the symbol rate changes inside each frame:
// the sync and frame information word are always 1600 symbols/s, 2-level.
public sealed class FlexDecoder
{
    private const ulong SyncMarker = 0xA6C6AAAA;
    private const int SyncTolerance = 3; // bit errors accepted in the marker and in the mode code
    private const int PhaseWords = 88;
    private const string NumericChars = "0123456789 U -][";

    private static readonly (uint Code, int Baud, int Levels)[] Modes =
    {
        (0x870C, 1600, 2),
        (0xB068, 1600, 4),
        (0x7B18, 3200, 2),
        (0xDEA0, 3200, 4),
        (0x4C7C, 3200, 4)
    };

    private enum State
    {
        Sync1,
        Fiw,
        Sync2,
        Data
    }

    private readonly SymbolSlicer _slicer;
    private State _state = State.Sync1;
    private ulong _syncBuffer;
    private bool _inverted;
    private int _baud = 1600;
    private int _levels = 2;
    private int _count;
    private uint _fiwTx;
    private int _cycle;
    private int _frame;
    private int _dataSymbols;
    private readonly byte[] _dataBuffer = new byte[3200 * 1760 / 1000 + 2];
    private readonly uint[][] _phaseTx = { new uint[PhaseWords], new uint[PhaseWords], new uint[PhaseWords], new uint[PhaseWords] };
    private readonly float[] _dataSoft = new float[3200 * 1760 / 1000 + 2];
    // Per phase, per word, per bit (index = bit number in the transmitted word): how sure the bit decision was.
    private readonly float[][][] _phaseRel = Enumerable.Range(0, 4).Select(_ => Enumerable.Range(0, PhaseWords).Select(_ => new float[32]).ToArray()).ToArray();

    // Soft-decision (Chase) repair of words with more than two bad bits. PAGERSCOPE_SOFT=0 turns it off for tests.
    public static bool SoftDecision = Environment.GetEnvironmentVariable("PAGERSCOPE_SOFT") != "0";

    // adaptiveCornerHz: when set, the slicer learns the audio path's high-pass, starting from this corner.
    public FlexDecoder(double sampleRate, bool decisionFeedback = false, double? adaptiveCornerHz = null, double baselineGain = 0)
    {
        _slicer = new SymbolSlicer(sampleRate, 1600, 3200) { UseFeedback = decisionFeedback, BaselineGain = baselineGain };
        if (adaptiveCornerHz is double corner)
        {
            _slicer.AdaptHighPass = true;
            _slicer.InitialCornerHz = corner;
        }
        _slicer.SymbolReceived = OnSymbol;
    }

    // Called once per received frame with every page in it and how many of its codewords were valid.
    public Action<FlexFrame>? FrameDecoded { get; set; }

    private List<PagerMessage> _frameMessages = new();

    public Action<string>? FrameInfo { get; set; }

    public bool Synced => _state != State.Sync1;

    public double LearntCornerHz => _slicer.CornerHz;

    public int FramesDecoded { get; private set; }

    public void Process(float sample)
    {
        _slicer.Process(sample);
    }

    private void OnSymbol(int symbol)
    {
        int rectified = _inverted ? 3 - symbol : symbol;
        switch (_state)
        {
            case State.Sync1:
                HuntSync(symbol);
                break;
            case State.Fiw:
                _count++;
                if (_count > 16)
                {
                    _fiwTx = (_fiwTx << 1) | (uint)(rectified > 1 ? 1 : 0);
                }
                if (_count == 48)
                {
                    if (DecodeFiw())
                    {
                        _state = State.Sync2;
                        _count = 0;
                        _slicer.Baud = _baud;
                    }
                    else
                    {
                        _state = State.Sync1;
                    }
                }
                break;
            case State.Sync2:
                _count++;
                if (_count >= _baud * 25 / 1000 - 1)
                {
                    // Recording starts one symbol early and ends one late, so a timing slip of one symbol
                    // at the rate change can be undone when the frame is decoded.
                    _state = State.Data;
                    _dataSymbols = 0;
                    _slicer.AllowShrink = false;
                    _slicer.TrackLevels = false;
                }
                break;
            case State.Data:
                _dataBuffer[_dataSymbols] = (byte)rectified;
                _dataSoft[_dataSymbols] = (float)(_inverted ? -_slicer.LastSoft : _slicer.LastSoft);
                _dataSymbols++;
                if (_dataSymbols >= _baud * 1760 / 1000 + 2)
                {
                    DecodeFrame();
                    _slicer.Baud = 1600;
                    _slicer.AllowShrink = true;
                    _slicer.TrackLevels = true;
                    _state = State.Sync1;
                    _syncBuffer = 0;
                }
                break;
        }
    }

    // In the sync, a bit is 1 for a low symbol; data bits are 1 for a high symbol.
    private void HuntSync(int symbol)
    {
        _syncBuffer = (_syncBuffer << 1) | (symbol < 2 ? 1UL : 0UL);
        int mode = MatchSync(_syncBuffer);
        bool inverted = false;
        if (mode < 0)
        {
            mode = MatchSync(~_syncBuffer);
            inverted = true;
        }
        if (mode < 0)
        {
            return;
        }
        _inverted = inverted;
        _baud = Modes[mode].Baud;
        _levels = Modes[mode].Levels;
        _state = State.Fiw;
        _count = 0;
        _fiwTx = 0;
    }

    private static int MatchSync(ulong buffer)
    {
        uint marker = (uint)((buffer >> 16) & 0xFFFFFFFF);
        uint high = (uint)(buffer >> 48) & 0xFFFF;
        uint low = (uint)(~buffer) & 0xFFFF;
        if (Bch3121.PopCount(marker ^ (uint)SyncMarker) > SyncTolerance || Bch3121.PopCount(high ^ low) > SyncTolerance)
        {
            return -1;
        }
        for (int i = 0; i < Modes.Length; i++)
        {
            if (Bch3121.PopCount(high ^ Modes[i].Code) <= SyncTolerance)
            {
                return i;
            }
        }
        return -1;
    }

    private bool DecodeFiw()
    {
        if (!TryWord(_fiwTx, out uint fiw))
        {
            return false;
        }
        uint sum = (fiw & 0xF) + ((fiw >> 4) & 0xF) + ((fiw >> 8) & 0xF) + ((fiw >> 12) & 0xF) + ((fiw >> 16) & 0xF) + ((fiw >> 20) & 1);
        if ((sum & 0xF) != 0xF)
        {
            return false;
        }
        _cycle = (int)((fiw >> 4) & 0xF);
        _frame = (int)((fiw >> 8) & 0x7F);
        return true;
    }

    // Converts a received word (transmission order, first bit in bit 31) to the FLEX 21-bit value,
    // whose least significant bit is the first bit sent.
    public static bool TryWord(uint tx, out uint value)
    {
        return TryWord(tx, out value, out _);
    }

    public static bool TryWord(uint tx, out uint value, out int fixedBits)
    {
        if (!Bch3121.TryCorrect(tx, out uint corrected, out fixedBits))
        {
            value = 0;
            return false;
        }
        value = ReverseData(corrected >> 11);
        return true;
    }

    public static uint ReverseData(uint data21)
    {
        uint r = 0;
        for (int i = 0; i < 21; i++)
        {
            if ((data21 & (1u << (20 - i))) != 0)
            {
                r |= 1u << i;
            }
        }
        return r;
    }

    // Symbols are spread over 11 blocks of 8 words: within a block, consecutive bits go to consecutive words.
    // At 3200 symbols/s, even symbols carry phases A/B and odd symbols phases C/D.
    private void Deinterleave(int offset)
    {
        foreach (uint[] p in _phaseTx)
        {
            Array.Clear(p);
        }
        int total = _baud * 1760 / 1000;
        for (int n = 0; n < total; n++)
        {
            int symbol = _dataBuffer[n + offset];
            uint bitA = symbol > 1 ? 1u : 0u;
            uint bitB = (symbol == 1 || symbol == 2) ? 1u : 0u;
            int counter = _baud == 3200 ? n >> 1 : n;
            int first = _baud == 3200 && (n & 1) == 1 ? 2 : 0;
            int word = ((counter >> 8) << 3) | (counter & 7);
            int position = (counter >> 3) & 31;
            _phaseTx[first][word] |= bitA << (31 - position);
            _phaseTx[first + 1][word] |= bitB << (31 - position);
            // Bit A is the sign (distance from the zero line); bit B is inner/outer (distance from the 2/3 lines).
            float v = Math.Abs(_dataSoft[n + offset]);
            _phaseRel[first][word][31 - position] = v;
            _phaseRel[first + 1][word][31 - position] = Math.Abs(v - 2f / 3f);
        }
    }

    private int CountValidWords(bool weighted = false)
    {
        int valid = 0;
        int phases = _baud == 3200 ? 4 : 2;
        for (int p = 0; p < phases; p++)
        {
            if (_levels == 2 && (p & 1) == 1)
            {
                continue;
            }
            for (int w = 0; w < PhaseWords; w++)
            {
                // All-zero and all-one words are valid codewords but are also what a stuck slicer produces,
                // so they do not count as evidence that the frame was received well.
                if (Bch3121.TryCorrect(_phaseTx[p][w], out uint c, out int errors) && c != 0 && c != 0xFFFFFFFF)
                {
                    // Weighted: a clean word is stronger evidence than a corrected one (which may be a miscorrection).
                    valid += weighted ? 3 - errors : 1;
                }
            }
        }
        return valid;
    }

    private void DecodeFrame()
    {
        FramesDecoded++;
        // A one-symbol shift leaves most words valid (they just move to the neighbouring word),
        // so the nominal alignment is kept unless a shifted one is clearly better.
        Deinterleave(1);
        int bestOffset = 1;
        int nominalValid = CountValidWords();
        int bestValid = nominalValid + 6;
        foreach (int offset in new[] { 0, 2 })
        {
            Deinterleave(offset);
            int valid = CountValidWords();
            if (valid > bestValid)
            {
                bestValid = valid;
                bestOffset = offset;
            }
        }
        if (bestOffset == 1)
        {
            bestValid = nominalValid;
        }
        Deinterleave(bestOffset);
        int quality = CountValidWords(weighted: true);
        string mode = _baud + "/" + _levels;
        FrameInfo?.Invoke($"FLEX {mode} cycle {_cycle} frame {_frame}");
        _frameMessages = new List<PagerMessage>();
        DecodePhase(0, 'A');
        if (_levels == 4)
        {
            DecodePhase(1, 'B');
        }
        if (_baud == 3200)
        {
            DecodePhase(2, 'C');
            if (_levels == 4)
            {
                DecodePhase(3, 'D');
            }
        }
        FrameDecoded?.Invoke(new FlexFrame(_cycle, _frame, mode, quality, _frameMessages));
    }

    private void DecodePhase(int index, char name)
    {
        uint[] tx = _phaseTx[index];
        var value = new uint[PhaseWords];
        var ok = new bool[PhaseWords];
        var fixedBits = new int[PhaseWords];
        var repaired = new bool[PhaseWords];
        for (int i = 0; i < PhaseWords; i++)
        {
            ok[i] = TryWord(tx[i], out value[i], out fixedBits[i]);
            if (!ok[i] && SoftDecision && SoftBch.TryChase(tx[i], _phaseRel[index][i], out uint fixedWord, out int flips))
            {
                ok[i] = true;
                repaired[i] = true;
                value[i] = ReverseData(fixedWord >> 11);
                fixedBits[i] = flips;
            }
        }
        if (repaired[0])
        {
            return; // the block information word must decode on its own
        }
        if (!ok[0])
        {
            return;
        }
        uint biw = value[0];
        if (biw == 0 || biw == 0x1FFFFF)
        {
            return;
        }
        int vectorStart = (int)((biw >> 10) & 0x3F);
        int addressStart = (int)((biw >> 8) & 3) + 1;
        if (vectorStart < addressStart || vectorStart + (vectorStart - addressStart) > PhaseWords)
        {
            return;
        }
        // Soft repairs are only trusted inside message areas: address and vector words decide whether a page
        // exists at all, so they must decode on their own (otherwise noise could be turned into fake pages).
        for (int i = 0; i < vectorStart + (vectorStart - addressStart) && i < PhaseWords; i++)
        {
            if (repaired[i])
            {
                repaired[i] = false;
                ok[i] = false;
            }
        }

        string protocol = "FLEX " + _baud + "/" + _levels;
        for (int i = addressStart; i < vectorStart; i++)
        {
            if (!ok[i] || value[i] == 0 || value[i] == 0x1FFFFF)
            {
                continue;
            }
            uint aw = value[i];
            int j = vectorStart + i - addressStart;
            bool longAddress = aw < 0x8001 || aw > 0x1E0000;
            long capcode;
            if (longAddress)
            {
                if (i + 1 >= vectorStart || !ok[i + 1])
                {
                    continue;
                }
                // Long address: two address words. This mapping is unverified against a live long-address page.
                capcode = aw + ((long)(value[i + 1] ^ 0x1FFFFF) << 15) + 0x1F9000;
            }
            else
            {
                capcode = aw - 0x8000;
            }
            if (j >= PhaseWords || !ok[j])
            {
                if (longAddress)
                {
                    i++;
                }
                continue;
            }
            uint viw = value[j];
            int type = (int)((viw >> 4) & 7);
            var ctx = new PageContext(value, ok, fixedBits, repaired, j, longAddress, protocol, capcode, name, tx, _phaseRel[index]);
            switch (type)
            {
                case 5:
                case 0:
                    EmitAlpha(ctx, viw, type == 0);
                    break;
                case 3:
                case 4:
                case 7:
                    EmitNumeric(ctx, viw, type == 7);
                    break;
                case 2:
                    EmitTone(ctx, viw);
                    break;
                case 6:
                    EmitBinary(ctx, viw);
                    break;
                default:
                    break;
            }
            if (longAddress)
            {
                i++;
            }
        }
    }

    private readonly record struct PageContext(uint[] Value, bool[] Ok, int[] FixedBits, bool[] Repaired, int Vector, bool LongAddress, string Protocol, long Capcode, char Phase, uint[] Tx, float[][] Rel);

    private void EmitAlpha(PageContext c, uint viw, bool secure)
    {
        int start = (int)((viw >> 7) & 0x7F);
        int length = (int)((viw >> 14) & 0x7F);
        // With a long (two-word) address the message header word travels in the second vector word,
        // so the message area holds one word less and starts straight away with text.
        int headerIndex = c.LongAddress ? c.Vector + 1 : start;
        int first = c.LongAddress ? start : start + 1;
        int end = start + length - (c.LongAddress ? 2 : 1);
        if (length < 1 || end >= PhaseWords || headerIndex >= PhaseWords || end < first - 1)
        {
            return;
        }
        if (ChecksumRepair && !secure)
        {
            CheckAlpha(c, headerIndex, first, end);
        }
        uint header = c.Value[headerIndex];
        int fragment = (int)((header >> 11) & 3);
        int continued = (int)((header >> 10) & 1);
        var sb = new StringBuilder();
        bool errors = !c.Ok[headerIndex];
        int fixedBits = c.FixedBits[headerIndex];
        int soft = c.Repaired[headerIndex] ? 1 : 0;
        for (int w = first; w <= end; w++)
        {
            if (!c.Ok[w])
            {
                sb.Append("???");
                errors = true;
                continue;
            }
            uint dw = c.Value[w];
            // All-zero / all-one words are idle fill (three NULs or three DELs), never text.
            if (dw == 0 || dw == 0x1FFFFF)
            {
                continue;
            }
            fixedBits += c.FixedBits[w];
            soft += c.Repaired[w] ? 1 : 0;
            for (int k = 0; k < 3; k++)
            {
                // The first character of a first fragment is the message signature, not text.
                if (w == first && k == 0 && fragment == 3)
                {
                    continue;
                }
                char ch = (char)((dw >> (7 * k)) & 0x7F);
                if (ch == (char)0x03)
                {
                    continue;
                }
                TextUtil.AppendPagerChar(sb, ch);
            }
        }
        string flag = continued == 1 ? "F" : fragment == 3 ? "K" : "C";
        Emit(c, secure ? PageType.Binary : PageType.Alpha, TextUtil.TrimTrailingControl(sb.ToString()), errors, fixedBits, "frag " + flag, secure ? -1 : fragment, continued == 1, soft);
    }

    // Checksum-checked repair of an alpha fragment (see AlphaCheck). PAGERSCOPE_KCHECK=0 turns it off for tests.
    public static bool ChecksumRepair = Environment.GetEnvironmentVariable("PAGERSCOPE_KCHECK") != "0";

    private static void CheckAlpha(PageContext c, int headerIndex, int first, int end)
    {
        var idx = new List<int> { headerIndex };
        for (int w = first; w <= end; w++)
        {
            idx.Add(w);
        }
        AlphaCheck.Repair(idx, c.Tx, c.Rel, c.Value, c.Ok, c.Repaired, c.FixedBits);
    }

    private void EmitNumeric(PageContext c, uint viw, bool numbered)
    {
        int start = (int)((viw >> 7) & 0x7F);
        int extra = (int)((viw >> 14) & 7);
        var words = new List<int>();
        if (c.LongAddress)
        {
            words.Add(c.Vector + 1);
            for (int w = start; w < start + extra; w++)
            {
                words.Add(w);
            }
        }
        else
        {
            for (int w = start; w <= start + extra; w++)
            {
                words.Add(w);
            }
        }
        var sb = new StringBuilder();
        bool errors = false;
        int fixedBits = 0;
        int skip = numbered ? 10 : 2;
        int digit = 0;
        int bits = 0;
        foreach (int w in words)
        {
            if (w >= PhaseWords)
            {
                return;
            }
            if (!c.Ok[w])
            {
                errors = true;
            }
            fixedBits += c.FixedBits[w];
            uint dw = c.Value[w];
            for (int k = 0; k < 21; k++)
            {
                int bit = (int)((dw >> k) & 1);
                if (skip > 0)
                {
                    skip--;
                    continue;
                }
                digit |= bit << bits;
                bits++;
                if (bits == 4)
                {
                    if (digit != 0xC)
                    {
                        sb.Append(c.Ok[w] ? NumericChars[digit] : '?');
                    }
                    digit = 0;
                    bits = 0;
                }
            }
        }
        Emit(c, PageType.Numeric, sb.ToString().Trim(), errors, fixedBits, numbered ? "numbered" : "");
    }

    private void EmitTone(PageContext c, uint viw)
    {
        int kind = (int)((viw >> 7) & 3);
        var sb = new StringBuilder();
        if (kind == 0)
        {
            for (int bit = 9; bit <= 17; bit += 4)
            {
                sb.Append(NumericChars[(int)((viw >> bit) & 0xF)]);
            }
            if (c.LongAddress && c.Vector + 1 < PhaseWords && c.Ok[c.Vector + 1])
            {
                uint w = c.Value[c.Vector + 1];
                for (int bit = 0; bit <= 16; bit += 4)
                {
                    sb.Append(NumericChars[(int)((w >> bit) & 0xF)]);
                }
            }
        }
        Emit(c, kind == 0 ? PageType.Numeric : PageType.Tone, sb.ToString().Trim(), false, c.FixedBits[c.Vector], kind == 0 ? "short" : "");
    }

    private void EmitBinary(PageContext c, uint viw)
    {
        int start = (int)((viw >> 7) & 0x7F);
        int length = (int)((viw >> 14) & 0x7F);
        int end = start + length - 1;
        if (length < 1 || end >= PhaseWords)
        {
            return;
        }
        var sb = new StringBuilder();
        bool errors = false;
        for (int w = start; w <= end; w++)
        {
            errors |= !c.Ok[w];
            sb.Append(c.Value[w].ToString("X6")).Append(' ');
        }
        Emit(c, PageType.Binary, sb.ToString().Trim(), errors, 0, "");
    }

    // Pages other than alpha: count repaired words among the address/vector words and the message area.
    private static int CountRepaired(PageContext c)
    {
        int n = c.Repaired[c.Vector] ? 1 : 0;
        uint viw = c.Value[c.Vector];
        int start = (int)((viw >> 7) & 0x7F), length = (int)((viw >> 14) & 0x7F);
        for (int w = start; w < start + length && w < c.Repaired.Length; w++)
        {
            n += c.Repaired[w] ? 1 : 0;
        }
        return n;
    }

    private void Emit(PageContext c, PageType type, string text, bool errors, int fixedBits, string detail, int fragment = -1, bool more = false, int repairedWords = -1)
    {
        string d = $"{_cycle:D2}.{_frame:D3} {c.Phase}";
        if (detail.Length > 0)
        {
            d += " " + detail;
        }
        _frameMessages.Add(new PagerMessage
        {
            Time = DateTime.Now,
            Protocol = c.Protocol,
            Capcode = c.Capcode,
            Type = type,
            Text = text,
            HasErrors = errors,
            CorrectedBits = fixedBits,
            RepairedWords = repairedWords >= 0 ? repairedWords : CountRepaired(c),
            Detail = d,
            Fragment = fragment,
            MoreFollows = more,
            LongAddress = c.LongAddress
        });
    }
}

public sealed record FlexFrame(int Cycle, int Frame, string Mode, int ValidWords, IReadOnlyList<PagerMessage> Messages);
