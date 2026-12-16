// Produced by MrBungle
// 2026-12-10

using System.Globalization;
using System.Text;

namespace PagerScope.Core;

public enum FilterKind
{
    Capcode = 1,
    Text = 3
}

// One filter rule, stored in the same line format PDW uses in filters.ini:
// type,"capcode","label","text",reject,f5,f6,f7,f8,"f9"[,hits,dd-mm-yy,hh:mm:ss]
// Fields f5..f9 are kept exactly as read so a file written back still works in PDW.
// f7 is used as the label colour index when it is not 0 (an interpretation, not a documented fact).
public sealed class FilterRule
{
    public FilterKind Kind { get; set; } = FilterKind.Capcode;
    public string Capcode { get; set; } = "";
    public string Label { get; set; } = "";
    public string Text { get; set; } = "";
    public bool Reject { get; set; }

    // PDW "Monitor only": the page stays in the upper (monitor) list, with the label, instead of going to the filter pane.
    public bool MonitorOnly { get; set; }
    public string[] Extra { get; set; } = { "0", "0", "0", "0", "" };
    public int Hits { get; set; }
    public DateTime? LastHit { get; set; }

    // Hits per "|" alternative (0.10.8, MrBungle 2026-12-15): "Wifey | babe" counts Wifey and babe separately, so the
    // combined Hits number doesn't hide which word does the work. Kept in a side file (see FilterSet.WordHitsPath)
    // so filters.ini stays exactly PDW's format. Key = the alternative, trimmed, lower case.
    public Dictionary<string, int> WordHits { get; } = new(StringComparer.OrdinalIgnoreCase);

    // The rule's "|" alternatives, trimmed, empty ones dropped. One entry for a rule without "|".
    public IReadOnlyList<string> Alternatives =>
        Text.Split('|').Select(a => a.Trim()).Where(a => a.Length > 0).ToList();

    // "Wifey 66 · babe 2" for a "|" rule, else "".
    public string WordHitsText =>
        Text.Contains('|') ? string.Join(" · ", Alternatives.Select(a => a + " " + (WordHits.TryGetValue(a, out int n) ? n : 0))) : "";

    // Counts a hit on every alternative that matches this page.
    internal void CountWordHits(string pageText)
    {
        if (!Text.Contains('|'))
        {
            return;
        }
        string page = ForMatching(pageText);
        foreach (string a in Alternatives)
        {
            if (AlternativeMatches(a, page))
            {
                WordHits[a] = WordHits.TryGetValue(a, out int n) && n < int.MaxValue ? n + 1 : Math.Max(1, n);
            }
        }
    }

    public int ColourIndex
    {
        get => Extra.Length > 2 && int.TryParse(Extra[2], out int c) ? c : 0;
        set
        {
            if (Extra.Length < 5)
            {
                string[] grown = { "0", "0", "0", "0", "" };
                Array.Copy(Extra, grown, Extra.Length);
                Extra = grown;
            }
            Extra[2] = Math.Clamp(value, 0, 16).ToString(CultureInfo.InvariantCulture);
        }
    }

    // PDW's "Match exact message" box: bit 16 of field f8 (PDW source, FILTERS.INI notes). The whole page must equal the text.
    public bool MatchExact
    {
        get => Extra.Length > 3 && int.TryParse(Extra[3], out int f) && (f & 16) != 0;
        set
        {
            if (Extra.Length < 5)
            {
                string[] grown = { "0", "0", "0", "0", "" };
                Array.Copy(Extra, grown, Extra.Length);
                Extra = grown;
            }
            int f = Extra.Length > 3 && int.TryParse(Extra[3], out int v) ? v : 0;
            f = value ? f | 16 : f & ~16;
            Extra[3] = f.ToString(CultureInfo.InvariantCulture);
        }
    }

