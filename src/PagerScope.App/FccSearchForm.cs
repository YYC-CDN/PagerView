// Produced by MrBungle
// 2026-12-21

using System.Globalization;
using System.Text.RegularExpressions;

namespace PagerScope.App;

// Radio > FCC Search: type a frequency (929.6625, 929.6 for everything starting with it, or 929-932 for a range),
// a callsign (KNKP566) or part of a name or town (Spok, Ogden), and see every paging license that matches:
// who owns it, whether it is still active, and where the transmitter is.
public sealed class FccSearchForm : Form
{
    private readonly AppSettings _settings;
    private readonly Action<double, string> _save;
    private readonly ComboBox _query = new() { Width = 260, DropDownStyle = ComboBoxStyle.DropDown };
    private readonly TextBox _state = new() { Width = 40, CharacterCasing = CharacterCasing.Upper, MaxLength = 2 };
    private readonly TextBox _home = new() { Width = 170 };
    private readonly CheckBox _activeOnly = new() { Text = "Active only", AutoSize = true };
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
    private readonly Label _status = new() { Dock = DockStyle.Bottom, Height = 24, Padding = new Padding(8, 4, 8, 0), UseMnemonic = false };
    private readonly Button _download = new() { AutoSize = true };
    private readonly Button _add = new() { Text = "Add to saved frequencies", AutoSize = true, Enabled = false };
    private readonly ToolTip _tips = new() { AutoPopDelay = 20000, InitialDelay = 300 };
    private CancellationTokenSource? _downloading;
    private List<(FccRecord Rec, double Miles)> _shown = new();

