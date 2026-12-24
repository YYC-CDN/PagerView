// Produced by MrBungle
// 2026-12-11

namespace PagerScope.App;

// View > Statistics...: live table like PDW's (this hour / today, numeric / alpha / other per mode),
// what happened to today's pages, and a bar per hour of today. Stays open and updates every second.
public sealed class StatisticsForm : Form
{
    private readonly PageStats _stats;
    private readonly Theme _theme;
    private readonly DataGridView _grid = new()
    {
        Dock = DockStyle.Top,
        Height = 205,
        ReadOnly = true,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        AllowUserToResizeRows = false,
        RowHeadersVisible = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
        ScrollBars = ScrollBars.None,
    };
    private readonly Label _summary = new() { Dock = DockStyle.Top, Height = 98, Padding = new Padding(6, 6, 6, 0) };
    private readonly Panel _chart = new() { Dock = DockStyle.Fill, MinimumSize = new Size(0, 120) };
    private readonly DataGridView _freqGrid = new()
    {
        Dock = DockStyle.Fill,
        ReadOnly = true,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        AllowUserToResizeRows = false,
        RowHeadersVisible = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
    };
    private readonly Func<double, string> _nameOf;
    private Font? _bold;
    private Label _chartTitle = new();

    // The frequency picked in the table, or null for all of them: the chart shows just that one (MrBungle, 2026-12-23).
    // Click a row to pick it, click it again to go back to all frequencies.
    private string? PickedFreqKey;

