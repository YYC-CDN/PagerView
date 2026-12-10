// Produced by MrBungle
// 2026-12-10

using System.Globalization;
using System.Net;
using System.Text;
using PagerScope.Core;

namespace PagerScope.App;

// Favorites > Favorites report: reads the daily page logs (pages-yyyy-MM-dd.txt) for a date range,
// picks out every page your CURRENT favorite rules match, and writes one easy-to-read HTML page.
// Using the logs (not just the pages on screen) means "Yesterday" works after a restart too.
public static class FavoritesReport
{
    public sealed class Item
    {
        public DateTime Time;
        public string Capcode = "";
        public string Text = "";
        public double Hz;
        public bool Damaged;
        public string Group = "";
        public int Count = 1;
        public List<string> OtherCapcodes = new();
    }

    public static List<Item> Collect(string folder, DateTime from, DateTime to, FilterSet rules, bool useIgnoreRules, TimeSpan samePage)
    {
        var items = new List<Item>();
        for (DateTime day = from.Date; day <= to.Date; day = day.AddDays(1))
        {
            string path = Path.Combine(folder, "pages-" + day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".txt");
            if (!File.Exists(path))
            {
                continue;
            }
            string[] lines;
            try
            {
                // The log is being written while PagerView runs: open it shared.
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var sr = new StreamReader(fs, Encoding.UTF8);
                lines = sr.ReadToEnd().Split('\n');
            }
            catch (IOException)
            {
                continue;
            }
            foreach (string raw in lines)
            {
                Item? item = Parse(raw.TrimEnd('\r'), rules, useIgnoreRules);
                if (item != null && item.Time >= from && item.Time < to)
                {
                    items.Add(item);
                }
            }
        }
        return Fold(items, samePage);
    }

