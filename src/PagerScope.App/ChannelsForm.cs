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
        HeaderStyle = ColumnHeaderStyle.Clickable,
        Font = new Font("Consolas", 11f),
    };
    private readonly Label _span = new() { Dock = DockStyle.Bottom, Height = 46, Padding = new Padding(8, 4, 8, 0), UseMnemonic = false };
    private readonly int _sampleRate;
    private bool _filling;
    private bool _mouseOffBox;
    // Every row, shown or hidden by "Hide dead licenses" (MrBungle, 2026-12-22).
    private readonly List<ListViewItem> _all = new();
    // Which rows are ticked, kept here because a row's own tick can't be read while it's hidden.
    private readonly HashSet<ListViewItem> _ticked = new();
    private readonly CheckBox _hideDead = new() { Text = "Hide cancelled, expired and terminated licenses", AutoSize = true, Margin = new Padding(8, 4, 8, 4) };
    private readonly Label _hiddenNote = new() { AutoSize = true, Margin = new Padding(8, 6, 8, 4), UseMnemonic = false };
    private Dictionary<string, List<FccRecord>>? _byCall;
    // Click a column header to sort by it; click again to reverse (MrBungle, 2026-12-22).
    private int _sortColumn;
    private bool _sortDescending;
    private static readonly string[] Headers = { "MHz", "License", "Name" };
    private readonly Theme _theme;
    private readonly int _dongles;

    public ChannelsForm(IEnumerable<SavedFrequency> saved, IEnumerable<double> decoding, int sampleRate, int dongles, Theme theme)
    {
        _theme = theme;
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
                   "wider sets are split across the dongles ticked in Radio > Dongles... Double-click a name to rename it. Pick several with Ctrl or Shift (Ctrl+A picks them all) and press Delete to remove them."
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
        _list.Columns.Add("License", 110);
        _list.Columns.Add("Name", 600);
        foreach (SavedFrequency f in all.OrderBy(f => f.Hz))
        {
            _all.Add(MakeItem(f, decoding.Any(hz => Math.Abs(hz - f.Hz) < 1000)));
        }
        ShowRows();
        _hideDead.CheckedChanged += (_, _) => ShowRows();
        _list.ColumnClick += (_, e) =>
        {
            _sortDescending = e.Column == _sortColumn && !_sortDescending;
            _sortColumn = e.Column;
            ShowRows();
        };
        _list.ItemChecked += (_, e) =>
        {
            if (!_filling)
            {
                if (e.Item.Checked)
                {
                    _ticked.Add(e.Item);
                }
                else
                {
                    _ticked.Remove(e.Item);
                }
                UpdateSpan();
            }
        };
        // Windows ticks or unticks a row by itself when you double-click it, so renaming a channel by
        // double-clicking its name quietly dropped it from (or added it to) the decode list. Only the box
        // itself (or the Space key) changes a tick now (MrBungle, 2026-12-23).
        _list.MouseDown += (_, e) =>
        {
            ListViewHitTestInfo hit = _list.HitTest(e.Location);
            _mouseOffBox = hit.Item != null && hit.Location != ListViewHitTestLocations.StateImage;
        };
        _list.MouseUp += (_, _) => _mouseOffBox = false;
        _list.ItemCheck += (_, e) =>
        {
            if (_mouseOffBox && !_filling)
            {
                e.NewValue = e.CurrentValue;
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
        // Right-click a frequency (MrBungle, 2026-12-23): centre the waterfall on it, look it up, or rename it.
        var menu = new ContextMenuStrip();
        var centre = new ToolStripMenuItem("Center the waterfall on this frequency", null, (_, _) => CentreOnSelected()) { Font = new Font(menu.Font, FontStyle.Bold) };
        menu.Items.Add(centre);
        menu.Items.Add("Look it up in FCC Search", null, (_, _) => OpenFccSearch());
        menu.Items.Add("Rename...", null, (_, _) => RenameSelected());
        menu.Opening += (_, e) =>
        {
            _mouseOffBox = false;
            if (_list.SelectedItems.Count == 0)
            {
                e.Cancel = true;
            }
            centre.Enabled = CentreOn != null;
        };
        _list.ContextMenuStrip = menu;
        _list.KeyDown += (_, e) =>
        {
            _mouseOffBox = false; // Space still ticks the picked rows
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
        // FCC Search opens beside this window (not on top of it), so both can be used at once (MrBungle, 2026-12-22).
        var fcc = new Button { Text = "FCC Search...", AutoSize = true };
        fcc.Click += (_, _) => OpenFccSearch();
        var none = new Button { Text = "Untick all", AutoSize = true };
        var rename = new Button { Text = "Rename...", AutoSize = true };
        var centreBtn = new Button { Text = "Center in waterfall", AutoSize = true };
        centreBtn.Click += (_, _) => CentreOnSelected();
        var delete = new Button { Text = "Delete", AutoSize = true };
        delete.Click += (_, _) => DeleteSelected();
        add.Click += (_, _) => AddFrequency();
        rename.Click += (_, _) => RenameSelected();
        none.Click += (_, _) =>
        {
            _filling = true;
            _ticked.Clear();
            foreach (ListViewItem it in _list.Items)
            {
                it.Checked = false;
            }
            _filling = false;
            UpdateSpan();
        };
        // Ticks every frequency shown, the opposite of Untick all (MrBungle, 2026-12-22). Ctrl+A still selects every row for Delete.
        var tickAll = new Button { Text = "Tick all", AutoSize = true };
        tickAll.Click += (_, _) =>
        {
            _filling = true;
            foreach (ListViewItem it in _list.Items)
            {
                it.Checked = true;
                _ticked.Add(it);
            }
            _filling = false;
            UpdateSpan();
        };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);
        buttons.Controls.Add(none);
        buttons.Controls.Add(tickAll);
        buttons.Controls.Add(add);
        buttons.Controls.Add(fcc);
        buttons.Controls.Add(centreBtn);
        buttons.Controls.Add(rename);
        buttons.Controls.Add(delete);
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
        var filterRow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false };
        filterRow.Controls.Add(_hideDead);
        filterRow.Controls.Add(_hiddenNote);
        Controls.Add(filterRow);
        Controls.Add(helpPanel);
        theme.Apply(this);
        _list.BackColor = theme.GridBack;
        _list.ForeColor = theme.Text;
        _hiddenNote.ForeColor = theme.DimText;
        foreach (ListViewItem it in _all)
        {
            Colour(it);
        }
        UpdateSpan();
        // Never narrower than the longest name, so nothing is cut off as names get longer.
        Shown += (_, _) =>
        {
            int longest = 0;
            foreach (ListViewItem item in _all)
            {
                longest = Math.Max(longest, TextRenderer.MeasureText(item.Text + "  " + item.SubItems[1].Text + "  " + item.SubItems[2].Text, _list.Font).Width + 30);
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

    public List<double> Selected => _all.Where(_ticked.Contains).Select(i => ((SavedFrequency)i.Tag!).Hz).ToList();

    // Saved frequencies removed with Delete (applied even if the window is cancelled, like renames).
    public List<double> Deleted { get; } = new();

    private ListViewItem MakeItem(SavedFrequency f, bool ticked)
    {
        var item = new ListViewItem((f.Hz / 1e6).ToString("0.0000", CultureInfo.InvariantCulture)) { Tag = f, UseItemStyleForSubItems = false };
        if (ticked)
        {
            _ticked.Add(item);
        }
        char status = LicenseStatus(f);
        item.SubItems.Add(status switch { 'A' => "Active", 'E' => "Expired", 'C' => "Cancelled", 'T' => "Terminated", _ => "" });
        item.SubItems.Add(f.Name);
        Colour(item);
        return item;
    }

    private static bool IsDead(ListViewItem item) => item.SubItems.Count > 1 && item.SubItems[1].Text is "Expired" or "Cancelled" or "Terminated";

    // Active licenses in green (like FCC Search), dead ones dimmed; unknown ones (no callsign, nationwide) stay normal.
    private void Colour(ListViewItem item)
    {
        Color text = IsDead(item) ? _theme.DimText : _theme.Text;
        foreach (ListViewItem.ListViewSubItem sub in item.SubItems)
        {
            sub.ForeColor = text;
        }
        if (item.SubItems.Count > 1 && item.SubItems[1].Text == "Active")
        {
            item.SubItems[1].ForeColor = Color.FromArgb(30, 160, 80);
        }
    }

    private static readonly System.Text.RegularExpressions.Regex CallsignInName =
        new(@"\b([KW][A-Z]{2,3}\d{3,4}|[KW][A-Z]\d{2,4}|[A-Z]{3}\d{3})\b", System.Text.RegularExpressions.RegexOptions.Compiled);

    // The license status for a saved frequency: from the FCC data when its name holds a callsign (and that
    // download exists), else from a status word in the name (FCC Search adds "[CANCELLED]" etc.).
    private char LicenseStatus(SavedFrequency f)
    {
        string name = f.Name ?? "";
        foreach (System.Text.RegularExpressions.Match m in CallsignInName.Matches(name.ToUpperInvariant()))
        {
            if (!FccData.HasData)
            {
                break;
            }
            try
            {
                _byCall ??= FccData.Records.GroupBy(r => r.Callsign, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);
            }
            catch
            {
                break;
            }
            if (_byCall.TryGetValue(m.Groups[1].Value, out List<FccRecord>? recs) && recs.Count > 0)
            {
                FccRecord? onFreq = recs.FirstOrDefault(r => Math.Abs(r.Mhz * 1e6 - f.Hz) < 1000);
                return (onFreq ?? recs.OrderByDescending(r => r.Status == 'A').First()).Status;
            }
        }
        string up = name.ToUpperInvariant();
        if (up.Contains("ACTIVE")) return 'A';
        if (up.Contains("CANCELLED") || up.Contains("CANCELED")) return 'C';
        if (up.Contains("EXPIRED")) return 'E';
        if (up.Contains("TERMINATED")) return 'T';
        return '\0';
    }

    // Active first, then unknown (no callsign), then the dead ones.
    private static int LicenseRank(string status) => status switch { "Active" => 0, "" => 1, "Expired" => 2, "Cancelled" => 3, _ => 4 };

    // Fills the list from _all, leaving out dead licenses when that box is ticked. Hidden rows keep their tick.
    private void ShowRows()
    {
        _filling = true;
        _list.BeginUpdate();
        _list.Items.Clear();
        int hidden = 0;
        double Hz(ListViewItem i) => ((SavedFrequency)i.Tag!).Hz;
        IOrderedEnumerable<ListViewItem> sorted = _sortColumn switch
        {
            1 => _sortDescending
                ? _all.OrderByDescending(i => LicenseRank(i.SubItems[1].Text)).ThenBy(Hz)
                : _all.OrderBy(i => LicenseRank(i.SubItems[1].Text)).ThenBy(Hz),
            2 => _sortDescending
                ? _all.OrderByDescending(i => i.SubItems[2].Text, StringComparer.CurrentCultureIgnoreCase).ThenBy(Hz)
                : _all.OrderBy(i => i.SubItems[2].Text.Length == 0 ? 1 : 0).ThenBy(i => i.SubItems[2].Text, StringComparer.CurrentCultureIgnoreCase).ThenBy(Hz),
            _ => _sortDescending ? _all.OrderByDescending(Hz) : _all.OrderBy(Hz),
        };
        for (int c = 0; c < _list.Columns.Count && c < Headers.Length; c++)
        {
            _list.Columns[c].Text = Headers[c] + (c == _sortColumn ? (_sortDescending ? " \u25BC" : " \u25B2") : "");
        }
        foreach (ListViewItem it in sorted)
        {
            if (_hideDead.Checked && IsDead(it))
            {
                hidden++;
                continue;
            }
            _list.Items.Add(it);
            it.Checked = _ticked.Contains(it);
        }
        _list.EndUpdate();
        _filling = false;
        int dead = _all.Count(IsDead);
        _hiddenNote.Text = hidden > 0 ? $"{hidden} hidden" : dead > 0 ? $"{dead} dead license{(dead == 1 ? "" : "s")} in the list" : "";
        if (IsHandleCreated)
        {
            UpdateSpan();
        }
    }

    private void FitColumns()
    {
        if (_list.Columns.Count == 3)
        {
            _list.Columns[2].Width = Math.Max(200, _list.ClientSize.Width - _list.Columns[0].Width - _list.Columns[1].Width - 4);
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
        string what = pick.Count == 1 ? $"{pick[0].Text} {pick[0].SubItems[2].Text}".Trim() : $"these {pick.Count} frequencies";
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
            _all.Remove(it);
            _ticked.Remove(it);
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

    // Set by the main window: builds the FCC Search window, and saves a frequency it picks straight into settings.
    public Func<Action<double, string>, Form>? FccSearchFactory { get; set; }
    public Action<double, string>? SaveToSettings { get; set; }
    private Form? _fcc;

    // Set by the main window: makes this frequency the one the waterfall centres on and the meters show.
    public Action<double>? CentreOn { get; set; }

    private void CentreOnSelected()
    {
        if (CentreOn == null || _list.SelectedItems.Count == 0 || _list.SelectedItems[0].Tag is not SavedFrequency sf)
        {
            return;
        }
        ListViewItem row = _list.SelectedItems[0];
        // It has to be decoded to be shown, so tick it if it isn't.
        _mouseOffBox = false;
        if (!row.Checked)
        {
            row.Checked = true;
        }
        CentreOn(sf.Hz);
    }

    private void OpenFccSearch()
    {
        if (FccSearchFactory == null)
        {
            return;
        }
        // The frequency picked in the list goes straight into the search.
        string? mhz = _list.SelectedItems.Count > 0 ? _list.SelectedItems[0].Text : null;
        if (_fcc == null || _fcc.IsDisposed)
        {
            _fcc = FccSearchFactory((hz, name) =>
            {
                SaveToSettings?.Invoke(hz, name);
                ShowSaved(hz, name);
            });
            _fcc.Show(this);
        }
        else
        {
            _fcc.Activate();
        }
        if (mhz != null && _fcc is FccSearchForm f)
        {
            f.SearchFor(mhz);
        }
    }

    // A frequency FCC Search just saved: rename its row, or add it (unticked) if it's new.
    private void ShowSaved(double hz, string name)
    {
        ListViewItem? row = _all.FirstOrDefault(i => Math.Abs(((SavedFrequency)i.Tag!).Hz - hz) < 1000);
        if (row != null)
        {
            var sf = (SavedFrequency)row.Tag!;
            sf.Name = name;
            row.SubItems[2].Text = name;
            char st = LicenseStatus(sf);
            row.SubItems[1].Text = st switch { 'A' => "Active", 'E' => "Expired", 'C' => "Cancelled", 'T' => "Terminated", _ => "" };
            Colour(row);
            Renamed.Remove(sf.Hz);
        }
        else
        {
            _all.Add(MakeItem(new SavedFrequency { Hz = hz, Name = name }, false));
            Deleted.RemoveAll(d => Math.Abs(d - hz) < 1000);
        }
        ShowRows();
    }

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
        ListViewItem renamed = _list.SelectedItems[0];
        renamed.SubItems[2].Text = name;
        char st = LicenseStatus(sf);
        renamed.SubItems[1].Text = st switch { 'A' => "Active", 'E' => "Expired", 'C' => "Cancelled", 'T' => "Terminated", _ => "" };
        Colour(renamed);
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
        if (_all.Any(i => Math.Abs(((SavedFrequency)i.Tag!).Hz - hz) < 1000))
        {
            return;
        }
        var sf = new SavedFrequency { Hz = hz, Name = name.Text.Trim() };
        Added.Add(sf);
        _all.Add(MakeItem(sf, true));
        ShowRows();
        Deleted.RemoveAll(d => Math.Abs(d - hz) < 1);
        UpdateSpan();
    }
}
