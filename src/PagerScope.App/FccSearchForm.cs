// Produced by MrBungle
// 2026-12-21

using System.Globalization;
using System.Text.RegularExpressions;

namespace PagerScope.App;

// Radio > FCC Search: type a frequency (929.6625, 929.6 for everything starting with it, or 929-932 for a range),
// a callsign or part of a name or town (Spok, Portland), and see every paging license that matches:
// who owns it, whether it is still active, and where the transmitter is.
public sealed class FccSearchForm : Form
{
    private readonly AppSettings _settings;
    private readonly Action<double, string> _save;
    private readonly ComboBox _query = new() { Width = 260, DropDownStyle = ComboBoxStyle.DropDown };
    private readonly TextBox _state = new() { Width = 40, CharacterCasing = CharacterCasing.Upper, MaxLength = 2, PlaceholderText = "All" };
    private readonly TextBox _home = new() { Width = 170, PlaceholderText = "e.g. 41.2345, -112.0123" };
    private readonly CheckBox _activeOnly = new() { Text = "Active licenses only", AutoSize = true };
    private readonly DataGridView _grid = new()
    {
        Dock = DockStyle.Fill,
        ReadOnly = true,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        AllowUserToResizeRows = false,
        RowHeadersVisible = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        MultiSelect = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None,
    };
    private readonly InstantTips _statusTip = Tips.Fast();
    private readonly Label _status = new() { Dock = DockStyle.Bottom, Height = 24, Padding = new Padding(8, 4, 8, 0), UseMnemonic = false };
    private readonly Button _download = new() { AutoSize = true };
    private readonly Button _locate = new() { Text = "Find me", AutoSize = true };
    private readonly Button _add = new() { Text = "Add to saved frequencies", AutoSize = true, Enabled = false };
    private readonly InstantTips _tips = Tips.Fast();
    private Color _dim = Color.Gray;
    private readonly Label _dataDate = new() { AutoSize = true, Margin = new Padding(10, 0, 0, 0), UseMnemonic = false };
    private readonly Label _empty = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, UseMnemonic = false, Font = new Font("Segoe UI", 10f) };
    private List<(FccRecord Rec, double Miles)> _shown = new();

    // MrBungle, 2026-12-23: a faint transmitter tower sending out waves fills the empty window,
    // above the "Type a frequency..." hint. Drawn, not an image, so it stays sharp at any size.
    private static void DrawTower(Graphics g, Rectangle area)
    {
        int room = area.Height / 2 - 30; // space above the centred hint text
        if (room < 80 || area.Width < 160)
        {
            return;
        }
        // The site name below the hint, in the tower's colour (MrBungle, 2026-12-23).
        using (var siteFont = new Font("Segoe UI Semibold", 26f))
        using (var siteBrush = new SolidBrush(Color.FromArgb(140, 0x4F, 0xD0, 0x8A)))
        {
            const string site = "pagerview.com";
            SizeF sz = g.MeasureString(site, siteFont);
            g.DrawString(site, siteFont, siteBrush, (area.Width - sz.Width) / 2f, area.Height / 2f + 24);
        }
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        float h = Math.Min((room - 10) / 1.32f, 260); // the outer wave reaches 0.3 h above the tower
        float cx = area.Width / 2f;
        float top = area.Height / 2f - 30 - h;
        float baseY = top + h;
        float half = h * 0.22f;
        Color c = Color.FromArgb(102, 0x4F, 0xD0, 0x8A); // PagerView green, 40%
        using var pen = new Pen(c, Math.Max(2f, h / 110f)) { LineJoin = System.Drawing.Drawing2D.LineJoin.Round };
        using var thin = new Pen(c, Math.Max(1.2f, h / 200f));
        float mastTop = top + h * 0.18f;
        // Legs of the lattice tower.
        g.DrawLine(pen, cx - half, baseY, cx, mastTop);
        g.DrawLine(pen, cx + half, baseY, cx, mastTop);
        // Cross bracing.
        int bays = 5;
        for (int i = 0; i < bays; i++)
        {
            float y0 = baseY - (baseY - mastTop) * i / bays;
            float y1 = baseY - (baseY - mastTop) * (i + 1) / bays;
            float w0 = half * (1 - (float)i / bays);
            float w1 = half * (1 - (float)(i + 1) / bays);
            g.DrawLine(thin, cx - w0, y0, cx + w1, y1);
            g.DrawLine(thin, cx + w0, y0, cx - w1, y1);
            g.DrawLine(thin, cx - w1, y1, cx + w1, y1);
        }
        // Antenna whip and the beacon at the top.
        g.DrawLine(pen, cx, mastTop, cx, top + h * 0.04f);
        float r = Math.Max(3f, h / 40f);
        using (var dot = new SolidBrush(c))
        {
            g.FillEllipse(dot, cx - r, top + h * 0.04f - r, 2 * r, 2 * r);
        }
        // Radio waves on both sides.
        float wy = top + h * 0.04f;
        for (int i = 1; i <= 3; i++)
        {
            float rr = h * 0.1f * i;
            using var wave = new Pen(Color.FromArgb(102 - 22 * (i - 1), c), pen.Width);
            g.DrawArc(wave, cx - rr, wy - rr, 2 * rr, 2 * rr, -40, 80);
            g.DrawArc(wave, cx - rr, wy - rr, 2 * rr, 2 * rr, 140, 80);
        }
    }

    public FccSearchForm(AppSettings settings, Theme theme, Action<double, string> saveFrequency)
    {
        _settings = settings;
        _save = saveFrequency;
        Text = "FCC Search";
        Icon = Branding.AppIcon;
        StartPosition = FormStartPosition.CenterScreen;
        WindowMemory.Attach(this, "FccSearch");
        Size = new Size(1330, 632); // MrBungle's chosen default (2026-12-21): everything fits without resizing
        MinimumSize = new Size(760, 360);
        Font = new Font("Segoe UI", 9f);
        Padding = new Padding(10, 8, 10, 6);

        // Search bar: one wide box and the main button, like a browser or Explorer search.
        _query.Font = new Font("Segoe UI", 11f);
        _query.Dock = DockStyle.Fill;
        _query.Margin = new Padding(0, 0, 8, 0);
        var search = new Button { Text = "Search", Width = 96, Height = _query.Height + 2, Margin = new Padding(0), Font = new Font("Segoe UI", 9.5f, FontStyle.Bold) };
        var bar = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, RowCount = 2, Margin = new Padding(0) };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var heading = new Label { Text = "Search by frequency, callsign or name", AutoSize = true, Font = new Font("Segoe UI", 9f, FontStyle.Bold), Margin = new Padding(0, 0, 0, 4) };
        bar.Controls.Add(heading, 0, 0);
        bar.SetColumnSpan(heading, 2);
        bar.Controls.Add(_query, 0, 1);
        bar.Controls.Add(search, 1, 1);

        var hint = new Label
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            Padding = new Padding(0, 4, 0, 8),
            UseMnemonic = false,
            ForeColor = theme.DimText,
            Text = "Try 929.6625 (one frequency), 931.4 (everything starting with it), 929-932 (a range), a callsign, or Spok / Portland (a name or town).",
        };

        // Filters, on one tidy row: each label sits level with its box.
        var filters = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 7, RowCount = 1, Margin = new Padding(0), Padding = new Padding(0, 0, 0, 8) };
        for (int c = 0; c < 7; c++)
        {
            filters.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        }
        Label FilterLabel(string text) => new() { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 6, 0) };
        _state.Anchor = AnchorStyles.Left;
        _state.Margin = new Padding(0, 0, 20, 0);
        _home.Anchor = AnchorStyles.Left;
        _home.Width = 190;
        _home.Margin = new Padding(0, 0, 6, 0);
        _locate.Anchor = AnchorStyles.Left;
        _locate.Margin = new Padding(0, 0, 20, 0);
        _activeOnly.Anchor = AnchorStyles.Left;
        _activeOnly.Margin = new Padding(0);
        filters.Controls.Add(FilterLabel("State:"), 0, 0);
        filters.Controls.Add(_state, 1, 0);
        filters.Controls.Add(FilterLabel("My location:"), 2, 0);
        filters.Controls.Add(_home, 3, 0);
        filters.Controls.Add(_locate, 4, 0);
        filters.Controls.Add(_activeOnly, 5, 0);

        // Bottom row, Windows dialog style: data on the left, actions on the right.
        var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 4, RowCount = 1, Padding = new Padding(0, 8, 0, 0) };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var close = new Button { Text = "Close", MinimumSize = new Size(88, 28), AutoSize = true, DialogResult = DialogResult.Cancel, Margin = new Padding(8, 0, 0, 0) };
        _add.MinimumSize = new Size(88, 28);
        _add.Margin = new Padding(8, 0, 0, 0);
        _download.MinimumSize = new Size(88, 28);
        _download.Margin = new Padding(0);
        _dataDate.Anchor = AnchorStyles.Left;
        _dataDate.ForeColor = theme.DimText;
        bottom.Controls.Add(_download, 0, 0);
        bottom.Controls.Add(_dataDate, 1, 0);
        bottom.Controls.Add(_add, 2, 0);
        bottom.Controls.Add(close, 3, 0);
        // Opened from Channels to decode the window is not a dialog, so DialogResult alone doesn't close it.
        close.Click += (_, _) => Close();
        CancelButton = close;
        AcceptButton = search;

        _status.Dock = DockStyle.Bottom;
        _status.Height = 26;
        _status.Padding = new Padding(2, 6, 0, 0);
        _status.TextAlign = ContentAlignment.MiddleLeft;

        _tips.SetToolTip(_download,
            "Gets the newest copy of the FCC's license database (data.fcc.gov), which the FCC refreshes every week.\n" +
            "It downloads about 90 MB (paging licenses plus the 929 MHz private paging licenses), keeps only the paging\n" +
            "frequencies (about 10 MB) and deletes the rest. Takes a minute or two and shows its progress. Nothing about you is sent.");
        _tips.SetToolTip(_add, "Saves the picked frequency to your Saved frequencies list (double-click a row does the same).");
        _tips.SetToolTip(_activeOnly, "Show only licenses the FCC lists as active. Untick to see expired, cancelled and terminated ones too.");
        _tips.SetToolTip(_home, "Optional: where you are, as latitude, longitude (like 41.2345, -112.0123).\nWith it, results are sorted by distance and the Miles column fills in. It stays on this PC.");
        _tips.SetToolTip(_locate, "Asks Windows where this PC is (it uses nearby Wi-Fi, like a phone does) and fills in My location.\n" +
            "Windows location must be turned on (Settings > Privacy > Location). Nothing is sent anywhere by PagerView.");
        _tips.SetToolTip(_state, "Two-letter state, like UT, to see only that state. Empty = every state. It starts empty each time.");
        _tips.SetToolTip(_query, "Type a frequency, callsign, company or town and press Enter. Your past searches are in the list.");

        // Results table: fixed widths for the short columns, the two text columns share what's left.
        AddColumn("MHz", 84, DataGridViewContentAlignment.MiddleRight);
        AddColumn("Callsign", 92);
        AddColumn("Status", 84);
        AddColumn("Carrier", 130);
        AddColumn("Licensee", 0, fill: 40);
        AddColumn("Site", 0, fill: 60);
        AddColumn("State", 50, DataGridViewContentAlignment.MiddleCenter);
        AddColumn("ERP (W)", 80, DataGridViewContentAlignment.MiddleRight);
        AddColumn("Height (ft)", 96, DataGridViewContentAlignment.MiddleRight);
        AddColumn("Miles", 60, DataGridViewContentAlignment.MiddleRight);
        AddColumn("Expires", 100, DataGridViewContentAlignment.MiddleCenter);
        AddColumn("Service", 104);
        _grid.BorderStyle = BorderStyle.FixedSingle;
        _grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        _grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        _grid.ColumnHeadersHeight = 30;
        _grid.RowTemplate.Height = 26;
        _grid.EnableHeadersVisualStyles = false;

        var gridHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0) };
        gridHost.Controls.Add(_grid);
        gridHost.Controls.Add(_empty);
        _empty.BringToFront();
        _empty.Paint += (_, e) => DrawTower(e.Graphics, _empty.ClientRectangle);

        Controls.Add(gridHost);
        Controls.Add(_status);
        Controls.Add(bottom);
        Controls.Add(filters);
        Controls.Add(hint);
        Controls.Add(bar);
        theme.Apply(this);
        theme.ApplyGrid(_grid);
        hint.ForeColor = theme.DimText;
        _dataDate.ForeColor = theme.DimText;
        _empty.ForeColor = theme.DimText;
        _dim = Blend(theme.Text, theme.GridBack, 0.45f);
        // Short columns are at least as wide as their (bold) headings, so none reads "St...".
        foreach (DataGridViewColumn col in _grid.Columns)
        {
            if (col.AutoSizeMode != DataGridViewAutoSizeColumnMode.Fill)
            {
                col.Width = Math.Max(col.Width, col.GetPreferredWidth(DataGridViewAutoSizeColumnMode.ColumnHeader, true) + 8);
            }
        }
        _empty.BackColor = theme.GridBack;
        _grid.ColumnHeadersDefaultCellStyle.Font = new Font(Font, FontStyle.Bold);
        _grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
        _grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
        _grid.DefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
        _grid.AlternatingRowsDefaultCellStyle.BackColor = Blend(theme.GridBack, theme.Text, 0.05f);

        foreach (string h in _settings.FccHistory)
        {
            _query.Items.Add(h);
        }
        // The state filter starts empty every time (MrBungle, 2026-12-21): a remembered state hid results.
        _home.Text = _settings.FccHome;
        _activeOnly.Checked = _settings.FccActiveOnly;

        search.Click += (_, _) => RunSearch(remember: true);
        _query.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                RunSearch(remember: true);
            }
        };
        _query.SelectionChangeCommitted += (_, _) => BeginInvoke(() => RunSearch(remember: true));
        _activeOnly.CheckedChanged += (_, _) => RunSearch(remember: false);
        _state.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                RunSearch(remember: false);
            }
        };
        _state.Leave += (_, _) => RunSearch(remember: false);
        _home.Leave += (_, _) => RunSearch(remember: false);
        _grid.SelectionChanged += (_, _) => _add.Enabled = _grid.SelectedRows.Count > 0;
        _grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0)
            {
                AddSelected();
            }
        };
        // Right-click a license: open AntennaSearch's map at its transmitter site (MrBungle, 2026-12-22). Their site
        // can't search by callsign, but its map takes coordinates in the link.
        var menu = new ContextMenuStrip();
        var onMap = new ToolStripMenuItem("Show on AntennaSearch", null, (_, _) => ShowOnAntennaSearch());
        var addItem = new ToolStripMenuItem("Add to saved frequencies", null, (_, _) => AddSelected());
        // Search for everything under the same callsign (all its frequencies and sites) (MrBungle, 2026-12-23).
        var byCall = new ToolStripMenuItem("Search this callsign", null, (_, _) =>
        {
            if (_grid.SelectedRows.Count > 0 && _grid.SelectedRows[0].Tag is FccRecord rec && rec.Callsign.Length > 0)
            {
                SearchFor(rec.Callsign);
            }
        });
        menu.Items.Add(byCall);
        menu.Items.Add(onMap);
        menu.Items.Add(addItem);
        menu.Opening += (_, e) =>
        {
            FccRecord? r = _grid.SelectedRows.Count > 0 ? _grid.SelectedRows[0].Tag as FccRecord : null;
            if (r == null)
            {
                e.Cancel = true;
                return;
            }
            byCall.Enabled = r.Callsign.Length > 0;
            byCall.Text = byCall.Enabled ? $"Search callsign {r.Callsign}" : "Search this callsign (none listed)";
            onMap.Enabled = !double.IsNaN(r.Lat) && !double.IsNaN(r.Lon);
            onMap.Text = onMap.Enabled ? "Show on AntennaSearch" : "Show on AntennaSearch (no site listed for this license)";
        };
        _grid.ContextMenuStrip = menu;
        _grid.CellMouseDown += (_, e) =>
        {
            if (e.Button == MouseButtons.Right && e.RowIndex >= 0)
            {
                _grid.ClearSelection();
                _grid.Rows[e.RowIndex].Selected = true;
                _grid.CurrentCell = _grid.Rows[e.RowIndex].Cells[Math.Max(0, e.ColumnIndex)];
            }
        };
        _add.Click += (_, _) => AddSelected();
        _download.Click += (_, _) => Download();
        _locate.Click += async (_, _) => await LocateAsync();
        FormClosing += (_, _) => SaveFilters();
        Shown += (_, _) =>
        {
            _query.Focus();
            UpdateDataStatus();
        };
    }

    private void AddColumn(string header, int width, DataGridViewContentAlignment align = DataGridViewContentAlignment.MiddleLeft, int fill = 0)
    {
        var c = new DataGridViewTextBoxColumn { HeaderText = header, SortMode = DataGridViewColumnSortMode.Automatic };
        if (fill > 0)
        {
            c.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            c.FillWeight = fill;
            c.MinimumWidth = 120;
        }
        else
        {
            c.Width = width;
        }
        c.DefaultCellStyle.Alignment = align;
        c.HeaderCell.Style.Alignment = align;
        _grid.Columns.Add(c);
    }

    private static Color Blend(Color a, Color b, float t) =>
        Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    private void UpdateDataStatus()
    {
        DateTime? date = FccData.DataDate;
        _download.Text = date == null ? "Download FCC data..." : "Update FCC data...";
        _dataDate.Text = date == null ? "No FCC data yet" : $"FCC data from {date:MMMM d, yyyy}";
        if (_grid.Rows.Count == 0)
        {
            ShowEmpty(date == null
                ? "No FCC data yet.\n\nClick Download FCC data below. It takes a minute or two."
                : "Type a frequency, callsign or name above and press Enter.");
        }
    }

    // The message in the middle of the empty table (before a search, or when nothing matched).
    private void ShowEmpty(string? text)
    {
        _empty.Text = text ?? "";
        _empty.Visible = text != null;
    }

    private void SaveFilters()
    {
        _settings.FccHome = _home.Text.Trim();
        _settings.FccActiveOnly = _activeOnly.Checked;
        _settings.Save();
    }

    private void Remember(string q)
    {
        _settings.FccHistory.RemoveAll(h => string.Equals(h, q, StringComparison.OrdinalIgnoreCase));
        _settings.FccHistory.Insert(0, q);
        if (_settings.FccHistory.Count > 25)
        {
            _settings.FccHistory.RemoveRange(25, _settings.FccHistory.Count - 25);
        }
        _query.BeginUpdate();
        _query.Items.Clear();
        foreach (string h in _settings.FccHistory)
        {
            _query.Items.Add(h);
        }
        _query.EndUpdate();
        _query.Text = q;
        _query.SelectionStart = q.Length;
    }

    private static readonly Regex CallsignLike = new(@"^[A-Z]{1,3}[0-9][A-Z0-9]{0,4}$|^[A-Z]{3,4}[0-9]{2,3}$", RegexOptions.Compiled);
    private static readonly Regex Range = new(@"^\s*(\d+(?:\.\d+)?)\s*(?:-|to)\s*(\d+(?:\.\d+)?)\s*$", RegexOptions.Compiled);

    // Fills the search box and searches, e.g. for the frequency picked in Channels to decode (MrBungle, 2026-12-23).
    public void SearchFor(string query)
    {
        _query.Text = query;
        RunSearch(remember: true);
    }

    private void RunSearch(bool remember)
    {
        string q = _query.Text.Trim();
        if (q.Length == 0)
        {
            return;
        }
        if (!FccData.HasData)
        {
            UpdateDataStatus();
            return;
        }
        if (remember)
        {
            Remember(q);
        }
        SaveFilters();

        Func<FccRecord, bool> match;
        Match m = Range.Match(q);
        string upper = q.ToUpperInvariant();
        if (m.Success)
        {
            double a = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            double b = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            double lo = Math.Min(a, b), hi = Math.Max(a, b);
            match = r => r.Mhz >= lo - 0.00001 && r.Mhz <= hi + 0.00001;
        }
        else if (double.TryParse(q, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
        {
            // Prefix match on the frequency, so 931.4 finds 931.4000 to 931.4999 and 931.4375 finds just that one.
            string prefix = q.TrimEnd('0');
            if (prefix.EndsWith('.'))
            {
                prefix = prefix.TrimEnd('.');
            }
            match = r => r.Mhz.ToString("0.00000", CultureInfo.InvariantCulture).StartsWith(prefix, StringComparison.Ordinal);
        }
        else if (CallsignLike.IsMatch(upper))
        {
            match = r => r.Callsign.StartsWith(upper, StringComparison.Ordinal);
        }
        else
        {
            match = r => r.Licensee.Contains(q, StringComparison.OrdinalIgnoreCase)
                         || r.Carrier.Contains(q, StringComparison.OrdinalIgnoreCase)
                         || r.City.Contains(q, StringComparison.OrdinalIgnoreCase)
                         || r.Address.Contains(q, StringComparison.OrdinalIgnoreCase);
        }

        string state = _state.Text.Trim().ToUpperInvariant();
        bool activeOnly = _activeOnly.Checked;
        bool haveHome = TryHome(out double homeLat, out double homeLon);

        var found = new List<(FccRecord, double)>();
        foreach (FccRecord r in FccData.Records)
        {
            if (activeOnly && r.Status != 'A')
            {
                continue;
            }
            if (state.Length > 0 && r.State != state)
            {
                continue;
            }
            if (!match(r))
            {
                continue;
            }
            double miles = haveHome && !double.IsNaN(r.Lat) ? FccData.Miles(homeLat, homeLon, r.Lat, r.Lon) : double.NaN;
            found.Add((r, miles));
        }
        _shown = haveHome
            ? found.OrderBy(x => double.IsNaN(x.Item2) ? double.MaxValue : x.Item2).ThenBy(x => x.Item1.Mhz).ToList()
            : found.OrderBy(x => x.Item1.Mhz).ThenBy(x => x.Item1.State).ThenBy(x => x.Item1.City).ToList();

        const int max = 3000;
        _grid.SuspendLayout();
        _grid.Rows.Clear();
        var rows = new List<DataGridViewRow>();
        foreach ((FccRecord r, double miles) in _shown.Take(max))
        {
            var row = new DataGridViewRow();
            row.CreateCells(_grid,
                r.Mhz.ToString("0.0000", CultureInfo.InvariantCulture),
                r.Callsign,
                r.StatusText,
                r.Carrier,
                r.Licensee,
                string.Join(", ", new[] { r.Address, r.City }.Where(s => s.Length > 0)),
                r.State,
                r.ErpW > 0 ? r.ErpW.ToString("#,0", CultureInfo.InvariantCulture) : "",
                r.HeightM > 0 ? (r.HeightM * 3.28084).ToString("0", CultureInfo.InvariantCulture) : "",
                double.IsNaN(miles) ? "" : miles.ToString(miles < 10 ? "0.0" : "0", CultureInfo.InvariantCulture),
                r.Expires,
                r.ServiceText);
            row.Tag = r;
            // Active in green, dead licenses dimmed, so the live ones stand out at a glance.
            row.Cells[2].Style.ForeColor = r.Status == 'A' ? Color.FromArgb(30, 160, 80) : _dim;
            if (r.Status != 'A')
            {
                row.DefaultCellStyle.ForeColor = _dim;
            }
            rows.Add(row);
        }
        _grid.Rows.AddRange(rows.ToArray());
        _grid.ResumeLayout();
        _grid.ClearSelection();
        _add.Enabled = false;

        string more = _shown.Count > max ? $", showing the first {max:N0} (add a state to narrow it down)" : "";
        string filters = (activeOnly ? "active licenses" : "all licenses") + (state.Length > 0 ? " in " + state : "");
        _status.Text = $"{_shown.Count:N0} result{(_shown.Count == 1 ? "" : "s")} for \"{q}\" ({filters}){more}"
                       + (haveHome ? ", nearest first." : ".")
                       + (haveHome || _home.Text.Trim().Length == 0 ? "" : "  My location isn't readable: type it like 41.2345, -112.0123");
        // MrBungle, 2026-12-26: Spok's 929.6125/929.6625 showed only cancelled licenses yet were busy. Many 929/931 MHz
        // paging channels are nationwide licenses whose towers aren't listed with the FCC, so say so when a paging
        // frequency has no live license with a tower on it.
        bool pagingFreq = double.TryParse(q, NumberStyles.Float, CultureInfo.InvariantCulture, out double qMhz) && qMhz >= 929 && qMhz < 932;
        string nationwide = pagingFreq && !FccData.Records.Any(r => match(r) && r.Status == 'A' && !double.IsNaN(r.Lat))
            ? "No live license with a tower is listed here, but many 929 and 931 MHz paging channels are nationwide licenses whose towers aren't listed with the FCC, so the channel can still be busy (Spok and American Messaging run this way)."
            : "";
        if (nationwide.Length > 0)
        {
            _status.Text += "  Nationwide channel? Towers often aren't listed.";
            _statusTip.SetToolTip(_status, nationwide);
        }
        else
        {
            _statusTip.SetToolTip(_status, "");
        }
        ShowEmpty(_shown.Count > 0 ? null
            : nationwide.Length > 0 ? $"No active license with a tower for \"{q}\".\n\n{nationwide}"
            : activeOnly ? $"Nothing found for \"{q}\".\n\nTry fewer digits, another state, or untick Active licenses only."
            : $"Nothing found for \"{q}\".\n\nTry fewer digits or another state.");
    }

    private bool TryHome(out double lat, out double lon)
    {
        lat = lon = double.NaN;
        string[] parts = _home.Text.Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 2
               && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out lat)
               && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out lon)
               && Math.Abs(lat) <= 90 && Math.Abs(lon) <= 180;
    }

    private void ShowOnAntennaSearch()
    {
        if (_grid.SelectedRows.Count == 0 || _grid.SelectedRows[0].Tag is not FccRecord r || double.IsNaN(r.Lat) || double.IsNaN(r.Lon))
        {
            return;
        }
        string url = "https://www.antennasearch.com/map?q=" + Uri.EscapeDataString(
            r.Lat.ToString("0.######", CultureInfo.InvariantCulture) + "," + r.Lon.ToString("0.######", CultureInfo.InvariantCulture));
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = url, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Couldn't open the browser: " + ex.Message, Text);
        }
    }

    private void AddSelected()
    {
        if (_grid.SelectedRows.Count == 0 || _grid.SelectedRows[0].Tag is not FccRecord r)
        {
            return;
        }
        string suggested = $"{(r.Carrier.Length > 0 ? r.Carrier : r.Licensee)} {r.City} {r.Callsign}".Trim();
        if (r.Status != 'A')
        {
            suggested += " " + r.StatusText.ToUpperInvariant();
        }
        var sf = new SavedFrequency { Hz = Math.Round(r.Mhz * 1e6 / 100) * 100, Name = suggested };
        string? name = ChannelsForm.AskName(sf, this);
        if (name == null)
        {
            return;
        }
        _save(sf.Hz, name);
        _status.Text = $"Saved {sf.Hz / 1e6:0.0000} MHz as {name}. Tick it in Channels... to decode it.";
    }

    private void Download()
    {
        using var dlg = new FccDownloadForm(this);
        dlg.ShowDialog(this);
        UpdateDataStatus();
        if (dlg.DialogResult == DialogResult.OK && _query.Text.Trim().Length > 0)
        {
            RunSearch(remember: false);
        }
        else if (dlg.DialogResult == DialogResult.OK)
        {
            _status.Text = $"FCC data updated ({FccData.Records.Count:N0} frequencies). Type a search above.";
        }
    }

    private async Task LocateAsync()
    {
        _locate.Enabled = false;
        string old = _status.Text;
        _status.Text = "Asking Windows where this PC is...";
        try
        {
            (double lat, double lon, double accuracy)? fix = await WindowsLocation.GetAsync();
            if (IsDisposed)
            {
                return;
            }
            if (fix == null)
            {
                _status.Text = "Windows couldn't tell where this PC is. Check Settings > Privacy > Location is on, or type your location in.";
                return;
            }
            _home.Text = string.Create(CultureInfo.InvariantCulture, $"{fix.Value.lat:0.0000}, {fix.Value.lon:0.0000}");
            SaveFilters();
            _status.Text = $"Location found (to about {fix.Value.accuracy:0} m).";
            if (_query.Text.Trim().Length > 0)
            {
                RunSearch(remember: false);
            }
        }
        finally
        {
            if (!IsDisposed)
            {
                _locate.Enabled = true;
            }
        }
    }
}

