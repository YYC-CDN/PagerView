// Produced by MrBungle
// 2026-12-10

using System.Diagnostics;
using System.Text.RegularExpressions;
using PagerScope.Core;

namespace PagerScope.App;

// Shows one whole page: wrapped, selectable text with clickable links. Opened by double-clicking a page.
public sealed class MessageViewForm : Form
{
    private static readonly Regex UrlPattern = new(@"(https?://|www\.)[^\s<>""|]+", RegexOptions.IgnoreCase);

    public MessageViewForm(PagerMessage m, string? label, Theme theme, IReadOnlyList<string>? others = null, FilterRule? rule = null)
    {
        Text = "Page from " + m.CapcodeText;
        Icon = Branding.AppIcon;
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(640, 380);
        MinimumSize = new Size(360, 220);
        BackColor = theme.Back;
        ForeColor = theme.Text;
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };

        string header = $"{m.Time:yyyy-MM-dd HH:mm:ss}    {(m.FrequencyHz > 0 ? (m.FrequencyHz / 1e6).ToString("0.0000") + " MHz    " : "")}Capcode {m.CapcodeText}"
            + (string.IsNullOrWhiteSpace(label) ? "" : "    " + label)
            + (m.RepairedWords > 0 ? $"    (weak signal: {m.RepairedWords} word{(m.RepairedWords == 1 ? "" : "s")} repaired)" : "");
        if (rule != null)
        {
            // Which rule put this page here, so an old rule that now catches junk is easy to find.
            string what = rule.Kind == FilterKind.Capcode
                ? "capcode " + rule.Capcode + (rule.Text.Trim().Length > 0 ? " + text \"" + rule.Text.Trim() + "\"" : "")
                : "text \"" + rule.Text.Trim() + "\"" + (rule.MatchExact ? " (exact)" : "");
            header += $"\nMatched rule: {(rule.MonitorOnly ? "Monitor only" : "Favorite")}, {what}"
                + (rule.Label.Trim().Length > 0 ? $", label \"{rule.Label.Trim()}\"" : "")
                + (rule.Hits > 0 ? $", {rule.Hits} hits" : "");
        }
        if (others != null && others.Count > 0)
        {
            header += $"\nAlso sent to {others.Count} more: " + string.Join(", ", others);
        }
        // A read-only text box instead of a label, so the capcode (or anything up here) can be selected and copied.
        var top = new TextBox
        {
            Text = header.Replace("\n", "\r\n"),
            ReadOnly = true,
            Multiline = true,
            WordWrap = true,
            BorderStyle = BorderStyle.None,
            BackColor = theme.Back,
            ForeColor = theme.DimText,
            Dock = DockStyle.Fill,
            TabStop = false,
        };
        var topPanel = new Panel { Dock = DockStyle.Top, Padding = new Padding(8, 6, 8, 4), BackColor = theme.Back };
        topPanel.Controls.Add(top);
        void FitTop()
        {
            // Grow the header to fit its text at the current width (it wraps on narrow windows).
            int width = Math.Max(100, ClientSize.Width - 16);
            Size need = TextRenderer.MeasureText(top.Text, top.Font, new Size(width, 0), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
            topPanel.Height = need.Height + 14;
        }
        Resize += (_, _) => FitTop();
        Load += (_, _) => FitTop();

        string body = m.Text.Replace("<CR><LF>", "\n").Replace("<LF>", "\n").Replace("<CR>", "\n").Trim('\n');
        var box = new RichTextBox
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            WordWrap = true,
            DetectUrls = true,
            BorderStyle = BorderStyle.None,
            Font = new Font("Consolas", 11f),
            BackColor = theme.GridBack,
            ForeColor = theme.Text,
            Text = body,
            ScrollBars = RichTextBoxScrollBars.Vertical,
        };
        box.LinkClicked += (_, e) => OpenLink(e.LinkText);
        Shown += (_, _) => { top.SelectionLength = 0; ActiveControl = box; };
        var bodyPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8), BackColor = theme.GridBack };
        bodyPanel.Controls.Add(box);

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(6) };
        var close = new Button { Text = "Close", Width = 90, DialogResult = DialogResult.Cancel };
        var copyCap = new Button { Text = "Copy capcode", Width = 100 };
        copyCap.Click += (_, _) => Clipboard.SetText(m.CapcodeText);
        var addFav = new Button { Text = "Add capcode to favorites...", Width = 170 };
        addFav.Click += (_, _) => { AddCapcodeToFavorites = true; Close(); };
        var copy = new Button { Text = "Copy text", Width = 90 };
        copy.Click += (_, _) => Clipboard.SetText(box.SelectionLength > 0 ? box.SelectedText : body);
        // Close sits alone on the bottom row, bottom-right (Rob: it's the most used button).
        var closeRow = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(6, 0, 6, 6) };
        closeRow.Controls.Add(close);
        buttons.Padding = new Padding(6, 6, 6, 2);
        buttons.Controls.Add(copy);
        buttons.Controls.Add(copyCap);
        buttons.Controls.Add(addFav);
        if (rule != null)
        {
            var showRule = new Button { Text = "Show this rule...", Width = 120 };
            showRule.Click += (_, _) => { ShowMatchedRule = true; Close(); };
            buttons.Controls.Add(showRule);
        }
        var links = UrlPattern.Matches(body).Select(x => x.Value.TrimEnd('.', ',', ')', '>')).Distinct().ToList();
        if (links.Count > 0)
        {
            var open = new Button { Text = links.Count == 1 ? "Open link" : $"Open first link", Width = 110 };
            open.Click += (_, _) => OpenLink(links[0]);
            var copyLink = new Button { Text = "Copy link", Width = 90 };
            copyLink.Click += (_, _) => Clipboard.SetText(links[0]);
            buttons.Controls.Add(open);
            buttons.Controls.Add(copyLink);
        }
        foreach (Button b in buttons.Controls.OfType<Button>().Append(close))
        {
            b.AutoSize = true;
            b.MinimumSize = new Size(b.Width, 0);
            theme.Apply(b);
        }
        CancelButton = close;

        Controls.Add(bodyPanel);
        Controls.Add(buttons);
        Controls.Add(closeRow);
        Controls.Add(topPanel);
    }

    // Set when "Add capcode to favorites..." was pressed: the main window then opens the rules editor.
    public bool AddCapcodeToFavorites { get; private set; }

    // Set when "Show this rule..." was pressed: the main window opens the rules editor on that rule.
    public bool ShowMatchedRule { get; private set; }

    private void OpenLink(string url)
    {
        if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            url = "https://" + url;
        }
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Could not open " + url + "\n" + ex.Message, Text);
        }
    }
}
