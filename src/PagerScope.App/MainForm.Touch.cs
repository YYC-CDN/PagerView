// Produced by MrBungle
// 2026-12-12
using System.Globalization;

namespace PagerScope.App;

// Touch mode (0.10.5, MrBungle 2026-12-12): a finger-friendly layout for touchscreen laptops such as a Toughbook,
// drawn like the touch mockup: its own dark style, a big top bar, a button rail on the right, All /
// Favorites / Hidden tabs, and roomy rows. "Touch mode" sits on the menu bar after Help; the menu bar folds
// into the ☰ button while touch mode is on. Always OFF when PagerView starts.
public sealed partial class MainForm
{
    private bool _touch;
    private readonly ToolStripMenuItem _touchMenu = new("Touch mode") { ToolTipText = "A finger-friendly layout for touchscreens.\nPinch the waterfall to zoom, drag a finger to pan or scroll the page lists." };
    private readonly Panel _touchBar = new() { Dock = DockStyle.Top, Height = 84, Visible = false, Tag = "keep-colour", BackColor = TouchStyle.Panel };
    private readonly Panel _touchRail = new() { Dock = DockStyle.Right, Width = 138, Visible = false, Tag = "keep-colour", BackColor = TouchStyle.Panel, Padding = new Padding(8, 10, 8, 10) };
    private readonly Panel _touchTabs = new() { Dock = DockStyle.Top, Height = 64, Visible = false, Tag = "keep-colour", BackColor = TouchStyle.Back };
    private readonly TouchButton _tStart = new() { Text = "Start", Font = new Font("Segoe UI", 17f, FontStyle.Bold) };
    private readonly TouchButton _tDown = new() { Text = "‹", Font = new Font("Segoe UI", 22f, FontStyle.Bold) };
    private readonly TouchButton _tUp = new() { Text = "›", Font = new Font("Segoe UI", 22f, FontStyle.Bold) };
    private readonly TouchReadout _tFreq = new();
    private readonly TouchButton _tSaved = new() { Text = "Saved ▾" };
    private readonly TouchMeter _tSignal = new() { Label = "Signal" };
    private readonly TouchMeter _tAdc = new() { Label = "ADC", Bar = Color.FromArgb(59, 130, 196) };
    private readonly TouchPill _tSync = new() { Text = "Stopped" };
    private readonly TouchButton _tMenu = new() { Icon = TouchIcon.Menu };
    // CPU readout, same number and colours as the normal top strip (MrBungle, 2026-12-22).
    private readonly Label _tCpu = new() { TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI", 13f, FontStyle.Bold), BackColor = TouchStyle.Panel, ForeColor = TouchStyle.Text, Text = "CPU --", UseMnemonic = false, Tag = "keep-colour" };
    private readonly TouchButton _tWaterfall = new() { Text = "Waterfall", Icon = TouchIcon.Waterfall };
    private readonly Label _tInfo = new() { AutoSize = false, TextAlign = ContentAlignment.MiddleRight, ForeColor = TouchStyle.Muted, BackColor = TouchStyle.Back, Font = new Font("Segoe UI", 11f), Tag = "keep-colour" };
    private readonly TouchButton[] _tTabs = { new() { Text = "All" }, new() { Text = "Favorites" }, new() { Text = "Hidden" } };
    private readonly System.Windows.Forms.Timer _touchTimer = new() { Interval = 150 };
    private readonly Dictionary<ToolStripItem, Font> _menuFonts = new();
    private readonly HashSet<ToolStripDropDown> _scaledDropDowns = new();
    private readonly Dictionary<DataGridViewColumn, int> _columnWidths = new();
    private Font? _headerFont;
    private int _touchTab;
    private bool _hiddenBefore;

    private int RowPad => _touch ? 30 : 7;

    private void BuildTouch()
    {
        _touchMenu.Click += (_, _) => ApplyTouch(!_touch);
        // Menu bar order (MrBungle, 2026-12-23): ... FCC Search, Phone / Tablet, Touch mode, then Help last.
        int helpAt = -1;
        for (int i = 0; i < _menu.Items.Count; i++)
        {
            if (_menu.Items[i].Text == "&Help")
            {
                helpAt = i;
            }
        }
        if (helpAt >= 0)
        {
            _menu.Items.Insert(helpAt, _touchMenu);
        }
        else
        {
            _menu.Items.Add(_touchMenu);
        }
        _menu.ShowItemToolTips = true;

        // ---- top bar ----
        _tStart.Click += (_, _) => UserToggle();
        _tDown.Click += (_, _) => StepTuned(-12_500);
        _tUp.Click += (_, _) => StepTuned(12_500);
        _tFreq.Click += (_, _) => TypeFrequency();
        _tSaved.Click += (_, _) => ShowSavedMenu();
        _tMenu.Click += (_, _) => _menu.Visible = !_menu.Visible;
        _tSync.Font = new Font("Segoe UI", 12f, FontStyle.Bold);
        _touchBar.Controls.AddRange(new Control[] { _tStart, _tDown, _tFreq, _tUp, _tSaved, _tSignal, _tAdc, _tCpu, _tSync, _tMenu });
        _touchBar.Layout += (_, _) => LayoutTouchBar();
        _touchBar.Paint += (_, e) =>
        {
            using var pen = new Pen(TouchStyle.Border);
            e.Graphics.DrawLine(pen, 0, _touchBar.Height - 1, _touchBar.Width, _touchBar.Height - 1);
        };

        // ---- right rail ----
        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = false, Padding = new Padding(0), BackColor = TouchStyle.Panel, Tag = "keep-colour" };
        void Add(TouchButton b, Action act)
        {
            b.Size = new Size(118, 78);
            b.Margin = new Padding(2, 0, 2, 10);
            b.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
            b.Radius = 14;
            b.Click += (_, _) => act();
            flow.Controls.Add(b);
        }
        Add(_tWaterfall, () => _showRadio.Checked = !_showRadio.Checked);
        Add(new TouchButton { Text = "Channels", Icon = TouchIcon.Channels }, PickChannels);
        Add(new TouchButton { Text = "Dongles", Icon = TouchIcon.Dongle }, ShowDongles);
        Add(new TouchButton { Text = "Statistics", Icon = TouchIcon.Stats }, ShowStatistics);
        Add(new TouchButton { Text = "Rules", Icon = TouchIcon.Rules }, () => EditFilters(null));
        Add(new TouchButton { Text = "Settings", Icon = TouchIcon.Settings }, () => ShowSettings(null));
        Add(new TouchButton { Text = "Zoom in", Icon = TouchIcon.ZoomIn }, () => _waterfall.Zoom(2));
        Add(new TouchButton { Text = "Zoom out", Icon = TouchIcon.ZoomOut }, () => _waterfall.Zoom(0.5));
        Add(new TouchButton { Text = "Newest", Icon = TouchIcon.Newest }, ShowNewestPage);
        Add(new TouchButton { Text = "Normal", Icon = TouchIcon.Exit }, () => ApplyTouch(false));
        _touchRail.Controls.Add(flow);
        // Never scroll bars on the rail (MrBungle, 2026-12-13): the buttons shrink to fit the height instead.
        void FitRail()
        {
            List<TouchButton> buttons = flow.Controls.OfType<TouchButton>().ToList();
            if (buttons.Count == 0 || flow.ClientSize.Height <= 0)
            {
                return;
            }
            int gap = flow.ClientSize.Height < buttons.Count * 70 ? 4 : 10;
            int h = Math.Clamp(flow.ClientSize.Height / buttons.Count - gap, 34, 78);
            int w = Math.Max(60, flow.ClientSize.Width - 4);
            foreach (TouchButton b in buttons)
            {
                b.Size = new Size(w, h);
                b.Margin = new Padding(2, 0, 2, gap);
            }
        }
        flow.Resize += (_, _) => FitRail();
        _touchRail.Paint += (_, e) =>
        {
            using var pen = new Pen(TouchStyle.Border);
            e.Graphics.DrawLine(pen, 0, 0, 0, _touchRail.Height);
        };

        // ---- tabs over the page list ----
        for (int i = 0; i < _tTabs.Length; i++)
        {
            int tab = i;
            TouchButton t = _tTabs[i];
            t.Radius = 24;
            t.Font = new Font("Segoe UI", 13f, FontStyle.Bold);
            t.Size = new Size(i == 0 ? 90 : 130, 48);
            t.Click += (_, _) => SetTouchTab(tab);
            _touchTabs.Controls.Add(t);
        }
        _touchTabs.Controls.Add(_tInfo);
        _touchTabs.Layout += (_, _) =>
        {
            int x = 16;
            foreach (TouchButton t in _tTabs)
            {
                t.Location = new Point(x, 8);
                x += t.Width + 10;
            }
            _tInfo.Bounds = new Rectangle(x + 10, 8, Math.Max(10, _touchTabs.Width - x - 26), 48);
        };

        // ---- page lists ----
        foreach (DataGridView grid in new[] { _grid, _favGrid })
        {
            grid.CellPainting += TouchCellPainting;
            grid.CellFormatting += TouchCellFormatting;
        }
        _touchTimer.Tick += (_, _) => RefreshTouch();
    }