    // PDW's "SMTP" box (bit 8 of field f8): send an email when this rule matches.
    public bool Notify
    {
        get => Extra.Length > 3 && int.TryParse(Extra[3], out int f) && (f & 8) != 0;
        set
        {
            if (Extra.Length < 5)
            {
                string[] grown = { "0", "0", "0", "0", "" };
                Array.Copy(Extra, grown, Extra.Length);
                Extra = grown;
            }
            int f = Extra.Length > 3 && int.TryParse(Extra[3], out int v) ? v : 0;
            f = value ? f | 8 : f & ~8;
            Extra[3] = f.ToString(CultureInfo.InvariantCulture);
        }
    }

    // Same order as PDW: a capcode rule must match the capcode, and also its text when it has one.
    // A text rule matches the text only. Text: exact (whole page), "^" = page starts with, else anywhere.
    public bool Matches(PagerMessage m)
    {
        if (Kind == FilterKind.Capcode)
        {
            // PDW: a 7-digit rule only matches short addresses, a 9-digit rule only long ones.
            string pattern = Capcode.Trim();
            if ((pattern.Length == 7 || pattern.Length == 9) && pattern.Length != m.CapcodeText.Length)
            {
                return false;
            }
            if (!CapcodeMatches(pattern, m.Capcode))
            {
                return false;
            }
            return Text.Trim().Length == 0 || TextRuleMatches(m.Text);
        }
        return TextRuleMatches(m.Text);
    }

    private bool TextRuleMatches(string pageText)
    {
        string page = ForMatching(pageText);
        // '|' = OR (0.10.8, MrBungle 2026-12-15): "mom | dad" matches either. Each side is a full rule text of its
        // own, so & and ^ work inside it ("grandpa & hospital | grandma & hospital"). PDW reads '|' as plain text.
        if (Text.Contains('|'))
        {
            foreach (string alt in Text.Split('|'))
            {
                string a = alt.Trim();
                if (a.Length > 0 && AlternativeMatches(a, page))
                {
                    return true;
                }
            }
            return false;
        }
        return AlternativeMatches(Text, page);
    }

    private bool AlternativeMatches(string text, string page)
    {
        if (MatchExact)
        {
            return string.Equals(CollapseSpaces(text).Trim(), page.Trim(), StringComparison.OrdinalIgnoreCase);
        }
        if (text.StartsWith('^') && text.Length > 1)
        {
            return page.TrimStart().StartsWith(CollapseSpaces(text.Substring(1)), StringComparison.OrdinalIgnoreCase);
        }
        return TextMatches(text, page);
    }

    // Line breaks are kept in the page text as <LF>/<CR>; PDW-style rules expect plain spaces there.
    private static string ForMatching(string text)
    {
        return CollapseSpaces(text.Replace("<CR><LF>", " ").Replace("<LF>", " ").Replace("<CR>", " "));
    }

    // Runs of spaces/tabs count as one space, in rules and pages alike, so "SPAM ALERT 2" also catches "SPAM  ALERT 2".
    private static string CollapseSpaces(string s)
    {
        return System.Text.RegularExpressions.Regex.Replace(s, @"[ \t\u00A0]+", " ");
    }

    // '?' matches any digit. The pattern is compared against the capcode padded with zeros to the pattern's length,
    // so "0007630" and "7630" both match capcode 7630.
    public static bool CapcodeMatches(string pattern, long capcode)
    {
        pattern = pattern.Trim();
        if (pattern.Length == 0)
        {
            return false;
        }
        string digits = capcode.ToString(CultureInfo.InvariantCulture);
        if (digits.Length > pattern.Length)
        {
            string trimmed = pattern.TrimStart('0');
            if (trimmed.Length == 0 || digits.Length > trimmed.Length)
            {
                return false;
            }
            pattern = trimmed;
        }
        digits = digits.PadLeft(pattern.Length, '0');
        for (int i = 0; i < pattern.Length; i++)
        {
            if (pattern[i] != '?' && pattern[i] != digits[i])
            {
                return false;
            }
        }
        return true;
    }

