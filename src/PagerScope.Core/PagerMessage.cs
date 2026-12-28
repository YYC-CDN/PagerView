// Produced by MrBungle
// 2026-12-10

namespace PagerScope.Core;

public enum PageType
{
    Tone,
    Numeric,
    Alpha,
    Binary,
    Unknown
}

public sealed class PagerMessage
{
    public DateTime Time { get; init; } = DateTime.Now;
    public string Protocol { get; init; } = "";
    public long Capcode { get; init; }
    public PageType Type { get; init; }
    public int Function { get; init; } = -1;
    public string Text { get; init; } = "";
    public int CorrectedBits { get; init; }
    // Words rebuilt by soft-decision decoding (more than two bad bits, fixed using bit confidence).
    public int RepairedWords { get; init; }
    public bool HasErrors { get; init; }
    public string Detail { get; init; } = "";

    // FLEX alphanumeric fragment number (3 = first or only fragment, -1 = not an alpha page) and whether
    // more fragments of this page follow in later frames.
    public int Fragment { get; init; } = -1;
    public bool MoreFollows { get; init; }

    // Identity of one logical page across an incomplete preview and the later update(s) that replace it.
    // 0 means not assigned (messages read from older logs, and non-FLEX messages).
    public long PageId { get; init; }
    // True when this is an incomplete preview that a later message with the same PageId can replace.
    public bool IsPreview { get; init; }
    // True when this message replaces an earlier preview with the same PageId (used by the live list).
    public bool IsUpdate { get; init; }

    // Radio frequency the page was received on, when PagerScope tuned it itself (0 = unknown).
    public double FrequencyHz { get; set; }

    // FLEX long (two-word) address. PDW shows long addresses with 9 digits and short ones with 7.
    public bool LongAddress { get; init; }

    public string CapcodeText => Capcode.ToString(LongAddress || Capcode > 9999999 ? "D9" : "D7");

    public override string ToString()
    {
        string err = HasErrors ? " [ERR]" : "";
        return $"{Time:yyyy-MM-dd HH:mm:ss} {Protocol,-12} {CapcodeText,10} {Type,-7} {Text}{err}";
    }
}
