// Produced by MrBungle
// 2026-12-10

namespace PagerScope.Core;

// Decides whether two pages are the same text sent to different pagers, allowing for a few
// characters garbled by weak signal (e.g. "Dept PROBLEM" vs "DeptROBLEM", "CALLER: Brian" vs "CALLE07Pan").
public static class SamePage
{
    public const double MinSimilarity = 0.85;

    public static string Normalize(string text)
    {
        var sb = new System.Text.StringBuilder(text.Length);
        bool space = false;
        foreach (char c in text.Replace("<CR>", " ").Replace("<LF>", " "))
        {
            if (char.IsWhiteSpace(c))
            {
                space = sb.Length > 0;
                continue;
            }
            if (space)
            {
                sb.Append(' ');
                space = false;
            }
            sb.Append(c);
        }
        return sb.ToString();
    }

    public static bool Similar(string a, string b)
    {
        a = Normalize(a);
        b = Normalize(b);
        if (a.Length < 6 || b.Length < 6)
        {
            return false;
        }
        if (string.Equals(a, b, StringComparison.Ordinal))
        {
            return true;
        }
        // Short pages must match exactly: a few changed characters can be a different page.
        if (Math.Min(a.Length, b.Length) < 24)
        {
            return false;
        }
        int longer = Math.Max(a.Length, b.Length);
        int maxEdits = (int)Math.Floor(longer * (1 - MinSimilarity));
        if (Math.Abs(a.Length - b.Length) > maxEdits)
        {
            return false;
        }
        return Distance(a, b, maxEdits) <= maxEdits;
    }

    // Levenshtein distance limited to a band of +/- max; returns max+1 when it is larger.
    public static int Distance(string a, string b, int max)
    {
        int n = a.Length, m = b.Length;
        var prev = new int[m + 1];
        var cur = new int[m + 1];
        for (int j = 0; j <= m; j++)
        {
            prev[j] = j;
        }
        for (int i = 1; i <= n; i++)
        {
            int lo = Math.Max(1, i - max), hi = Math.Min(m, i + max);
            cur[0] = i;
            if (lo > 1)
            {
                cur[lo - 1] = max + 1;
            }
            int rowMin = cur[0];
            for (int j = lo; j <= hi; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                int v = Math.Min(prev[j - 1] + cost, Math.Min(prev[j] + 1, cur[j - 1] + 1));
                cur[j] = v;
                rowMin = Math.Min(rowMin, v);
            }
            if (hi < m)
            {
                cur[hi + 1] = max + 1;
            }
            if (rowMin > max)
            {
                return max + 1;
            }
            (prev, cur) = (cur, prev);
            Array.Fill(cur, max + 1);
        }
        return prev[m];
    }
}
