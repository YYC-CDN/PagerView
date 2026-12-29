// Produced by MrBungle
// 2026-12-10

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using PagerScope.Core;

namespace PagerScope.App;

public sealed partial class MainForm : Form
{
    private const int MaxRows = 20000;

    private readonly AppSettings _settings = AppSettings.Load();
    private readonly AudioInput _audio = new();
    private readonly AudioRecorder _recorder = new();
    private readonly ToolStripMenuItem _recordItem = new("Record what PagerView hears");
    private int _rate = 48000;
    private readonly MessageLog _log = new();
    private readonly ConcurrentQueue<PagerMessage> _incoming = new();
    private readonly List<Entry> _all = new();
    private FilterSet _filters = new();
    private int _ignoredCount;
    private bool _filtersDirty;
    private readonly List<PagerMessage> _recent = new();
    private TimeSpan SamePageWindow => TimeSpan.FromMinutes(Math.Clamp(_settings.SamePageMinutes, 1, 60));
    private readonly object _hubLock = new();
    private DecoderHub? _hub;
    private bool _running;
    private int _shownCount;
    private int _favoriteCount;
    private int _duplicateCount;
    private int _unreadableCount;
    private Theme _theme = Theme.Dark;

    private readonly List<string> _deviceNames = new();
    private int _deviceIndex = -1;
    private readonly ToolStripMenuItem _inputMenu = new("&Input");
    private readonly ToolStripMenuItem _rateMenu = new("Sample rate");
    private readonly ToolStripMenuItem _startItem = new("Start listening");
    private readonly Button _startButton = new() { Text = "Start", Width = 80, Height = 26 };
    private readonly LevelMeter _level = new() { Width = 420, Height = 22, Margin = new Padding(3, 5, 3, 3) };
    private readonly Label _syncLabel = new() { AutoSize = true, Text = "Stopped", Padding = new Padding(6, 4, 6, 4), Margin = new Padding(6, 4, 3, 3), Tag = "pane-title", MinimumSize = new Size(84, 0), TextAlign = ContentAlignment.MiddleCenter };
    private readonly CheckBox _hideTone = new() { Text = "Hide tone-only pages" };
    private readonly CheckBox _hideNumeric = new() { Text = "Hide numeric pages" };
    private readonly CheckBox _groupSame = new() { Text = "Group the same page sent to many pagers" };
    private readonly CheckBox _hideUnreadable = new() { Text = "Hide unreadable pages (encrypted or data)" };
    private readonly CheckBox _hideErrors = new() { Text = "Hide damaged pages" };
    private readonly CheckBox _hideTests = new() { Text = "Hide test and keep-alive pages" };
    private readonly CheckBox _showHidden = new() { Text = "Show hidden pages too (greyed, with the reason)" };
    private readonly Housekeeping _housekeeping = new();
    private int _testCount;
    private readonly CheckBox _dropDuplicates = new() { Text = "Drop repeats of a page to the same pager" };
    private readonly CheckBox _autoScroll = new() { Text = "Auto-scroll to new pages" };
    private readonly CheckBox _newestFirst = new() { Text = "Newest pages at the top" };
    private readonly CheckBox _logToFile = new() { Text = "Save to log" };
    private string _themeName = "Dark";
    private readonly List<ToolStripMenuItem> _themeItems = new();
    private readonly CheckBox _showCapcode = new() { Text = "Show capcode column" };
    private readonly CheckBox _showType = new() { Text = "Show type column" };
    private readonly CheckBox _showLabel = new() { Text = "Show label column" };
    private readonly CheckBox _showScope = new() { Text = "Signal monitor" };
    private readonly SignalScope _scope = new() { Dock = DockStyle.Top, Height = 120 };
    private readonly SplitContainer _split = new() { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterWidth = 6, FixedPanel = FixedPanel.None };
    private readonly TouchGrid _grid = new();
    private readonly TouchGrid _favGrid = new();
    private readonly Label _favTitle = new() { Text = "  Favorites", Dock = DockStyle.Top, Height = 22, TextAlign = ContentAlignment.MiddleLeft, Tag = "pane-title" };
    private readonly Font _boldFont = new("Consolas", 9.5f, FontStyle.Bold);
    private readonly MenuStrip _menu = new();
    private readonly StatusStrip _status = new();
    private readonly ToolStripStatusLabel _statusText = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ToolStripStatusLabel _countText = new();
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 100 };
    private bool _splitReady;

    // Hidden: why the page would normally be hidden (null = shown). Kept only while "Show hidden pages" is on.
    private sealed record Entry(PagerMessage Message, FilterRule? Favorite, string? Hidden = null)
    {
        // A matched rule puts the page in the favorites pane, except PDW "monitor only" rules (upper list, with label).
        public bool InFavPane => Favorite != null && !Favorite.MonitorOnly;

        // Other capcodes that got this same page within a couple of minutes (shown as "+N" on one row).
        public List<string> Others { get; } = new();

        public string CapcodeCell => Others.Count == 0 ? Message.CapcodeText : $"{Message.CapcodeText} +{Others.Count}";
    }

    private const string PdwFiltersPath = @"C:\pdw3.12-full\filters.ini";
    private const int ColTime = 0, ColFreq = 1, ColCapcode = 2, ColType = 3, ColLabel = 4, ColMessage = 5;

    public MainForm()
    {
        WindowMemory.Settings = _settings;
        Text = "PagerView " + Branding.FullVersion + " - FLEX pager decoder";
        Icon = Branding.AppIcon;
        Width = 1200;
        Height = 860;
        StartPosition = FormStartPosition.CenterScreen;
        RestoreWindow();
        Font = new Font("Segoe UI", 9f);

        LoadSettingsIntoControls();
        StartupLog.Mark("Settings loaded");
        BuildLayout();
        StartupLog.Mark("Window built");
        RefreshDevices();
        ApplyTheme();
        ApplyColumns();
        StartupLog.Mark("Theme applied");
        Shown += (_, _) =>
        {
            StartupLog.Mark("Shown: start");
            _ = RefreshSdrDevicesAsync();
            RestoreSplit();
            LoadFilters();
            StartupLog.Mark("Rules loaded");
            RestoreRecentPages();
            StartupLog.Mark("Recent pages restored");
            AskUsageCount();
            Updater.CleanUpAfterUpdate();
            StartupLog.Mark("Shown: done");
            if (Program.JustUpdated)
            {
                _statusText.Text = $"Updated to PagerView {Branding.Version}";
            }
            if (Program.RestoredFrom != null)
            {
                _statusText.Text = "Restored from " + Program.RestoredFrom;
                MessageBox.Show(this, "Settings and rules restored from\n" + Program.RestoredFrom, "Restore", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else if (Program.RestoreError != null)
            {
                MessageBox.Show(this, "The restore didn't work, so your settings were left as they were.\n\n" + Program.RestoreError, "Restore", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            if (_settings.AutoStart && !_running)
            {
                ShowStarting();
                var go = new System.Windows.Forms.Timer { Interval = 500 };
                go.Tick += (_, _) =>
                {
                    go.Stop();
                    go.Dispose();
                    if (!_running && UsingSdr)
                    {
                        // The SDR start ends the "Starting..." look itself when the dongles are running.
                        ToggleRunning();
                        return;
                    }
                    if (!_running)
                    {
                        ToggleRunning();
                    }
                    EndStarting();
                };
                go.Start();
            }
            if (_settings.CheckUpdatesAtStart)
            {
                var t = new System.Windows.Forms.Timer { Interval = 4000 };
                t.Tick += (_, _) => { t.Stop(); t.Dispose(); CheckForUpdates(false); };
                t.Start();
            }
        };

        _startButton.Click += (_, _) => UserToggle();
        _hideTone.CheckedChanged += (_, _) => RebuildGrid();
        _hideNumeric.CheckedChanged += (_, _) => RebuildGrid();
        _hideErrors.CheckedChanged += (_, _) => RebuildGrid();
        _showCapcode.CheckedChanged += (_, _) => ApplyColumns();
        _showType.CheckedChanged += (_, _) => ApplyColumns();
        _showLabel.CheckedChanged += (_, _) => ApplyColumns();
        _showFrequency.CheckedChanged += (_, _) => ApplyColumns();
        _showFreqName.CheckedChanged += (_, _) => { if (_showFreqName.Checked && !_showFrequency.Checked) { _showFrequency.Checked = true; } RefreshFreqCells(); };
        _newestFirst.CheckedChanged += (_, _) => RebuildGrid();
        _showHidden.CheckedChanged += (_, _) => RebuildGrid();
        _showScope.CheckedChanged += (_, _) => _scope.Visible = _showScope.Checked;
        _split.SplitterMoved += (_, _) =>
        {
            if (_splitReady && _split.Height > 0)
            {
                _settings.SplitRatio = (double)_split.SplitterDistance / _split.Height;
            }
        };
        _timer.Tick += (_, _) => OnTimer();
        _audio.SamplesAvailable += OnSamples;
        _audio.Stopped += reason =>
        {
            if (IsHandleCreated && !IsDisposed)
            {
                BeginInvoke(() => OnAudioStopped(reason));
            }
        };
        FormClosing += (_, _) => OnClosing();
        _screenshotKey = new ScreenshotKey(() => BeginInvoke(new Action(TakeScreenshot)));
        FormClosed += (_, _) => _screenshotKey.Dispose();
        _timer.Start();
    }

    private void BuildLayout()
    {
        var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6, 4, 6, 4), WrapContents = false };
        top.Controls.Add(_startButton);
        top.Controls.Add(BuildFrequencyStrip());
        top.Controls.Add(Caption("Signal"));
        top.Controls.Add(_level);
        top.Controls.Add(_syncLabel);
        top.Controls.Add(_adc);
        top.Controls.Add(_cpuLabel);
        _topStrip = top;
        VistaStyle.RegisterBand(top, toolbar: true);
        VistaStyle.AttachGlassLabel(_syncLabel);
        top.Layout += (_, _) => ArrangeTopStrip();
        _cpuTip.SetToolTip(_cpuLabel, "How much of this computer's processor PagerView is using. Turns orange, then red, when decoding gets close to the limit.");
        Tips.Fast().SetToolTip(_adc, "How loud the raw signal is going into the dongle. Aim for about 20-50%.\nRed \"ADC overload\" means the gain is too high: lower it.");

        SetUpGrid(_grid);
        SetUpGrid(_favGrid);
        RestoreColumnWidths(_grid, "main");
        RestoreColumnWidths(_favGrid, "fav");
        _split.Panel1.Controls.Add(_grid);
        _split.Panel2.Controls.Add(_favGrid);
        _split.Panel2.Controls.Add(_favTitle);
        // Windows 95 theme: the Favorites bar is a flat navy title bar; Vista: a glossy blue gradient.
        _favTitle.Paint += (_, e) =>
        {
            if (_theme.IsDark)
            {
                return;
            }
            Rectangle r = _favTitle.ClientRectangle;
            if (r.Width <= 0 || r.Height <= 0)
            {
                return;
            }
            if (_theme.IsVista)
            {
                // Vista: a glossy Aero-blue title bar.
                using (var back = new SolidBrush(_theme.Back))
                {
                    e.Graphics.FillRectangle(back, r);
                }
                VistaStyle.Glass(e.Graphics, new Rectangle(r.Left, r.Top, r.Width - 1, r.Height - 1), Color.FromArgb(62, 112, 178), 2, Color.FromArgb(40, 80, 140));
                using var vbold = new Font(_favTitle.Font, FontStyle.Bold);
                var tr = new Rectangle(r.Left + 1, r.Top + 1, r.Width, r.Height);
                TextRenderer.DrawText(e.Graphics, _favTitle.Text, vbold, tr, Color.FromArgb(90, 0, 0, 40), TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                TextRenderer.DrawText(e.Graphics, _favTitle.Text, vbold, r, Color.White, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                return;
            }
            using Brush brush = new SolidBrush(Color.FromArgb(0, 0, 128));
            e.Graphics.FillRectangle(brush, r);
            using var bold = new Font(_favTitle.Font, FontStyle.Bold);
            TextRenderer.DrawText(e.Graphics, _favTitle.Text, bold, r, Color.White, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        };

        _status.Items.Add(_statusText);
        _status.Items.Add(_radioInfo);
        _status.Items.Add(_countText);
        // CPU lives in the top strip since 0.10.8; the status bar copy is gone (0.10.9, MrBungle 2026-12-19).
        _status.ShowItemToolTips = true;

        _scope.Visible = _showScope.Checked;
        _scope.Height = 90;
        BuildRadioPanel();

        BuildMenu();
        Controls.Add(_split);
        Controls.Add(_touchTabs);
        Controls.Add(_scope);
        Controls.Add(_radioSplitter);
        Controls.Add(_radioPanel);
        Controls.Add(_touchRail);
        Controls.Add(top);
        Controls.Add(_touchBar);
        Controls.Add(_menu);
        Controls.Add(_status);
        MainMenuStrip = _menu;
    }

    // Column widths are kept in the settings per list ("main" / "fav") and column name.
    private void RestoreColumnWidths(DataGridView grid, string key)
    {
        foreach (DataGridViewColumn c in grid.Columns)
        {
            if (c.AutoSizeMode != DataGridViewAutoSizeColumnMode.Fill && _settings.ColumnWidths.TryGetValue(key + ":" + c.HeaderText, out int w) && w >= 20)
            {
                c.Width = w;
            }
        }
        grid.ColumnWidthChanged += (_, e) =>
        {
            if (e.Column.AutoSizeMode != DataGridViewAutoSizeColumnMode.Fill && !_touch)
            {
                _settings.ColumnWidths[key + ":" + e.Column.HeaderText] = e.Column.Width;
            }
        };
    }

    private void RestoreWindow()
    {
        int[] w = _settings.Window;
        Rectangle b = w.Length == 4 ? new Rectangle(w[0], w[1], w[2], w[3]) : Rectangle.Empty;
        if (b.Width >= 400 && b.Height >= 300 && Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(b)))
        {
            StartPosition = FormStartPosition.Manual;
            Bounds = b;
        }
        if (_settings.WindowMaximized)
        {
            WindowState = FormWindowState.Maximized;
        }
    }

    private Font? _italicFont;

    private Font MessageFont()
    {
        try
        {
            var f = new Font(_settings.MessageFontName, Math.Clamp(_settings.MessageFontSize + (_touch ? 4f : 0f), 6f, 40f));
            // Windows quietly swaps in another font when the name isn't installed; fall back to Consolas then.
            if (string.Equals(f.Name, _settings.MessageFontName, StringComparison.OrdinalIgnoreCase))
            {
                return f;
            }
            f.Dispose();
        }
        catch (ArgumentException)
        {
        }
        return new Font("Consolas", Math.Clamp(_settings.MessageFontSize + (_touch ? 4f : 0f), 6f, 40f));
    }

    private (string Name, float Size) FontOption(int i)
    {
        string[] fallback = { "Verdana|10", "Cascadia Mono|10", "Segoe UI|10" };
        string raw = i < _settings.FontOptions.Count ? _settings.FontOptions[i] : fallback[i];
        string[] parts = raw.Split('|');
        float size = parts.Length > 1 && float.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float f) ? f : 10f;
        return (parts[0].Trim().Length > 0 ? parts[0].Trim() : "Segoe UI", Math.Clamp(size, 6f, 36f));
    }

    private bool IsMessageFont(string name, float size) =>
        string.Equals(_settings.MessageFontName, name, StringComparison.OrdinalIgnoreCase) && Math.Abs(_settings.MessageFontSize - size) < 0.05f;

    // View > Message font...: font and size of the two page lists (menus and buttons stay Segoe UI).
    private void PickMessageFont()
    {
        using var dlg = new FontDialog
        {
            Font = MessageFont(),
            ShowEffects = false,
            AllowVerticalFonts = false,
            FontMustExist = true,
            MinSize = 6,
            MaxSize = 36,
        };
        if (dlg.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }
        // Touch mode shows the font 4 pt bigger; save the normal size.
        SetMessageFont(dlg.Font.Name, Math.Max(6f, dlg.Font.SizeInPoints - (_touch ? 4f : 0f)));
    }

    private void SetMessageFont(string name, float size)
    {
        _settings.MessageFontName = name;
        _settings.MessageFontSize = size;
        _settings.Save();
        _italicFont = null;
        foreach (DataGridView grid in new[] { _grid, _favGrid })
        {
            grid.DefaultCellStyle.Font = MessageFont();
            grid.RowTemplate.Height = grid.DefaultCellStyle.Font.Height + RowPad;
        }
        RebuildGrid();
        _statusText.Text = $"Message font: {_grid.DefaultCellStyle.Font.Name} {_grid.DefaultCellStyle.Font.SizeInPoints:0.#} pt";
    }

    private void SetUpGrid(DataGridView grid)
    {
        grid.Dock = DockStyle.Fill;
        grid.ReadOnly = true;
        grid.AllowUserToAddRows = false;
        grid.AllowUserToDeleteRows = false;
        grid.AllowUserToResizeRows = false;
        // The header row can't be dragged taller (MrBungle 2026-12-15: it could be pulled huge by accident).
        grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        grid.RowHeadersVisible = false;
        grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None;
        grid.DefaultCellStyle.Font = MessageFont();
        grid.RowTemplate.Height = grid.DefaultCellStyle.Font.Height + RowPad;
        grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
        grid.Columns.Add(Column("Date / time", 160));
        grid.Columns.Add(Column("MHz", 85));
        grid.Columns.Add(Column("Capcode", 100));
        grid.Columns.Add(Column("Type", 70));
        grid.Columns.Add(Column("Label", 160));
        var messageColumn = Column("Message", 400);
        messageColumn.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
        messageColumn.MinimumWidth = 250;
        grid.Columns.Add(messageColumn);
        grid.ContextMenuStrip = BuildContextMenu(grid);
        grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) ShowWholePage(grid); };
        grid.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.Handled = true;
                ShowWholePage(grid);
            }
            else if (e.KeyCode == Keys.Delete && e.Modifiers == Keys.None)
            {
                // Del removes the highlighted page(s) from the list (the log file keeps them, as always).
                e.Handled = true;
                DeleteSelected(grid);
            }
        };
    }

    private void ShowWholePage(DataGridView grid)
    {
        if (SelectedMessage(grid) is PagerMessage m)
        {
            string? label = grid.SelectedRows[0].Cells[ColLabel].Value as string;
            Entry? entry = _all.FirstOrDefault(x => ReferenceEquals(x.Message, m));
            using var view = new MessageViewForm(m, label, _theme, entry?.Others, entry?.Favorite, _touch, m.FrequencyHz > 0 ? ChannelName(m.FrequencyHz) : null);
            view.ShowDialog(this);
            if (view.ShowMatchedRule && entry?.Favorite != null)
            {
                EditFilters(null, entry.Favorite);
            }
            if (view.AddCapcodeToFavorites)
            {
                EditFilters(new FilterRule { Kind = FilterKind.Capcode, Capcode = m.CapcodeText });
            }
        }
    }

    private void ApplyColumns()
    {
        foreach (DataGridView grid in new[] { _grid, _favGrid })
        {
            grid.Columns[ColFreq].Visible = _showFrequency.Checked;
            grid.Columns[ColFreq].HeaderText = _showFreqName.Checked ? "Frequency" : "MHz";
            grid.Columns[ColCapcode].Visible = _showCapcode.Checked;
            grid.Columns[ColType].Visible = _showType.Checked;
            grid.Columns[ColLabel].Visible = _showLabel.Checked;
        }
    }

    private void SetTheme(string name)
    {
        if (name == _themeName)
        {
            return;
        }
        _themeName = name;
        foreach (ToolStripMenuItem item in _themeItems)
        {
            item.Checked = (string)item.Tag! == name;
        }
        ApplyTheme();
        RebuildGrid();
        _favTitle.Invalidate();
    }

    private void ApplyTheme()
    {
        // Touch mode always uses the dark look, whatever theme is picked.
        _theme = Theme.ByName(_touch ? "Dark" : _themeName);
        _theme.Apply(this);
        _scope.Theme = _theme;
        _waterfall.Theme = _theme;
        _spectrumView.Theme = _theme;
        _freqDisplay.Theme = _theme;
        UpdateSyncLabel();
        UpdateStartButtonColour();
        if (_touch)
        {
            ApplyTouchGridColours();
        }
    }

    // Start is a green "go" button and Stop a muted red one (MrBungle, 2026-12-11).
    private void UpdateStartButtonColour()
    {
        _theme.Apply(_startButton);
        bool dark = _theme.IsDark;
        Color back = _running
            ? (dark ? Color.FromArgb(150, 45, 45) : Color.FromArgb(200, 70, 70))
            : (dark ? Color.FromArgb(35, 130, 60) : Color.FromArgb(50, 160, 75));
        Color edge = _running
            ? (dark ? Color.FromArgb(190, 80, 80) : Color.FromArgb(160, 40, 40))
            : (dark ? Color.FromArgb(70, 175, 95) : Color.FromArgb(30, 120, 50));
        _startButton.FlatStyle = FlatStyle.Flat;
        _startButton.UseVisualStyleBackColor = false;
        _startButton.BackColor = back;
        _startButton.ForeColor = Color.White;
        _startButton.FlatAppearance.BorderColor = edge;
        _startButton.FlatAppearance.MouseOverBackColor = ControlPaint.Light(back, 0.15f);
        _startButton.FlatAppearance.MouseDownBackColor = ControlPaint.Dark(back, 0.1f);
        _startButton.Font = new Font(_startButton.Font, FontStyle.Bold);
        // Vista: a glossy green / red Aero pill.
        VistaStyle.SetTint(_startButton, back);
    }

    private void RestoreSplit()
    {
        int h = _split.Height;
        if (h > 140)
        {
            // Set here, once the window has its real size: WinForms rejects minimum sizes that do not fit.
            _split.Panel1MinSize = 50;
            _split.Panel2MinSize = 50;
            double ratio = Math.Clamp(_settings.SplitRatio, 0.15, 0.9);
            int distance = (int)(h * ratio);
            _split.SplitterDistance = Math.Clamp(distance, _split.Panel1MinSize, Math.Max(_split.Panel1MinSize, h - _split.Panel2MinSize - _split.SplitterWidth));
        }
        _splitReady = true;
    }

    private void BuildMenu()
    {
        // File: recordings, the page log and screenshots.
        var file = new ToolStripMenuItem("&File");
        file.DropDownItems.Add("Decode a recording...", null, async (_, _) => await DecodeFileAsync());
        _recordItem.Click += (_, _) => ToggleRecording();
        file.DropDownItems.Add(_recordItem);
        // 0.10.7: the set-and-forget options live in File > Settings... now (MrBungle: the menus were getting busy).
        _settingItems.Clear();
        _settingShortcuts.Clear();
        var restore = new ToolStripMenuItem("Bring back the last 12 hours of pages at start") { CheckOnClick = true, Checked = _settings.RestorePages };
        restore.CheckedChanged += (_, _) => { _settings.RestorePages = restore.Checked; _settings.Save(); };
        AddSetting("General", SettingToggle.From(restore, "When PagerView opens, the pages from the last 12 hours are shown again from the log."));
        AddSetting("General", SettingToggle.From(_logToFile, "Every page is written to a text file per day in the log folder (needed for the Favorites report)."));
        AddSetting("General", new SettingButtons("", null, new (Func<string>, Action)[] { (() => "Open log folder", OpenLogFolder) }));
        AddSetting("Backup", new SettingHeading("Back up and restore"));
        AddSetting("Backup", new SettingButtons("", "One zip with your settings, saved frequencies, favorites and ignore rules, dongles, statistics and email setup. "
            + "Restoring saves your current setup first (\"before-restore\" in Documents\\PagerView\\Backups), so it can be undone.",
            new (Func<string>, Action)[] { (() => "Back up now...", BackUpSettings), (() => "Restore from a backup...", RestoreSettings) }));
        AddSetting("Backup", new SettingToggle("Back up automatically when PagerView closes",
            $"Each time PagerView closes, a backup is saved to Documents\\PagerView\\Backups. Each one is small (a few KB), and only the newest {Backup.AutoKeep} automatic backups are kept; your own backups are never deleted.",
            () => _settings.AutoBackupOnExit, v => { _settings.AutoBackupOnExit = v; _settings.Save(); }));
        AddSetting("Backup", new SettingButtons("", null, new (Func<string>, Action)[] { (() => "Open backup folder", OpenBackupFolder) }));
        file.DropDownItems.Add(new ToolStripSeparator());
        // F12 works from any PagerView window, dialogs included (ScreenshotKey); the menu only shows it.
        file.DropDownItems.Add(new ToolStripMenuItem("Screenshot to desktop", null, (_, _) => TakeScreenshot())
        {
            ShortcutKeys = _screenshotKey is { Active: true } ? Keys.None : Keys.F12,
            ShortcutKeyDisplayString = "F12",
        });
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add("Exit", null, (_, _) => Close());

        _startItem.ShortcutKeys = Keys.F5;
        _startItem.Click += (_, _) => UserToggle();

        // View: what the window shows. The long lists of options are grouped in sub-menus.
        var view = new ToolStripMenuItem("&View");
        // View > Theme: Dark, Windows 95 or Vista (MrBungle, 2026-12-11).
        var themeMenu = new ToolStripMenuItem("Theme");
        foreach ((string name, string text) in new[] { ("Dark", "Dark"), ("Windows95", "Windows 95 (grey)"), ("Vista", "Vista") })
        {
            var item = new ToolStripMenuItem(text) { Tag = name, Checked = name == _themeName };
            item.Click += (_, _) => SetTheme(name);
            _themeItems.Add(item);
            themeMenu.DropDownItems.Add(item);
        }
        string[] themeNames = { "Dark", "Windows95", "Vista" };
        AddSetting("Display", new SettingChoice("Theme", null, new[] { "Dark", "Windows 95 (grey)", "Vista" },
            () => Array.IndexOf(themeNames, _themeName), i => SetTheme(themeNames[i])));
        ToolStripMenuItem waterfallItem = MenuToggle(_showRadio);
        waterfallItem.ShortcutKeys = Keys.F9;
        view.DropDownItems.Add(waterfallItem);
        view.DropDownItems.Add(BuildWaterfallMenu());
        view.DropDownItems.Add(MenuToggle(_showScope));
        view.DropDownItems.Add(new ToolStripSeparator());

        view.DropDownItems.Add(MenuToggle(_showHidden));
        AddSetting("Pages", new SettingHeading("Hide pages"));
        AddSetting("Pages", SettingToggle.From(_hideErrors));
        AddSetting("Pages", SettingToggle.From(_hideUnreadable));
        AddSetting("Pages", SettingToggle.From(_hideTests));
        AddSetting("Pages", SettingToggle.From(_hideNumeric));
        AddSetting("Pages", SettingToggle.From(_hideTone));
        AddSetting("Pages", SettingToggle.From(_showHidden, "Also in the View menu."));
        AddSetting("Pages", new SettingHeading("Favorites report"));
        AddSetting("Pages", new SettingToggle("Tidy up email pages in the page window and Favorites report",
            "When you open a page (double-click) and in the Favorites report, pages that come from an email, like Google Voice texts, are shown without their <https://...> links and the YOUR ACCOUNT / HELP CENTER footer, "
            + "so only the message is left. The page window has a Show whole page button. The lists, rules and every log always keep the whole, unedited page.",
            () => _settings.TidyEmailPages, v => { _settings.TidyEmailPages = v; PageTidy.Enabled = v; _settings.Save(); }));
        AddSetting("Pages", new SettingHeading("Repeated pages"));
        AddSetting("Pages", SettingToggle.From(_groupSame));
        AddSetting("Pages", SettingToggle.From(_dropDuplicates));
        int[] minutes = { 2, 5, 10, 15, 30 };
        AddSetting("Pages", new SettingChoice("Same page if repeated within", null, minutes.Select(m => $"{m} minutes").ToArray(),
            () => Array.IndexOf(minutes, _settings.SamePageMinutes), i => { _settings.SamePageMinutes = minutes[i]; _settings.Save(); }));
        AddSetting("Display", new SettingHeading("Columns"));
        AddSetting("Display", SettingToggle.From(_showFrequency));
        AddSetting("Display", SettingToggle.From(_showFreqName));
        AddSetting("Display", SettingToggle.From(_showCapcode));
        AddSetting("Display", SettingToggle.From(_showType));
        AddSetting("Display", SettingToggle.From(_showLabel));
        view.DropDownItems.Add(new ToolStripSeparator());
        var fontMenu = new ToolStripMenuItem("Message font");
        fontMenu.DropDownItems.Add(new ToolStripMenuItem("Bigger", null, (_, _) => SetMessageFont(_settings.MessageFontName, Math.Min(36f, _settings.MessageFontSize + 1f)), Keys.Control | Keys.Shift | Keys.Oemplus));
        fontMenu.DropDownItems.Add(new ToolStripMenuItem("Smaller", null, (_, _) => SetMessageFont(_settings.MessageFontName, Math.Max(6f, _settings.MessageFontSize - 1f)), Keys.Control | Keys.Shift | Keys.OemMinus));
        fontMenu.DropDownItems.Add(new ToolStripSeparator());
        // Option 1-3: three favourite fonts, Ctrl+Shift+1/2/3. Ticked when it's the one in use.
        var optionItems = new List<ToolStripMenuItem>();
        for (int i = 0; i < 3; i++)
        {
            int n = i;
            var item = new ToolStripMenuItem("", null, (_, _) =>
            {
                var (name, size) = FontOption(n);
                SetMessageFont(name, size);
            }, Keys.Control | Keys.Shift | (Keys.D1 + i));
            optionItems.Add(item);
            fontMenu.DropDownItems.Add(item);
        }
        var standard = new ToolStripMenuItem("Back to the standard font (Consolas 9.5)", null, (_, _) => SetMessageFont("Consolas", 9.5f));
        fontMenu.DropDownItems.Add(standard);
        fontMenu.DropDownItems.Add(new ToolStripSeparator());
        fontMenu.DropDownItems.Add("Choose font and size...", null, (_, _) => PickMessageFont());
        var save = new ToolStripMenuItem("Save current font as");
        for (int i = 0; i < 3; i++)
        {
            int n = i;
            save.DropDownItems.Add($"Option {i + 1}", null, (_, _) =>
            {
                while (_settings.FontOptions.Count < 3)
                {
                    _settings.FontOptions.Add("Segoe UI|10");
                }
                _settings.FontOptions[n] = _settings.MessageFontName + "|" + _settings.MessageFontSize.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
                _settings.Save();
                _statusText.Text = $"Option {n + 1} is now {_settings.MessageFontName} {_settings.MessageFontSize:0.#}";
            });
        }
        fontMenu.DropDownItems.Add(save);
        fontMenu.DropDownOpening += (_, _) =>
        {
            for (int i = 0; i < 3; i++)
            {
                var (name, size) = FontOption(i);
                optionItems[i].Text = $"Option {i + 1}: {name} {size:0.#}";
                optionItems[i].Checked = IsMessageFont(name, size);
            }
            standard.Checked = IsMessageFont("Consolas", 9.5f);
        };
        // The font items keep their Ctrl+Shift shortcuts (handled in ProcessCmdKey, as they're not on a menu now).
        foreach (ToolStripMenuItem item in fontMenu.DropDownItems.OfType<ToolStripMenuItem>().Where(i => i.ShortcutKeys != Keys.None))
        {
            ToolStripMenuItem it = item;
            _settingShortcuts[it.ShortcutKeys] = () => it.PerformClick();
        }
        AddSetting("Display", new SettingHeading("Message font"));
        AddSetting("Display", new SettingButtons("", "Ctrl+Shift+Plus / Minus: bigger / smaller. Ctrl+Shift+1, 2, 3: your three saved fonts.", new (Func<string>, Action)[]
        {
            (() => "Bigger", () => SetMessageFont(_settings.MessageFontName, Math.Min(36f, _settings.MessageFontSize + 1f))),
            (() => "Smaller", () => SetMessageFont(_settings.MessageFontName, Math.Max(6f, _settings.MessageFontSize - 1f))),
            (() => "Choose font and size...", PickMessageFont),
            (() => "Standard (Consolas 9.5)", () => SetMessageFont("Consolas", 9.5f)),
        }));
        AddSetting("Display", new SettingButtons("Saved fonts", null, Enumerable.Range(0, 3).Select(i => ((Func<string>)(() =>
        {
            var (name, size) = FontOption(i);
            return $"{(IsMessageFont(name, size) ? "\u2714 " : "")}Option {i + 1}: {name} {size:0.#}";
        }), (Action)(() => { var (name, size) = FontOption(i); SetMessageFont(name, size); }))).ToArray()));
        AddSetting("Display", new SettingButtons("Save the current font as", null, Enumerable.Range(0, 3).Select(i => ((Func<string>)(() => $"Option {i + 1}"),
            (Action)(() => save.DropDownItems[i].PerformClick()))).ToArray()));
        var ruleColours = new ToolStripMenuItem("Use rule colours") { CheckOnClick = true, Checked = _settings.UseRuleColours, AutoToolTip = false,
            ToolTipText = "Shows favorite pages in their rule's colour (set in the rules window's Colour column; PDW's label colours)." };
        ruleColours.CheckedChanged += (_, _) => { _settings.UseRuleColours = ruleColours.Checked; _settings.Save(); RebuildGrid(); };
        AddSetting("Display", new SettingHeading("Page lists"));
        AddSetting("Display", SettingToggle.From(ruleColours));
        AddSetting("Display", SettingToggle.From(_newestFirst));
        AddSetting("Display", SettingToggle.From(_autoScroll));
        view.DropDown.ShowItemToolTips = true;
        // Menu audit (MrBungle, 2026-12-23): finding pages together, the phone view only on the menu bar,
        // F3 / Shift+F3 as shortcuts only, and the three Clear items in one sub-menu.
        view.DropDownItems.Add(new ToolStripMenuItem("Find in the lists...", null, (_, _) => ShowFind(), Keys.Control | Keys.F) { AutoToolTip = false, ToolTipText = "Jump to a page on screen by words, capcode, label or frequency. F3 / Shift+F3 find the next / previous one." });
        view.DropDownItems.Add(new ToolStripMenuItem("Search history...", null, (_, _) => ShowHistory(), Keys.Control | Keys.H) { AutoToolTip = false, ToolTipText = "Search every logged page by words, capcode, frequency and date, and export to CSV." });
        view.DropDownItems.Add(new ToolStripMenuItem("Statistics...", null, (_, _) => ShowStatistics(), Keys.Control | Keys.T));
        _settingShortcuts[Keys.F3] = () => FindAgain(+1);
        _settingShortcuts[Keys.Shift | Keys.F3] = () => FindAgain(-1);
        view.DropDownItems.Add(new ToolStripSeparator());
        var clear = new ToolStripMenuItem("Clear lists");
        clear.DropDownItems.Add(new ToolStripMenuItem("Messages (top)", null, (_, _) => ClearList(favorites: false), Keys.Control | Keys.Delete));
        clear.DropDownItems.Add("Favorites (bottom)", null, (_, _) => ClearList(favorites: true));
        clear.DropDownItems.Add(new ToolStripMenuItem("Both", null, (_, _) => ClearMessages(), Keys.Control | Keys.Shift | Keys.Delete));
        view.DropDownItems.Add(clear);

        // Favorites: the rules, the report, and how the rules behave.
        var filters = new ToolStripMenuItem("F&avorites");
        filters.DropDownItems.Add(new ToolStripMenuItem("Edit favorites and ignore rules...", null, (_, _) => EditFilters(null)) { Font = new Font(SystemFonts.MenuFont ?? Font, FontStyle.Bold) });
        filters.DropDownItems.Add(new ToolStripMenuItem("Favorites report...", null, (_, _) => MakeFavoritesReport()) { ShortcutKeys = Keys.Control | Keys.R });
        filters.DropDownItems.Add(new ToolStripMenuItem("Capcode directory...", null, (_, _) => EditCapcodes()) { ToolTipText = "Names for capcodes, shown in the Label column." });
        filters.DropDownItems.Add(new ToolStripSeparator());
        var useIgnore = new ToolStripMenuItem("Use ignore rules") { CheckOnClick = true, Checked = _settings.UseIgnoreRules };
        useIgnore.CheckedChanged += (_, _) => _settings.UseIgnoreRules = useIgnore.Checked;
        filters.DropDownOpening += (_, _) => useIgnore.Checked = _settings.UseIgnoreRules;
        filters.DropDownItems.Add(useIgnore);
        AddSetting("Pages", new SettingHeading("Rules"));
        AddSetting("Pages", new SettingToggle("Use ignore rules", "Also in the Favorites menu.", () => _settings.UseIgnoreRules, v => useIgnore.Checked = v));
        var beep = new ToolStripMenuItem("Beep on a favorite") { CheckOnClick = true, Checked = _settings.BeepOnFavorite };
        beep.CheckedChanged += (_, _) => _settings.BeepOnFavorite = beep.Checked;
        AddSetting("Alerts", new SettingHeading("Favorites"));
        AddSetting("Alerts", SettingToggle.From(beep, "Plays the favorite sound when a page matches a favorite rule."));
        var sound = new ToolStripMenuItem("Favorite sound");
        var disamb = new ToolStripMenuItem("Speech Disambiguation (Windows)") { Tag = DisambiguationWav };
        var excl = new ToolStripMenuItem("Windows exclamation") { Tag = "" };
        disamb.Click += (_, _) => SetFavoriteSound(DisambiguationWav);
        excl.Click += (_, _) => SetFavoriteSound("");
        sound.DropDownItems.Add(disamb);
        sound.DropDownItems.Add(excl);
        var pickWin = new ToolStripMenuItem("Pick a Windows sound...", null, (_, _) => PickWindowsSound());
        sound.DropDownItems.Add(pickWin);
        var chooseWav = new ToolStripMenuItem("Choose a .wav file of your own...");
        sound.DropDownItems.Add(chooseWav);
        chooseWav.Click += (_, _) =>
        {
            using var dlg = new OpenFileDialog { Filter = "Sound files (*.wav)|*.wav", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyMusic) };
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                SetFavoriteSound(dlg.FileName);
            }
        };
        sound.DropDownItems.Add(new ToolStripSeparator());
        sound.DropDownItems.Add("Play it", null, (_, _) => PlayFavoriteSound());
        sound.DropDownOpening += (_, _) =>
        {
            disamb.Enabled = File.Exists(DisambiguationWav);
            disamb.Checked = string.Equals(_settings.FavoriteSound, DisambiguationWav, StringComparison.OrdinalIgnoreCase) && disamb.Enabled;
            excl.Checked = !disamb.Checked && (_settings.FavoriteSound.Length == 0 || !File.Exists(_settings.FavoriteSound));
            bool other = !disamb.Checked && !excl.Checked;
            bool inWindows = _settings.FavoriteSound.StartsWith(WindowsMedia + "\\", StringComparison.OrdinalIgnoreCase);
            pickWin.Checked = other && inWindows;
            chooseWav.Checked = other && !inWindows;
            pickWin.Text = pickWin.Checked ? $"Pick a Windows sound... ({Path.GetFileNameWithoutExtension(_settings.FavoriteSound)})" : "Pick a Windows sound...";
        };
        AddSetting("Alerts", new SettingChoice("Favorite sound", null, new[] { "Speech Disambiguation (Windows)", "Windows exclamation", "Another Windows sound...", "A .wav file of your own..." },
            () => string.Equals(_settings.FavoriteSound, DisambiguationWav, StringComparison.OrdinalIgnoreCase) && File.Exists(DisambiguationWav) ? 0
                : _settings.FavoriteSound.Length == 0 || !File.Exists(_settings.FavoriteSound) ? 1
                : _settings.FavoriteSound.StartsWith(WindowsMedia + "\\", StringComparison.OrdinalIgnoreCase) ? 2 : 3,
            i =>
            {
                if (i == 0) SetFavoriteSound(DisambiguationWav);
                else if (i == 1) SetFavoriteSound("");
                else if (i == 2) PickWindowsSound();
                else chooseWav.PerformClick();
            }));
        AddSetting("Alerts", new SettingButtons("", null, new (Func<string>, Action)[]
        {
            (() => "Play it", PlayFavoriteSound),
            (() => "Pick a Windows sound...", PickWindowsSound),
            (() => "Choose a .wav file...", () => chooseWav.PerformClick()),
        }));
        AddSetting("Alerts", new SettingHeading("Nothing decoded"));
        int[] quietSteps = { 0, 15, 30, 60, 120 };
        AddSetting("Alerts", new SettingChoice("Warn when nothing is decoded for",
            "A dead antenna, LNA or cable still gives the dongle noise, so PagerView keeps listening happily. If no page at all comes in "
            + "(hidden ones count) for this long while listening, the status bar says so and it's noted in dongle-log.txt.",
            new[] { "Off", "15 minutes", "30 minutes", "1 hour", "2 hours" },
            () => Math.Max(0, Array.IndexOf(quietSteps, _settings.QuietWarnMinutes)),
            i => { _settings.QuietWarnMinutes = quietSteps[i]; _settings.Save(); }));
        AddSetting("Alerts", new SettingToggle("Also send it as an email/text alert",
            "Uses your Email alerts settings. A second message says when pages are coming in again.",
            () => _settings.QuietWarnEmail, v => { _settings.QuietWarnEmail = v; _settings.Save(); }));
        AddSetting("Alerts", new SettingHeading("One carrier goes quiet"));
        AddSetting("Alerts", new SettingToggle("Warn when one channel stops while the others keep decoding",
            "Each ticked channel's last 24 hours of pages give its normal rate. When a channel that should have sent at least 10 pages "
            + "in the quiet time has sent none, while other channels are still decoding, the status bar says so and it's noted in dongle-log.txt. "
            + "That usually means the carrier's transmitter, not your setup. Needs 2 hours of listening first.",
            () => _settings.CarrierQuietWarn, v => { _settings.CarrierQuietWarn = v; _settings.Save(); }));
        AddSetting("Alerts", new SettingToggle("Also send it as an email/text alert",
            "Uses your Email alerts settings. A second message says when that channel is back.",
            () => _settings.CarrierQuietEmail, v => { _settings.CarrierQuietEmail = v; _settings.Save(); }));
        AddSetting("Alerts", new SettingHeading("Email"));
        AddSetting("Alerts", new SettingButtons("", "Sends an email when a page matches a rule with Email ticked in the rules window.",
            new (Func<string>, Action)[] { (() => "Email alerts...", EditEmailAlerts) }));
        AddSetting("Alerts", new SettingToggle("Tidy up email pages in alerts",
            "Before an alert is emailed or texted, pages that came from an email, like Google Voice texts, lose their <https://...> links and the "
            + "YOUR ACCOUNT / HELP CENTER footer, so the text on your phone is just the message.",
            () => _settings.Email.TidyText, v => { _settings.Email.TidyText = v; _settings.Save(); }));
        filters.DropDownItems.Add(new ToolStripSeparator());
        filters.DropDownItems.Add("Import PDW filters.ini...", null, (_, _) => ImportFilters(null));
        filters.DropDownItems.Add("Start a new empty rule list...", null, (_, _) => StartFreshFilters());

        var help = new ToolStripMenuItem("&Help");
        help.DropDownItems.Add("Getting started...", null, (_, _) => ShowGettingStarted());
        // MrBungle, 2026-12-23: one click to each folder PagerView keeps files in.
        var folders = new ToolStripMenuItem("PagerView's folders");
        string appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PagerView");
        var folderList = new (string, Func<string>)[]
        {
            ("Program (PagerView.exe)", () => AppContext.BaseDirectory.TrimEnd('\\')),
            ("Settings, favorites and rules", () => appData),
            ("Page logs", () => _log.Folder),
            ("Recordings", () => Path.Combine(_log.Folder, "recordings")),
            ("Backups", () => Backup.BackupFolder),
            ("FCC license data", () => FccData.Folder),
        };
        foreach ((string label, Func<string> path) in folderList)
        {
            var item = new ToolStripMenuItem(label) { AutoToolTip = false };
            item.Click += (_, _) => OpenFolder(path());
            folders.DropDownItems.Add(item);
            folders.DropDownOpening += (_, _) => item.ToolTipText = path();
        }
        folders.DropDown.ShowItemToolTips = true;
        help.DropDownItems.Add(folders);
        help.DropDownItems.Add(new ToolStripSeparator());
        help.DropDownItems.Add("pagerview.com", null, (_, _) => OpenUrl("https://pagerview.com"));
        help.DropDownItems.Add("PagerView on GitHub (news, issues, source)", null, (_, _) => OpenUrl("https://github.com/" + Updater.Repo));
        // MrBungle, 2026-12-22: handy for finding which tower a paging frequency comes from.
        help.DropDownItems.Add("AntennaSearch.com (find towers and antennas near you)", null, (_, _) => OpenUrl("https://www.antennasearch.com/"));
        InitWebView();
        AddSetting("General", new SettingHeading("PagerView's folders"));
        for (int row = 0; row < folderList.Length; row += 3)
        {
            AddSetting("General", new SettingButtons("", null, folderList.Skip(row).Take(3)
                .Select(f => ((Func<string>)(() => f.Item1), (Action)(() => OpenFolder(f.Item2())))).ToArray()));
        }
        help.DropDownItems.Add(new ToolStripSeparator());
        var diag = new ToolStripMenuItem("Write a troubleshooting log") { CheckOnClick = true };
        diag.CheckedChanged += (_, _) =>
        {
            _diagPath = diag.Checked ? Path.Combine(_log.Folder, $"troubleshooting-{DateTime.Now:yyyy-MM-dd-HHmmss}.txt") : null;
            _statusText.Text = diag.Checked ? "Writing every decoded page, shown or not, to " + _diagPath : "Troubleshooting log stopped";
        };
        help.DropDownItems.Add(diag);
        help.DropDownItems.Add(new ToolStripSeparator());
        help.DropDownItems.Add("Check for updates...", null, (_, _) => CheckForUpdates(true));
        var autoUpdate = new ToolStripMenuItem("Check for updates when PagerView starts")
        {
            CheckOnClick = true,
            Checked = _settings.CheckUpdatesAtStart,
            AutoToolTip = false,
            ToolTipText = "Asks GitHub whether a newer PagerView has been released. Nothing about you is sent.\n" +
                          "If there is one, you choose: Update now, Skip this version, or Later.",
        };
        autoUpdate.CheckedChanged += (_, _) => _settings.CheckUpdatesAtStart = autoUpdate.Checked;
        AddSetting("General", new SettingHeading("Updates"));
        AddSetting("General", SettingToggle.From(autoUpdate));
        AddSetting("General", new SettingButtons("", null, new (Func<string>, Action)[] { (() => "Check for updates now...", () => CheckForUpdates(true)) }));
        AddSetting("General", new SettingHeading("Privacy"));
        AddSetting("General", new SettingToggle("Send an anonymous \"app started\" count",
            "When PagerView opens it sends one hit to GoatCounter with the version number, so the developer can see how many people use it. No pages, frequencies, capcodes or personal details are sent. Takes effect the next time PagerView opens.",
            () => _settings.SendStartCount, v => { _settings.SendStartCount = v; _settings.Save(); }));
        help.DropDown.ShowItemToolTips = true;
        help.DropDownItems.Add(new ToolStripSeparator());
        help.DropDownItems.Add("About PagerView", null, (_, _) =>
        {
            using var about = new AboutForm("https://pagerview.com");
            about.ShowDialog(this);
        });

        _menu.Items.Add(file);
        _menu.Items.Add(_inputMenu);
        _menu.Items.Add(BuildRadioMenu());
        _menu.Items.Add(view);
        _menu.Items.Add(filters);
        // Settings is its own top-level item (MrBungle, 2026-12-13), one click opens the window. Ctrl+, too.
        _menu.Items.Add(new ToolStripMenuItem("&Settings", null, (_, _) => ShowSettings(null)) { ToolTipText = "All the options (Ctrl+,)" });
        _settingShortcuts[Keys.Control | Keys.Oemcomma] = () => ShowSettings(null);
        // FCC Search is a top-level item between Settings and Help (MrBungle, 2026-12-21: a major feature). Ctrl+Shift+F too.
        _menu.Items.Add(new ToolStripMenuItem("F&CC Search", null, (_, _) => ShowFccSearch()) { ToolTipText = "Look up paging licenses by frequency, callsign or name (Ctrl+Shift+F)" });
        // MrBungle, 2026-12-23: the phone and tablet view is a headline feature, so it's on the menu bar too.
        _menu.Items.Add(new ToolStripMenuItem("&Phone / Tablet", null, (_, _) => ShowWebViewWindow()) { ToolTipText = "See live pages on a phone or iPad on your home Wi-Fi" });
        _settingShortcuts[Keys.Control | Keys.Shift | Keys.F] = ShowFccSearch;
        _menu.Items.Add(help);
        BuildTouch();
        StickyMenus.Attach(_menu);
    }

    // The Input menu lists the recording devices as a pick-one list, then the sample rate. Start is on the Radio menu.
    private void BuildInputMenu()
    {
        _inputMenu.DropDownItems.Clear();
        _inputMenu.DropDownItems.Add(new ToolStripMenuItem("Radio (RTL-SDR dongle)") { Enabled = false, Font = new Font(Font, FontStyle.Bold) });
        if (_sdrNames.Count == 0)
        {
            _inputMenu.DropDownItems.Add(new ToolStripMenuItem(_lookingForDongles
                ? "   (looking for RTL-SDR dongles...)"
                : "   (no RTL-SDR found: plug it in, close SDR#, then Refresh)") { Enabled = false });
        }
        for (int i = 0; i < _sdrNames.Count; i++)
        {
            int index = i;
            var item = new ToolStripMenuItem("   " + _sdrNames[i]) { Checked = UsingSdr && i == _settings.SdrIndex, Enabled = !_running };
            item.Click += (_, _) =>
            {
                _settings.Source = "sdr";
                _settings.SdrIndex = index;
                UpdateRadioVisibility();
                BuildInputMenu();
                _statusText.Text = "Input: " + _sdrNames[index];
            };
            _inputMenu.DropDownItems.Add(item);
        }
        var bandwidth = new ToolStripMenuItem("   Bandwidth");
        foreach (double bw in new[] { 12_500.0, 16_000, 20_000, 25_000, 30_000 })
        {
            double value = bw;
            bandwidth.DropDownItems.Add(new ToolStripMenuItem($"{bw / 1000:0.#} kHz", null, (_, _) =>
            {
                SetBandwidth(value);
                BuildInputMenu();
            }) { Checked = Math.Abs(_settings.BandwidthHz - bw) < 1 });
        }
        _inputMenu.DropDownItems.Add(bandwidth);
        _inputMenu.DropDownItems.Add(new ToolStripSeparator());
        _inputMenu.DropDownItems.Add(new ToolStripMenuItem("Sound card (audio from SDR# or a scanner)") { Enabled = false, Font = new Font(Font, FontStyle.Bold) });
        if (_deviceNames.Count == 0)
        {
            _inputMenu.DropDownItems.Add(new ToolStripMenuItem("   (no recording devices found)") { Enabled = false });
        }
        for (int i = 0; i < _deviceNames.Count; i++)
        {
            int index = i;
            var item = new ToolStripMenuItem("   " + _deviceNames[i]) { Checked = !UsingSdr && i == _deviceIndex, Enabled = !_running };
            item.Click += (_, _) =>
            {
                _settings.Source = "audio";
                _deviceIndex = index;
                _settings.DeviceName = _deviceNames[index];
                UpdateRadioVisibility();
                BuildInputMenu();
                _statusText.Text = "Input: " + _deviceNames[index];
            };
            _inputMenu.DropDownItems.Add(item);
        }
        _inputMenu.DropDownItems.Add(new ToolStripSeparator());
        _rateMenu.Text = "   Sound card sample rate";
        _rateMenu.DropDownItems.Clear();
        foreach (int rate in new[] { 22050, 44100, 48000 })
        {
            int r = rate;
            var item = new ToolStripMenuItem(r + " Hz") { Checked = _settings.SampleRate == r, Enabled = !_running };
            item.Click += (_, _) =>
            {
                _settings.SampleRate = r;
                BuildInputMenu();
            };
            _rateMenu.DropDownItems.Add(item);
        }
        _inputMenu.DropDownItems.Add(_rateMenu);
        _inputMenu.DropDownItems.Add(new ToolStripSeparator());
        _inputMenu.DropDownItems.Add(new ToolStripMenuItem("Refresh the device list", null, async (_, _) =>
        {
            RefreshDevices();
            await RefreshSdrDevicesAsync();
        }) { Enabled = !_running && !_lookingForDongles });
        _theme.ApplyItems(_inputMenu.DropDownItems);
    }

    // Rewritten 2026-12-23 for the current window (Channels button, FCC Search, Settings).
    // 2026-12-28: shown in the themed GettingStartedForm using the app's UI font, and explains the marks
    // in a page in plain language.
    private const string SetupHelp =
        "1. Plug in your RTL-SDR dongle. It needs the WinUSB driver (Zadig), the same one SDR# uses. Close SDR# first: only one program can use a dongle at a time.\n\n" +
        "2. Press Start (F5). The waterfall shows what the dongle hears.\n\n" +
        "3. Pick what to decode: press Channels (Ctrl+K), add your pager frequencies and tick them. Every ticked channel is decoded at the same time. Don't know your frequencies? FCC Search lists the paging licenses near you, and Radio > Decode everything listens to every channel your dongles cover.\n\n" +
        "4. Pages appear in the top list. Right-click a page to make a favorite or ignore rule; favorites also show in the lower list. Search history (Ctrl+H) finds older pages.\n\n" +
        "5. Everything else (gain, Bias-T for an LNA, alerts, themes, backups) is in Settings.\n\n" +
        "What the marks in a page mean:\n" +
        "   [...] at the start: the beginning of a multi-part page was missed. PagerView only got the later part.\n" +
        "   [...] at the end: PagerView was still waiting for the rest, or never got it.\n" +
        "   ??? inside the text: those characters were received, but they couldn't be corrected. That's different from [...].\n" +
        "   (weak signal: N word(s) repaired): the page had errors, but PagerView was able to fix them.\n\n" +
        "More help and the FAQ: pagerview.com";

    private void ShowGettingStarted()
    {
        using var form = new GettingStartedForm(SetupHelp, _theme, Font);
        form.ShowDialog(this);
    }

    private void LoadFilters()
    {
        try
        {
            if (File.Exists(_settings.FiltersPath))
            {
                _filters = FilterSet.Load(_settings.FiltersPath);
            }
            else if (!_settings.FiltersImportOffered && File.Exists(PdwFiltersPath))
            {
                _settings.FiltersImportOffered = true;
                var answer = MessageBox.Show(this,
                    "Found PDW filters at " + PdwFiltersPath + ".\n\nCopy them into PagerView? PDW's own file is only read, never changed.",
                    Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (answer == DialogResult.Yes)
                {
                    ImportFilters(PdwFiltersPath);
                }
            }
        }
        catch (Exception ex)
        {
            _statusText.Text = "Could not read filters: " + ex.Message;
        }
    }

    // Saves the current rules as a dated backup next to filters.ini, then starts over with no rules.
    private void StartFreshFilters()
    {
        int count = _filters.Rules.Count;
        var answer = MessageBox.Show(this,
            $"Start over with an empty rule list?\n\nYour {count} current rules are saved first as a backup file in the same folder, " +
            "so nothing is lost (Favorites > Import PDW filters.ini... can bring them back). PDW's own file is not touched.",
            Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
        if (answer != DialogResult.OK)
        {
            return;
        }
        try
        {
            if (count > 0)
            {
                string dir = Path.GetDirectoryName(_settings.FiltersPath) ?? ".";
                Directory.CreateDirectory(dir);
                string backup = Path.Combine(dir, $"filters-backup-{DateTime.Now:yyyy-MM-dd-HHmmss}.ini");
                _filters.Save(backup);
            }
            _filters = new FilterSet();
            SaveFilters();
            _settings.UseIgnoreRules = true;
            _statusText.Text = count > 0 ? $"Started a new empty rule list ({count} old rules backed up)." : "Started a new empty rule list.";
            EditFilters(null);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Could not start a new rule list: " + ex.Message, Text);
        }
    }

    private void ImportFilters(string? path)
    {
        if (path == null)
        {
            using var dialog = new OpenFileDialog { Filter = "PDW filters (filters.ini)|*.ini|All files (*.*)|*.*", Title = "Import PDW filters" };
            if (File.Exists(PdwFiltersPath))
            {
                dialog.InitialDirectory = Path.GetDirectoryName(PdwFiltersPath);
            }
            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                return;
            }
            path = dialog.FileName;
        }
        try
        {
            FilterSet imported = FilterSet.Load(path);
            if (_filters.Rules.Count > 0)
            {
                var answer = MessageBox.Show(this,
                    $"Replace your {_filters.Rules.Count} current rules with the {imported.Rules.Count} rules in this file?\n\nYes replaces them, No adds the imported rules to the current ones.",
                    Text, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (answer == DialogResult.Cancel)
                {
                    return;
                }
                if (answer == DialogResult.No)
                {
                    imported.Rules.InsertRange(0, _filters.Rules);
                }
            }
            _filters = imported;
            SaveFilters();
            _statusText.Text = $"Imported {imported.Rules.Count} rules: {imported.Rules.Count(r => !r.Reject)} favorites, {imported.Rules.Count(r => r.Reject)} ignore";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Could not import " + path + "\n" + ex.Message, Text);
        }
    }

    private void SaveFilters()
    {
        try
        {
            _filters.Save(_settings.FiltersPath);
            _filtersDirty = false;
        }
        catch (Exception ex)
        {
            _statusText.Text = "Could not save filters: " + ex.Message;
        }
    }

    private void EditFilters(FilterRule? newRule, FilterRule? showRule = null)
    {
        using var editor = new FilterEditorForm(_filters, newRule, showRule);
        _theme.Apply(editor);
        editor.Saved += () =>
        {
            SaveFilters();
            // Adding an ignore rule while the rules are switched off would look like it does nothing.
            if (!_settings.UseIgnoreRules && (newRule?.Reject == true || editor.AddedIgnoreRule))
            {
                _settings.UseIgnoreRules = true;
                _statusText.Text = "Ignore rules switched back on (Favorites > Use ignore rules).";
            }
        };
        editor.ShowDialog(this);
        // Save wrote the rules immediately. Reload the saved file when the window closes so edits made
        // after the last Save are dropped and _filters matches what is on disk.
        LoadFiltersQuietly();
    }

    // Closing the editor may have left unsaved edits in its grid (or changed rule objects in place);
    // reload the saved file so only what was Saved is kept.
    private void LoadFiltersQuietly()
    {
        try
        {
            _filters = File.Exists(_settings.FiltersPath) ? FilterSet.Load(_settings.FiltersPath) : new FilterSet();
        }
        catch (Exception)
        {
            // Keep the rules in memory if the file cannot be read back.
        }
    }

    // The less-used options live in the menus; each menu item mirrors an off-screen check box that holds the state.
    private static ToolStripMenuItem MenuToggle(CheckBox box)
    {
        var item = new ToolStripMenuItem(box.Text) { CheckOnClick = true, Checked = box.Checked };
        item.CheckedChanged += (_, _) => box.Checked = item.Checked;
        box.CheckedChanged += (_, _) => item.Checked = box.Checked;
        return item;
    }

    private FlowLayoutPanel? _topStrip;
    private bool _arranging;

    // Top strip (MrBungle, 2026-12-11): every control sits on the same centre line, and the Signal and ADC
    // bars share whatever width is left over (signal gets 60%), so the row is filled edge to edge.
    private void ArrangeTopStrip()
    {
        if (_arranging || _topStrip == null)
        {
            return;
        }
        _arranging = true;
        try
        {
            int rowH = Math.Max(_freqDisplay.Height, _startButton.Height);
            CenterRow(_topStrip, rowH);
            int used = 0;
            foreach (Control c in _topStrip.Controls)
            {
                if (c.Visible && c != _level && c != _adc)
                {
                    used += c.Width + c.Margin.Horizontal;
                }
            }
            int spare = _topStrip.ClientSize.Width - _topStrip.Padding.Horizontal - used - _level.Margin.Horizontal - _adc.Margin.Horizontal - 4;
            int levelW = Math.Max(160, (int)(spare * 0.6));
            int adcW = Math.Max(120, spare - levelW);
            if (_level.Width != levelW)
            {
                _level.Width = levelW;
            }
            if (_adc.Width != adcW)
            {
                _adc.Width = adcW;
            }
        }
        finally
        {
            _arranging = false;
        }
    }

    private static void CenterRow(FlowLayoutPanel panel, int rowH)
    {
        foreach (Control c in panel.Controls)
        {
            if (c is FlowLayoutPanel inner)
            {
                inner.Margin = new Padding(inner.Margin.Left, 0, inner.Margin.Right, 0);
                CenterRow(inner, rowH);
                continue;
            }
            int t = Math.Max(0, (rowH - c.Height) / 2);
            var want = new Padding(c.Margin.Left, t, c.Margin.Right, Math.Max(0, rowH - c.Height - t));
            if (c.Margin != want)
            {
                c.Margin = want;
            }
        }
    }

    private static Label Caption(string text)
    {
        return new Label { Text = text, AutoSize = true, Padding = new Padding(0, 6, 0, 0), Margin = new Padding(10, 3, 3, 3) };
    }

    private static DataGridViewTextBoxColumn Column(string name, int width)
    {
        return new DataGridViewTextBoxColumn { HeaderText = name, Width = width, SortMode = DataGridViewColumnSortMode.NotSortable };
    }

    // Anonymous "app started" count (GoatCounter). On by default; since 0.10.8 it can be switched off in
    // Settings > General > Privacy (MrBungle 2026-12-14).
    private void AskUsageCount()
    {
        _settings.UsageCountAsked = true;
        _settings.UsageCountAllowed = _settings.SendStartCount;
        if (_settings.SendStartCount && PagerView.Usage.UsageCounter.Configured)
        {
            PagerView.Usage.UsageCounter.SendStart(Branding.Version);
        }
    }

    private bool _updateDialogOpen;

    // Help > Check for updates (manual) or the quiet check a few seconds after start.
    private async void CheckForUpdates(bool manual)
    {
        if (_updateDialogOpen)
        {
            return;
        }
        ReleaseInfo? r;
        try
        {
            r = await Updater.GetLatestAsync();
        }
        catch (Exception ex)
        {
            if (manual && MessageBox.Show(this, $"Couldn't reach GitHub to check for updates.\n\n{ex.Message}\n\nOpen the releases page instead?",
                    "PagerView", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
            {
                Updater.OpenPage("");
            }
            return;
        }
        if (r == null || !r.IsNewerThan(Branding.Version))
        {
            if (manual)
            {
                MessageBox.Show(this, $"You have the latest version of PagerView.", "PagerView");
            }
            return;
        }
        if (!manual && r.VersionText == _settings.SkippedUpdateVersion)
        {
            return;
        }

        _updateDialogOpen = true;
        string? zip;
        using (var form = new UpdateForm(r, _theme))
        {
            DialogResult res = form.ShowDialog(this);
            _updateDialogOpen = false;
            if (form.SkipThisVersion)
            {
                _settings.SkippedUpdateVersion = r.VersionText;
                _settings.Save();
                return;
            }
            zip = res == DialogResult.OK ? form.ZipPath : null;
        }
        if (zip == null)
        {
            return;
        }

        string exe;
        try
        {
            exe = Updater.Install(zip, r.VersionText);
        }
        catch (Exception ex)
        {
            if (MessageBox.Show(this, "The update couldn't be installed, so nothing was changed.\n\n" + ex.Message +
                    "\n\nOpen the release page to download it yourself?", "PagerView", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
            {
                Updater.OpenPage(r.PageUrl);
            }
            return;
        }
        try
        {
            Updater.Restart(exe);
        }
        catch (Exception)
        {
            MessageBox.Show(this, $"PagerView {r.VersionText} is installed. Close PagerView and start it again to use it.", "PagerView");
            return;
        }
        Close();
    }

    private ContextMenuStrip BuildContextMenu(DataGridView grid)
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add(new ToolStripMenuItem("Show the whole page (double-click)", null, (_, _) => ShowWholePage(grid)) { Font = new Font(menu.Font, FontStyle.Bold) });
        menu.Items.Add("Copy message", null, (_, _) => CopySelected(grid, m => m.Text));
        menu.Items.Add("Copy capcode", null, (_, _) => CopySelected(grid, m => m.CapcodeText));
        menu.Items.Add("Copy whole row", null, (_, _) => CopySelected(grid, FormatLine));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Delete this page", null, (_, _) => DeleteSelected(grid)) { ShortcutKeyDisplayString = "Del" });
        menu.Items.Add("Clear this list", null, (_, _) => ClearList(favorites: grid == _favGrid));
        menu.Items.Add("Clear both lists", null, (_, _) => ClearMessages());
        menu.Items.Add(new ToolStripSeparator());
        var showRule = new ToolStripMenuItem("Show the rule that matched this page...", null, (_, _) =>
        {
            if (SelectedMessage(grid) is PagerMessage m && _all.FirstOrDefault(x => ReferenceEquals(x.Message, m))?.Favorite is FilterRule rule)
            {
                EditFilters(null, rule);
            }
        });
        menu.Opening += (_, _) => showRule.Enabled = SelectedMessage(grid) is PagerMessage m && _all.FirstOrDefault(x => ReferenceEquals(x.Message, m))?.Favorite != null;
        menu.Items.Add(showRule);
        menu.Items.Add("Name this capcode...", null, (_, _) =>
        {
            if (SelectedMessage(grid) is PagerMessage m)
            {
                NameCapcode(m);
            }
        });
        menu.Items.Add("Add this capcode to favorites...", null, (_, _) =>
        {
            if (SelectedMessage(grid) is PagerMessage m)
            {
                EditFilters(new FilterRule { Kind = FilterKind.Capcode, Capcode = m.CapcodeText });
            }
        });
        menu.Items.Add("Ignore this capcode", null, (_, _) =>
        {
            if (SelectedMessage(grid) is PagerMessage m)
            {
                EditFilters(new FilterRule { Kind = FilterKind.Capcode, Capcode = m.CapcodeText, Reject = true });
            }
        });
        menu.Items.Add("Add pages with this text to favorites...", null, (_, _) =>
        {
            if (SelectedMessage(grid) is PagerMessage m)
            {
                EditFilters(new FilterRule { Kind = FilterKind.Text, Text = m.Text.Length > 60 ? m.Text.Substring(0, 60) : m.Text });
            }
        });
        menu.Items.Add("Ignore pages with this text...", null, (_, _) =>
        {
            if (SelectedMessage(grid) is PagerMessage m)
            {
                EditFilters(new FilterRule { Kind = FilterKind.Text, Text = m.Text.Length > 60 ? m.Text.Substring(0, 60) : m.Text, Reject = true });
            }
        });
        return menu;
    }

    private void LoadSettingsIntoControls()
    {
        _hideTone.Checked = _settings.HideTone;
        _hideNumeric.Checked = _settings.HideNumeric;
        _groupSame.Checked = _settings.GroupSamePage;
        _hideUnreadable.Checked = _settings.HideUnreadable;
        _hideErrors.Checked = _settings.HideErrors;
        _hideTests.Checked = _settings.HideTests;
        PageTidy.Enabled = _settings.TidyEmailPages;
        _dropDuplicates.Checked = _settings.DropDuplicates;
        _autoScroll.Checked = _settings.AutoScroll;
        _newestFirst.Checked = _settings.NewestFirst;
        _logToFile.Checked = _settings.LogToFile;
        _themeName = _settings.ThemeName is "Dark" or "Windows95" or "Vista"
            ? _settings.ThemeName
            : (_settings.DarkTheme ? "Dark" : "Windows95");
        foreach (ToolStripMenuItem item in _themeItems)
        {
            item.Checked = (string)item.Tag! == _themeName;
        }
        _showCapcode.Checked = _settings.ShowCapcode;
        _showType.Checked = _settings.ShowType;
        _showLabel.Checked = _settings.ShowLabel;
        _showHidden.Checked = _settings.ShowHidden;
        _showScope.Checked = _settings.ShowScope;
        // F9 / View > Show the waterfall is remembered across restarts (MrBungle, 2026-12-23; it used to always come back).
        _showRadio.Checked = _settings.ShowRadio;
        _showFrequency.Checked = _settings.ShowFrequency;
        _showFreqName.Checked = _settings.ShowFrequencyName;
        _log.Folder = _settings.LogFolder;
    }

    private void SaveSettingsFromControls()
    {
        if (_deviceIndex >= 0 && _deviceIndex < _deviceNames.Count)
        {
            _settings.DeviceName = _deviceNames[_deviceIndex];
        }
        _settings.HideTone = _hideTone.Checked;
        _settings.HideNumeric = _hideNumeric.Checked;
        _settings.GroupSamePage = _groupSame.Checked;
        _settings.HideUnreadable = _hideUnreadable.Checked;
        _settings.HideErrors = _hideErrors.Checked;
        _settings.HideTests = _hideTests.Checked;
        _settings.DropDuplicates = _dropDuplicates.Checked;
        _settings.AutoScroll = _autoScroll.Checked;
        _settings.NewestFirst = _newestFirst.Checked;
        _settings.WindowMaximized = WindowState == FormWindowState.Maximized;
        Rectangle bounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        _settings.Window = new[] { bounds.X, bounds.Y, bounds.Width, bounds.Height };
        _settings.LogToFile = _logToFile.Checked;
        _settings.ThemeName = _themeName;
        _settings.DarkTheme = _themeName == "Dark";
        _settings.ShowCapcode = _showCapcode.Checked;
        _settings.ShowType = _showType.Checked;
        _settings.ShowLabel = _showLabel.Checked;
        _settings.ShowHidden = _showHidden.Checked;
        _settings.ShowScope = _showScope.Checked;
        _settings.ShowRadio = _showRadio.Checked;
        _settings.ShowFrequency = _showFrequency.Checked;
        _settings.ShowFrequencyName = _showFreqName.Checked;
        _settings.Save();
    }

    private void RefreshDevices()
    {
        _deviceNames.Clear();
        _deviceIndex = -1;
        try
        {
            _deviceNames.AddRange(AudioInput.DeviceNames());
        }
        catch (Exception ex)
        {
            _statusText.Text = "Could not list recording devices: " + ex.Message;
        }
        if (_deviceNames.Count == 0)
        {
            _statusText.Text = "No recording devices found. Install a virtual audio cable and send SDR# audio to it.";
        }
        else
        {
            int index = _deviceNames.IndexOf(_settings.DeviceName);
            if (index < 0)
            {
                // Prefer a virtual cable if one is present: that is where SDR# audio usually goes.
                index = _deviceNames.FindIndex(n => n.Contains("CABLE", StringComparison.OrdinalIgnoreCase) || n.Contains("Virtual", StringComparison.OrdinalIgnoreCase));
            }
            _deviceIndex = Math.Max(0, index);
            _statusText.Text = "Input: " + _deviceNames[_deviceIndex] + "   (change it in the Input menu)";
        }
        BuildInputMenu();
    }

    // While the dongles are opening (several seconds on some PCs, and right after PagerView opens when it
    // starts by itself) the button says "Starting..." in amber and can't be clicked, so a click meant as
    // "Start" doesn't land afterwards as "Stop" (0.10.9, MrBungle 2026-12-19).
    private bool _starting;

    private void UserToggle()
    {
        if (!_starting)
        {
            ToggleRunning();
        }
    }

    // The button shows what it is waiting on and for how long, e.g. "Opening 1 of 2 · 4s", and the status bar
    // says why; if one step takes more than 4 seconds, the status bar explains that USB is being slow
    // (0.10.9, MrBungle 2026-12-19).
    private string _stageButton = "Starting", _stageTouch = "Starting", _stageStatus = "", _stageSlow = "";
    private readonly System.Diagnostics.Stopwatch _stageClock = new();
    private System.Windows.Forms.Timer? _stageTimer;
    private const int StartButtonWidth = 80;

    private void ShowStarting()
    {
        _starting = true;
        _startButton.Enabled = false;
        _startItem.Enabled = false;
        Color amber = Color.FromArgb(190, 135, 20);
        _startButton.BackColor = amber;
        _startButton.FlatAppearance.BorderColor = ControlPaint.Dark(amber, 0.1f);
        VistaStyle.SetTint(_startButton, amber);
        SetStartStage("Starting", "Starting", "Starting...", "Starting...");
        if (_stageTimer == null)
        {
            _stageTimer = new System.Windows.Forms.Timer { Interval = 500 };
            _stageTimer.Tick += (_, _) => ShowStage();
        }
        _stageTimer.Start();
        ++_startSession;
    }

    private void SetStartStage(string button, string touch, string status, string slow)
    {
        if (!_starting)
        {
            return;
        }
        _stageButton = button;
        _stageTouch = touch;
        _stageStatus = status;
        _stageSlow = slow;
        _stageClock.Restart();
        ShowStage();
    }

    private void ShowStage()
    {
        if (!_starting || IsDisposed)
        {
            return;
        }
        int secs = (int)_stageClock.Elapsed.TotalSeconds;
        string text = secs >= 1 ? $"{_stageButton}... {secs}s" : _stageButton + "...";
        if (_startButton.Text != text)
        {
            _startButton.Text = text;
            int need = TextRenderer.MeasureText(text, _startButton.Font).Width + 18;
            int width = Math.Max(StartButtonWidth, need);
            if (_startButton.Width != width)
            {
                _startButton.Width = width;
                ArrangeTopStrip();
            }
        }
        string status = secs >= 4 ? _stageSlow : _stageStatus;
        if (secs >= 20)
        {
            status += " If this goes on, unplug the dongles and plug them back in.";
        }
        if (_statusText.Text != status)
        {
            _statusText.Text = status;
        }
        if (_touch)
        {
            _tStart.Text = secs >= 1 ? $"{_stageTouch} {secs}s" : _stageTouch;
        }
        _startButton.Update();
    }

    private int _startSession;

    // Clicks made while the window was busy opening the dongles are still queued; they are handled before
    // this timer fires, while the button is still disabled, so they do nothing.
    private void EndStarting()
    {
        _stageTimer?.Stop();
        int session = _startSession;
        var t = new System.Windows.Forms.Timer { Interval = 150 };
        t.Tick += (_, _) =>
        {
            t.Stop();
            t.Dispose();
            if (session != _startSession)
            {
                return; // a newer start is under way
            }
            _starting = false;
            if (_startButton.Width != StartButtonWidth)
            {
                _startButton.Width = StartButtonWidth;
                ArrangeTopStrip();
            }
            _startButton.Enabled = true;
            _startItem.Enabled = true;
            if (!_running)
            {
                _startButton.Text = "Start";
            }
            UpdateStartButtonColour();
            RefreshTouch();
        };
        t.Start();
    }

    private async void ToggleRunning()
    {
        if (_running)
        {
            StopAudio();
            return;
        }
        if (UsingSdr)
        {
            if (_sdrStartBusy)
            {
                return;
            }
            lock (_hubLock)
            {
                _hub = null;
            }
            ShowStarting();
            bool started;
            try
            {
                started = await StartSdr();
            }
            finally
            {
                EndStarting();
            }
            if (!started)
            {
                _startButton.Text = "Start";
                UpdateStartButtonColour();
                return;
            }
            _running = true;
            _startButton.Text = "Stop";
            UpdateStartButtonColour();
            _startItem.Text = "Stop listening";
            BuildInputMenu();
            return;
        }
        if (_deviceIndex < 0 || _deviceIndex >= _deviceNames.Count)
        {
            MessageBox.Show(this, "Choose a recording device in the Input menu first.", Text);
            return;
        }
        int rate = _settings.SampleRate is 22050 or 44100 or 48000 ? _settings.SampleRate : 48000;
        lock (_hubLock)
        {
            _hub = CreateHub(rate);
        }
        _scope.SampleRate = rate;
        _rate = rate;
        _scope.Clear();
        try
        {
            _audio.Start(_deviceIndex, rate);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Could not open the recording device:\n" + ex.Message, Text);
            return;
        }
        _running = true;
        _startButton.Text = "Stop";
        UpdateStartButtonColour();
        _startItem.Text = "Stop listening";
        BuildInputMenu();
        _statusText.Text = "Listening on " + _deviceNames[_deviceIndex] + " at " + rate + " Hz";
    }

    private void ToggleRecording()
    {
        if (_recorder.IsRecording)
        {
            StopRecording();
            return;
        }
        if (!_running)
        {
            MessageBox.Show(this, "Press Start first: the recording is of the audio PagerView is listening to.", Text);
            return;
        }
        // MrBungle, 2026-12-24: with more than one channel, ask which one to record (it records the waterfall's channel),
        // and put the MHz in the file name.
        string mhzTag = "";
        if (UsingSdr && _settings.Channels.Count > 0)
        {
            double? pick = _settings.Channels.Count == 1 ? _settings.Channels[0] : PickRecordChannel();
            if (pick == null)
            {
                return;
            }
            if (Math.Abs(pick.Value - _settings.MonitorHz) >= 1)
            {
                CentreOnChannel(pick.Value);
            }
            mhzTag = "-" + (pick.Value / 1e6).ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture);
        }
        string folder = Path.Combine(_log.Folder, "recordings");
        string path = Path.Combine(folder, $"pagerview-{DateTime.Now:yyyy-MM-dd-HHmmss}{mhzTag}.wav");
        try
        {
            _recorder.Start(path, _rate);
            _recordItem.Text = "Stop recording";
            _recordItem.Checked = true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Could not start recording:\n" + ex.Message, Text);
        }
    }

    // Which channel to record: a list of the decoding channels, the waterfall's one picked. Null when cancelled.
    private double? PickRecordChannel()
    {
        using var form = new Form
        {
            Text = "Record which channel?",
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterScreen,
            MinimizeBox = false,
            MaximizeBox = false,
            ShowInTaskbar = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(12),
        };
        var layout = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
        layout.Controls.Add(new Label { Text = "PagerView records one channel at a time. Pick the one to record:", AutoSize = true, Margin = new Padding(0, 0, 0, 8) });
        var list = new ListBox { Width = 420, IntegralHeight = true };
        List<double> channels = _settings.Channels.OrderBy(c => c).ToList();
        foreach (double hz in channels)
        {
            string name = ChannelName(hz);
            string mhz = (hz / 1e6).ToString("0.0000");
            list.Items.Add(name.EndsWith(" MHz") ? mhz + " MHz" : $"{mhz} MHz   {name}");
        }
        list.Height = list.ItemHeight * Math.Min(channels.Count, 12) + 6;
        int current = channels.FindIndex(c => Math.Abs(c - _settings.MonitorHz) < 1000);
        list.SelectedIndex = current >= 0 ? current : 0;
        layout.Controls.Add(list);
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Width = 420, Margin = new Padding(0, 10, 0, 0) };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
        var ok = new Button { Text = "Record", DialogResult = DialogResult.OK, AutoSize = true };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);
        layout.Controls.Add(buttons);
        form.Controls.Add(layout);
        form.AcceptButton = ok;
        form.CancelButton = cancel;
        list.DoubleClick += (_, _) => { form.DialogResult = DialogResult.OK; form.Close(); };
        _theme.Apply(form);
        return form.ShowDialog(this) == DialogResult.OK && list.SelectedIndex >= 0 ? channels[list.SelectedIndex] : null;
    }

    private void StopRecording()
    {
        if (!_recorder.IsRecording)
        {
            return;
        }
        _recorder.Stop();
        _recordItem.Text = "Record what PagerView hears";
        _recordItem.Checked = false;
        _statusText.Text = $"Saved {_recorder.Length:mm\\:ss} of audio to {_recorder.Path}";
    }

    private void StopAudio()
    {
        StopRecording();
        _audio.Stop();
        StopSdr();
        _running = false;
        _startButton.Text = "Start";
        UpdateStartButtonColour();
        _startItem.Text = "Start listening";
        BuildInputMenu();
        _level.Value = 0;
        _level.Caption = null;
        UpdateSyncLabel();
        _statusText.Text = "Stopped";
    }

    private void UpdateSyncLabel()
    {
        DecoderHub? hub = _hub;
        if (_running && _engine != null)
        {
            _syncLabel.Text = RadioSynced ? "Sync" : !AllRadioChannels.Any() ? "No channel" : "Searching";
            _syncLabel.BackColor = RadioSynced ? _theme.SyncBack : _theme.StatusBack;
        }
        else if (!_running || hub == null)
        {
            _syncLabel.Text = "Stopped";
            _syncLabel.BackColor = _theme.StatusBack;
        }
        else if (hub.Synced)
        {
            _syncLabel.Text = "Sync";
            _syncLabel.BackColor = _theme.SyncBack;
        }
        else if (hub.InputLevel < 0.01)
        {
            _syncLabel.Text = "No audio";
            _syncLabel.BackColor = _theme.WarnBack;
        }
        else
        {
            _syncLabel.Text = "Searching";
            _syncLabel.BackColor = _theme.StatusBack;
        }
        _syncLabel.ForeColor = !_theme.IsDark && _syncLabel.BackColor == _theme.SyncBack ? Color.White : _theme.Text;
        // Windows 95 theme: a sunken status panel; Vista: a thin frame.
        _syncLabel.BorderStyle = _theme.IsClassic ? BorderStyle.Fixed3D : _theme.IsVista ? BorderStyle.FixedSingle : BorderStyle.None;
    }

    private void OnAudioStopped(string reason)
    {
        if (_running)
        {
            StopAudio();
            if (reason.Length > 0)
            {
                _statusText.Text = "Input stopped: " + reason;
            }
        }
    }

    private DecoderHub CreateHub(int rate)
    {
        var hub = new DecoderHub(rate) { DecodePocsag = _settings.DecodePocsag };
        hub.MessageDecoded += m => _incoming.Enqueue(m);
        return hub;
    }

    // Runs on the audio thread.
    private void OnSamples(float[] samples, int count)
    {
        _scope.FromSdr = false;
        _scope.Push(samples.AsSpan(0, count));
        _recorder.Write(samples.AsSpan(0, count));
        lock (_hubLock)
        {
            _hub?.Process(samples.AsSpan(0, count));
        }
    }

    private async Task DecodeFileAsync()
    {
        using var dialog = new OpenFileDialog { Filter = "WAV recordings (*.wav)|*.wav|All files (*.*)|*.*", Title = "Decode a recording of SDR# audio" };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }
        _startButton.Enabled = false;
        _statusText.Text = "Decoding " + Path.GetFileName(dialog.FileName) + "...";
        try
        {
            int frames = await Task.Run(() =>
            {
                float[] samples = WavFile.Read(dialog.FileName, out int rate);
                var hub = CreateHub(rate);
                hub.Process(samples);
                hub.Flush();
                return hub.FramesDecoded;
            });
            _statusText.Text = $"Decoded {Path.GetFileName(dialog.FileName)}: {frames} FLEX frames found";
        }
        catch (Exception ex)
        {
            _statusText.Text = "Could not decode the file: " + ex.Message;
        }
        finally
        {
                _startButton.Enabled = true;
        }
    }

    // Title bar status, e.g. "PagerView 0.7.3 - Decoding 3 of 4 channels - 58 pages - Recording".
    private string _lastTitle = "";
    private string _lastRejected = "";
    private DateTime _lastRejectedAt;

    // The title bar shows the last page that was hidden (ignore rule or unreadable) for a few seconds.
    // Same wording as PDW's title bar ("Rejected Message : capcode text").
    private void NoteRejected(string what, PagerMessage m)
    {
        string t = DisplayText(m.Text).Trim();
        _lastRejected = $"{what} : {m.CapcodeText} " + (t.Length > 60 ? t.Substring(0, 60) + "..." : t);
        _lastRejectedAt = DateTime.Now;
    }

    // Favorites > Favorites report: every favorite page in a date range on one readable page in the browser.
    private void MakeFavoritesReport()
    {
        using var form = new FavoritesReportForm(_settings.ReportRange, _settings.ReportGrouped, _logToFile.Checked);
        _theme.Apply(form);
        if (form.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }
        _settings.ReportRange = form.RangeIndex;
        _settings.ReportGrouped = form.Grouped;
        _settings.Save();
        try
        {
            Cursor = Cursors.WaitCursor;
            List<FavoritesReport.Item> items = FavoritesReport.Collect(_log.Folder, form.From, form.To, _filters, _settings.UseIgnoreRules, SamePageWindow);
            string html = FavoritesReport.Html(items, form.RangeName, form.From, form.To, form.Grouped, dark: true, ReportFreqName);
            string folder = Path.Combine(_log.Folder, "reports");
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, $"favorites-{DateTime.Now:yyyy-MM-dd-HHmmss}.html");
            File.WriteAllText(path, html, System.Text.Encoding.UTF8);
            Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
            _statusText.Text = $"Favorites report: {items.Count} page(s), saved in {folder}";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Could not make the report:\n" + ex.Message, Text);
        }
        finally
        {
            Cursor = Cursors.Default;
        }
    }

    private string ReportFreqName(double hz)
    {
        string mhz = (hz / 1e6).ToString("0.0000");
        SavedFrequency? saved = _settings.SavedFrequencies.FirstOrDefault(f => Math.Abs(f.Hz - hz) < 1000 && !string.IsNullOrWhiteSpace(f.Name));
        return saved != null ? $"{saved.Name} ({mhz})" : mhz;
    }

    // Frequency column: MHz, or the saved-frequency name (falls back to MHz when it has no name).
    private string FreqCell(double hz)
    {
        if (hz <= 0)
        {
            return "";
        }
        if (_showFreqName.Checked)
        {
            SavedFrequency? saved = _settings.SavedFrequencies.FirstOrDefault(f => Math.Abs(f.Hz - hz) < 1000 && !string.IsNullOrWhiteSpace(f.Name));
            if (saved != null)
            {
                return saved.Name;
            }
        }
        return (hz / 1e6).ToString("0.0000");
    }

    // Widens (never narrows) a short column so names like "American Messaging" and "420012345 +3" are not cut off.
    private static void FitColumn(DataGridView grid, int col, string text)
    {
        DataGridViewColumn c = grid.Columns[col];
        if (string.IsNullOrEmpty(text) || !c.Visible || c.AutoSizeMode == DataGridViewAutoSizeColumnMode.Fill)
        {
            return;
        }
        Font font = grid.DefaultCellStyle.Font ?? grid.Font;
        int need = TextRenderer.MeasureText(text, font).Width + 14;
        if (need > c.Width && need < 400)
        {
            c.Width = need;
        }
    }

    private void RefreshFreqCells()
    {
        foreach (DataGridView grid in new[] { _grid, _favGrid })
        {
            grid.Columns[ColFreq].HeaderText = _showFreqName.Checked ? "Frequency" : "MHz";
            if (_showFreqName.Checked && grid.Columns[ColFreq].Width < 140)
            {
                grid.Columns[ColFreq].Width = 140;
            }
            foreach (DataGridViewRow row in grid.Rows)
            {
                if (row.Tag is PagerMessage m)
                {
                    row.Cells[ColFreq].Value = FreqCell(m.FrequencyHz);
                    FitColumn(grid, ColFreq, (string)row.Cells[ColFreq].Value);
                }
            }
        }
    }

    private string ChannelName(double hz)
    {
        SavedFrequency? saved = _settings.SavedFrequencies.FirstOrDefault(f => Math.Abs(f.Hz - hz) < 1000 && !string.IsNullOrWhiteSpace(f.Name));
        return saved != null ? saved.Name : $"{hz / 1e6:0.0000} MHz";
    }

    private void UpdateTitle()
    {
        string state;
        if (!_running)
        {
            state = "Stopped";
        }
        else if (_engine != null)
        {
            var all = AllRadioChannels.ToList();
            int total = all.Count;
            int synced = all.Count(c => c.Synced);
            // Channels that are decoding right now, by their saved name (e.g. "Hospital paging") or else their frequency.
            var active = all.Where(c => c.Synced).Select(c => ChannelName(c.FrequencyHz)).ToList();
            string names = active.Count <= 3 ? string.Join(", ", active) : string.Join(", ", active.Take(3)) + $" +{active.Count - 3}";
            state = total == 0 ? "Listening, no channel set"
                : synced == 0 ? (total == 1 ? $"Searching {ChannelName(all[0].FrequencyHz)}" : $"Searching {total} channels")
                : total == 1 ? $"Decoding {names}"
                : $"Decoding {synced} of {total} channels: {names}";
        }
        else
        {
            state = _hub?.Synced == true ? "Decoding sound card" : "Listening to sound card";
        }
        if (_running && _settings.ScanAll && _radios.Count > 0)
        {
            var scan = _radios.SelectMany(r => r.Engine.ScanChannels).ToList();
            int live = scan.Count(c => c.Synced);
            state += $" - Everything: {scan.Count} more channels" + (live > 0 ? $", {live} decoding" : "");
        }
        string title = $"PagerView {Branding.FullVersion} - {state} - {_shownCount + _favoriteCount} pages";
        if (_recorder.IsRecording)
        {
            title += " - Recording";
        }
        if (!_settings.UseIgnoreRules)
        {
            title += " - Ignore rules off";
        }
        if (_lastRejected.Length > 0 && (DateTime.Now - _lastRejectedAt).TotalSeconds < 8)
        {
            title += " - " + _lastRejected;
        }
        if (title != _lastTitle)
        {
            _lastTitle = title;
            Text = title;
        }
    }

    private void OnTimer()
    {
        UpdateTitle();
        UpdateWebView();
        _channelsButtonRefresh?.Invoke();
        CheckDongleStalls();
        CheckOverload();
        CheckQuiet();
        CheckCarrierQuiet();
        _stats?.Roll(DateTime.Now);
        bool added = false;
        // Only follow new pages in a list you are looking at the newest end of: if you scrolled
        // away (reading back through favorites), that list keeps your place.
        bool mainAtNewest = AtNewest(_grid), favAtNewest = AtNewest(_favGrid);
        while (_incoming.TryDequeue(out PagerMessage? m))
        {
            QuietPageArrived();
            CarrierPageArrived(m.FrequencyHz);
            // A late continuation of a page that was already shown incomplete: replace that row and judge
            // the rules again on the whole text instead of adding a separate "[...]" page (MrBungle, 2026-12-27).
            if (m.PageId > 0 && m.IsUpdate && ApplyFragmentUpdate(m))
            {
                added = true;
                continue;
            }
            // Seen before repeat-dropping, so a page on a steady timer is recognised even when its copies are dropped.
            bool housekeeping = _housekeeping.IsTimedRepeat(m) || Housekeeping.LooksLikeTest(m.Text);
            string? hidden = null;
            FilterResult result = _filters.Evaluate(m, _settings.UseIgnoreRules);
            if (result.Rejected && !_settings.UseIgnoreRules)
            {
                result = FilterResult.None;
            }
            bool repeat = false;
            if (_dropDuplicates.Checked)
            {
                repeat = IsRepeat(m, out PagerMessage? recentCopy, out int recentIndex);
                if (repeat && recentCopy != null && m.PageId > 0 && !m.IsPreview && IsCleaner(m, recentCopy))
                {
                    if (TryReplaceRepeat(m, recentCopy, recentIndex))
                    {
                        continue;
                    }
                    // The earlier copy was hidden, so there is no row to replace: let the cleaner copy
                    // go through the normal filters as a new page.
                    _recent[recentIndex] = m;
                    repeat = false;
                }
            }
            if (repeat)
            {
                _duplicateCount++;
                hidden = "repeat";
                NoteRejected("Blocked Duplicate Message", m);
            }
            else
            {
                if (result.Rejected || result.Favorite)
                {
                    _filtersDirty = true;
                }
                if (result.Rejected)
                {
                    _ignoredCount++;
                    NoteRejected("Rejected Message", m);
                    FilterRule rule = result.RejectRule!;
                    hidden = rule.Kind == FilterKind.Text ? $"ignore rule text \"{rule.Text}\"" : $"ignore rule capcode {rule.Capcode}";
                }
                else if (!result.Favorite && _hideTests.Checked && housekeeping)
                {
                    _testCount++;
                    hidden = "test/keep-alive";
                }
                // A favorite is always shown; anything else that is not readable text is dropped when asked.
                else if (!result.Favorite && _hideUnreadable.Checked && (m.Type == PageType.Binary || Readability.LooksUnreadable(m.Text)))
                {
                    _unreadableCount++;
                    NoteRejected("Unreadable Message", m);
                    hidden = "unreadable";
                }
            }
            WriteDiag(m, hidden ?? (Passes(new Entry(m, null, null)) ? "shown" : m.HasErrors && _hideErrors.Checked ? "damaged" : "tone"));
            Stats.Add(m, hidden, result.Favorite);
            if (hidden != null && !_showHidden.Checked)
            {
                continue;
            }
            var entry = new Entry(m, hidden == null ? result.FavoriteRule : null, hidden);
            if (hidden == null && _groupSame.Checked && FindSamePage(entry) is Entry group)
            {
                // The same page to another pager: one row with "+N" instead of a new row (like PDW's message-only duplicate check).
                if (group.Message.HasErrors && !m.HasErrors)
                {
                    // Show the clean copy instead of the damaged one; the damaged one's capcode joins the "+N" list.
                    var better = new Entry(m, group.Favorite, null);
                    better.Others.Add(group.Message.CapcodeText);
                    better.Others.AddRange(group.Others);
                    _all[_all.IndexOf(group)] = better;
                    RebuildGrid();
                }
                else
                {
                    group.Others.Add(m.CapcodeText);
                    UpdateCapcodeCell(group);
                }
                if (_logToFile.Checked)
                {
                    _log.Write(m, result.Label);
                }
                continue;
            }
            _all.Add(entry);
            if (_logToFile.Checked && hidden == null)
            {
                _log.Write(m, result.Label);
            }
            // Only email what the Favorites window would show: a damaged page that "Hide damaged pages" keeps off the
            // screen isn't emailed either (MrBungle, 2026-12-26: garbled Google Voice pages were arriving by email).
            if (hidden == null && result.FavoriteRule is FilterRule notifyRule && notifyRule.Notify && Passes(entry))
            {
                if (_alerts == null)
                {
                    PagerView.Alerts.EmailAlerts.LogFolder = _log.Folder;
                    _alerts = new PagerView.Alerts.EmailAlerts(() => _settings.Email);
                }
                _alerts.Notify(m, notifyRule, m.FrequencyHz > 0 ? ReportFreqName(m.FrequencyHz) : "");
            }
            if (Passes(entry))
            {
                // Only chime when the favorite is actually going to be shown. Display filters such as
                // "Hide damaged pages" or "Hide tone" can otherwise swallow it after the rule matched.
                if (entry.InFavPane && _settings.BeepOnFavorite)
                {
                    PlayFavoriteSound();
                }
                AddRow(entry);
                added = true;
            }
        }
        if (_all.Count > MaxRows * 2)
        {
            _all.RemoveRange(0, _all.Count - MaxRows);
            RebuildGrid();
        }
        if (added && _autoScroll.Checked)
        {
            if (mainAtNewest)
            {
                ScrollToNewest(_grid);
            }
            if (favAtNewest)
            {
                ScrollToNewest(_favGrid);
            }
        }

        DecoderHub? hub = _hub;
        RadioTick();
        LogFrameDiagnostics();
        if (_running && _engine != null)
        {
            UpdateSyncLabel();
        }
        else if (_running && hub != null)
        {
            _level.Value = (float)hub.InputLevel;
            UpdateSyncLabel();
        }
        if (_scope.Visible)
        {
            _scope.Refresh();
        }
        _favTitle.Text = $"  Favorites ({_favoriteCount})";
        if (_recorder.IsRecording)
        {
            _statusText.Text = $"Recording {_recorder.Length:mm\\:ss} to {_recorder.Path}";
        }
        string logNote = _log.LastError != null ? "   Log error: " + _log.LastError : "";
        if (_alerts?.LastStatus is string alert)
        {
            logNote += "   " + alert;
        }
        // Shorter status bar (0.10.9, MrBungle 2026-12-19): the hidden kinds are one number, the breakdown is in the tooltip.
        int hiddenTotal = _unreadableCount + _testCount + _duplicateCount;
        _countText.Text = $"{_shownCount} shown, {_favoriteCount} favorites, {(_settings.UseIgnoreRules ? $"{_ignoredCount} ignored" : "IGNORE RULES OFF")}, {hiddenTotal} hidden{logNote}";
        _countText.ToolTipText = $"{_unreadableCount} unreadable, {_testCount} test/keep-alive, {_duplicateCount} repeats dropped";
    }

    // Saves a picture of the PagerView window to the desktop, like SDRTrunk's screenshot button.
    private ScreenshotKey? _screenshotKey;

    private void TakeScreenshot()
    {
        try
        {
            // Let the menu close before taking the picture.
            Application.DoEvents();
            Rectangle r = WindowState == FormWindowState.Maximized ? Screen.FromControl(this).WorkingArea : Bounds;
            // A dialog or message box in front is part of the picture, even where it hangs outside the main window.
            IntPtr front = ScreenshotKey.GetForegroundWindow();
            if (front != Handle && ScreenshotKey.IsOurs(front) && ScreenshotKey.GetWindowRect(front, out ScreenshotKey.Rect fr))
            {
                r = Rectangle.Union(r, Rectangle.FromLTRB(fr.Left, fr.Top, fr.Right, fr.Bottom));
                r.Intersect(SystemInformation.VirtualScreen);
            }
            using var bmp = new Bitmap(r.Width, r.Height);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.CopyFromScreen(r.Location, Point.Empty, r.Size);
            }
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string path = Path.Combine(desktop, $"PagerView-{DateTime.Now:yyyy-MM-dd-HHmmss}.png");
            bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            _statusText.Text = "Screenshot saved: " + path;
        }
        catch (Exception ex)
        {
            _statusText.Text = "Could not save the screenshot: " + ex.Message;
        }
    }

    private string? _diagPath;

    // Every page the decoder hands over, with what the list did with it. Small text file for troubleshooting.
    private void WriteDiag(PagerMessage m, string fate)
    {
        if (_diagPath == null)
        {
            return;
        }
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_diagPath)!);
            File.AppendAllText(_diagPath, string.Join('\t', m.Time.ToString("HH:mm:ss"), (m.FrequencyHz / 1e6).ToString("0.0000"), m.CapcodeText, m.Type, m.Detail, m.HasErrors ? "ERR" : "", fate, m.Text.Replace('\t', ' ')) + "\r\n");
        }
        catch (Exception)
        {
            _diagPath = null;
        }
    }


    private Entry? FindSamePage(Entry e) => FindSamePage(e, _all);

    private Entry? FindSamePage(Entry e, List<Entry> list)
    {
        PagerMessage m = e.Message;
        string text = m.Text.Trim();
        if (text.Length < 6 || m.Type == PageType.Tone)
        {
            return null;
        }
        for (int i = list.Count - 1, n = 0; i >= 0 && n < 300; i--, n++)
        {
            Entry g = list[i];
            if (m.Time - g.Message.Time > SamePageWindow)
            {
                break;
            }
            if (g.Hidden == null && g.InFavPane == e.InFavPane && g.Message.Capcode != m.Capcode
                && !g.Others.Contains(m.CapcodeText) && PageTidy.SamePage(g.Message.Text, text))
            {
                return g;
            }
        }
        return null;
    }

    private void UpdateCapcodeCell(Entry g)
    {
        DataGridView grid = g.InFavPane ? _favGrid : _grid;
        foreach (DataGridViewRow row in grid.Rows)
        {
            if (ReferenceEquals(row.Tag, g.Message))
            {
                row.Cells[ColCapcode].Value = g.CapcodeCell;
                row.Cells[ColCapcode].ToolTipText = string.Join("\n", new[] { g.Message.CapcodeText }.Concat(g.Others));
                FitColumn(grid, ColCapcode, g.CapcodeCell);
                break;
            }
        }
    }

    // The same page to the same pager again within the window (paging systems resend), even with a few
    // garbled characters. When it matches, previous/previousIndex identify the copy that was kept.
    private bool IsRepeat(PagerMessage m, out PagerMessage? previous, out int previousIndex)
    {
        TimeSpan window = SamePageWindow;
        _recent.RemoveAll(r => m.Time - r.Time > window);
        previous = null;
        previousIndex = -1;
        for (int i = _recent.Count - 1; i >= 0; i--)
        {
            if (_recent[i].Capcode == m.Capcode && PageTidy.SamePage(_recent[i].Text, m.Text))
            {
                previous = _recent[i];
                previousIndex = i;
                return true;
            }
        }
        if (m.Text.Trim().Length > 0)
        {
            _recent.Add(m);
        }
        if (_recent.Count > 3000)
        {
            _recent.RemoveRange(0, _recent.Count - 3000);
        }
        return false;
    }

    private bool Passes(Entry e)
    {
        PagerMessage m = e.Message;
        if (e.Hidden != null && !_showHidden.Checked)
        {
            return false;
        }
        if (_hideTone.Checked && m.Type == PageType.Tone)
        {
            return false;
        }
        // Favorites are always shown, numeric or not.
        if (_hideNumeric.Checked && m.Type == PageType.Numeric && e.Favorite == null)
        {
            return false;
        }
        if (_hideErrors.Checked && m.HasErrors)
        {
            return false;
        }
        return true;
    }

    // Favorites go to the lower pane, everything else to the upper one.
    // Line breaks inside a page are shown as " | " so a page stays on one line of the list.
    private static string DisplayText(string text)
    {
        return text.Replace("<CR><LF>", "<LF>").Replace("<LF>", " | ").Replace("<CR>", " | ");
    }

    // One page as a grid row, styled, not yet in the grid. Used by AddRow and by RebuildGrid's batch add.
    private DataGridViewRow BuildRow(Entry e, DataGridView grid, out object[] cells)
    {
        PagerMessage m = e.Message;
        // The favorites pane shows the tidied message (no links, footers or HTML), like the page window and
        // favorites report; the top list and the logs keep the raw page (MrBungle, 2026-12-23).
        string text = DisplayText(grid == _favGrid ? PageTidy.Apply(m.Text) : m.Text);
        if (m.HasErrors)
        {
            text += "  [damaged]";
        }
        if (e.Hidden != null)
        {
            text = $"[hidden: {e.Hidden}]  {text}";
        }
        cells = new object[] { m.Time.ToString("yyyy-MM-dd HH:mm:ss"), FreqCell(m.FrequencyHz), e.CapcodeCell, TypeName(m.Type), LabelFor(e), text };
        var row = new DataGridViewRow();
        row.CreateCells(grid, cells);
        row.Height = grid.RowTemplate.Height;
        row.Tag = m;
        if (e.Hidden != null)
        {
            row.DefaultCellStyle.ForeColor = _theme.DimText;
            row.DefaultCellStyle.Font = _italicFont ??= new Font(MessageFont(), FontStyle.Italic);
        }
        else if (m.HasErrors)
        {
            row.DefaultCellStyle.BackColor = _theme.DamagedBack;
        }
        else if (m.Type == PageType.Numeric)
        {
            row.DefaultCellStyle.ForeColor = _theme.NumericText;
        }
        else if (m.Type == PageType.Tone)
        {
            row.DefaultCellStyle.ForeColor = _theme.ToneText;
        }
        if (e.Favorite != null && _settings.UseRuleColours)
        {
            // PDW-style label colour: shown on the whole favorite row so it is visible without the Label column.
            Color c = _theme.LabelColour(e.Favorite.ColourIndex);
            if (c != Color.Empty)
            {
                row.DefaultCellStyle.ForeColor = c;
            }
        }
        return row;
    }

    private void AddRow(Entry e)
    {
        DataGridView grid = e.InFavPane ? _favGrid : _grid;
        DataGridViewRow row = BuildRow(e, grid, out object[] cells);
        if (_newestFirst.Checked)
        {
            // Inserting at the top pushes everything down one row: keep the rows you're reading still.
            int first = grid.Rows.Count > 0 ? grid.FirstDisplayedScrollingRowIndex : -1;
            grid.Rows.Insert(0, row);
            if (first > 0)
            {
                try
                {
                    grid.FirstDisplayedScrollingRowIndex = first + 1;
                }
                catch (InvalidOperationException)
                {
                }
            }
        }
        else
        {
            grid.Rows.Add(row);
        }
        FitColumn(grid, ColFreq, (string)cells[ColFreq]);
        FitColumn(grid, ColCapcode, (string)cells[ColCapcode]);
        if (e.InFavPane)
        {
            _favoriteCount++;
        }
        else
        {
            _shownCount++;
        }
        if (grid.Rows.Count > MaxRows)
        {
            grid.Rows.RemoveAt(_newestFirst.Checked ? grid.Rows.Count - 1 : 0);
            if (grid == _grid)
            {
                _shownCount--;
            }
            else
            {
                _favoriteCount--;
            }
        }
    }

    // Scrolling fails while the grid has no room to show rows (for example when minimized); that is harmless.
    private void ScrollToNewest(DataGridView grid)
    {
        if (!_newestFirst.Checked)
        {
            ScrollToEnd(grid);
        }
        else if (grid.Rows.Count > 0)
        {
            try
            {
                grid.FirstDisplayedScrollingRowIndex = 0;
            }
            catch (InvalidOperationException)
            {
            }
        }
    }

    public static void ScrollToEnd(DataGridView grid)
    {
        if (grid.Rows.Count == 0)
        {
            return;
        }
        try
        {
            grid.FirstDisplayedScrollingRowIndex = grid.Rows.Count - 1;
        }
        catch (InvalidOperationException)
        {
        }
    }

    private static string TypeName(PageType t)
    {
        return t switch
        {
            PageType.Alpha => "Alpha",
            PageType.Numeric => "Numeric",
            PageType.Tone => "Tone",
            PageType.Binary => "Binary",
            _ => "Other"
        };
    }

    // True when the list shows its newest page (top row, or bottom row with oldest-first order).
    private bool AtNewest(DataGridView grid)
    {
        if (grid.Rows.Count == 0)
        {
            return true;
        }
        int first = grid.FirstDisplayedScrollingRowIndex;
        if (_newestFirst.Checked)
        {
            return first <= 0;
        }
        int visible = grid.DisplayedRowCount(false);
        return first < 0 || first + visible >= grid.Rows.Count - 1;
    }

    private void RebuildGrid()
    {
        // Remember where each list was, so a rebuild (new clean copy of a page, a setting change)
        // doesn't throw you back to the top while you're reading.
        bool mainAtNewest = AtNewest(_grid), favAtNewest = AtNewest(_favGrid);
        object? mainAnchor = FirstShownTag(_grid), favAnchor = FirstShownTag(_favGrid);
        _grid.SuspendLayout();
        _favGrid.SuspendLayout();
        _grid.Rows.Clear();
        _favGrid.Rows.Clear();
        _shownCount = 0;
        _favoriteCount = 0;
        _theme.ApplyGrid(_grid);
        _theme.ApplyGrid(_favGrid);
        // 0.10.8: build all rows first and add them in one go. Adding thousands one at a time (each one
        // inserted at the top, and each one measured for column width) froze the window for seconds whenever
        // the lists were rebuilt, e.g. after closing a settings or rules window (MrBungle, 2026-12-13).
        var mainRows = new List<DataGridViewRow>();
        var favRows = new List<DataGridViewRow>();
        string longFreq = "", longCap = "", longFavFreq = "", longFavCap = "";
        int start = Math.Max(0, _all.Count - MaxRows);
        for (int i = start; i < _all.Count; i++)
        {
            Entry e = _all[i];
            if (!Passes(e))
            {
                continue;
            }
            DataGridView grid = e.InFavPane ? _favGrid : _grid;
            DataGridViewRow row = BuildRow(e, grid, out object[] cells);
            string f = (string)cells[ColFreq], c = (string)cells[ColCapcode];
            if (e.InFavPane)
            {
                favRows.Add(row);
                if (f.Length > longFavFreq.Length) longFavFreq = f;
                if (c.Length > longFavCap.Length) longFavCap = c;
            }
            else
            {
                mainRows.Add(row);
                if (f.Length > longFreq.Length) longFreq = f;
                if (c.Length > longCap.Length) longCap = c;
            }
        }
        foreach (List<DataGridViewRow> rows in new[] { mainRows, favRows })
        {
            if (rows.Count > MaxRows)
            {
                rows.RemoveRange(0, rows.Count - MaxRows);
            }
            if (_newestFirst.Checked)
            {
                rows.Reverse();
            }
        }
        _grid.Rows.AddRange(mainRows.ToArray());
        _favGrid.Rows.AddRange(favRows.ToArray());
        _shownCount = mainRows.Count;
        _favoriteCount = favRows.Count;
        FitColumn(_grid, ColFreq, longFreq);
        FitColumn(_grid, ColCapcode, longCap);
        FitColumn(_favGrid, ColFreq, longFavFreq);
        FitColumn(_favGrid, ColCapcode, longFavCap);
        _grid.ResumeLayout();
        _favGrid.ResumeLayout();
        Restore(_grid, mainAtNewest, mainAnchor);
        Restore(_favGrid, favAtNewest, favAnchor);
    }

    private static object? FirstShownTag(DataGridView grid)
    {
        int first = grid.Rows.Count > 0 ? grid.FirstDisplayedScrollingRowIndex : -1;
        return first >= 0 && first < grid.Rows.Count ? grid.Rows[first].Tag : null;
    }

    private void Restore(DataGridView grid, bool wasAtNewest, object? anchor)
    {
        if (wasAtNewest || anchor == null)
        {
            if (_autoScroll.Checked || anchor == null)
            {
                ScrollToNewest(grid);
            }
            return;
        }
        foreach (DataGridViewRow row in grid.Rows)
        {
            if (ReferenceEquals(row.Tag, anchor))
            {
                try
                {
                    grid.FirstDisplayedScrollingRowIndex = row.Index;
                }
                catch (InvalidOperationException)
                {
                }
                return;
            }
        }
    }

    // At start: put the last 12 hours of logged pages back in both lists (not the ones you cleared),
    // so a restart doesn't empty the window. Reads the page log, so it needs View... File > Save to log.
    private async void RestoreRecentPages()
    {
        if (!_settings.RestorePages || !_logToFile.Checked)
        {
            return;
        }
        try
        {
            DateTime now = DateTime.Now;
            string folder = _log.Folder;
            bool useIgnore = _settings.UseIgnoreRules;
            FilterSet rules = _filters;
            DateTime? favCleared = _settings.FavoritesClearedAt, msgCleared = _settings.MessagesClearedAt;
            var deleted = _settings.DeletedPages.ToHashSet();
            bool Important(PagerMessage page)
            {
                FilterResult r = rules.Evaluate(page, useIgnore, countHit: false);
                return r.FavoriteRule != null || r.RejectRule != null;
            }
            // Reading and rule-matching a day of pages can take a moment: do it off the UI thread.
            List<Entry> found = await Task.Run(() =>
            {
                List<PagerMessage> pages = MessageLog.Read(folder, now.AddHours(-12), now, Important);
                if (pages.Count > MaxRows)
                {
                    pages = pages.GetRange(pages.Count - MaxRows, MaxRows);
                }
                var list = new List<Entry>();
                foreach (PagerMessage m in pages)
                {
                    FilterResult result = rules.Evaluate(m, useIgnore, countHit: false);
                    if (result.Rejected)
                    {
                        continue;
                    }
                    var entry = new Entry(m, result.FavoriteRule, null);
                    DateTime? cleared = entry.InFavPane ? favCleared : msgCleared;
                    if ((cleared is not DateTime c || m.Time > c) && !deleted.Contains(DeletedKey(m)))
                    {
                        list.Add(entry);
                    }
                }
                return list;
            });
            var restored = new List<Entry>();
            foreach (Entry entry in found)
            {
                if (_groupSame.Checked && FindSamePage(entry, restored) is Entry group)
                {
                    if (!group.Others.Contains(entry.Message.CapcodeText))
                    {
                        group.Others.Add(entry.Message.CapcodeText);
                    }
                    continue;
                }
                restored.Add(entry);
            }
            if (restored.Count > 0)
            {
                // Pages decoded since start-up stay after the restored ones.
                _all.InsertRange(0, restored);
                RebuildGrid();
                _statusText.Text = $"Brought back {restored.Count} page(s) from the last 12 hours (from the log).";
            }
        }
        catch (Exception)
        {
            // A damaged or locked log only means an empty window, as before.
        }
    }

    private void ClearList(bool favorites)
    {
        // Remember when, so a restart doesn't bring the cleared pages back from the log.
        if (favorites)
        {
            _settings.FavoritesClearedAt = DateTime.Now;
        }
        else
        {
            _settings.MessagesClearedAt = DateTime.Now;
        }
        _settings.Save();
        _all.RemoveAll(e => e.InFavPane == favorites);
        RebuildGrid();
    }

    private void ClearMessages()
    {
        _settings.MessagesClearedAt = _settings.FavoritesClearedAt = DateTime.Now;
        _settings.Save();
        _all.Clear();
        _recent.Clear();
        _duplicateCount = 0;
        _ignoredCount = 0;
        _unreadableCount = 0;
        _testCount = 0;
        RebuildGrid();
    }

    // Removes the highlighted rows from the list and highlights the next one, so Del can be pressed again.
    private void DeleteSelected(DataGridView grid)
    {
        var gone = grid.SelectedRows.Cast<DataGridViewRow>().Select(r => r.Tag).OfType<PagerMessage>().ToHashSet();
        if (gone.Count == 0)
        {
            return;
        }
        int at = grid.SelectedRows.Cast<DataGridViewRow>().Min(r => r.Index);
        _all.RemoveAll(e => gone.Contains(e.Message));
        // Remember them for 13 hours so a restart doesn't bring them back from the log.
        DateTime keep = DateTime.Now.AddHours(-13);
        _settings.DeletedPages.RemoveAll(k => !DateTime.TryParse(k.Split('|')[0], CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime t) || t < keep);
        _settings.DeletedPages.AddRange(gone.Select(DeletedKey));
        _settings.Save();
        RebuildGrid();
        if (grid.Rows.Count > 0)
        {
            int next = Math.Min(at, grid.Rows.Count - 1);
            grid.ClearSelection();
            grid.Rows[next].Selected = true;
            grid.CurrentCell = grid.Rows[next].Cells.Cast<DataGridViewCell>().FirstOrDefault(c => c.Visible);
        }
    }

    private static string DeletedKey(PagerMessage m) =>
        m.Time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "|" + m.CapcodeText;

    private static PagerMessage? SelectedMessage(DataGridView grid)
    {
        return grid.SelectedRows.Count > 0 ? grid.SelectedRows[0].Tag as PagerMessage : null;
    }

    private static void CopySelected(DataGridView grid, Func<PagerMessage, string> pick)
    {
        var sb = new StringBuilder();
        foreach (DataGridViewRow row in grid.SelectedRows.Cast<DataGridViewRow>().OrderBy(r => r.Index))
        {
            if (row.Tag is PagerMessage m)
            {
                sb.AppendLine(pick(m));
            }
        }
        if (sb.Length > 0)
        {
            Clipboard.SetText(sb.ToString().TrimEnd());
        }
    }

    private static string FormatLine(PagerMessage m)
    {
        return $"{m.Time:yyyy-MM-dd HH:mm:ss}\t{m.CapcodeText}\t{m.Type}\t{m.Text}";
    }

    private PagerView.Alerts.EmailAlerts? _alerts;
    private PageStats? _stats;
    private StatisticsForm? _statsForm;

    private void EditEmailAlerts()
    {
        PagerView.Alerts.EmailAlerts.LogFolder = _log.Folder;
        using var form = new EmailForm(_settings.Email);
        _theme.Apply(form);
        if (form.ShowDialog(this) == DialogResult.OK)
        {
            _settings.Email = form.Result;
            _settings.Save();
            _statusText.Text = _settings.Email.Enabled ? "Email alerts on (for rules with the Email box ticked)" : "Email alerts off";
        }
    }

    private const string DisambiguationWav = @"C:\Windows\Media\Speech Disambiguation.wav";
    private System.Media.SoundPlayer? _favPlayer;

    private void SetFavoriteSound(string path)
    {
        _settings.FavoriteSound = path;
        _settings.Save();
        _favPlayer?.Dispose();
        _favPlayer = null;
        PlayFavoriteSound();
    }

    // The chosen .wav, or the Windows exclamation sound when there is none (not every Windows has
    // the speech sounds: some Windows 11 versions dropped them).
    private void PlayFavoriteSound()
    {
        try
        {
            string path = _settings.FavoriteSound;
            if (path.Length > 0 && File.Exists(path))
            {
                _favPlayer ??= new System.Media.SoundPlayer(path);
                _favPlayer.Play();
                return;
            }
        }
        catch (Exception)
        {
            _favPlayer = null;
        }
        System.Media.SystemSounds.Exclamation.Play();
    }

    private void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Could not open " + url + "\n" + ex.Message, Text);
        }
    }

    private void OpenFolder(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo { FileName = folder, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Could not open " + folder + "\n" + ex.Message, Text);
        }
    }

    private void OpenBackupFolder()
    {
        try
        {
            Directory.CreateDirectory(Backup.BackupFolder);
            Process.Start(new ProcessStartInfo { FileName = Backup.BackupFolder, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Could not open " + Backup.BackupFolder + "\n" + ex.Message, Text);
        }
    }

    private void OpenLogFolder()
    {
        try
        {
            Directory.CreateDirectory(_log.Folder);
            Process.Start(new ProcessStartInfo { FileName = _log.Folder, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Could not open " + _log.Folder + "\n" + ex.Message, Text);
        }
    }

    // Created on first use so the stats file is read once; counts every decoded page from then on.
    private PageStats Stats => _stats ??= CreateStats();

    private PageStats CreateStats()
    {
        PageStats stats = PageStats.Load();
        stats.LogFolder = _log.Folder;
        stats.WriteHourlyFile = () => _settings.StatsToFile;
        return stats;
    }

    // View > Statistics... (Ctrl+T): like PDW's statistics window, but stays open and updates live.
    private void ShowStatistics()
    {
        if (_statsForm is { IsDisposed: false })
        {
            _statsForm.Activate();
            return;
        }
        _statsForm = new StatisticsForm(Stats, _theme, _settings, _log.Folder,
            hz => _settings.SavedFrequencies.FirstOrDefault(f => Math.Abs(f.Hz - hz) < 1000 && !string.IsNullOrWhiteSpace(f.Name))?.Name ?? "");
        StatisticsForm stats = _statsForm;
        stats.FccLookup = mhz => ShowFccSearch(mhz, stats);
        _statsForm.Show(this);
    }

    // View > Search history... (Ctrl+H): searches the daily page logs.
    private HistoryForm? _historyForm;

    private void ShowHistory()
    {
        if (_historyForm is { IsDisposed: false })
        {
            _historyForm.Activate();
            return;
        }
        _historyForm = new HistoryForm(_log.Folder, _theme, _settings.SavedFrequencies,
            hz => _settings.SavedFrequencies.FirstOrDefault(f => Math.Abs(f.Hz - hz) < 1000 && !string.IsNullOrWhiteSpace(f.Name))?.Name ?? "",
            _filters, _settings.UseIgnoreRules);
        _historyForm.Show(this);
    }

    private bool _closing;

    private void OnClosing()
    {
        _closing = true;
        SaveSettingsFromControls();
        _stats?.Save();
        if (_filtersDirty)
        {
            SaveFilters();
        }
        if (_settings.AutoBackupOnExit)
        {
            try
            {
                Backup.CreateAuto(_settings.FiltersPath);
            }
            catch (Exception)
            {
                // Never stop PagerView from closing because of a backup.
            }
        }
        _recorder.Dispose();
        _audio.Dispose();
    }
}
