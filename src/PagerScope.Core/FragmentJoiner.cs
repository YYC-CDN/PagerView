// Produced by MrBungle
// 2026-12-10

using System.Text;

namespace PagerScope.Core;

// FLEX sends a long alphanumeric page in fragments, one per frame: the first carries fragment number 3,
// later ones 0, 1, 2, 0..., and every fragment but the last says "more follows". PDW shows the joined page;
// this does the same.
//
// A page that is still incomplete after TimeoutSeconds is shown with [...], but it is not forgotten. It is
// kept for LateSeconds: a late continuation is appended to the same page and sent again with the same
// PageId and IsUpdate set, so the live list can replace the incomplete row and judge the rules again on
// the whole text. A tail 31m40s after its head was seen in the 2026-12-27 log (MrBungle, 2026-12-27).
public sealed class FragmentJoiner
{
    private sealed class Partial
    {
        public long Id;
        public required PagerMessage First;
        public readonly StringBuilder Text = new();
        public bool Errors;
        public int Bits;
        public int Repaired;
        public int Parts;
        public bool Headless;         // started with a later fragment (0/1/2); the text starts with [...]
        public bool Previewed;        // an incomplete version with this Id has been sent
        public int NextFragment = -1; // expected next fragment number (0..2); -1 when nothing more is expected
        public double LastSeconds;
    }

    private readonly Dictionary<long, Partial> _open = new();
    private readonly Dictionary<long, List<Partial>> _dormant = new();
    private long _nextId = DateTime.UtcNow.Ticks;

    // How long to wait for the next fragment before showing the page incomplete. FLEX frames are 1.875 s
    // apart, but a pager only wakes for some of them, so the carrier often sends the rest of a long page
    // about 60 s later. With the old 30 s wait, a week of logs had 55 pages split in two that way; 75 s
    // joins nearly all of those (MrBungle, 2026-12-23).
    public double TimeoutSeconds { get; set; } = 75;

    // How long an already-shown incomplete page stays eligible for a late tail.
    public double LateSeconds { get; set; } = 7200;

    public event Action<PagerMessage>? MessageReady;

    // nowSeconds: stream time, used only for the two windows above.
    public void Add(PagerMessage m, double nowSeconds)
    {
        Expire(nowSeconds);
        if (m.Type != PageType.Alpha || m.Fragment < 0)
        {
            MessageReady?.Invoke(m);
            return;
        }
        if (m.Fragment == 3)
        {
            AddFirst(m, nowSeconds);
        }
        else
        {
            AddContinuation(m, nowSeconds);
        }
    }

    private void AddFirst(PagerMessage m, double nowSeconds)
    {
        if (_open.Remove(m.Capcode, out Partial? old))
        {
            // A new page started before the old one finished. Show the old one incomplete, but keep it
            // in case its tail still comes later.
            Retire(old, nowSeconds);
        }
        Partial p = NewPartial(m, nowSeconds, headless: false);
        if (!m.MoreFollows)
        {
            MessageReady?.Invoke(Build(p, complete: true, update: false));
            return;
        }
        p.NextFragment = 0;
        _open[m.Capcode] = p;
    }

    private void AddContinuation(PagerMessage m, double nowSeconds)
    {
        _open.TryGetValue(m.Capcode, out Partial? active);
        Partial? target = null;

        if (active != null && (active.NextFragment < 0 || active.NextFragment == m.Fragment))
        {
            target = active;
        }
        else
        {
            target = FindDormant(m.Capcode, m.Fragment, nowSeconds);
            if (target == null)
            {
                if (active != null)
                {
                    // Keep the old tolerant behaviour if the numbering is not what we expect.
                    target = active;
                }
                else if (GetDormant(m.Capcode, nowSeconds) is { Count: 1 } list)
                {
                    target = list[0];
                }
            }
        }

        if (target == null)
        {
            // No earlier part: either a whole page whose head was missed (no more follows), or the start
            // of a page whose head was missed. Keep the [...] the log and the list have always shown.
            Partial p = NewPartial(m, nowSeconds, headless: true);
            if (!m.MoreFollows)
            {
                MessageReady?.Invoke(Build(p, complete: true, update: false));
                return;
            }
            p.NextFragment = NextOf(m.Fragment);
            _open[m.Capcode] = p;
            return;
        }

        bool wasPreviewed = target.Previewed;
        if (ReferenceEquals(target, active))
        {
            _open.Remove(m.Capcode);
        }
        else
        {
            RemoveDormant(m.Capcode, target);
        }

        target.Text.Append(m.Text);
        target.Parts++;
        target.Errors |= m.HasErrors;
        target.Bits += m.CorrectedBits;
        target.Repaired += m.RepairedWords;
        target.LastSeconds = nowSeconds;

        if (!m.MoreFollows)
        {
            target.NextFragment = -1;
            MessageReady?.Invoke(Build(target, complete: true, update: wasPreviewed));
            return;
        }

        target.NextFragment = NextOf(m.Fragment);
        if (wasPreviewed)
        {
            // Show the longer text straight away. It is still incomplete and can be completed later.
            MessageReady?.Invoke(Build(target, complete: false, update: true));
            AddDormant(target);
        }
        else
        {
            _open[m.Capcode] = target;
        }
    }

