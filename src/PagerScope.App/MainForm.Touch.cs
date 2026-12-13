// Produced by MrBungle
// 2026-12-12

namespace PagerScope.App;

// Touch mode (0.10.5, Rob 2026-12-12): a finger-friendly layout for touchscreen laptops such as a Toughbook.
// Turned on and off from "Touch mode" on the menu bar, after Help. Always OFF when PagerView starts.
public sealed partial class MainForm
{
    private bool _touch;
    private readonly ToolStripMenuItem _touchMenu = new("Touch mode") { ToolTipText = "Bigger buttons, rows and text for touchscreens, with a button bar on the right.\nPinch the waterfall to zoom, drag a finger to pan or scroll the page list." };
    private readonly Panel _touchRail = new() { Dock = DockStyle.Right, Width = 112, Visible = false, Padding = new Padding(6) };
    private readonly Button _stepDown = new() { Text = "‹", Visible = false, Margin = new Padding(0, 0, 4, 0), Padding = new Padding(0) };
    private readonly Button _stepUp = new() { Text = "›", Visible = false, Margin = new Padding(0, 0, 4, 0), Padding = new Padding(0) };
    private readonly Dictionary<ToolStripItem, Font> _menuFonts = new();
    private readonly HashSet<ToolStripDropDown> _scaledDropDowns = new();
    private Font? _syncFont, _savedFont, _headerFont, _statusFont;

    private int RowPad => _touch ? 26 : 7;

    private void BuildTouch()
    {
        _touchMenu.Click += (_, _) => ApplyTouch(!_touch);
        _menu.Items.Add(_touchMenu);
        _menu.ShowItemToolTips = true;

        // ‹ › beside the frequency: step the tuned channel 12.5 kHz (tapping half a digit is fiddly with a finger).
        if (_freqDisplay.Parent is FlowLayoutPanel strip)
        {
            strip.Controls.Add(_stepDown);
            strip.Controls.Add(_stepUp);
            strip.Controls.SetChildIndex(_stepDown, strip.Controls.IndexOf(_freqDisplay));
            strip.Controls.SetChildIndex(_stepUp, strip.Controls.IndexOf(_freqDisplay) + 1);
        }
        _stepDown.Click += (_, _) => StepTuned(-12_500);
        _stepUp.Click += (_, _) => StepTuned(12_500);

        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(0) };
        void Add(string text, Action act)
        {
            var b = new Button { Text = text, Width = 96, Height = 64, Margin = new Padding(2, 0, 2, 8), FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI", 11f, FontStyle.Bold) };
            b.Click += (_, _) => act();
            flow.Controls.Add(b);
        }
        Add("Waterfall", () => _showRadio.Checked = !_showRadio.Checked);
        Add("Channels", PickChannels);
        Add("Dongles", ShowDongles);
        Add("Statistics", ShowStatistics);
        Add("Rules", () => EditFilters(null));
        Add("Zoom in", () => _waterfall.Zoom(2));
        Add("Zoom out", () => _waterfall.Zoom(0.5));
        Add("Newest page", ShowNewestPage);
        _touchRail.Controls.Add(flow);
    }

    private void StepTuned(double delta)
    {
        double from = _settings.MonitorHz > 0 ? _settings.MonitorHz : Math.Round(_freqDisplay.Hz / 12_500) * 12_500;
        Tune(from + delta);
    }

    private void ShowNewestPage()
    {
        if (_grid.RowCount == 0)
        {
            return;
        }
        try
        {
            _grid.FirstDisplayedScrollingRowIndex = _newestFirst.Checked ? 0 : _grid.RowCount - 1;
        }
        catch (InvalidOperationException)
        {
        }
    }

    private void ApplyTouch(bool on)
    {
        _touch = on;
        _touchMenu.Text = on ? "Touch mode: ON" : "Touch mode";
        _touchMenu.Checked = on;
        SuspendLayout();
        try
        {
            ScaleMenu(_menu.Items, on);

            _startButton.Size = on ? new Size(130, 54) : new Size(80, 26);
            _startButton.Font = new Font("Segoe UI", on ? 15f : 9f, FontStyle.Bold);
            _syncFont ??= _syncLabel.Font;
            _syncLabel.Font = on ? new Font(_syncFont.FontFamily, 13f, FontStyle.Bold) : _syncFont;
            _savedFont ??= _savedFreqs.Font;
            _savedFreqs.Font = on ? new Font(_savedFont.FontFamily, 14f) : _savedFont;
            _statusFont ??= _status.Font;
            _status.Font = on ? new Font(_statusFont.FontFamily, 12f) : _statusFont;
            _level.Height = on ? 36 : 22;
            _adc.Height = on ? 36 : 22;
            foreach (Button b in new[] { _stepDown, _stepUp })
            {
                b.Visible = on;
                b.Size = new Size(54, Math.Max(44, _freqDisplay.Height));
                b.Font = new Font("Segoe UI", 20f, FontStyle.Bold);
            }
            _touchRail.Visible = on;

            _italicFont = null;
            foreach (DataGridView grid in new[] { _grid, _favGrid })
            {
                _headerFont ??= grid.ColumnHeadersDefaultCellStyle.Font;
                grid.ColumnHeadersDefaultCellStyle.Font = on ? new Font("Segoe UI", 12f, FontStyle.Bold) : _headerFont;
                grid.DefaultCellStyle.Font = MessageFont();
                grid.RowTemplate.Height = grid.DefaultCellStyle.Font.Height + RowPad;
            }
        }
        finally
        {
            ResumeLayout(true);
        }
        ApplyTheme();
        RebuildGrid();
        _topStrip?.PerformLayout();
        _statusText.Text = on ? "Touch mode on: tap Touch mode again to go back." : "Touch mode off.";
    }

    // Menus get bigger text in touch mode, including ones opened later.
    private void ScaleMenu(ToolStripItemCollection items, bool on)
    {
        foreach (ToolStripItem item in items)
        {
            if (!_menuFonts.TryGetValue(item, out Font? orig))
            {
                orig = item.Font;
                _menuFonts[item] = orig;
            }
            item.Font = on ? new Font(orig.FontFamily, orig.SizeInPoints * 1.5f, orig.Style) : orig;
            if (item is ToolStripMenuItem mi && mi.HasDropDown)
            {
                ToolStripDropDown dd = mi.DropDown;
                if (_scaledDropDowns.Add(dd))
                {
                    dd.Opening += (_, _) => ScaleMenu(dd.Items, _touch);
                }
                ScaleMenu(dd.Items, on);
            }
        }
    }
}
