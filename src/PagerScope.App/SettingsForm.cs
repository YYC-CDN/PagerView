// Produced by MrBungle
// 2026-12-13

namespace PagerScope.App;

// File > Settings... (0.10.7, MrBungle 2026-12-13: "the menus are getting rather busy"). The set-and-forget options
// moved here from the menus, on pages down the left like Windows Settings. Every change applies straight
// away (no OK / Cancel), exactly as the menu ticks did: each row drives the same code the menu item did.
internal abstract record SettingItem(string Text, string? Help);

// A tick box.
internal sealed record SettingToggle(string Text, string? Help, Func<bool> Get, Action<bool> Set) : SettingItem(Text, Help)
{
    public static SettingToggle From(ToolStripMenuItem item, string? help = null)
        => new(item.Text ?? "", help ?? NullIfEmpty(item.ToolTipText), () => item.Checked, v => item.Checked = v);

    public static SettingToggle From(CheckBox box, string? help = null)
        => new(box.Text, help, () => box.Checked, v => box.Checked = v);

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;
}

// Pick one of a few.
internal sealed record SettingChoice(string Text, string? Help, string[] Options, Func<int> Get, Action<int> Set) : SettingItem(Text, Help);

// A row of buttons (labels can change, e.g. "PPM: 3").
internal sealed record SettingButtons(string Text, string? Help, (Func<string> Label, Action Run)[] Buttons) : SettingItem(Text, Help);

// A small heading inside a page.
internal sealed record SettingHeading(string Text) : SettingItem(Text, null);

internal sealed class SettingsForm : Form
{
    private readonly List<(string Page, SettingItem Item)> _items;
    private readonly Theme _theme;
    private readonly bool _touch;
    private readonly Panel _content = new() { Dock = DockStyle.Fill, AutoScroll = true };
    private readonly List<Action> _refreshers = new();
    private readonly List<Control> _navButtons = new();
    private readonly ListBox _nav = new() { Dock = DockStyle.Fill, IntegralHeight = false, BorderStyle = BorderStyle.None };
    private string _page = "";
    private bool _refreshing;

