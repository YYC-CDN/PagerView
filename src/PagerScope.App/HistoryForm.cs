// Produced by MrBungle
// 2026-12-23

using System.Diagnostics;
using System.Globalization;
using System.Text;
using PagerScope.Core;

namespace PagerScope.App;

// View > Search history... (Ctrl+H): searches every page in the daily log files by words, capcode,
// frequency and date, newest first, and can export the matches as a CSV file. Reads the logs only.
public sealed class HistoryForm : Form
{
    private const int MaxShown = 20_000;

    private readonly string _folder;
    private readonly Theme _theme;
    private readonly Func<double, string> _nameOf;
    private readonly TextBox _words = new() { Width = 300, PlaceholderText = "Words (all must appear; -word leaves pages out)" };
    private readonly TextBox _capcode = new() { Width = 130, PlaceholderText = "Capcode(s)" };
    private readonly ComboBox _freq = new() { Width = 220, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox _range = new() { Width = 120, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly DateTimePicker _from = new() { Width = 110, Format = DateTimePickerFormat.Short };
    private readonly DateTimePicker _to = new() { Width = 110, Format = DateTimePickerFormat.Short };
    private readonly CheckBox _damaged = new() { Text = "Include damaged pages", AutoSize = true, Checked = true };
    private readonly Button _search = new() { Text = "Search", Width = 96, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold) };
    private readonly Button _export = new() { Text = "Export CSV...", AutoSize = true, Enabled = false };
    private readonly Label _status = new() { AutoSize = true, Anchor = AnchorStyles.Left, Padding = new Padding(0, 6, 0, 0) };
    private readonly DataGridView _grid = new()
    {
        Dock = DockStyle.Fill,
        ReadOnly = true,
        VirtualMode = true,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        AllowUserToResizeRows = false,
        RowHeadersVisible = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        MultiSelect = true,
        ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
    };
    private List<Hit> _hits = new();
    private CancellationTokenSource? _cts;

    private sealed record Hit(PagerMessage Page, string Label);

    public HistoryForm(string logFolder, Theme theme, IEnumerable<SavedFrequency> saved, Func<double, string> nameOf)
    {
        _folder = logFolder;
        _theme = theme;
        _nameOf = nameOf;
        Text = "Search history";
        Icon = Branding.AppIcon;
        StartPosition = FormStartPosition.CenterScreen;
        WindowMemory.Attach(this, "History");
        Size = new Size(1200, 760);
        MinimumSize = new Size(900, 420);
        ShowInTaskbar = false;
        Font = new Font("Segoe UI", 9f);
        KeyPreview = true;

        _freq.Items.Add("All frequencies");
        foreach (SavedFrequency f in saved.OrderBy(f => f.Hz))
        {
            _freq.Items.Add(f);
        }
        _freq.SelectedIndex = 0;
        _range.Items.AddRange(new object[] { "Today", "Last 7 days", "Last 30 days", "Everything", "Pick dates" });
        _range.SelectedIndex = 1;
        _to.Value = DateTime.Today;
        _from.Value = DateTime.Today.AddDays(-6);
        _range.SelectedIndexChanged += (_, _) => ApplyRange();
        _from.ValueChanged += (_, _) => { if (_from.Focused) _range.SelectedIndex = 4; };
        _to.ValueChanged += (_, _) => { if (_to.Focused) _range.SelectedIndex = 4; };

        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6, 6, 6, 2), WrapContents = true };
        Control Labelled(string text, Control c)
        {
            var p = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 0, 10, 4), WrapContents = false };
            p.Controls.Add(new Label { Text = text, AutoSize = true, Padding = new Padding(0, 6, 2, 0) });
            p.Controls.Add(c);
            return p;
        }
        bar.Controls.Add(Labelled("Find", _words));
        bar.Controls.Add(Labelled("Capcode", _capcode));
        bar.Controls.Add(Labelled("Frequency", _freq));
        bar.Controls.Add(Labelled("When", _range));
        bar.Controls.Add(Labelled("From", _from));
        bar.Controls.Add(Labelled("to", _to));
        _damaged.Margin = new Padding(0, 5, 10, 0);
        bar.Controls.Add(_damaged);
        bar.Controls.Add(_search);

        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Date / time", Width = 140 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Frequency", Width = 170 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Capcode", Width = 90 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Label", Width = 140 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Message", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
        _grid.CellValueNeeded += (_, e) =>
        {
            if (e.RowIndex < 0 || e.RowIndex >= _hits.Count)
            {
                return;
            }
            Hit h = _hits[e.RowIndex];
            e.Value = e.ColumnIndex switch
            {
                0 => h.Page.Time.ToString("yyyy-MM-dd HH:mm:ss"),
                1 => FreqText(h.Page.FrequencyHz),
                2 => h.Page.CapcodeText,
                3 => h.Label,
                _ => (h.Page.HasErrors ? "[damaged] " : "") + h.Page.Text,
            };
        };
        _grid.CellDoubleClick += (_, e) => OpenPage(e.RowIndex);
        _grid.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                OpenPage(_grid.CurrentCell?.RowIndex ?? -1);
                e.Handled = true;
            }
            else if (e.Control && e.KeyCode == Keys.C)
            {
                CopySelected();
                e.Handled = true;
            }
        };

        var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 3, Padding = new Padding(6) };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var close = new Button { Text = "Close", MinimumSize = new Size(88, 28), AutoSize = true, Margin = new Padding(8, 0, 0, 0) };
        close.Click += (_, _) => Close();
        _export.MinimumSize = new Size(88, 28);
        bottom.Controls.Add(_status, 0, 0);
        bottom.Controls.Add(_export, 1, 0);
        bottom.Controls.Add(close, 2, 0);

        Controls.Add(_grid);
        Controls.Add(bottom);
        Controls.Add(bar);
        AcceptButton = _search;
        CancelButton = close;

        var tips = Tips.Fast();
        tips.SetToolTip(_words, "Every word must be in the page (any case). Put a minus in front of a word to leave out pages with it, e.g. trauma -test.");
        tips.SetToolTip(_capcode, "One or more capcodes, separated by commas or spaces. Part of a capcode works too.");
        tips.SetToolTip(_grid, "Double-click (or Enter) opens the whole page. Ctrl+C copies the picked rows.");
        _search.Click += async (_, _) => await RunSearchAsync();
        _export.Click += (_, _) => ExportCsv();
        FormClosed += (_, _) => _cts?.Cancel();
        theme.Apply(this);
        theme.ApplyGrid(_grid);
        Shown += (_, _) => _words.Focus();
        _status.Text = "Type what you're looking for and press Enter. Leave everything empty to list every page in the dates picked.";
    }

    private string FreqText(double hz)
    {
        if (hz <= 0)
        {
            return "";
        }
        string name = _nameOf(hz);
        return name.Length > 0 ? name : (hz / 1e6).ToString("0.0000", CultureInfo.InvariantCulture);
    }

    private void ApplyRange()
    {
        DateTime today = DateTime.Today;
        switch (_range.SelectedIndex)
        {
            case 0:
                _from.Value = today;
                _to.Value = today;
                break;
            case 1:
                _from.Value = today.AddDays(-6);
                _to.Value = today;
                break;
            case 2:
                _from.Value = today.AddDays(-29);
                _to.Value = today;
                break;
            case 3:
                _from.Value = FirstLogDay() ?? today;
                _to.Value = today;
                break;
        }
    }

    private DateTime? FirstLogDay()
    {
        try
        {
            return Directory.EnumerateFiles(_folder, "pages-*.txt")
                .Select(p => DateTime.TryParseExact(Path.GetFileNameWithoutExtension(p).Substring(6), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime d) ? d : (DateTime?)null)
                .Where(d => d != null).Min();
        }
        catch (IOException)
        {
            return null;
        }
    }

    private async Task RunSearchAsync()
    {
        _cts?.Cancel();
        var cts = new CancellationTokenSource();
        _cts = cts;
        string[] words = _words.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string[] want = words.Where(w => !w.StartsWith('-') || w.Length == 1).ToArray();
        string[] skip = words.Where(w => w.StartsWith('-') && w.Length > 1).Select(w => w[1..]).ToArray();
        string[] caps = _capcode.Text.Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(c => c.TrimStart('0')).ToArray();
        double freq = _freq.SelectedItem is SavedFrequency sf ? sf.Hz : 0;
        DateTime from = _from.Value.Date, to = _to.Value.Date;
        if (to < from)
        {
            (from, to) = (to, from);
        }
        bool damaged = _damaged.Checked;
        _search.Enabled = false;
        _status.Text = "Searching...";
        var watch = Stopwatch.StartNew();
        int days = 0;
        List<Hit> hits;
        try
        {
            hits = await Task.Run(() =>
            {
                var found = new List<Hit>();
                for (DateTime day = to; day >= from; day = day.AddDays(-1))
                {
                    cts.Token.ThrowIfCancellationRequested();
                    string path = Path.Combine(_folder, "pages-" + day.ToString("yyyy-MM-dd") + ".txt");
                    if (!File.Exists(path))
                    {
                        continue;
                    }
                    days++;
                    var dayHits = new List<Hit>();
                    try
                    {
                        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                        using var sr = new StreamReader(fs, Encoding.UTF8);
                        string? line;
                        while ((line = sr.ReadLine()) != null)
                        {
                            if (MessageLog.ParseLine(line) is not PagerMessage m)
                            {
                                continue;
                            }
                            if (!damaged && m.HasErrors)
                            {
                                continue;
                            }
                            if (freq > 0 && Math.Abs(m.FrequencyHz - freq) >= 1000)
                            {
                                continue;
                            }
                            if (caps.Length > 0 && !caps.Any(c => m.CapcodeText.TrimStart('0').Contains(c, StringComparison.Ordinal)))
                            {
                                continue;
                            }
                            string label = line.Split('\t') is { Length: > 6 } f ? f[6] : "";
                            if (want.Any(w => !m.Text.Contains(w, StringComparison.OrdinalIgnoreCase) && !label.Contains(w, StringComparison.OrdinalIgnoreCase)))
                            {
                                continue;
                            }
                            if (skip.Any(w => m.Text.Contains(w, StringComparison.OrdinalIgnoreCase)))
                            {
                                continue;
                            }
                            dayHits.Add(new Hit(m, label));
                        }
                    }
                    catch (IOException)
                    {
                    }
                    dayHits.Reverse(); // newest first
                    found.AddRange(dayHits);
                }
                return found;
            }, cts.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        finally
        {
            if (!IsDisposed)
            {
                _search.Enabled = true;
            }
        }
        if (IsDisposed || cts.IsCancellationRequested)
        {
            return;
        }
        _allHits = hits;
        _hits = hits.Count > MaxShown ? hits.GetRange(0, MaxShown) : hits;
        _grid.RowCount = 0;
        _grid.RowCount = _hits.Count;
        _grid.Invalidate();
        _export.Enabled = hits.Count > 0;
        string more = hits.Count > MaxShown ? $" (showing the newest {MaxShown:N0}; Export CSV saves them all)" : "";
        _status.Text = hits.Count == 0
            ? $"Nothing found in {days} day{(days == 1 ? "" : "s")} of logs."
            : $"{hits.Count:N0} page{(hits.Count == 1 ? "" : "s")} found in {days} day{(days == 1 ? "" : "s")} of logs{more}. {watch.Elapsed.TotalSeconds:0.0} s.";
    }

    private List<Hit> _allHits = new();

    private void OpenPage(int row)
    {
        if (row < 0 || row >= _hits.Count)
        {
            return;
        }
        Hit h = _hits[row];
        using var view = new MessageViewForm(h.Page, h.Label.Length > 0 ? h.Label : null, _theme, carrier: h.Page.FrequencyHz > 0 ? FreqText(h.Page.FrequencyHz) : null);
        _theme.Apply(view);
        view.ShowDialog(this);
    }

    private void CopySelected()
    {
        var rows = _grid.SelectedRows.Cast<DataGridViewRow>().Select(r => r.Index).OrderBy(i => i).ToList();
        if (rows.Count == 0)
        {
            return;
        }
        var sb = new StringBuilder();
        foreach (int i in rows)
        {
            Hit h = _hits[i];
            sb.AppendLine(string.Join('\t', h.Page.Time.ToString("yyyy-MM-dd HH:mm:ss"), FreqText(h.Page.FrequencyHz), h.Page.CapcodeText, h.Label, h.Page.Text));
        }
        Clipboard.SetText(sb.ToString());
    }

    private void ExportCsv()
    {
        using var dlg = new SaveFileDialog
        {
            Filter = "CSV file (*.csv)|*.csv",
            FileName = $"PagerView-history-{DateTime.Now:yyyy-MM-dd-HHmm}.csv",
            InitialDirectory = Directory.Exists(_folder) ? _folder : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        };
        if (dlg.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }
        static string Q(string s) => "\"" + s.Replace("\"", "\"\"") + "\"";
        try
        {
            using var w = new StreamWriter(dlg.FileName, false, new UTF8Encoding(true));
            w.WriteLine("Date/time,MHz,Frequency name,Capcode,Type,Damaged,Label,Message");
            foreach (Hit h in _allHits)
            {
                PagerMessage m = h.Page;
                w.WriteLine(string.Join(',',
                    Q(m.Time.ToString("yyyy-MM-dd HH:mm:ss")),
                    Q(m.FrequencyHz > 0 ? (m.FrequencyHz / 1e6).ToString("0.0000", CultureInfo.InvariantCulture) : ""),
                    Q(m.FrequencyHz > 0 ? _nameOf(m.FrequencyHz) : ""),
                    Q(m.CapcodeText),
                    Q(m.Type.ToString()),
                    Q(m.HasErrors ? "yes" : ""),
                    Q(h.Label),
                    Q(m.Text)));
            }
            _status.Text = $"Saved {_allHits.Count:N0} pages to {Path.GetFileName(dlg.FileName)}.";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Couldn't save the file: " + ex.Message, Text);
        }
    }
}