    private void LayoutTouchBar()
    {
        int h = 60, y = (_touchBar.Height - h) / 2, x = 16;
        Rectangle Next(int w, int gap = 8)
        {
            var r = new Rectangle(x, y, w, h);
            x += w + gap;
            return r;
        }
        _tStart.Bounds = Next(132, 16);
        _tDown.Bounds = Next(56);
        _tFreq.Bounds = Next(270);
        _tUp.Bounds = Next(56);
        _tSaved.Bounds = Next(120, 16);
        int right = _touchBar.Width - 16;
        _tMenu.Bounds = new Rectangle(right - 60, y, 60, h);
        right -= 60 + 12;
        _tSync.Bounds = new Rectangle(right - 190, y, 190, h);
        right -= 190 + 12;
        _tCpu.Bounds = new Rectangle(right - 130, y, 130, h);
        right -= 130 + 16;
        int mw = Math.Max(120, right - x);
        _tSignal.Bounds = new Rectangle(x, y + 2, mw, 26);
        _tAdc.Bounds = new Rectangle(x, y + 32, mw, 26);
    }

    private void StepTuned(double delta)
    {
        double from = _settings.MonitorHz > 0 ? _settings.MonitorHz : Math.Round(_freqDisplay.Hz / 12_500) * 12_500;
        Tune(from + delta);
    }

