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
    // Sender-side gateways often stop a long FLEX alpha page at about 240 characters and send the cut
    // text as a complete single fragment ("frag K"). Show a gentle hint for long clean single-fragment
    // alpha pages; it is not a reception error.
    private const int PossibleSenderCutLength = 235;
    private const int PossibleSenderCutVisibleLength = 180;

    // touch (0.10.6, MrBungle 2026-12-12): opened from touch mode, so it gets the same dark look, big text and big
    // finger-sized buttons, and the carrier name on top. carrier = the channel's saved name (or MHz).
    public MessageViewForm(PagerMessage m, string? label, Theme theme, IReadOnlyList<string>? others = null, FilterRule? rule = null, bool touch = false, string? carrier = null)
    {
        Text = "Page from " + m.CapcodeText;
        Icon = Branding.AppIcon;
        StartPosition = FormStartPosition.CenterScreen;
        WindowMemory.Attach(this, touch ? "PageTouch" : "Page");
        Size = new Size(640, 380);
        MinimumSize = new Size(360, 220);
        if (touch)
        {
            // Big, but always fits the screen it opens on.
            Rectangle work = Screen.FromPoint(Cursor.Position).WorkingArea;
            Size = new Size(Math.Min(1000, work.Width * 9 / 10), Math.Min(720, work.Height * 85 / 100));
            MinimumSize = new Size(Math.Min(520, work.Width), Math.Min(400, work.Height));
        }
        Color back = touch ? TouchStyle.Back : theme.Back;
        Color panel = touch ? TouchStyle.Panel : theme.GridBack;
        BackColor = back;
        ForeColor = touch ? TouchStyle.Text : theme.Text;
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
        if (MayBeCutShortBySender(m))
        {
            header += "\nPossibly cut short by the sender — no further parts were sent.";
        }
        // A read-only text box instead of a label, so the capcode (or anything up here) can be selected and copied.
        var top = new TextBox
        {
            Text = header.Replace("\n", "\r\n"),
            ReadOnly = true,
            Multiline = true,
            WordWrap = true,
            BorderStyle = BorderStyle.None,
            BackColor = back,
            ForeColor = touch ? TouchStyle.Muted : theme.DimText,
            Dock = DockStyle.Fill,
            TabStop = false,
        };
        if (touch)
        {
            top.Font = new Font("Segoe UI", 12f);
        }
        var topPanel = new Panel { Dock = DockStyle.Top, Padding = touch ? new Padding(18, 4, 18, 8) : new Padding(8, 6, 8, 4), BackColor = back };
        topPanel.Controls.Add(top);
        Label? carrierLabel = null;
        if (touch)
        {
            // Carrier first, big and cyan like the touch list.
            carrierLabel = new Label
            {
                Text = string.IsNullOrWhiteSpace(carrier) ? (m.FrequencyHz > 0 ? (m.FrequencyHz / 1e6).ToString("0.0000") + " MHz" : "Page") : carrier,
                Dock = DockStyle.Top,
                AutoSize = false,
                Height = 48,
                Padding = new Padding(16, 10, 16, 0),
                Font = new Font("Segoe UI", 18f, FontStyle.Bold),
                ForeColor = TouchStyle.Cyan,
                BackColor = back,
                Tag = "keep-colour",
                AutoEllipsis = true,
            };
        }
        void FitTop()
        {
            // Grow the header to fit its text at the current width (it wraps on narrow windows).
            int width = Math.Max(100, ClientSize.Width - topPanel.Padding.Horizontal);
            Size need = TextRenderer.MeasureText(top.Text, top.Font, new Size(width, 0), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
            topPanel.Height = need.Height + topPanel.Padding.Vertical + 2;
        }
        Resize += (_, _) => FitTop();
        Load += (_, _) => FitTop();

        // Tidy email pages here too (MrBungle, 2026-12-15): Google Voice links and footer hidden, same as the Favorites
        // report, so the message isn't buried. "Show whole page" brings the original text back.
        static string Lines(string t) => t.Replace("<CR><LF>", "\n").Replace("<LF>", "\n").Replace("<CR>", "\n").Trim('\n');
        string whole = Lines(m.Text);
        string tidy = Lines(PageTidy.Apply(m.Text));
        bool canTidy = tidy != whole;
        string body = tidy;
        var box = new RichTextBox
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            WordWrap = true,
            DetectUrls = true,
            BorderStyle = BorderStyle.None,
            Font = touch ? new Font("Segoe UI", 20f) : new Font("Consolas", 11f),
            BackColor = panel,
            ForeColor = touch ? TouchStyle.Text : theme.Text,
            Text = body,
            ScrollBars = RichTextBoxScrollBars.Vertical,
        };
        box.LinkClicked += (_, e) => OpenLink(e.LinkText);
        // Free copying (MrBungle, 2026-12-13): drag with the mouse to highlight any part, then Ctrl+C or right-click > Copy.
        // The highlight stays visible when a button is clicked, and Copy text copies just the highlighted part.
        box.HideSelection = false;
        top.HideSelection = false;
        box.ContextMenuStrip = CopyMenu(box, body);
        top.ContextMenuStrip = CopyMenu(top, top.Text);
        box.KeyDown += (_, e) => { if (e.Control && e.KeyCode == Keys.A) { box.SelectAll(); e.SuppressKeyPress = true; } };
        top.KeyDown += (_, e) => { if (e.Control && e.KeyCode == Keys.A) { top.SelectAll(); e.SuppressKeyPress = true; } };
        TextBoxBase lastSelected = box;
        box.SelectionChanged += (_, _) => { if (box.SelectionLength > 0) lastSelected = box; };
        top.MouseUp += (_, _) => { if (top.SelectionLength > 0) lastSelected = top; };
        Shown += (_, _) => { top.SelectionLength = 0; ActiveControl = box; };
        var bodyPanel = new Panel { Dock = DockStyle.Fill, Padding = touch ? new Padding(20, 14, 12, 14) : new Padding(8), BackColor = panel };
        bodyPanel.Controls.Add(box);

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(6, 6, 6, 2), BackColor = back };
        // Close sits alone on the bottom row, bottom-right (MrBungle: it's the most used button).
        var closeRow = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(6, 0, 6, 6), BackColor = back };
        if (touch)
        {
            buttons.Padding = new Padding(12, 10, 12, 4);
            closeRow.Padding = new Padding(12, 4, 12, 12);
        }
        // Normal buttons, or big rounded finger-sized ones in touch mode.
        Control MakeButton(string text, int width, Action? click)
        {
            Control b;
            if (touch)
            {
                b = new TouchButton { Text = text, Size = new Size(Math.Max(170, width + 70), 64), Margin = new Padding(6) };
            }
            else
            {
                var nb = new Button { Text = text, Width = width, AutoSize = true };
                nb.MinimumSize = new Size(width, 0);
                theme.Apply(nb);
                b = nb;
            }
            if (click != null)
            {
                b.Click += (_, _) => click();
            }
            return b;
        }
        Control close = MakeButton("Close", 90, touch ? new Action(Close) : null);
        if (close is Button closeButton)
        {
            closeButton.DialogResult = DialogResult.Cancel;
            CancelButton = closeButton;
        }
        else if (close is TouchButton tb)
        {
            tb.Fill = TouchStyle.Blue;
            tb.Edge = TouchStyle.Blue;
            tb.Size = new Size(240, 72);
            tb.Font = new Font("Segoe UI", 14f, FontStyle.Bold);
        }
        closeRow.Controls.Add(close);
        if (canTidy)
        {
            Control toggle = null!;
            toggle = MakeButton("Show whole page", 120, () =>
            {
                body = body == tidy ? whole : tidy;
                box.Text = body;
                box.ContextMenuStrip = CopyMenu(box, body);
                toggle.Text = body == tidy ? "Show whole page" : "Show tidy page";
            });
            buttons.Controls.Add(toggle);
        }
        buttons.Controls.Add(MakeButton("Copy text", 90, () => Clipboard.SetText(lastSelected.SelectionLength > 0 ? lastSelected.SelectedText : body)));
        buttons.Controls.Add(MakeButton("Copy capcode", 100, () => Clipboard.SetText(m.CapcodeText)));
        buttons.Controls.Add(MakeButton(touch ? "Add to favorites" : "Add capcode to favorites...", touch ? 120 : 170, () => { AddCapcodeToFavorites = true; Close(); }));
        if (rule != null)
        {
            buttons.Controls.Add(MakeButton(touch ? "Show rule" : "Show this rule...", touch ? 100 : 120, () => { ShowMatchedRule = true; Close(); }));
        }
        // No link buttons (MrBungle, 2026-12-13): every link in the text is clickable, and any of it can be highlighted and copied.

        Controls.Add(bodyPanel);
        Controls.Add(buttons);
        Controls.Add(closeRow);
        Controls.Add(topPanel);
        if (carrierLabel != null)
        {
            Controls.Add(carrierLabel);
        }
    }

    // Set when "Add capcode to favorites..." was pressed: the main window then opens the rules editor.
    public bool AddCapcodeToFavorites { get; private set; }

    // Set when "Show this rule..." was pressed: the main window opens the rules editor on that rule.
    public bool ShowMatchedRule { get; private set; }

    private static bool MayBeCutShortBySender(PagerMessage m)
    {
        if (m.Type != PageType.Alpha
            || m.IsPreview
            || m.HasErrors
            || !m.Detail.Contains("frag K", StringComparison.Ordinal)
            || m.Text.Trim().Length < PossibleSenderCutLength)
        {
            return false;
        }
        // A Google Voice footer/link can make a short complete message fill the fragment. Measure the
        // tidied text (the same clean-up the message window uses) so hidden boilerplate can't trigger
        // the hint; the real truncated favorite keeps 195 visible characters, the short complete one 37.
        string visible = PageTidy.Clean(m.Text)
            .Replace("<CR><LF>", "\n").Replace("<LF>", "\n").Replace("<CR>", "\n").Trim();
        return visible.Length >= PossibleSenderCutVisibleLength;
    }

    // Right-click menu for the text boxes: Copy (the highlighted part), Copy the whole message, Select all.
    private static ContextMenuStrip CopyMenu(TextBoxBase box, string whole)
    {
        var menu = new ContextMenuStrip();
        var copy = new ToolStripMenuItem("Copy", null, (_, _) => { if (box.SelectionLength > 0) Clipboard.SetText(box.SelectedText); }) { ShortcutKeyDisplayString = "Ctrl+C" };
        menu.Items.Add(copy);
        menu.Items.Add("Copy all of it", null, (_, _) => { if (whole.Length > 0) Clipboard.SetText(whole); });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Select all", null, (_, _) => { box.Focus(); box.SelectAll(); }) { ShortcutKeyDisplayString = "Ctrl+A" });
        menu.Opening += (_, _) => copy.Enabled = box.SelectionLength > 0;
        return menu;
    }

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
