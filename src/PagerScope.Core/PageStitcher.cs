// Produced by MrBungle
// 2026-12-27

using System.Text;

namespace PagerScope.Core;

// One page as the daily log holds it, with the rule label that was written beside it.
public sealed class LoggedPage
{
    public required PagerMessage Message { get; init; }
    public string Label { get; init; } = "";
}

// Rejoins pages in the daily logs that are stored as separate rows: an incomplete head and the
// "[...]"-prefixed parts that arrived later. New-format rows carry a PageId and are replaced by their
// newest row; older rows have no page id and are rejoined here from the markers. This is for pages
// already in the history (and a part that arrived after PagerView was restarted); the live
// FragmentJoiner keeps new pages together.
//
// A gap up to shortGapSeconds is always bridged. A longer gap (up to longGapSeconds) is only bridged
// when the head, the new part or the joined page matches a rule. The App passes that test, so ordinary
// garbled pages are not guessed together. (MrBungle, 2026-12-27.)
public static class PageStitcher
{
    public const double DefaultShortGapSeconds = 90;
    public const double DefaultLongGapSeconds = 7200;

    private readonly record struct Key(string Protocol, string Capcode, long FrequencyBits);

    private sealed class Partial
    {
        public required PagerMessage First;
        public string Label = "";
        public readonly StringBuilder Text = new();
        public bool Errors;
        public int Parts;
        public bool Headless;
        public double LastSeconds;
        public long Order;
    }

    public static List<LoggedPage> Stitch(IReadOnlyList<LoggedPage> rows, double shortGapSeconds = DefaultShortGapSeconds,
        double longGapSeconds = DefaultLongGapSeconds, Func<PagerMessage, bool>? important = null)
    {
        // New rows (PageId > 0) are revisions of one page; the last one read is the current one. Keep the
        // position of the first row so a page stays at its start time.
        var dedup = new List<(LoggedPage Page, long Order)>();
        var byId = new Dictionary<long, int>();
        long seq = 0;
        foreach (LoggedPage row in rows)
        {
            PagerMessage m = row.Message;
            if (m.PageId > 0)
            {
                if (byId.TryGetValue(m.PageId, out int at))
                {
                    dedup[at] = (row, dedup[at].Order);
                }
                else
                {
                    byId[m.PageId] = dedup.Count;
                    dedup.Add((row, seq));
                }
            }
            else
            {
                dedup.Add((row, seq));
            }
            seq++;
        }
        dedup.Sort((a, b) =>
        {
            int c = a.Page.Message.Time.CompareTo(b.Page.Message.Time);
            return c != 0 ? c : a.Order.CompareTo(b.Order);
        });

        var open = new Dictionary<Key, List<Partial>>();
        var output = new List<(LoggedPage Page, long Order)>();
        foreach ((LoggedPage row, long order) in dedup)
        {
            PagerMessage m = row.Message;
            if (m.PageId > 0 || m.Type != PageType.Alpha || !m.Protocol.Contains("FLEX", StringComparison.OrdinalIgnoreCase))
            {
                output.Add((row, order));
                continue;
            }
            bool cont = IsContinuation(m);
            bool head = !cont && IsIncomplete(m);
            if (!head && !cont)
            {
                output.Add((row, order));
                continue;
            }
            Key key = KeyOf(m);
            double now = m.Time.Ticks / (double)TimeSpan.TicksPerSecond;
            if (head)
            {
                var p = new Partial
                {
                    First = m,
                    Label = row.Label,
                    Errors = m.HasErrors,
                    Parts = 1,
                    Headless = false,
                    LastSeconds = now,
                    Order = order,
                };
                p.Text.Append(StripIncompleteMarker(m.Text));
                Add(open, key, p);
                continue;
            }

            // A continuation or a tail, starting with [...].
            open.TryGetValue(key, out List<Partial>? list);
            if (list != null)
            {
                list.RemoveAll(p => now - p.LastSeconds > longGapSeconds);
                if (list.Count == 0)
                {
                    open.Remove(key);
                    list = null;
                }
            }
            Partial? target = null;
            int eligible = 0;
            if (list != null)
            {
                foreach (Partial p in list)
                {
                    double gap = now - p.LastSeconds;
                    if (gap > longGapSeconds)
                    {
                        continue;
                    }
                    if (gap > shortGapSeconds && !IsImportant(p, m, important))
                    {
                        continue;
                    }
                    eligible++;
                    target = p;
                    if (eligible > 1)
                    {
                        break;
                    }
                }
            }
            if (eligible != 1)
            {
                // Ambiguous (two unfinished pages for the same capcode): do not guess which one this is.
                target = null;
            }
            if (target == null)
            {
                if (IsIncomplete(m))
                {
                    // Head was missed but this middle part says more follows: keep it to join the later parts.
                    var p = new Partial
                    {
                        First = m,
                        Label = row.Label,
                        Errors = m.HasErrors,
                        Parts = 1,
                        Headless = true,
                        LastSeconds = now,
                        Order = order,
                    };
                    p.Text.Append(ContinuationText(m.Text));
                    Add(open, key, p);
                }
                else
                {
                    output.Add((row, order));
                }
                continue;
            }

            // Remove the chosen partial. It stays removed if this part finishes the page.
            list!.Remove(target);
            if (list.Count == 0)
            {
                open.Remove(key);
            }
            target.Text.Append(ContinuationText(m.Text));
            target.Parts++;
            target.Errors |= m.HasErrors;
            target.LastSeconds = now;
            if (target.Label.Length == 0)
            {
                target.Label = row.Label;
            }
            if (!IsIncomplete(m))
            {
                output.Add((new LoggedPage { Message = Build(target, complete: true), Label = target.Label }, target.Order));
            }
            else
            {
                Add(open, key, target);
            }
        }

        // Still open at the end: leave them as they were, marked incomplete.
        foreach (List<Partial> list in open.Values)
        {
            foreach (Partial p in list)
            {
                output.Add((new LoggedPage { Message = Build(p, complete: false), Label = p.Label }, p.Order));
            }
        }

        output.Sort((a, b) =>
        {
            int c = a.Page.Message.Time.CompareTo(b.Page.Message.Time);
            return c != 0 ? c : a.Order.CompareTo(b.Order);
        });
        return output.Select(x => x.Page).ToList();
    }