    private void TypeFrequency()
    {
        string? text = Prompt("Frequency", "Frequency in MHz (for example 929.9375):", (_freqDisplay.Hz / 1e6).ToString("0.0000", CultureInfo.InvariantCulture));
        if (text != null && double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v > 0)
        {
            double hz = v < 10_000 ? v * 1e6 : v;
            Tune(hz);
            _waterfall.ShowAround(hz, 300_000);
        }
    }

    private void ShowSavedMenu()
    {
        var menu = new ContextMenuStrip { Font = new Font("Segoe UI", 14f), ShowImageMargin = false };
        foreach (SavedFrequency f in _settings.SavedFrequencies.OrderBy(f => f.Hz))
        {
            SavedFrequency pick = f;
            var item = new ToolStripMenuItem(f.ToString()) { Padding = new Padding(8, 10, 8, 10) };
            item.Click += (_, _) =>
            {
                Tune(pick.Hz);
                _waterfall.ShowAround(pick.Hz, 300_000);
            };
            menu.Items.Add(item);
        }
        if (menu.Items.Count == 0)
        {
            menu.Items.Add("No saved frequencies yet");
        }
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        menu.Show(_tSaved, new Point(0, _tSaved.Height));
    }

    private void ShowNewestPage()
    {
        DataGridView grid = _touchTab == 1 ? _favGrid : _grid;
        if (grid.RowCount == 0)
        {
            return;
        }
        try
        {
            grid.FirstDisplayedScrollingRowIndex = _newestFirst.Checked ? 0 : grid.RowCount - 1;
        }
        catch (InvalidOperationException)
        {
        }
    }