    // Case-insensitive "contains". Several strings joined with '&' must all be present.
    // '?' matches any single character.
    public static bool TextMatches(string pattern, string text)
    {
        if (string.IsNullOrEmpty(pattern))
        {
            return false;
        }
        pattern = CollapseSpaces(pattern);
        // As in PDW, the parts joined with & must all appear, in that order.
        int from = 0;
        foreach (string part in pattern.Split('&'))
        {
            if (part.Length == 0)
            {
                continue;
            }
            int at = IndexOfWildcard(text, part, from);
            if (at < 0)
            {
                return false;
            }
            from = at + part.Length;
        }
        return true;
    }

    private static int IndexOfWildcard(string text, string part, int from)
    {
        if (!part.Contains('?'))
        {
            return text.IndexOf(part, from, StringComparison.OrdinalIgnoreCase);
        }
        for (int start = from; start + part.Length <= text.Length; start++)
        {
            bool ok = true;
            for (int i = 0; i < part.Length; i++)
            {
                if (part[i] != '?' && char.ToUpperInvariant(part[i]) != char.ToUpperInvariant(text[start + i]))
                {
                    ok = false;
                    break;
                }
            }
            if (ok)
            {
                return start;
            }
        }
        return -1;
    }
}

public sealed class FilterResult
{
    public static readonly FilterResult None = new(null, null);

    public FilterResult(FilterRule? reject, FilterRule? favorite)
    {
        RejectRule = reject;
        FavoriteRule = favorite;
    }

    public FilterRule? RejectRule { get; }
    public FilterRule? FavoriteRule { get; }
    public bool Rejected => RejectRule != null;
    public bool Favorite => FavoriteRule != null;
    public string Label => FavoriteRule?.Label ?? "";
}

public sealed class FilterSet
{
    public List<FilterRule> Rules { get; } = new();

    // A favorite rule wins over an ignore rule, so a page you asked to see is never hidden by a broad
    // ignore rule. The first favorite with a label gives the label.
    // Exactly like PDW: the FIRST rule in the list that matches decides. An ignore rule drops the page;
    // any other rule shows it in the favorites pane (or, for "monitor only", in the upper list with its label).
    public FilterResult Evaluate(PagerMessage m, bool useIgnoreRules = true, bool countHit = true)
    {
        foreach (FilterRule r in Rules)
        {
            if ((r.Reject && !useIgnoreRules) || !r.Matches(m))
            {
                continue;
            }
            if (countHit)
            {
                Hit(r, m.Time);
                r.CountWordHits(m.Text);
            }
            return r.Reject ? new FilterResult(r, null) : new FilterResult(null, r);
        }
        return FilterResult.None;
    }

    private static void Hit(FilterRule r, DateTime when)
    {
        if (r.Hits < int.MaxValue)
        {
            r.Hits++;
        }
        r.LastHit = when;
    }

