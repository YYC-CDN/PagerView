// Produced by MrBungle
// 2026-12-10

using System.Text.RegularExpressions;

namespace PagerScope.Core;

// Spots network housekeeping pages: test pages, keep-alives and pages a capcode sends on a fixed timer.
public sealed class Housekeeping
{
    // Whole-message patterns (case and punctuation ignored). Kept short and literal so real
    // messages that merely mention a test are not caught.
    private static readonly Regex TestText = new(
        @"^(this is (a|an) )?(test|testing|test page|test message|test msg|page test|pager test|system test|network test|" +
        @"tst|keep ?alive|keepalive msg|ka|heart ?beat|hb|ping|ack|alive|status ok|ok|link test|loop ?back test|daily test|weekly test)" +
        @"( page| message| msg)?( please ignore| ignore| disregard| please disregard)?( \d{1,6})?$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private readonly Dictionary<(long, string), List<DateTime>> _seen = new();

    public static bool LooksLikeTest(string text)
    {
        string t = Normalise(text);
        return t.Length > 0 && t.Length <= 60 && TestText.IsMatch(t);
    }

    // True when this capcode has sent this same text at least three times on a steady timer
    // (gaps within 15% of each other, at least 20 s apart). Call once per received page.
    public bool IsTimedRepeat(PagerMessage m)
    {
        string text = Normalise(m.Text);
        var key = (m.Capcode, text);
        if (!_seen.TryGetValue(key, out List<DateTime>? times))
        {
            // Prune BEFORE adding the new, still empty list (0.10.9, MrBungle 2026-12-19): pruning after it read
            // times[^1] of an empty list, so once 20000 capcode+text pairs were seen every new page threw, the
            // page was lost and errors.txt grew by megabytes.
            if (_seen.Count >= 20000)
            {
                Prune(m.Time);
            }
            times = new List<DateTime>();
            _seen[key] = times;
        }
        times.Add(m.Time);
        if (times.Count > 6)
        {
            times.RemoveAt(0);
        }
        if (times.Count < 3)
        {
            return false;
        }
        double g1 = (times[^1] - times[^2]).TotalSeconds;
        double g2 = (times[^2] - times[^3]).TotalSeconds;
        if (g1 < 20 || g2 < 20)
        {
            return false;
        }
        return Math.Abs(g1 - g2) <= 0.15 * Math.Max(g1, g2);
    }

    private void Prune(DateTime now)
    {
        foreach (var k in _seen.Where(p => p.Value.Count == 0 || now - p.Value[^1] > TimeSpan.FromHours(6)).Select(p => p.Key).ToList())
        {
            _seen.Remove(k);
        }
        // Still too many (a very busy 6 hours): keep the most recent half.
        if (_seen.Count >= 20000)
        {
            foreach (var k in _seen.OrderBy(p => p.Value[^1]).Take(_seen.Count / 2).Select(p => p.Key).ToList())
            {
                _seen.Remove(k);
            }
        }
    }

    private static string Normalise(string text)
    {
        var chars = new List<char>(text.Length);
        bool space = false;
        foreach (char c in text)
        {
            if (char.IsLetterOrDigit(c))
            {
                chars.Add(char.ToLowerInvariant(c));
                space = false;
            }
            else if (!space && chars.Count > 0)
            {
                chars.Add(' ');
                space = true;
            }
        }
        return new string(chars.ToArray()).TrimEnd();
    }
}