    private void SetTouchTab(int tab)
    {
        _touchTab = tab;
        for (int i = 0; i < _tTabs.Length; i++)
        {
            TouchButton t = _tTabs[i];
            t.Fill = i == tab ? TouchStyle.Blue : TouchStyle.Button;
            t.Edge = i == tab ? TouchStyle.Blue : TouchStyle.Border;
            t.ForeColor = Color.White;
            t.Invalidate();
        }
        if (!_touch)
        {
            return;
        }
        _split.Panel1Collapsed = tab == 1;
        _split.Panel2Collapsed = tab != 1;
        if (_showHidden.Checked != (tab == 2))
        {
            _showHidden.Checked = tab == 2;
        }
    }

    // Copies the live readings from the normal controls into the touch bar.
    private void RefreshTouch()
    {
        if (!_touch)
        {
            return;
        }
        bool run = _startButton.Text == "Stop";
        if (!_starting)
        {
            _tStart.Text = run ? "Stop" : "Start";
        }
        _tStart.Fill = _starting ? Color.FromArgb(190, 135, 20) : run ? TouchStyle.Red : TouchStyle.Green;
        _tStart.Edge = _tStart.Fill;
        _tStart.Enabled = _startButton.Enabled;
        double hz = _freqDisplay.Hz;
        string mhz = (hz / 1e6).ToString("0.0000", CultureInfo.InvariantCulture) + " MHz";
        if (_tFreq.Text != mhz)
        {
            _tFreq.Text = mhz;
        }
        SavedFrequency? saved = _settings.SavedFrequencies.FirstOrDefault(f => Math.Abs(f.Hz - hz) < 1000 && f.Name.Length > 0);
        _tFreq.Sub = saved?.Name ?? "Tap to type a frequency";
        _tSignal.Value = _level.Value;
        _tSignal.Reading = _level.Caption ?? "";
        _tAdc.Value = _adc.Value;
        _tAdc.Reading = _adc.Caption ?? "";
        _tAdc.Bar = _adc.Alert ? TouchStyle.Red : Color.FromArgb(59, 130, 196);
        _tSignal.Invalidate();
        _tAdc.Invalidate();
        if (_tCpu.Text != _cpuLabel.Text)
        {
            _tCpu.Text = _cpuLabel.Text;
        }
        Color cpuColour = _cpuLabel.ForeColor == Color.FromArgb(235, 40, 40) || _cpuLabel.ForeColor == Color.DarkOrange ? _cpuLabel.ForeColor
            : _cpuLabel.Text == "CPU --" ? TouchStyle.Muted : TouchStyle.Green; // green when all is well (MrBungle)
        if (_tCpu.ForeColor != cpuColour)
        {
            _tCpu.ForeColor = cpuColour;
        }
        string sync = _syncLabel.Text;
        if (_tSync.Text != sync)
        {
            _tSync.Text = sync;
        }
        _tSync.Dot = sync.Contains("Decod", StringComparison.OrdinalIgnoreCase) || sync.Contains("Sync", StringComparison.OrdinalIgnoreCase) ? TouchStyle.Readout
            : sync.Contains("Search", StringComparison.OrdinalIgnoreCase) ? TouchStyle.Amber : TouchStyle.Muted;
        _tWaterfall.Checked = _showRadio.Checked;
        string title = Text;
        int dash = title.IndexOf(" - ", StringComparison.Ordinal);
        string info = dash >= 0 ? title[(dash + 3)..] : "";
        if (_tInfo.Text != info)
        {
            _tInfo.Text = info;
        }
    }

