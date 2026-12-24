// Produced by MrBungle
// 2026-12-10

namespace PagerScope.Core;

// FLEX sends a long alphanumeric page in fragments, one per frame: the first carries fragment number 3,
// later ones 0, 1, 2, 0..., and every fragment but the last says "more follows". PDW shows the joined
// page; this does the same. A page whose last fragment never arrives is shown as received, marked [...].
public sealed class FragmentJoiner
{
    private sealed class Partial
    {
        public required PagerMessage First;
        public readonly System.Text.StringBuilder Text = new();
        public bool Errors;
        public int Bits;
        public int Repaired;
        public int Parts;
        public double LastSeconds;
    }

    private readonly Dictionary<long, Partial> _open = new();

    // How long to wait for the next fragment. FLEX frames are 1.875 s apart, but a pager only wakes for some
    // of them, so the carrier often sends the rest of a long page about 60 s (32 frames) later. With the old
    // 30 s wait, a week of MrBungle's logs had 55 pages split in two that way (gaps 33-64 s, mostly 60-62 s);
    // 75 s joins nearly all of them (MrBungle, 2026-12-23).
    public double TimeoutSeconds { get; set; } = 75;

    public event Action<PagerMessage>? MessageReady;

    // nowSeconds: stream time, used only to give up on fragments that stop coming.
    public void Add(PagerMessage m, double nowSeconds)
    {
        Expire(nowSeconds);
        if (m.Type != PageType.Alpha || m.Fragment < 0)
        {
            MessageReady?.Invoke(m);
            return;
        }
        bool first = m.Fragment == 3;
        _open.TryGetValue(m.Capcode, out Partial? open);
        if (first && open != null)
        {
            // A new page started before the old one finished.
            _open.Remove(m.Capcode);
            Finish(open, complete: false);
            open = null;
        }
        if (first && !m.MoreFollows)
        {
            MessageReady?.Invoke(Clean(m, m.Text, m.HasErrors, m.CorrectedBits, 1, complete: true, m.RepairedWords));
            return;
        }
        if (open == null)
        {
            open = new Partial { First = m };
            if (!first)
            {
                open.Text.Append("[...] ");
                open.Errors = true;
            }
            _open[m.Capcode] = open;
        }
        open.Text.Append(m.Text);
        open.Errors |= m.HasErrors;
        open.Bits += m.CorrectedBits;
        open.Repaired += m.RepairedWords;
        open.Parts++;
        open.LastSeconds = nowSeconds;
        if (!m.MoreFollows)
        {
            _open.Remove(m.Capcode);
            Finish(open, complete: true);
        }
    }

    public void Flush()
    {
        foreach (Partial p in _open.Values.ToList())
        {
            Finish(p, complete: false);
        }
        _open.Clear();
    }

    public void Poll(double now) => Expire(now);

    private void Expire(double now)
    {
        if (_open.Count == 0)
        {
            return;
        }
        foreach (var kv in _open.Where(kv => now - kv.Value.LastSeconds > TimeoutSeconds).ToList())
        {
            _open.Remove(kv.Key);
            Finish(kv.Value, complete: false);
        }
    }

    private void Finish(Partial p, bool complete)
    {
        string text = p.Text.ToString();
        MessageReady?.Invoke(Clean(p.First, complete ? text : text + " [...]", p.Errors, p.Bits, p.Parts, complete, p.Repaired));
    }

    private static PagerMessage Clean(PagerMessage m, string text, bool errors, int bits, int parts, bool complete, int repaired)
    {
        // Pages often begin with a line break; it only wastes the start of the line.
        while (text.StartsWith("<LF>", StringComparison.Ordinal) || text.StartsWith("<CR>", StringComparison.Ordinal))
        {
            text = text.Substring(4);
        }
        string detail = m.Detail;
        if (parts > 1)
        {
            detail += $" ({parts} parts)";
        }
        if (!complete)
        {
            detail += " incomplete";
        }
        return new PagerMessage
        {
            Time = m.Time,
            Protocol = m.Protocol,
            Capcode = m.Capcode,
            Type = m.Type,
            Function = m.Function,
            Text = text.TrimStart(),
            CorrectedBits = bits,
            RepairedWords = repaired,
            HasErrors = errors,
            Detail = detail,
            Fragment = m.Fragment,
            MoreFollows = false,
            LongAddress = m.LongAddress,
            FrequencyHz = m.FrequencyHz
        };
    }
}