    private static Item? Parse(string line, FilterSet rules, bool useIgnoreRules)
    {
        string[] f = line.Split('\t');
        if (f.Length < 8 || !DateTime.TryParseExact(f[0], "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime time))
        {
            return null;
        }
        if (!long.TryParse(f[2], NumberStyles.None, CultureInfo.InvariantCulture, out long capcode))
        {
            return null;
        }
        Enum.TryParse(f[3], out PageType type);
        var m = new PagerMessage
        {
            Time = time,
            Protocol = f[1],
            Capcode = capcode,
            LongAddress = f[2].Length >= 9,
            Type = type,
            Detail = f[4],
            HasErrors = f[5] == "ERR",
            Text = f[7],
        };
        FilterResult result = rules.Evaluate(m, useIgnoreRules, countHit: false);
        if (result.FavoriteRule is not FilterRule rule || rule.MonitorOnly)
        {
            return null;
        }
        double.TryParse(f.Length > 8 ? f[8] : "", NumberStyles.Float, CultureInfo.InvariantCulture, out double mhz);
        string group = rule.Label.Trim();
        if (group.Length == 0)
        {
            group = rule.Kind == FilterKind.Capcode
                ? "Capcode " + rule.Capcode + (rule.Text.Trim().Length > 0 ? " + \"" + rule.Text.Trim() + "\"" : "")
                : "Text \"" + rule.Text.Trim() + "\"";
        }
        return new Item { Time = time, Capcode = m.CapcodeText, Text = m.Text, Hz = mhz * 1e6, Damaged = m.HasErrors, Group = group };
    }

    // The same page sent to several pagers (or repeated) within the same-page window becomes one line with a count.
    private static List<Item> Fold(List<Item> items, TimeSpan window)
    {
        var kept = new List<Item>();
        foreach (Item it in items.OrderBy(i => i.Time))
        {
            Item? same = null;
            for (int k = kept.Count - 1; k >= 0 && it.Time - kept[k].Time <= window; k--)
            {
                if (kept[k].Group == it.Group && SamePage.Similar(kept[k].Text, it.Text))
                {
                    same = kept[k];
                    break;
                }
            }
            if (same == null)
            {
                kept.Add(it);
                continue;
            }
            same.Count++;
            if (it.Capcode != same.Capcode && !same.OtherCapcodes.Contains(it.Capcode))
            {
                same.OtherCapcodes.Add(it.Capcode);
            }
            if (same.Damaged && !it.Damaged)
            {
                same.Text = it.Text;
                same.Damaged = false;
            }
        }
        return kept;
    }

    public static string Html(List<Item> items, string rangeName, DateTime from, DateTime to, bool grouped, bool dark, Func<double, string> freqName)
    {
        string bg = dark ? "#16191d" : "#ffffff", fg = dark ? "#e4e6e8" : "#1b1d20", muted = dark ? "#8b939c" : "#5f6670";
        string card = dark ? "#1f2328" : "#f4f6f8", line = dark ? "#2c3238" : "#dde1e5", accent = dark ? "#5fd38a" : "#1a7f45";
        var sb = new StringBuilder();
        sb.Append("<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>PagerView favorites report - ")
          .Append(E(rangeName)).Append("</title><style>")
          .Append($"body{{background:{bg};color:{fg};font:16px/1.45 'Segoe UI',system-ui,sans-serif;margin:0;padding:24px 32px;max-width:1100px}}")
          .Append($"h1{{font-size:24px;margin:0 0 4px}} .sub{{color:{muted};margin-bottom:20px}}")
          .Append($"h2{{font-size:19px;margin:28px 0 8px;padding-bottom:4px;border-bottom:2px solid {accent}}} h2 .n{{color:{muted};font-weight:normal;font-size:15px}}")
          .Append($".toc a{{color:{accent};text-decoration:none;margin-right:16px;white-space:nowrap}}")
          .Append($".pg{{background:{card};border:1px solid {line};border-radius:6px;padding:8px 12px;margin:6px 0}}")
          .Append($".meta{{color:{muted};font-size:14px}} .meta b{{color:{fg};font-weight:600}} .x{{color:{accent};font-weight:600}}")
          .Append(".txt{font-size:17px;white-space:pre-wrap;word-break:break-word;margin-top:2px} .dmg{color:#d9822b}")
          .Append($"a{{color:{accent}}} @media print{{body{{background:#fff;color:#000}} .pg{{background:#fff}}}}")
          .Append("</style></head><body>");
        sb.Append("<h1>Favorites report: ").Append(E(rangeName)).Append("</h1><div class=\"sub\">")
          .Append(E(from.ToString("ddd yyyy-MM-dd HH:mm"))).Append(" to ").Append(E(to.AddSeconds(-1).ToString("ddd yyyy-MM-dd HH:mm")))
          .Append(" &middot; ").Append(items.Count).Append(items.Count == 1 ? " page" : " pages")
          .Append(" &middot; made by PagerView ").Append(Branding.Version).Append(" on ").Append(E(DateTime.Now.ToString("yyyy-MM-dd HH:mm"))).Append("</div>");

        if (items.Count == 0)
        {
            sb.Append("<p>No favorite pages in this time range.</p></body></html>");
            return sb.ToString();
        }

        if (grouped)
        {
            var groups = items.GroupBy(i => i.Group).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).ToList();
            sb.Append("<div class=\"toc\">");
            for (int n = 0; n < groups.Count; n++)
            {
                sb.Append("<a href=\"#g").Append(n).Append("\">").Append(E(groups[n].Key)).Append(" (").Append(groups[n].Count()).Append(")</a> ");
            }
            sb.Append("</div>");
            for (int n = 0; n < groups.Count; n++)
            {
                sb.Append("<h2 id=\"g").Append(n).Append("\">").Append(E(groups[n].Key)).Append(" <span class=\"n\">")
                  .Append(groups[n].Count()).Append("</span></h2>");
                foreach (Item it in groups[n].OrderByDescending(i => i.Time))
                {
                    Page(sb, it, showGroup: false, freqName);
                }
            }
        }
        else
        {
            foreach (Item it in items.OrderByDescending(i => i.Time))
            {
                Page(sb, it, showGroup: true, freqName);
            }
        }
        sb.Append("</body></html>");
        return sb.ToString();
    }

    private static void Page(StringBuilder sb, Item it, bool showGroup, Func<double, string> freqName)
    {
        sb.Append("<div class=\"pg\"><div class=\"meta\"><b>").Append(E(it.Time.ToString("ddd MMM d  HH:mm:ss"))).Append("</b> &middot; ")
          .Append(E(it.Capcode));
        if (it.OtherCapcodes.Count > 0)
        {
            sb.Append(" +").Append(it.OtherCapcodes.Count);
        }
        if (it.Hz > 0)
        {
            sb.Append(" &middot; ").Append(E(freqName(it.Hz)));
        }
        if (showGroup)
        {
            sb.Append(" &middot; ").Append(E(it.Group));
        }
        if (it.Count > 1)
        {
            sb.Append(" &middot; <span class=\"x\">&times;").Append(it.Count).Append("</span>");
        }
        if (it.Damaged)
        {
            sb.Append(" &middot; <span class=\"dmg\">damaged</span>");
        }
        sb.Append("</div><div class=\"txt\">").Append(Linkify(E(PageText(it.Text)))).Append("</div></div>");
    }

    // Line breaks in the page were kept as <CR>/<LF> markers.
    private static string PageText(string t) =>
        t.Replace("<CR><LF>", "\n").Replace("<LF>", "\n").Replace("<CR>", "\n").Trim();

    private static string Linkify(string encoded) =>
        System.Text.RegularExpressions.Regex.Replace(encoded, @"\bhttps?://[^\s<]+", m => $"<a href=\"{m.Value}\">{m.Value}</a>");

    private static string E(string s) => WebUtility.HtmlEncode(s);
}

// The small window behind Favorites > Favorites report...
public sealed class FavoritesReportForm : Form
{
    private readonly ComboBox _range = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
    private readonly DateTimePicker _from = new() { Format = DateTimePickerFormat.Custom, CustomFormat = "yyyy-MM-dd HH:mm", Width = 160 };
    private readonly DateTimePicker _to = new() { Format = DateTimePickerFormat.Custom, CustomFormat = "yyyy-MM-dd HH:mm", Width = 160 };
    private readonly CheckBox _grouped = new() { Text = "Group by favorite (label)", AutoSize = true, Checked = true };