    private void ApplyTouch(bool on)
    {
        // Remember each menu item's normal font BEFORE touch mode is marked on (0.10.6 captured too late, so
        // nothing was remembered and the menu bar stayed huge after leaving touch mode).
        if (on && !_touch)
        {
            CaptureMenuFonts(_menu.Items);
        }
        _touch = on;
        _touchMenu.Text = on ? "Touch mode: ON" : "Touch mode";
        _touchMenu.Checked = on;
        SuspendLayout();
        try
        {
            ApplyMenuFonts(_menu.Items, on);
            _touchBar.Visible = on;
            _touchRail.Visible = on;
            _touchTabs.Visible = on;
            if (_topStrip != null)
            {
                _topStrip.Visible = !on;
            }
            _menu.Visible = !on;
            BackColor = on ? TouchStyle.Back : BackColor;

            _italicFont = null;
            foreach (DataGridView grid in new[] { _grid, _favGrid })
            {
                _headerFont ??= grid.ColumnHeadersDefaultCellStyle.Font;
                grid.ColumnHeadersDefaultCellStyle.Font = on ? new Font("Segoe UI", 11f, FontStyle.Bold) : _headerFont;
                grid.DefaultCellStyle.Font = MessageFont();
                grid.RowTemplate.Height = grid.DefaultCellStyle.Font.Height + RowPad;
                grid.ColumnHeadersHeight = grid.ColumnHeadersDefaultCellStyle.Font.Height + (on ? 16 : 9);
                foreach (DataGridViewColumn col in grid.Columns)
                {
                    if (col.AutoSizeMode == DataGridViewAutoSizeColumnMode.Fill)
                    {
                        continue;
                    }
                    if (on)
                    {
                        _columnWidths[col] = col.Width;
                        col.Width = col.Index == ColFreq ? 260 : (int)(col.Width * 1.4);
                    }
                    else if (_columnWidths.TryGetValue(col, out int w))
                    {
                        col.Width = w;
                    }
                }
                // Touch rows are just the carrier and the message (MrBungle, 2026-12-12).
                if (on)
                {
                    foreach (DataGridViewColumn col in grid.Columns)
                    {
                        col.Visible = col.Index == ColFreq || col.Index == ColMessage;
                    }
                    grid.Columns[ColFreq].HeaderText = "Carrier";
                }
            }
            if (on)
            {
                _hiddenBefore = _showHidden.Checked;
                SetTouchTab(_hiddenBefore ? 2 : 0);
            }
            else
            {
                _split.Panel1Collapsed = false;
                _split.Panel2Collapsed = false;
                _showHidden.Checked = _hiddenBefore;
                foreach (DataGridView grid in new[] { _grid, _favGrid })
                {
                    grid.Columns[ColTime].Visible = true;
                    grid.Columns[ColMessage].Visible = true;
                }
                ApplyColumns();
            }
        }
        finally
        {
            ResumeLayout(true);
        }
        ApplyTheme();
        if (on)
        {
            ApplyTouchGridColours();
            RefreshTouch();
            _touchTimer.Start();
        }
        else
        {
            _touchTimer.Stop();
            foreach (DataGridView grid in new[] { _grid, _favGrid })
            {
                grid.AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle();
            }
        }
        RebuildGrid();
    }

    private void ApplyTouchGridColours()
    {
        foreach (DataGridView grid in new[] { _grid, _favGrid })
        {
            grid.EnableHeadersVisualStyles = false;
            grid.BackgroundColor = TouchStyle.Back;
            grid.GridColor = TouchStyle.Line;
            grid.BorderStyle = BorderStyle.None;
            grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            grid.DefaultCellStyle.BackColor = TouchStyle.Row;
            grid.DefaultCellStyle.ForeColor = TouchStyle.Text;
            grid.DefaultCellStyle.SelectionBackColor = TouchStyle.BlueDim;
            grid.DefaultCellStyle.SelectionForeColor = Color.White;
            grid.DefaultCellStyle.Padding = new Padding(6, 0, 6, 0);
            grid.AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle { BackColor = TouchStyle.RowAlt };
            grid.ColumnHeadersDefaultCellStyle.BackColor = TouchStyle.Panel;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = TouchStyle.Muted;
            grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = TouchStyle.Panel;
        }
        _split.BackColor = TouchStyle.Border;
        _split.Panel1.BackColor = TouchStyle.Back;
        _split.Panel2.BackColor = TouchStyle.Back;
    }

