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
    private readonly Label _summary = new() { Dock = DockStyle.Top, Height = 78, Padding = new Padding(6, 6, 6, 0) };
    private readonly Panel _chart = new() { Dock = DockStyle.Fill, MinimumSize = new Size(0, 120) };
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };

    public StatisticsForm(PageStats stats, Theme theme, AppSettings settings, string logFolder)
    {
        _stats = stats;
        _theme = theme;
        Text = "PagerView Statistics";
        Icon = Branding.AppIcon;
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(860, 640);
        MinimumSize = new Size(700, 540);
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
        var tip = new ToolTip();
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

        var chartTitle = new Label { Text = "Pages per hour today", Dock = DockStyle.Top, Height = 22, Padding = new Padding(6, 4, 0, 0) };
        _chart.Paint += PaintChart;
        _chart.Resize += (_, _) => _chart.Invalidate();
        typeof(Panel).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.SetValue(_chart, true);

        Controls.Add(_chart);
        Controls.Add(chartTitle);
        Controls.Add(_summary);
        Controls.Add(_grid);
        Controls.Add(bottom);

        theme.Apply(this);
        theme.ApplyGrid(_grid);
        _grid.CellBorderStyle = DataGridViewCellBorderStyle.Single;
        _chart.BackColor = theme.GridBack;

        _timer.Tick += (_, _) => Refresh2();
        Shown += (_, _) => { FitGrid(); Refresh2(); _grid.ClearSelection(); _timer.Start(); };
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
        _summary.Text =
            $"Today: {today:N0} pages decoded    Favorites: {d.Favorites:N0}    Damaged: {d.Damaged:N0}{busiest}\n" +
            $"Hidden today: {d.Rejected:N0} by ignore rules,  {d.Repeats:N0} repeats,  {d.Tests:N0} test/keep-alive,  {d.Unreadable:N0} unreadable\n" +
            $"This hour started {DateTime.Today.AddHours(d.Hour):h tt}. Counts reset at midnight and include hidden pages, like PDW.";
        _chart.Invalidate();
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
        int[] byHour = _stats.D.PagesByHour;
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