    public static FilterSet Load(string path)
    {
        var set = new FilterSet();
        foreach (string line in File.ReadAllLines(path, Encoding.Latin1))
        {
            List<string>? f = SplitCsv(line);
            if (f == null || f.Count < 5 || !int.TryParse(f[0], out int type))
            {
                continue;
            }
            if (type != (int)FilterKind.Capcode && type != (int)FilterKind.Text)
            {
                continue;
            }
            var rule = new FilterRule
            {
                Kind = (FilterKind)type,
                Capcode = f[1],
                Label = f[2],
                Text = f[3],
                Reject = int.TryParse(f[4].Trim(), out int rj) && (rj & 1) != 0,
                MonitorOnly = (rj & 2) != 0
            };
            var extra = new string[5];
            for (int i = 0; i < 5; i++)
            {
                extra[i] = 5 + i < f.Count ? f[5 + i] : (i == 4 ? "" : "0");
            }
            rule.Extra = extra;
            if (f.Count >= 13 && int.TryParse(f[10], out int hits))
            {
                rule.Hits = hits;
                if (DateTime.TryParseExact(f[11] + " " + f[12], "dd-MM-yy HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime last))
                {
                    rule.LastHit = last;
                }
            }
            set.Rules.Add(rule);
        }
        LoadWordHits(set, path);
        return set;
    }

    // filters.ini -> filters-wordhits.txt in the same folder. Lines: rule text<TAB>alternative<TAB>hits.
    public static string WordHitsPath(string path) =>
        Path.Combine(Path.GetDirectoryName(path) ?? "", Path.GetFileNameWithoutExtension(path) + "-wordhits.txt");

    private static void LoadWordHits(FilterSet set, string path)
    {
        try
        {
            string file = WordHitsPath(path);
            if (!File.Exists(file))
            {
                return;
            }
            foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
            {
                string[] f = line.Split('\t');
                if (f.Length != 3 || !int.TryParse(f[2], out int n))
                {
                    continue;
                }
                foreach (FilterRule r in set.Rules)
                {
                    if (r.Text == f[0] && r.Alternatives.Contains(f[1], StringComparer.OrdinalIgnoreCase))
                    {
                        r.WordHits[f[1]] = n;
                    }
                }
            }
        }
        catch (IOException)
        {
        }
    }

    private void SaveWordHits(string path)
    {
        var sb = new StringBuilder();
        foreach (FilterRule r in Rules)
        {
            if (!r.Text.Contains('|'))
            {
                continue;
            }
            foreach (string a in r.Alternatives)
            {
                if (r.WordHits.TryGetValue(a, out int n) && n > 0)
                {
                    sb.Append(r.Text.Replace('\t', ' ')).Append('\t').Append(a).Append('\t').Append(n).Append("\r\n");
                }
            }
        }
        string file = WordHitsPath(path);
        try
        {
            if (sb.Length == 0)
            {
                if (File.Exists(file))
                {
                    File.Delete(file);
                }
                return;
            }
            File.WriteAllText(file, sb.ToString(), Encoding.UTF8);
        }
        catch (IOException)
        {
        }
    }

    public void Save(string path)
    {
        var sb = new StringBuilder();
        sb.Append("[Filter]\r\n\r\nFilterCount=").Append(Rules.Count).Append("\r\n\r\n");
        foreach (FilterRule r in Rules)
        {
            sb.Append((int)r.Kind).Append(',')
              .Append(Quote(r.Capcode)).Append(',')
              .Append(Quote(r.Label)).Append(',')
              .Append(Quote(r.Text)).Append(',')
              .Append((r.Reject ? 1 : 0) + (r.MonitorOnly ? 2 : 0));
            for (int i = 0; i < 4; i++)
            {
                sb.Append(',').Append(r.Extra.Length > i ? r.Extra[i] : "0");
            }
            sb.Append(',').Append(Quote(r.Extra.Length > 4 ? r.Extra[4] : ""));
            if (r.Hits > 0 && r.LastHit is DateTime t)
            {
                sb.Append(',').Append(r.Hits).Append(',').Append(t.ToString("dd-MM-yy", CultureInfo.InvariantCulture)).Append(',').Append(t.ToString("HH:mm:ss", CultureInfo.InvariantCulture));
            }
            sb.Append("\r\n");
        }
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }
        string temp = path + ".tmp";
        File.WriteAllText(temp, sb.ToString(), Encoding.Latin1);
        File.Move(temp, path, true);
        SaveWordHits(path);
    }

    private static string Quote(string s)
    {
        return "\"" + s.Replace("\"", "'") + "\"";
    }

    // Splits a line of comma-separated fields where text fields are in double quotes.
    private static List<string>? SplitCsv(string line)
    {
        line = line.Trim();
        if (line.Length == 0 || line.StartsWith('[') || line.Contains('=') && !line.Contains('"'))
        {
            return null;
        }
        var fields = new List<string>();
        var current = new StringBuilder();
        bool quoted = false;
        foreach (char c in line)
        {
            if (c == '"')
            {
                quoted = !quoted;
            }
            else if (c == ',' && !quoted)
            {
                fields.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(c);
            }
        }
        fields.Add(current.ToString());
        return fields;
    }
}