    // Dark text colours from the normal themes (rule colours, numeric grey) are lightened so they read on black.
    private void TouchCellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (!_touch || sender is not DataGridView grid || e.RowIndex < 0)
        {
            return;
        }
        Color fore = grid.Rows[e.RowIndex].DefaultCellStyle.ForeColor;
        if (fore.IsEmpty)
        {
            fore = TouchStyle.Text;
        }
        if (fore.GetBrightness() < 0.55f)
        {
            fore = ControlPaint.LightLight(fore);
        }
        e.CellStyle.ForeColor = fore;
        e.CellStyle.BackColor = e.RowIndex % 2 == 1 ? TouchStyle.RowAlt : TouchStyle.Row;
    }

    // Carrier column: the saved frequency's name (American Messaging, SPOK Nationwide...), else the MHz, in bold.
    private void TouchCellPainting(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (!_touch || e.RowIndex < 0 || e.ColumnIndex != ColFreq || e.Graphics == null)
        {
            return;
        }
        bool selected = (e.State & DataGridViewElementStates.Selected) != 0;
        e.PaintBackground(e.CellBounds, selected);
        string raw = e.FormattedValue?.ToString() ?? "";
        string name = double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double mhz) && mhz > 1 ? ChannelName(mhz * 1e6) : raw;
        Rectangle r = e.CellBounds;
        using var bold = new Font("Segoe UI", 13f, FontStyle.Bold);
        TextRenderer.DrawText(e.Graphics, name, bold, new Rectangle(r.Left + 10, r.Top, r.Width - 14, r.Height), selected ? Color.White : TouchStyle.Cyan, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        e.Handled = true;
    }

    // The menus (behind ☰) get bigger text in touch mode, including ones opened later. Sizes always come from
    // the normal menu font (never from an already-enlarged one, which compounded and stuck after leaving touch
    // mode), and leaving puts back each item's own font from before touch mode was first turned on.
    private void CaptureMenuFonts(ToolStripItemCollection items)
    {
        foreach (ToolStripItem item in items)
        {
            if (!_menuFonts.ContainsKey(item) && !_touch)
            {
                _menuFonts[item] = item.Font;
            }
            if (item is ToolStripMenuItem mi && mi.HasDropDown)
            {
                CaptureMenuFonts(mi.DropDownItems);
            }
        }
    }

    private void ApplyMenuFonts(ToolStripItemCollection items, bool on)
    {
        float baseSize = (SystemFonts.MenuFont ?? Font).SizeInPoints;
        foreach (ToolStripItem item in items)
        {
            if (on)
            {
                Font current = _menuFonts.TryGetValue(item, out Font? orig) ? orig : item.Font;
                item.Font = new Font(current.FontFamily, baseSize * 1.5f, current.Style);
            }
            else if (_menuFonts.TryGetValue(item, out Font? orig))
            {
                item.Font = orig;
            }
            else
            {
                // Not remembered (an item added later): set the normal size outright. ResetFont isn't enough,
                // because a drop-down inherits its font from the (possibly still big) item that opened it.
                item.Font = new Font((SystemFonts.MenuFont ?? Font).FontFamily, baseSize, item.Font.Style);
            }
            if (item is ToolStripMenuItem mi && mi.HasDropDown)
            {
                ToolStripDropDown dd = mi.DropDown;
                if (_scaledDropDowns.Add(dd))
                {
                    dd.Opening += (_, _) => ApplyMenuFonts(dd.Items, _touch);
                }
                ApplyMenuFonts(dd.Items, on);
            }
        }
    }
}
