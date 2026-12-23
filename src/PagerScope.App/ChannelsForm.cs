// Produced by MrBungle
// 2026-12-10

using System.Globalization;

namespace PagerScope.App;

// Pick which saved frequencies to decode at the same time. One dongle covers about 2 MHz, so the form
// shows the span of the ticked channels and warns when they will not all fit.
public sealed class ChannelsForm : Form
{
    // A list with tick boxes that also allows picking many rows (Ctrl/Shift-click) to delete them together.
    // The tick box ticks; clicking the row only selects it (MrBungle, 2026-12-22).
    private readonly ListView _list = new()
    {
        Dock = DockStyle.Fill,
        View = View.Details,
        CheckBoxes = true,
        FullRowSelect = true,
        MultiSelect = true,
        HideSelection = false,
        HeaderStyle = ColumnHeaderStyle.Nonclickable,
        Font = new Font("Consolas", 11f),
    };
    private readonly Label _span = new() { Dock = DockStyle.Bottom, Height = 46, Padding = new Padding(8, 4, 8, 0), UseMnemonic = false };
    private readonly int _sampleRate;
    private bool _filling;
    private readonly int _dongles;

    public ChannelsForm(IEnumerable<SavedFrequency> saved, IEnumerable<double> decoding, int sampleRate, int dongles, Theme theme)
    {
        _sampleRate = sampleRate;
        _dongles = Math.Max(1, dongles);
        double maxSpanHz = DonglePlan.GroupSpan(sampleRate);
        Text = "Channels to decode";
        Icon = Branding.AppIcon;
        StartPosition = FormStartPosition.CenterScreen;
        WindowMemory.Attach(this, "Channels");
        Size = new Size(900, 640); // wide enough for FCC-style names (MrBungle, 2026-12-22)
        MinimumSize = new Size(360, 300);
        Font = new Font("Segoe UI", 9f);

        var help = new Label
        {
            AutoSize = true,
            Padding = new Padding(8, 6, 8, 6),
            UseMnemonic = false,
            Text = $"Tick the frequencies to decode together. One dongle covers about {maxSpanHz / 1e6:0.0} MHz; " +
                   "wider sets are split across the dongles ticked in Radio > Dongles... Double-click a name to rename it. Pick several with Ctrl or Shift and press Delete to remove them."
        };

        var all = saved.Select(s => new SavedFrequency { Hz = s.Hz, Name = s.Name }).ToList();
        foreach (double hz in decoding)
        {
            if (!all.Any(s => Math.Abs(s.Hz - hz) < 1000))
            {
                all.Add(new SavedFrequency { Hz = hz });
            }
        }
        _list.Columns.Add("MHz", 120);
        _list.Columns.Add("Name", 600);
        _filling = true;
        foreach (SavedFrequency f in all.OrderBy(f => f.Hz))
        {
            _list.Items.Add(MakeItem(f, decoding.Any(hz => Math.Abs(hz - f.Hz) < 1000)));
        }
        _filling = false;
        _list.ItemChecked += (_, _) =>
        {
            if (!_filling)
            {
                UpdateSpan();
            }
        };
        _list.MouseDoubleClick += (_, e) =>
        {
            ListViewHitTestInfo hit = _list.HitTest(e.Location);
            if (hit.Item != null && hit.Location != ListViewHitTestLocations.StateImage)
            {
                RenameSelected();
            }
        };
        _list.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Delete)
            {
                e.Handled = true;
                DeleteSelected();
            }
            else if (e.KeyCode == Keys.A && e.Control)
            {
                e.Handled = true;
                foreach (ListViewItem it in _list.Items)
                {
                    it.Selected = true;
                }
            }
        };
        _list.Resize += (_, _) => FitColumns();

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(6) };
        var ok = new Button { Text = "Decode these", AutoSize = true, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Close", AutoSize = true, DialogResult = DialogResult.Cancel };
        var add = new Button { Text = "Add frequency...", AutoSize = true };
        var none = new Button { Text = "Untick all", AutoSize = true };
        var rename = new Button { Text = "Rename...", AutoSize = true };
        var delete = new Button { Text = "Delete", AutoSize = true };
        delete.Click += (_, _) => DeleteSelected();
        add.Click += (_, _) => AddFrequency();
        rename.Click += (_, _) => RenameSelected();
        none.Click += (_, _) =>
        {
            _filling = true;
            foreach (ListViewItem it in _list.Items)
            {
                it.Checked = false;
            }
            _filling = false;
            UpdateSpan();
        };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);
        buttons.Controls.Add(none);
        buttons.Controls.Add(add);
        buttons.Controls.Add(rename);
        buttons.Controls.Add(delete);
        // Selects every row (same as Ctrl+A), so Delete can clear the whole list in one go (MrBungle, 2026-12-22).
        var selectAll = new Button { Text = "Select all", AutoSize = true };
        selectAll.Click += (_, _) =>
        {
            _list.BeginUpdate();
            foreach (ListViewItem it in _list.Items)
            {
                it.Selected = true;
            }
            _list.EndUpdate();
            _list.Focus();
        };
        buttons.Controls.Add(selectAll);
        AcceptButton = ok;
        CancelButton = cancel;

        Controls.Add(_list);
        Controls.Add(_span);
        Controls.Add(buttons);
        // Wraps to the window width and grows as tall as the text needs (no cut-off lines at any DPI).
        var helpPanel = new Panel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        helpPanel.Controls.Add(help);
        void FitHelp() => help.MaximumSize = new Size(Math.Max(200, ClientSize.Width), 0);
        Resize += (_, _) => FitHelp();
        Load += (_, _) => FitHelp();
        Controls.Add(helpPanel);
        theme.Apply(this);
        _list.BackColor = theme.GridBack;
        _list.ForeColor = theme.Text;
        UpdateSpan();
        // Never narrower than the longest name, so nothing is cut off as names get longer.
        Shown += (_, _) =>
        {
            int longest = 0;
            foreach (ListViewItem item in _list.Items)
            {
                longest = Math.Max(longest, TextRenderer.MeasureText(item.Text + "  " + item.SubItems[1].Text, _list.Font).Width + 30);
            }
            int need = longest + SystemInformation.VerticalScrollBarWidth + 40 + (Width - _list.ClientSize.Width);
            Rectangle area = Screen.FromControl(this).WorkingArea;
            if (need > Width)
            {
                int w = Math.Min(need, area.Width);
                Bounds = new Rectangle(area.Left + (area.Width - w) / 2, Top, w, Height);
            }
        };
    }

    public List<double> Selected => _list.CheckedItems.Cast<ListViewItem>().Select(i => ((SavedFrequency)i.Tag!).Hz).ToList();

    // Saved frequencies removed with Delete (applied even if the window is cancelled, like renames).
    public List<double> Deleted { get; } = new();

    private static ListViewItem MakeItem(SavedFrequency f, bool ticked)
    {
        var item = new ListViewItem((f.Hz / 1e6).ToString("0.0000", CultureInfo.InvariantCulture)) { Tag = f, Checked = ticked };
        item.SubItems.Add(f.Name);
        return item;
    }

    private void FitColumns()
    {
        if (_list.Columns.Count == 2)
        {
            _list.Columns[1].Width = Math.Max(200, _list.ClientSize.Width - _list.Columns[0].Width - 4);
        }
    }

    private void DeleteSelected()
    {
        List<ListViewItem> pick = _list.SelectedItems.Cast<ListViewItem>().ToList();
        if (pick.Count == 0)
        {
            MessageBox.Show(this, "Click the frequencies to delete first (Ctrl-click or Shift-click picks several), then press Delete.", Text);
            return;
        }
        string what = pick.Count == 1 ? $"{pick[0].Text} {pick[0].SubItems[1].Text}".Trim() : $"these {pick.Count} frequencies";
        if (MessageBox.Show(this, $"Delete {what} from your saved frequencies?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
        {
            return;
        }
        int at = pick.Min(i => i.Index);
        _list.BeginUpdate();
        foreach (ListViewItem it in pick)
        {
            var sf = (SavedFrequency)it.Tag!;
            Deleted.Add(sf.Hz);
            Renamed.Remove(sf.Hz);
            Added.RemoveAll(a => Math.Abs(a.Hz - sf.Hz) < 1);
            _list.Items.Remove(it);
        }
        _list.EndUpdate();
        if (_list.Items.Count > 0)
        {
            ListViewItem next = _list.Items[Math.Min(at, _list.Items.Count - 1)];
            next.Selected = true;
            next.Focused = true;
        }
        UpdateSpan();
    }

    // Frequencies typed in here that were not saved yet (they are saved as well when OK is pressed).
    public List<SavedFrequency> Added { get; } = new();

    private void UpdateSpan()
    {
        List<double> hz = Selected;
        if (hz.Count == 0)
        {
            _span.Text = "Nothing ticked: no channel will be decoded.";
            _span.ForeColor = Color.Orange;
            return;
        }
        double span = hz.Max() - hz.Min();
        int need = DonglePlan.Groups(hz, _sampleRate).Count;
        bool fits = need <= _dongles;
        string dongles = _dongles == 1 ? "1 dongle is" : $"{_dongles} dongles are";
        _span.Text = $"{hz.Count} channel{(hz.Count == 1 ? "" : "s")}, spanning {span / 1e6:0.000} MHz. " +
                     (need == 1 ? "Fits in one dongle."
                      : fits ? $"Needs {need} dongles: split across them automatically."
                      : $"Needs {need} dongles but {dongles} set up (Radio > Dongles...): some will not decode.");
        _span.ForeColor = fits ? Color.FromArgb(60, 200, 110) : Color.OrangeRed;
    }

    // New names given with Rename... (applied even if the window is cancelled).
    public Dictionary<double, string> Renamed { get; } = new();

    private void RenameSelected()
    {
        if (_list.SelectedItems.Count == 0 || _list.SelectedItems[0].Tag is not SavedFrequency sf)
        {
            MessageBox.Show(this, "Click a frequency in the list first, then Rename.", Text);
            return;
        }
        string? name = AskName(sf);
        if (name == null)
        {
            return;
        }
        sf.Name = name;
        Renamed[sf.Hz] = name;
        _list.SelectedItems[0].SubItems[1].Text = name;
    }

    public static string? AskName(SavedFrequency sf, IWin32Window? owner = null)
    {
        using var f = new Form { Text = "Rename frequency", FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterScreen, ClientSize = new Size(340, 104), MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false };
        var l = new Label { Text = $"Name for {sf.Hz / 1e6:0.0000} MHz:", Left = 10, Top = 12, AutoSize = true };
        var box = new TextBox { Left = 10, Top = 34, Width = 320, Text = sf.Name };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Left = 174, Top = 66, Width = 75 };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Left = 255, Top = 66, Width = 75 };
        f.Controls.AddRange(new Control[] { l, box, ok, cancel });
        f.AcceptButton = ok;
        f.CancelButton = cancel;
        f.Shown += (_, _) => box.SelectAll();
        return f.ShowDialog(owner) == DialogResult.OK ? box.Text.Trim() : null;
    }

    private void AddFrequency()
    {
        using var f = new Form { Text = "Add frequency", FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterScreen, ClientSize = new Size(320, 120), MinimizeBox = false, MaximizeBox = false };
        var l1 = new Label { Text = "MHz:", Left = 10, Top = 14, Width = 60 };
        var mhz = new TextBox { Left = 80, Top = 10, Width = 220 };
        var l2 = new Label { Text = "Name:", Left = 10, Top = 46, Width = 60 };
        var name = new TextBox { Left = 80, Top = 42, Width = 220 };
        var ok = new Button { Text = "Add", DialogResult = DialogResult.OK, Left = 144, Top = 78, Width = 75 };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Left = 225, Top = 78, Width = 75 };
        f.Controls.AddRange(new Control[] { l1, mhz, l2, name, ok, cancel });
        f.AcceptButton = ok;
        f.CancelButton = cancel;
        if (f.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }
        string t = mhz.Text.Trim().Replace(',', '.');
        if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) || v < 24 || v > 1766)
        {
            MessageBox.Show(this, "Type the frequency in MHz, for example 929.6625.", Text);
            return;
        }
        double hz = Math.Round(v * 1e6 / 100) * 100;
        if (_list.Items.Cast<ListViewItem>().Any(i => Math.Abs(((SavedFrequency)i.Tag!).Hz - hz) < 1000))
        {
            return;
        }
        var sf = new SavedFrequency { Hz = hz, Name = name.Text.Trim() };
        Added.Add(sf);
        int at = 0;
        while (at < _list.Items.Count && ((SavedFrequency)_list.Items[at].Tag!).Hz < hz)
        {
            at++;
        }
        _list.Items.Insert(at, MakeItem(sf, true));
        Deleted.RemoveAll(d => Math.Abs(d - hz) < 1);
        UpdateSpan();
    }
}