    private Partial NewPartial(PagerMessage m, double nowSeconds, bool headless)
    {
        var p = new Partial
        {
            Id = ++_nextId,
            First = m,
            Headless = headless,
            Errors = m.HasErrors,
            Bits = m.CorrectedBits,
            Repaired = m.RepairedWords,
            Parts = 1,
            LastSeconds = nowSeconds,
        };
        p.Text.Append(m.Text);
        return p;
    }

    // After fragment 3 comes 0, then 1, then 2, then 0 again.
    private static int NextOf(int fragment) => fragment >= 2 || fragment < 0 ? 0 : fragment + 1;

    public void Flush()
    {
        foreach (Partial p in _open.Values.ToList())
        {
            if (!p.Previewed)
            {
                MessageReady?.Invoke(Build(p, complete: false, update: false));
            }
        }
        _open.Clear();
        _dormant.Clear();
    }

    public void Poll(double now) => Expire(now);

    private void Expire(double now)
    {
        if (_open.Count > 0)
        {
            foreach (var kv in _open.Where(kv => now - kv.Value.LastSeconds > TimeoutSeconds).ToList())
            {
                _open.Remove(kv.Key);
                Retire(kv.Value, now);
            }
        }
        if (_dormant.Count == 0)
        {
            return;
        }
        foreach (long cap in _dormant.Keys.ToList())
        {
            List<Partial> list = _dormant[cap];
            list.RemoveAll(p => now - p.LastSeconds > LateSeconds);
            if (list.Count == 0)
            {
                _dormant.Remove(cap);
            }
        }
    }

    // Shows an active partial incomplete and keeps it for a late continuation.
    private void Retire(Partial p, double now)
    {
        if (!p.Previewed)
        {
            p.Previewed = true;
            MessageReady?.Invoke(Build(p, complete: false, update: false));
        }
        p.LastSeconds = now;
        AddDormant(p);
    }

    private void AddDormant(Partial p)
    {
        if (!_dormant.TryGetValue(p.First.Capcode, out List<Partial>? list))
        {
            list = new List<Partial>();
            _dormant[p.First.Capcode] = list;
        }
        if (!list.Contains(p))
        {
            list.Add(p);
        }
    }

    private void RemoveDormant(long capcode, Partial p)
    {
        if (_dormant.TryGetValue(capcode, out List<Partial>? list))
        {
            list.Remove(p);
            if (list.Count == 0)
            {
                _dormant.Remove(capcode);
            }
        }
    }

    private Partial? FindDormant(long capcode, int fragment, double now)
    {
        List<Partial>? list = GetDormant(capcode, now);
        if (list == null)
        {
            return null;
        }
        return list.Where(p => p.NextFragment == fragment).OrderByDescending(p => p.LastSeconds).FirstOrDefault();
    }

    private List<Partial>? GetDormant(long capcode, double now)
    {
        if (!_dormant.TryGetValue(capcode, out List<Partial>? list))
        {
            return null;
        }
        list.RemoveAll(p => now - p.LastSeconds > LateSeconds);
        if (list.Count == 0)
        {
            _dormant.Remove(capcode);
            return null;
        }
        return list;
    }

    private static PagerMessage Build(Partial p, bool complete, bool update)
    {
        string raw = p.Text.ToString();
        string text = (p.Headless ? "[...] " : "") + raw;
        if (!complete)
        {
            text += " [...]";
        }
        // Same clean-up as before: leading line breaks and spaces are not text.
        while (text.StartsWith("<LF>", StringComparison.Ordinal) || text.StartsWith("<CR>", StringComparison.Ordinal))
        {
            text = text.Substring(4);
        }
        text = text.TrimStart();

        string detail = p.First.Detail;
        if (p.Parts > 1)
        {
            detail += $" ({p.Parts} parts)";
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
            CorrectedBits = p.Bits,
            RepairedWords = p.Repaired,
            HasErrors = p.Errors,
            Detail = detail,
            Fragment = p.First.Fragment,
            MoreFollows = false,
            LongAddress = p.First.LongAddress,
            FrequencyHz = p.First.FrequencyHz,
            PageId = p.Id,
            IsPreview = !complete,
            IsUpdate = update,
        };
    }
}