// The progress window for Update FCC data: a bar, what it's doing, and Stop.
internal sealed class FccDownloadForm : Form
{
    private readonly ProgressBar _bar = new() { Dock = DockStyle.Top, Height = 22, Maximum = 100 };
    private readonly Label _text = new() { Dock = DockStyle.Top, Height = 40, Padding = new Padding(0, 8, 0, 0), UseMnemonic = false };
    private readonly Button _stop = new() { Text = "Stop", AutoSize = true };
    private readonly CancellationTokenSource _cancel = new();
    private bool _finished;

    public FccDownloadForm(Form owner)
    {
        Text = "Updating FCC data";
        Icon = Branding.AppIcon;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(460, 130);
        Font = owner.Font;
        BackColor = owner.BackColor;
        ForeColor = owner.ForeColor;
        Padding = new Padding(12);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
        buttons.Controls.Add(_stop);
        Controls.Add(_text);
        Controls.Add(_bar);
        Controls.Add(buttons);
        _text.Text = "Connecting to the FCC...";
        _stop.Click += (_, _) =>
        {
            if (_finished)
            {
                Close();
            }
            else
            {
                _stop.Enabled = false;
                _text.Text = "Stopping...";
                _cancel.Cancel();
            }
        };
        FormClosing += (_, e) =>
        {
            if (!_finished)
            {
                e.Cancel = true; // wait for the download to stop cleanly
                _cancel.Cancel();
            }
        };
        Shown += async (_, _) => await RunAsync();
    }

    private async Task RunAsync()
    {
        try
        {
            await FccData.UpdateAsync((text, pct) =>
            {
                if (IsHandleCreated && !IsDisposed)
                {
                    BeginInvoke(() =>
                    {
                        _text.Text = text;
                        if (pct < 0)
                        {
                            _bar.Style = ProgressBarStyle.Marquee;
                        }
                        else
                        {
                            _bar.Style = ProgressBarStyle.Continuous;
                            _bar.Value = Math.Clamp(pct, 0, 100);
                        }
                    });
                }
            }, _cancel.Token);
            _finished = true;
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (OperationCanceledException)
        {
            Finish("Stopped. The FCC data you had before is unchanged.");
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Finish("Couldn't get the FCC data: " + ex.Message);
        }
    }

    private void Finish(string message)
    {
        _finished = true;
        _bar.Style = ProgressBarStyle.Continuous;
        _bar.Value = 0;
        _text.Text = message;
        _stop.Text = "Close";
        _stop.Enabled = true;
        DialogResult = DialogResult.None;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _cancel.Dispose();
        }
        base.Dispose(disposing);
    }
}