    public FccSearchForm(AppSettings settings, Theme theme, Action<double, string> saveFrequency)
    {
        _settings = settings;
        _save = saveFrequency;
        Text = "FCC Search";
        Icon = Branding.AppIcon;
        StartPosition = FormStartPosition.CenterScreen;
        WindowMemory.Attach(this, "FccSearch");
        Size = new Size(1180, 640);
        MinimumSize = new Size(760, 360);
        Font = new Font("Segoe UI", 9f);

        var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6, 6, 6, 2), WrapContents = true };
        var search = new Button { Text = "Search", AutoSize = true };
        top.Controls.Add(new Label { Text = "Frequency, callsign or name:", AutoSize = true, Padding = new Padding(0, 6, 0, 0) });
        top.Controls.Add(_query);
        top.Controls.Add(search);
        top.Controls.Add(new Label { Text = "State:", AutoSize = true, Padding = new Padding(10, 6, 0, 0) });
        top.Controls.Add(_state);
        top.Controls.Add(new Label { Text = "Distance from (lat, lon):", AutoSize = true, Padding = new Padding(10, 6, 0, 0) });
        top.Controls.Add(_home);
        _activeOnly.Padding = new Padding(10, 4, 0, 0);
        top.Controls.Add(_activeOnly);

        var help = new Label
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            Padding = new Padding(8, 2, 8, 6),
            UseMnemonic = false,
            Text = "Examples: 929.6625 (one frequency), 931.4 (everything starting with it), 929-932 (a range), KNKP566 (a callsign), Spok or Ogden (a name or town). " +
                   "Nationwide licenses often list no transmitter sites, so a busy frequency can still show nothing near you.",
        };

        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(6) };
        var close = new Button { Text = "Close", AutoSize = true, DialogResult = DialogResult.Cancel };
        bottom.Controls.Add(close);
        bottom.Controls.Add(_add);
        bottom.Controls.Add(_download);
        CancelButton = close;
        _tips.SetToolTip(_download,
            "Gets the newest copy of the FCC's license database (data.fcc.gov), which the FCC refreshes every week.\n" +
            "It downloads about 90 MB (paging licenses plus the 929 MHz private paging licenses), keeps only the paging\n" +
            "frequencies (about 10 MB) and deletes the rest. Takes a minute or two. Nothing about you is sent.\n" +
            "Click it again while it runs to stop; the data you had stays as it was.");
        _tips.SetToolTip(_add, "Saves the picked frequency to your Saved frequencies list (double-click a row does the same).");
        _tips.SetToolTip(_activeOnly, "Show only licenses the FCC lists as active. Untick to see expired, cancelled and terminated ones too.");
        _tips.SetToolTip(_home, "Optional: your latitude and longitude, like 41.25, -112.01. Results are then sorted by distance.");
        _tips.SetToolTip(_state, "Two-letter state, like UT. Leave empty for every state.");

        AddColumn("MHz", 80, DataGridViewContentAlignment.MiddleRight);
        AddColumn("Callsign", 80);
        AddColumn("Status", 80);
        AddColumn("Licensee", 230);
        AddColumn("Site", 230);
        AddColumn("State", 46);
        AddColumn("ERP W", 66, DataGridViewContentAlignment.MiddleRight);
        AddColumn("Height ft", 66, DataGridViewContentAlignment.MiddleRight);
        AddColumn("Miles", 60, DataGridViewContentAlignment.MiddleRight);
        AddColumn("Expires", 80);
        AddColumn("Service", 100);

        Controls.Add(_grid);
        Controls.Add(_status);
        Controls.Add(bottom);
        Controls.Add(help);
        Controls.Add(top);
        theme.Apply(this);
        theme.ApplyGrid(_grid);

        foreach (string h in _settings.FccHistory)
        {
            _query.Items.Add(h);
        }
        _state.Text = _settings.FccState;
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
        _add.Click += (_, _) => AddSelected();
        _download.Click += async (_, _) => await DownloadAsync();
        FormClosing += (_, _) =>
        {
            _downloading?.Cancel();
            SaveFilters();
        };
        Shown += (_, _) =>
        {
            _query.Focus();
            UpdateDataStatus();
        };
    }

    private void AddColumn(string header, int width, DataGridViewContentAlignment align = DataGridViewContentAlignment.MiddleLeft)
    {
        var c = new DataGridViewTextBoxColumn { HeaderText = header, Width = width, SortMode = DataGridViewColumnSortMode.Automatic };
        c.DefaultCellStyle.Alignment = align;
        _grid.Columns.Add(c);
    }

    private void UpdateDataStatus()
    {
        DateTime? date = FccData.DataDate;
        _download.Text = date == null ? "Download FCC data" : "Update FCC data";
        if (date == null)
        {
            _status.Text = "No FCC data yet. Click Download FCC data: it fetches about 90 MB from the FCC and keeps a small copy (takes a minute or two).";
        }
        else if (_grid.Rows.Count == 0)
        {
            _status.Text = $"FCC data from {date:MMM d, yyyy}. The FCC updates it every week.";
        }
    }

    private void SaveFilters()
    {
        _settings.FccState = _state.Text.Trim();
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
                r.Licensee,
                string.Join(", ", new[] { r.Address, r.City }.Where(s => s.Length > 0)),
                r.State,
                r.ErpW > 0 ? r.ErpW.ToString("#,0", CultureInfo.InvariantCulture) : "",
                r.HeightM > 0 ? (r.HeightM * 3.28084).ToString("0", CultureInfo.InvariantCulture) : "",
                double.IsNaN(miles) ? "" : miles.ToString(miles < 10 ? "0.0" : "0", CultureInfo.InvariantCulture),
                r.Expires,
                r.ServiceText);
            row.Tag = r;
            rows.Add(row);
        }
        _grid.Rows.AddRange(rows.ToArray());
        _grid.ResumeLayout();
        _grid.ClearSelection();
        _add.Enabled = false;

        string more = _shown.Count > max ? $" (showing the first {max:N0}; add a state or narrow the search)" : "";
        string filters = (activeOnly ? "active only" : "all statuses") + (state.Length > 0 ? ", " + state : "");
        _status.Text = $"{_shown.Count:N0} found for \"{q}\" ({filters}){more}. FCC data from {FccData.DataDate:MMM d, yyyy}."
                       + (haveHome || _home.Text.Trim().Length == 0 ? "" : "  Distance: type it like 41.25, -112.01");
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

    private void AddSelected()
    {
        if (_grid.SelectedRows.Count == 0 || _grid.SelectedRows[0].Tag is not FccRecord r)
        {
            return;
        }
        string suggested = $"{r.Licensee} {r.City} {r.Callsign}".Trim();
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

    private async Task DownloadAsync()
    {
        if (_downloading != null)
        {
            _downloading.Cancel();
            return;
        }
        _downloading = new CancellationTokenSource();
        _download.Text = "Stop download";
        try
        {
            await FccData.UpdateAsync(s =>
            {
                if (IsHandleCreated && !IsDisposed)
                {
                    BeginInvoke(() => _status.Text = s);
                }
            }, _downloading.Token);
            if (!IsDisposed)
            {
                UpdateDataStatus();
                if (_query.Text.Trim().Length > 0)
                {
                    RunSearch(remember: false);
                }
            }
        }
        catch (OperationCanceledException)
        {
            _status.Text = "Download stopped. The FCC data you had before is unchanged.";
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException)
        {
            _status.Text = "Couldn't get the FCC data: " + ex.Message;
        }
        finally
        {
            _downloading.Dispose();
            _downloading = null;
            if (!IsDisposed)
            {
                _download.Text = FccData.HasData ? "Update FCC data" : "Download FCC data";
            }
        }
    }
}