    // Right-click a frequency > Look it up in FCC Search (MrBungle, 2026-12-24). Gets the MHz text, e.g. "929.9375".
    public Action<string>? FccLookup { get; set; }
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };

    public StatisticsForm(PageStats stats, Theme theme, AppSettings settings, string logFolder, Func<double, string> nameOf)
    {
        _stats = stats;
        _nameOf = nameOf;
        _theme = theme;
        Text = "PagerView Statistics";
        Icon = Branding.AppIcon;
        StartPosition = FormStartPosition.CenterScreen;
        WindowMemory.Attach(this, "Statistics");
        Size = new Size(1000, 680);
        MinimumSize = new Size(820, 560);
        ShowInTaskbar = false;
        Font = new Font("Segoe UI", 9f);

        _grid.Columns.Add("mode", "Mode");
        foreach (string when in new[] { "This hour", "Today" })
        {
            foreach (string kind in new[] { "Numeric", "Alpha", "Other" })
            {
                var col = new DataGridViewTextBoxColumn { HeaderText = $"{when}\n{kind}", SortMode = DataGridViewColumnSortMode.NotSortable };
                col.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                _grid.Columns.Add(col);
            }
        }
        _grid.Columns[0].SortMode = DataGridViewColumnSortMode.NotSortable;
        _grid.Columns[0].FillWeight = 140;
        _grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.True;
        foreach (string mode in PageStats.Modes)
        {
            _grid.Rows.Add(mode);
        }
        _grid.Rows.Add("Total");
        _grid.Rows[^1].DefaultCellStyle.Font = new Font(Font, FontStyle.Bold);

        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 40, FlowDirection = FlowDirection.LeftToRight, Padding = new Padding(4, 6, 4, 4) };
        var toFile = new CheckBox { Text = "Write hourly statistics to a file", AutoSize = true, Checked = settings.StatsToFile, Margin = new Padding(3, 6, 12, 3) };
        toFile.CheckedChanged += (_, _) => { settings.StatsToFile = toFile.Checked; settings.Save(); };
        var tip = Tips.Fast();
        tip.SetToolTip(toFile, "Adds one line per finished hour to statistics-yyyy-MM.txt in " + logFolder);
        var open = new Button { Text = "Open folder", AutoSize = true };
        open.Click += (_, _) =>
        {
            try
            {
                Directory.CreateDirectory(logFolder);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(logFolder) { UseShellExecute = true });
            }
            catch
            {
                // Explorer couldn't open it; nothing else to do.
            }
        };
        var close = new Button { Text = "Close", AutoSize = true, DialogResult = DialogResult.Cancel };
        close.Click += (_, _) => Close();
        CancelButton = close;
        bottom.Controls.AddRange(new Control[] { toFile, open, close });

        _chartTitle = new Label { Text = "Pages per hour today (all frequencies)", Dock = DockStyle.Top, Height = 22, Padding = new Padding(6, 4, 0, 0), AutoEllipsis = true };
        var chartTitle = _chartTitle;

        // Frequencies today, busiest first, beside the hourly chart.
        foreach (var (head, weight, right) in new[] { ("Frequency", 95, false), ("Name", 320, false), ("This hour", 60, true), ("Today", 60, true), ("Shown", 60, true), ("Share", 55, true), ("Text clean", 110, true) })
        {
            var col = new DataGridViewTextBoxColumn { HeaderText = head, FillWeight = weight, SortMode = DataGridViewColumnSortMode.NotSortable };
            if (right)
            {
                col.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            }
            _freqGrid.Columns.Add(col);
        }
        _freqGrid.CellClick += (_, e) =>
        {
            if (e.RowIndex < 0)
            {
                return;
            }
            string? key = _freqGrid.Rows[e.RowIndex].Tag as string;
            PickedFreqKey = key == PickedFreqKey ? null : key;
            ShowPicked();
            _chart.Invalidate();
        };
        var freqMenu = new ContextMenuStrip();
        var lookUp = new ToolStripMenuItem("Look it up in FCC Search", null, (_, _) =>
        {
            if (_freqGrid.CurrentRow is DataGridViewRow r && r.Cells[0].Value is string mhz && mhz.Length > 0)
            {
                FccLookup?.Invoke(mhz);
            }
        }) { Font = new Font(freqMenu.Font, FontStyle.Bold) };
        freqMenu.Items.Add(lookUp);
        freqMenu.Opening += (_, e) => e.Cancel = FccLookup == null || _freqGrid.CurrentRow == null;
        _freqGrid.ContextMenuStrip = freqMenu;
        // Right-click picks the row under the mouse first, so the menu acts on that frequency.
        _freqGrid.CellMouseDown += (_, e) =>
        {
            if (e.Button == MouseButtons.Right && e.RowIndex >= 0)
            {
                _freqGrid.CurrentCell = _freqGrid.Rows[e.RowIndex].Cells[Math.Max(0, e.ColumnIndex)];
            }
        };
        var tip2 = Tips.Fast();
        tip2.SetToolTip(_freqGrid, "Today = every page decoded on that frequency, shown or hidden. Shown = pages that made it to your list.\n" +
            "Text clean = text pages today that came through whole (repaired ones included), and how many of those the decoder had to repair. " +
            "A low figure means a weak signal: try the antenna, LNA or a different spot.");
        var freqTitle = new Label { Text = "Frequencies today (busiest first)", Dock = DockStyle.Top, Height = 22, Padding = new Padding(6, 4, 0, 0) };
        // Wider, and the divider can be dragged, so long frequency names fit (MrBungle, 2026-12-22).
        var freqPanel = new Panel { Dock = DockStyle.Right, Width = 760, Padding = new Padding(4, 0, 6, 6) };
        var divider = new Splitter { Dock = DockStyle.Right, Width = 6, MinSize = 300, MinExtra = 300 };
        freqPanel.Controls.Add(_freqGrid);
        freqPanel.Controls.Add(freqTitle);
        var chartPanel = new Panel { Dock = DockStyle.Fill };
        chartPanel.Controls.Add(_chart);
        chartPanel.Controls.Add(chartTitle);
        var lower = new Panel { Dock = DockStyle.Fill };
        lower.Controls.Add(chartPanel);
        lower.Controls.Add(divider);
        lower.Controls.Add(freqPanel);
        lower.Resize += (_, _) =>
        {
            // Keep the frequency table at least 40% of the window, leaving the chart room too.
            int want = Math.Max(470, lower.ClientSize.Width * 2 / 5);
            if (freqPanel.Width < want && lower.ClientSize.Width - want > 320)
            {
                freqPanel.Width = want;
            }
        };
        _chart.Paint += PaintChart;
        _chart.Resize += (_, _) => _chart.Invalidate();
        typeof(Panel).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.SetValue(_chart, true);

        Controls.Add(lower);
        Controls.Add(_summary);
        Controls.Add(_grid);
        Controls.Add(bottom);

        theme.Apply(this);
        theme.ApplyGrid(_grid);
        theme.ApplyGrid(_freqGrid);
        _grid.CellBorderStyle = DataGridViewCellBorderStyle.Single;
        _chart.BackColor = theme.GridBack;

        _timer.Tick += (_, _) => Refresh2();
        Shown += (_, _) => { FitGrid(); Refresh2(); _grid.ClearSelection(); _freqGrid.ClearSelection(); _timer.Start(); };
        DpiChanged += (_, _) => FitGrid();
        FormClosed += (_, _) => _timer.Dispose();
    }

    private void Refresh2()
    {
        _stats.Roll(DateTime.Now);
        PageStats.Data d = _stats.D;
        var totals = new int[6];
        for (int r = 0; r < PageStats.Modes.Length; r++)
        {
            string mode = PageStats.Modes[r];
            for (int k = 0; k < 3; k++)
            {
                int h = PageStats.Get(d.HourCounts, mode, k), t = PageStats.Get(d.DayCounts, mode, k);
                totals[k] += h;
                totals[3 + k] += t;
                SetCell(r, 1 + k, h);
                SetCell(r, 4 + k, t);
            }
        }
        for (int c = 0; c < 6; c++)
        {
            SetCell(PageStats.Modes.Length, 1 + c, totals[c]);
        }

        int today = totals[3] + totals[4] + totals[5];
        string busiest = "";
        int max = d.PagesByHour.Max();
        if (max > 0)
        {
            int hour = Array.IndexOf(d.PagesByHour, max);
            busiest = $"    Busiest hour: {DateTime.Today.AddHours(hour):h tt} ({max:N0})";
        }
        string busiestFreq = FillFrequencies(d);
        _summary.Text =
            $"Today: {today:N0} pages decoded    Favorites: {d.Favorites:N0}    Damaged: {d.Damaged:N0}{busiest}{busiestFreq}\n" +
            $"Hidden today: {d.Rejected:N0} by ignore rules,  {d.Repeats:N0} repeats,  {d.Tests:N0} test/keep-alive,  {d.Unreadable:N0} unreadable\n" +
            $"This hour started {DateTime.Today.AddHours(d.Hour):h tt}. Counts reset at midnight and include hidden pages, like PDW.";
        _chart.Invalidate();
    }

    // Keeps the picked frequency highlighted (rows move as counts change) and names it above the chart.
    private void ShowPicked()
    {
        DataGridViewRow? row = PickedFreqKey == null ? null : _freqGrid.Rows.Cast<DataGridViewRow>().FirstOrDefault(r => (r.Tag as string) == PickedFreqKey);
        if (row == null)
        {
            PickedFreqKey = null;
            _freqGrid.ClearSelection();
            _chartTitle.Text = "Pages per hour today (all frequencies). Click a frequency to see just that one.";
            return;
        }
        if (!row.Selected)
        {
            _freqGrid.ClearSelection();
            row.Selected = true;
        }
        string name = row.Cells[1].Value?.ToString() ?? "";
        _chartTitle.Text = $"Pages per hour today: {row.Cells[0].Value}{(name.Length > 0 ? " " + name : "")} (click it again for all)";
    }

    // Returns "    Busiest frequency: ..." for the summary line, or "" when nothing has come in yet.
    private string FillFrequencies(PageStats.Data d)
    {
        var day = d.FreqDay ?? new();
        var hour = d.FreqHour ?? new();
        var shown = d.FreqShown ?? new();
        int total = day.Values.Sum();
        var rows = day.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal).ToList();
        while (_freqGrid.Rows.Count < rows.Count)
        {
            _freqGrid.Rows.Add();
        }
        while (_freqGrid.Rows.Count > rows.Count)
        {
            _freqGrid.Rows.RemoveAt(_freqGrid.Rows.Count - 1);
        }
        for (int i = 0; i < rows.Count; i++)
        {
            string key = rows[i].Key;
            double hz = double.TryParse(key, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double v) ? v : 0;
            hour.TryGetValue(key, out int h);
            shown.TryGetValue(key, out int sh);
            int t = rows[i].Value;
            _freqGrid.Rows[i].Tag = key;
            SetText(_freqGrid.Rows[i].Cells[0], (hz / 1e6).ToString("0.0000"));
            SetText(_freqGrid.Rows[i].Cells[1], _nameOf(hz));
            SetText(_freqGrid.Rows[i].Cells[2], h == 0 ? "-" : h.ToString("N0"));
            SetText(_freqGrid.Rows[i].Cells[3], t.ToString("N0"));
            SetText(_freqGrid.Rows[i].Cells[4], sh == 0 ? "-" : sh.ToString("N0"));
            SetText(_freqGrid.Rows[i].Cells[5], total == 0 ? "-" : (100.0 * t / total).ToString("0") + "%");
            int[] tx = d.FreqText != null && d.FreqText.TryGetValue(key, out int[]? q) && q.Length == 3 ? q : new int[3];
            int all = tx[0] + tx[1] + tx[2];
            SetText(_freqGrid.Rows[i].Cells[6], all == 0 ? "-" : $"{100.0 * (tx[0] + tx[1]) / all:0}%" + (tx[1] > 0 ? $" ({tx[1]} fixed)" : ""));
            _bold ??= new Font(_freqGrid.Font, FontStyle.Bold);
            Font? want = i == 0 ? _bold : null;
            if (_freqGrid.Rows[i].DefaultCellStyle.Font != want)
            {
                _freqGrid.Rows[i].DefaultCellStyle.Font = want;
            }
        }
        ShowPicked();
        if (rows.Count == 0)
        {
            return "";
        }
        double top = double.TryParse(rows[0].Key, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double tv) ? tv : 0;
        string name = _nameOf(top);
        return $"\nBusiest frequency: {top / 1e6:0.0000} MHz{(name.Length > 0 ? " (" + name + ")" : "")} with {rows[0].Value:N0} pages, {(total == 0 ? 0 : 100.0 * rows[0].Value / total):0}% of today";
    }

    private static void SetText(DataGridViewCell cell, string text)
    {
        if (!Equals(cell.Value, text))
        {
            cell.Value = text;
        }
    }

    // Tall enough for the header and every row (FLEX 6400 and Total were cut off at some display scalings).
    private void FitGrid()
    {
        int rows = 0;
        foreach (DataGridViewRow r in _grid.Rows)
        {
            rows += r.Height;
        }
        _grid.Height = _grid.ColumnHeadersHeight + rows + 4;
    }

    private void SetCell(int row, int col, int value)
    {
        string text = value == 0 ? "-" : value.ToString("N0");
        if (!Equals(_grid.Rows[row].Cells[col].Value, text))
        {
            _grid.Rows[row].Cells[col].Value = text;
        }
    }

    private void PaintChart(object? sender, PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        string? key = PickedFreqKey;
        int[] byHour = key != null && _stats.D.FreqByHour != null && _stats.D.FreqByHour.TryGetValue(key, out int[]? one) && one.Length == 24
            ? one : key != null ? new int[24] : _stats.D.PagesByHour;
        int max = Math.Max(1, byHour.Max());
        Rectangle area = _chart.ClientRectangle;
        area.Inflate(-10, -8);
        int labelH = 16;
        int topLabel = 14;
        float slot = area.Width / 24f;
        float barW = Math.Max(2, slot * 0.7f);
        int now = DateTime.Now.Hour;
        using var font = new Font("Segoe UI", 7.5f);
        using var dim = new SolidBrush(_theme.DimText);
        using var bar = new SolidBrush(Color.FromArgb(60, 200, 90));
        using var barNow = new SolidBrush(Color.FromArgb(120, 240, 140));
        using var axis = new Pen(_theme.GridLine);
        int baseY = area.Bottom - labelH;
        g.DrawLine(axis, area.Left, baseY, area.Right, baseY);
        for (int h = 0; h < 24; h++)
        {
            float x = area.Left + h * slot + (slot - barW) / 2;
            float height = (baseY - area.Top - topLabel) * byHour[h] / (float)max;
            if (byHour[h] > 0)
            {
                g.FillRectangle(h == now ? barNow : bar, x, baseY - height, barW, height);
                string n = byHour[h].ToString("N0");
                SizeF ns = g.MeasureString(n, font);
                if (ns.Width <= slot + 4)
                {
                    g.DrawString(n, font, dim, x + barW / 2 - ns.Width / 2, baseY - height - ns.Height);
                }
            }
            if (h % 3 == 0)
            {
                string label = DateTime.Today.AddHours(h).ToString("h tt").ToLowerInvariant().Replace(" ", "");
                SizeF ls = g.MeasureString(label, font);
                g.DrawString(label, font, dim, x + barW / 2 - ls.Width / 2, baseY + 2);
            }
        }
    }
}