    public SettingsForm(List<(string Page, SettingItem Item)> items, Theme theme, bool touch, string? page = null)
    {
        _items = items;
        _theme = theme;
        _touch = touch;
        Text = "PagerView Settings";
        Icon = Branding.AppIcon;
        StartPosition = FormStartPosition.CenterScreen;
        WindowMemory.Attach(this, touch ? "SettingsTouch" : "Settings2");
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        Rectangle work = Screen.FromPoint(Cursor.Position).WorkingArea;
        Size = touch ? new Size(Math.Min(1100, work.Width * 9 / 10), Math.Min(760, work.Height * 9 / 10)) : new Size(Math.Min(1040, work.Width), Math.Min(740, work.Height));
        MinimumSize = new Size(Math.Min(520, work.Width), Math.Min(360, work.Height));
        Font = touch ? new Font("Segoe UI", 13f) : new Font("Segoe UI", 9.5f);

        List<string> pages = items.Select(x => x.Page).Distinct().ToList();
        var left = new Panel { Dock = DockStyle.Left, Width = touch ? 230 : 150, Padding = touch ? new Padding(12) : new Padding(6) };
        if (touch)
        {
            var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, BackColor = TouchStyle.Back, Tag = "keep-colour" };
            foreach (string p in pages)
            {
                var b = new TouchButton { Text = p, Size = new Size(200, 60), Margin = new Padding(0, 0, 0, 8) };
                b.Click += (_, _) => ShowPage(p);
                _navButtons.Add(b);
                stack.Controls.Add(b);
            }
            left.Controls.Add(stack);
        }
        else
        {
            _nav.Font = new Font("Segoe UI", 10.5f);
            _nav.ItemHeight = 26;
            _nav.DrawMode = DrawMode.OwnerDrawFixed;
            _nav.DrawItem += DrawNavItem;
            _nav.Items.AddRange(pages.Cast<object>().ToArray());
            _nav.SelectedIndexChanged += (_, _) => { if (_nav.SelectedItem is string p && p != _page) ShowPage(p); };
            left.Controls.Add(_nav);
        }

        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.RightToLeft, Padding = touch ? new Padding(12) : new Padding(6) };
        Control close;
        if (touch)
        {
            close = new TouchButton { Text = "Close", Size = new Size(220, 66), Fill = TouchStyle.Blue, Edge = TouchStyle.Blue, Font = new Font("Segoe UI", 14f, FontStyle.Bold) };
            close.Click += (_, _) => Close();
        }
        else
        {
            // The window is modeless (Show, not ShowDialog), so DialogResult alone doesn't close it: close on click.
            var b = new Button { Text = "Close", Width = 90, AutoSize = true };
            b.Click += (_, _) => Close();
            CancelButton = b;
            close = b;
        }
        bottom.Controls.Add(close);
        var note = new Label
        {
            Text = "Changes apply straight away.",
            AutoSize = true,
            Margin = new Padding(8, touch ? 22 : 8, 8, 0),
        };
        bottom.Controls.Add(note);

        Controls.Add(_content);
        Controls.Add(left);
        Controls.Add(bottom);

        if (touch)
        {
            BackColor = TouchStyle.Back;
            ForeColor = TouchStyle.Text;
            left.BackColor = TouchStyle.Back;
            bottom.BackColor = TouchStyle.Back;
            _content.BackColor = TouchStyle.Panel;
            note.ForeColor = TouchStyle.Muted;
            foreach (Control c in new Control[] { left, bottom, _content, note })
            {
                c.Tag = "keep-colour";
            }
        }
        else
        {
            theme.Apply(this);
            _nav.BackColor = theme.Back;
            _nav.ForeColor = theme.Text;
            _content.BackColor = theme.GridBack;
            note.ForeColor = theme.DimText;
        }
        Activated += (_, _) => RefreshAll();
        // Lay the page out again once the real width is known, and after a resize (help text wraps to fit).
        Shown += (_, _) => ShowPage(_page);
        ResizeEnd += (_, _) => ShowPage(_page);
        ShowPage(page != null && pages.Contains(page) ? page : pages.FirstOrDefault() ?? "");
    }

    private void DrawNavItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0)
        {
            return;
        }
        bool selected = (e.State & DrawItemState.Selected) != 0;
        Color back = selected ? (_theme.IsDark ? Color.FromArgb(31, 58, 95) : SystemColors.Highlight) : _nav.BackColor;
        Color fore = selected ? Color.White : _nav.ForeColor;
        using (var b = new SolidBrush(back))
        {
            e.Graphics.FillRectangle(b, e.Bounds);
        }
        TextRenderer.DrawText(e.Graphics, _nav.Items[e.Index].ToString(), _nav.Font, new Rectangle(e.Bounds.X + 10, e.Bounds.Y, e.Bounds.Width - 10, e.Bounds.Height), fore,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
    }

    public void ShowPage(string page)
    {
        _page = page;
        if (_touch)
        {
            foreach (TouchButton b in _navButtons.OfType<TouchButton>())
            {
                b.Checked = b.Text == page;
            }
        }
        else if (!Equals(_nav.SelectedItem, page))
        {
            _nav.SelectedItem = page;
        }
        _refreshers.Clear();
        _content.SuspendLayout();
        foreach (Control c in _content.Controls.Cast<Control>().ToList())
        {
            c.Dispose();
        }
        _content.Controls.Clear();
        // Back to the top before the new page goes in. Otherwise the old page's scroll position stays, and
        // the new page lands that far down with empty space above it (MrBungle's blank Backup page).
        _content.AutoScrollPosition = Point.Empty;
        _content.AutoScroll = false; // drops the old page's scroll range too
        var flow = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Location = new Point(0, 0),
            Padding = _touch ? new Padding(20, 14, 20, 20) : new Padding(14, 10, 14, 14),
            BackColor = _content.BackColor,
            Tag = _touch ? "keep-colour" : null,
        };
        int width = Math.Max(300, _content.ClientSize.Width - flow.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth - 4);
        flow.Controls.Add(MakeTitle(page));
        foreach ((string p, SettingItem item) in _items)
        {
            if (p != page)
            {
                continue;
            }
            foreach (Control c in Build(item, width))
            {
                flow.Controls.Add(c);
            }
        }
        _content.Controls.Add(flow);
        if (!_touch)
        {
            _theme.Apply(flow);
            flow.BackColor = _content.BackColor;
        }
        _content.ResumeLayout();
        flow.Location = new Point(0, 0);
        _content.AutoScroll = true; // scroll bar only when this page is taller than the window
        _content.AutoScrollPosition = Point.Empty;
        RefreshAll();
    }

    private Label MakeTitle(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Font = new Font("Segoe UI", _touch ? 20f : 14f, FontStyle.Bold),
        ForeColor = _touch ? TouchStyle.Cyan : _theme.Text,
        Margin = new Padding(0, 0, 0, _touch ? 12 : 8),
        Tag = "keep-colour",
    };

    private IEnumerable<Control> Build(SettingItem item, int width)
    {
        Color muted = _touch ? TouchStyle.Muted : _theme.DimText;
        switch (item)
        {
            case SettingHeading h:
                yield return new Label
                {
                    Text = h.Text,
                    AutoSize = true,
                    Font = new Font("Segoe UI", _touch ? 15f : 10.5f, FontStyle.Bold),
                    ForeColor = _touch ? TouchStyle.Text : _theme.Text,
                    Margin = new Padding(0, _touch ? 18 : 12, 0, 4),
                    Tag = "keep-colour",
                };
                yield break;

            case SettingToggle t:
                if (_touch)
                {
                    var b = new TouchButton { Size = new Size(Math.Min(width, 720), 58), Margin = new Padding(0, 4, 0, 2), Font = new Font("Segoe UI", 13f, FontStyle.Bold) };
                    b.Click += (_, _) => { t.Set(!t.Get()); RefreshAll(); };
                    _refreshers.Add(() => { bool on = t.Get(); b.Checked = on; b.Text = (on ? "✔  " : "☐  ") + t.Text; });
                    yield return b;
                }
                else
                {
                    var box = new CheckBox { Text = t.Text, AutoSize = true, Margin = new Padding(0, 6, 0, 0) };
                    box.CheckedChanged += (_, _) => { if (!_refreshing) { t.Set(box.Checked); RefreshAll(); } };
                    _refreshers.Add(() => box.Checked = t.Get());
                    yield return box;
                }
                break;

            case SettingChoice c:
                yield return new Label { Text = c.Text, AutoSize = true, Margin = new Padding(0, _touch ? 12 : 8, 0, 2), ForeColor = _touch ? TouchStyle.Text : _theme.Text, Tag = "keep-colour" };
                if (_touch)
                {
                    var row = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MaximumSize = new Size(width, 0), Margin = new Padding(0), BackColor = TouchStyle.Panel, Tag = "keep-colour" };
                    var buttons = new List<TouchButton>();
                    for (int i = 0; i < c.Options.Length; i++)
                    {
                        int n = i;
                        var b = new TouchButton { Text = c.Options[i], Size = new Size(Math.Max(140, TextRenderer.MeasureText(c.Options[i], Font).Width + 40), 56), Margin = new Padding(0, 4, 8, 4) };
                        b.Click += (_, _) => { c.Set(n); RefreshAll(); };
                        buttons.Add(b);
                        row.Controls.Add(b);
                    }
                    _refreshers.Add(() => { int sel = c.Get(); for (int i = 0; i < buttons.Count; i++) buttons[i].Checked = i == sel; });
                    yield return row;
                }
                else
                {
                    var combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Math.Min(width, 320), Margin = new Padding(0, 0, 0, 2) };
                    combo.Items.AddRange(c.Options.Cast<object>().ToArray());
                    combo.SelectedIndexChanged += (_, _) => { if (!_refreshing && combo.SelectedIndex >= 0) { c.Set(combo.SelectedIndex); RefreshAll(); } };
                    _refreshers.Add(() => combo.SelectedIndex = Math.Clamp(c.Get(), -1, combo.Items.Count - 1));
                    yield return combo;
                }
                break;

            case SettingButtons bs:
                if (bs.Text.Length > 0)
                {
                    yield return new Label { Text = bs.Text, AutoSize = true, Margin = new Padding(0, _touch ? 12 : 8, 0, 2), ForeColor = _touch ? TouchStyle.Text : _theme.Text, Tag = "keep-colour" };
                }
                var flow = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MaximumSize = new Size(width, 0), Margin = new Padding(0), BackColor = _content.BackColor, Tag = _touch ? "keep-colour" : null };
                foreach ((Func<string> label, Action run) in bs.Buttons)
                {
                    Control b;
                    if (_touch)
                    {
                        b = new TouchButton { Size = new Size(200, 56), Margin = new Padding(0, 4, 8, 4) };
                    }
                    else
                    {
                        var nb = new Button { AutoSize = true, MinimumSize = new Size(90, 0), Margin = new Padding(0, 2, 6, 2) };
                        _theme.Apply(nb);
                        b = nb;
                    }
                    b.Click += (_, _) => { run(); if (!IsDisposed) RefreshAll(); };
                    _refreshers.Add(() =>
                    {
                        string text = label();
                        b.Text = text;
                        if (b is TouchButton tb)
                        {
                            tb.Width = Math.Max(160, TextRenderer.MeasureText(text, tb.Font).Width + 40);
                        }
                    });
                    flow.Controls.Add(b);
                }
                yield return flow;
                break;
        }
        if (!string.IsNullOrWhiteSpace(item.Help))
        {
            yield return new Label
            {
                Text = item.Help.Replace("\n", " "),
                AutoSize = true,
                MaximumSize = new Size(Math.Min(width, _touch ? 720 : 560), 0),
                ForeColor = muted,
                Font = new Font("Segoe UI", _touch ? 11f : 8.5f),
                Margin = new Padding(_touch ? 4 : 18, 0, 0, 4),
                Tag = "keep-colour",
            };
        }
    }

    public void RefreshAll()
    {
        if (IsDisposed)
        {
            return;
        }
        _refreshing = true;
        try
        {
            foreach (Action r in _refreshers)
            {
                r();
            }
        }
        finally
        {
            _refreshing = false;
        }
    }
}