    private static Key KeyOf(PagerMessage m) =>
        new(m.Protocol, m.CapcodeText, BitConverter.DoubleToInt64Bits(m.FrequencyHz));

    private static bool IsIncomplete(PagerMessage m) =>
        m.Detail.Contains("incomplete", StringComparison.OrdinalIgnoreCase) ||
        m.Text.TrimEnd().EndsWith("[...]", StringComparison.Ordinal);

    private static bool IsContinuation(PagerMessage m) => m.Text.StartsWith("[...]", StringComparison.Ordinal);

    private static string StripIncompleteMarker(string text)
    {
        string t = text.TrimEnd();
        if (!t.EndsWith("[...]", StringComparison.Ordinal))
        {
            return text;
        }
        t = t[..^5];
        if (t.EndsWith(" ", StringComparison.Ordinal))
        {
            t = t[..^1];
        }
        return t;
    }

    private static string ContinuationText(string text)
    {
        if (text.StartsWith("[...] ", StringComparison.Ordinal))
        {
            text = text.Substring(6);
        }
        else if (text.StartsWith("[...]", StringComparison.Ordinal))
        {
            text = text.Substring(5);
        }
        return StripIncompleteMarker(text);
    }

    // Drop the notes FragmentJoiner adds ("(2 parts)", " incomplete") so the joined row does not keep
    // saying it is incomplete after it has been completed by PageStitcher.
    private static string CleanDetail(string detail)
    {
        while (true)
        {
            if (detail.EndsWith(" incomplete", StringComparison.OrdinalIgnoreCase))
            {
                detail = detail[..^11];
                continue;
            }
            int at = detail.LastIndexOf(" (", StringComparison.Ordinal);
            if (at >= 0 && detail.EndsWith(" parts)", StringComparison.Ordinal)
                && detail[(at + 2)..^7].All(char.IsDigit))
            {
                detail = detail[..at];
                continue;
            }
            return detail;
        }
    }

    private static void Add(Dictionary<Key, List<Partial>> open, Key key, Partial p)
    {
        if (!open.TryGetValue(key, out List<Partial>? list))
        {
            list = new List<Partial>();
            open[key] = list;
        }
        list.Add(p);
    }

    // Would the page after adding this part (or the head/part on its own) be one the rules care about?
    private static bool IsImportant(Partial p, PagerMessage next, Func<PagerMessage, bool>? important)
    {
        if (important == null)
        {
            return false;
        }
        if (important(p.First) || important(next))
        {
            return true;
        }
        int length = p.Text.Length;
        try
        {
            p.Text.Append(ContinuationText(next.Text));
            PagerMessage candidate = Build(p, complete: !IsIncomplete(next), parts: p.Parts + 1, errors: p.Errors || next.HasErrors);
            return important(candidate);
        }
        finally
        {
            p.Text.Length = length;
        }
    }

    private static PagerMessage Build(Partial p, bool complete, int? parts = null, bool? errors = null)
    {
        string raw = p.Text.ToString();
        string text = (p.Headless ? "[...] " : "") + raw;
        if (!complete)
        {
            text += " [...]";
        }
        while (text.StartsWith("<LF>", StringComparison.Ordinal) || text.StartsWith("<CR>", StringComparison.Ordinal))
        {
            text = text.Substring(4);
        }
        text = text.TrimStart();
        int n = parts ?? p.Parts;
        string detail = CleanDetail(p.First.Detail);
        if (n > 1)
        {
            detail += $" ({n} parts)";
        }
        if (!complete)
        {
            detail += " incomplete";
        }
        return new PagerMessage
        {
            Time = p.First.Time,
            Protocol = p.First.Protocol,
            Capcode = p.First.Capcode,
            Type = p.First.Type,
            Function = p.First.Function,
            Text = text,
            CorrectedBits = p.First.CorrectedBits,
            RepairedWords = p.First.RepairedWords,
            HasErrors = errors ?? p.Errors,
            Detail = detail,
            Fragment = p.First.Fragment,
            MoreFollows = false,
            LongAddress = p.First.LongAddress,
            FrequencyHz = p.First.FrequencyHz,
            PageId = 0,
        };
    }
}