    public DateTime From { get; private set; }
    public DateTime To { get; private set; }
    public string RangeName => _range.SelectedItem as string ?? "";
    public bool Grouped => _grouped.Checked;

    private static readonly string[] Ranges = { "Today", "Yesterday", "Today and yesterday", "Last 7 days", "Last 30 days", "Pick dates..." };

    public FavoritesReportForm(int lastRange, bool grouped, bool loggingOn)
    {
        Text = "Favorites report";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);

        _range.Items.AddRange(Ranges);
        _range.SelectedIndex = Math.Clamp(lastRange, 0, Ranges.Length - 1);
        _grouped.Checked = grouped;
        DateTime today = DateTime.Today;
        _from.Value = today.AddDays(-1);
        _to.Value = DateTime.Now;

        var table = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Dock = DockStyle.Fill };
        table.Controls.Add(new Label { Text = "Show favorite pages from:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        table.Controls.Add(_range, 1, 0);
        table.Controls.Add(new Label { Text = "From:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        table.Controls.Add(_from, 1, 1);
        table.Controls.Add(new Label { Text = "To:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 2);
        table.Controls.Add(_to, 1, 2);
        table.Controls.Add(_grouped, 0, 3);
        table.SetColumnSpan(_grouped, 2);
        var note = new Label
        {
            AutoSize = true,
            MaximumSize = new Size(380, 0),
            Margin = new Padding(3, 8, 3, 3),
            Text = loggingOn
                ? "Uses the saved page logs and your current favorite rules, so it also covers pages from before PagerView was last started. Opens in your web browser."
                : "View > Save to log is off, so pages are not being saved and the report may be empty. Switch it on to build up history."
        };
        table.Controls.Add(note, 0, 4);
        table.SetColumnSpan(note, 2);

        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill };
        var make = new Button { Text = "Make report", AutoSize = true, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(make);
        table.Controls.Add(buttons, 0, 5);
        table.SetColumnSpan(buttons, 2);
        Controls.Add(table);
        AcceptButton = make;
        CancelButton = cancel;

        _range.SelectedIndexChanged += (_, _) => UpdatePickers();
        UpdatePickers();
        make.Click += (_, _) => Resolve();
    }

    public int RangeIndex => _range.SelectedIndex;

    private void UpdatePickers()
    {
        bool custom = _range.SelectedIndex == Ranges.Length - 1;
        _from.Enabled = _to.Enabled = custom;
    }

    private void Resolve()
    {
        DateTime today = DateTime.Today, tomorrow = today.AddDays(1);
        (From, To) = _range.SelectedIndex switch
        {
            0 => (today, tomorrow),
            1 => (today.AddDays(-1), today),
            2 => (today.AddDays(-1), tomorrow),
            3 => (today.AddDays(-6), tomorrow),
            4 => (today.AddDays(-29), tomorrow),
            _ => (_from.Value <= _to.Value ? _from.Value : _to.Value, (_from.Value <= _to.Value ? _to.Value : _from.Value).AddMinutes(1)),
        };
    }
}
