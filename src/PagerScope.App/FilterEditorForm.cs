// Produced by MrBungle
// 2026-12-10

using System.Globalization;
using PagerScope.Core;

namespace PagerScope.App;

// Edits the favorite / ignore rules. Save applies the changes and leaves the window open; Close closes it.
public sealed class FilterEditorForm : Form
{
    private const string Favorite = "Favorite";
    private const string Ignore = "Ignore";
    private const string MonitorOnly = "Monitor only";
    private const string ByCapcode = "Capcode";
    private const string ByText = "Text";

    private const int ColExact = 4, ColLabel = 5, ColHits = 6, ColColour = 8, ColEmail = 9, ColOrder = 10;

    // Clicking a column header sorts the VIEW only (1st click A-Z / high-low, 2nd click reversed,
    // 3rd click back to rule order). The first matching rule wins, so the rules are always saved,
    // de-duplicated and moved in their real order; each row remembers its place in the hidden Order column.
    private int _sortColumn = -1;
    private bool _sortDescending;
    private Button? _ruleOrder;
    private readonly TextBox _find = new() { Width = 220, Margin = new Padding(3, 4, 3, 3) };
    private readonly Label _findCount = new() { AutoSize = true, Margin = new Padding(8, 7, 3, 3) };
    private readonly List<Button> _orderButtons = new();

    // Raised after Save has applied the grid to the rule set. MainForm writes it to disk and keeps
    // the window open so more changes can be made without reopening it (MrBungle, 2026-12-27).
    public event Action? Saved;

    private readonly FilterSet _set;
    private readonly DataGridView _grid = new();

    public FilterEditorForm(FilterSet set, FilterRule? newRule = null, FilterRule? showRule = null)
    {
        _set = set;
        Text = "Favorites and ignore rules";
        Width = 1000;
        Height = 600;
        StartPosition = FormStartPosition.CenterScreen;
        WindowMemory.Attach(this, "Rules");
        Font = new Font("Segoe UI", 9f);

        var help = new Label
        {
            AutoSize = true,
            UseMnemonic = false,
            Padding = new Padding(8, 6, 8, 6),
            Text = "Capcode rules: '?' matches any digit (12????? = every capcode starting with 12). " +
                   "Text rules: not case sensitive; join words with & to require all of them; '?' matches any one character; " +
                   "start with ^ for 'page starts with'; tick Exact for 'whole page is exactly this'. A capcode rule with text needs both.\n" +
                   "Works like PDW: the FIRST rule from the top that matches decides (use Move up / Move down). Ignore drops the page, " +
                   "Favorite puts it in the lower pane, Monitor only keeps it in the upper list with its label. New rules go to the top. " +
                   "Click a column title to sort the list (again to reverse, a third time for rule order); select rows with Shift or Ctrl and press Delete to clean out.\n" +
                   "Save applies your changes and leaves this window open. Close closes it; edits made since the last Save are dropped."
        };

        _grid.Dock = DockStyle.Fill;
        // No add-row at the bottom: new rules start on an empty line at the TOP (Add new rule / Ctrl+N).
        _grid.AllowUserToAddRows = false;
        _grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        _grid.AllowUserToDeleteRows = true;
        _grid.RowHeadersWidth = 24;
        _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _grid.BackgroundColor = SystemColors.Window;
        var action = new DataGridViewComboBoxColumn { HeaderText = "Action", Width = 100, FlatStyle = FlatStyle.Flat };
        action.Items.AddRange(Favorite, Ignore, MonitorOnly);
        var kind = new DataGridViewComboBoxColumn { HeaderText = "Match on", Width = 80, FlatStyle = FlatStyle.Flat };
        kind.Items.AddRange(ByCapcode, ByText);
        _grid.Columns.Add(action);
        _grid.Columns.Add(kind);
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Capcode", Width = 100 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Text", Width = 260 });
        _grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Exact", Width = 50, ToolTipText = "Match exact message: the whole page must be this text (PDW's setting)" });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Label", Width = 260 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Hits", Width = 60, ReadOnly = true });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Last hit", Width = 130, ReadOnly = true });
        var colour = new DataGridViewComboBoxColumn { HeaderText = "Colour", Width = 105, FlatStyle = FlatStyle.Flat, ToolTipText = "Colour of this rule's pages in the lists (PDW's label colour). View > Use rule colours turns colours on or off." };
        colour.Items.AddRange(Theme.LabelColourNames);
        _grid.Columns.Add(colour);
        _grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Email", Width = 50, ToolTipText = "Send an email / text alert when this rule matches (Favorites > Email alerts... sets where it goes). PDW's SMTP box." });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Order", Visible = false, ReadOnly = true });
        // Show each colour name in its own colour, so you can see what you picked.
        _grid.CellFormatting += (_, e) =>
        {
            if (e.ColumnIndex == ColColour && e.RowIndex >= 0 && e.CellStyle != null)
            {
                int i = Array.IndexOf(Theme.LabelColourNames, e.Value as string ?? "");
                Color shown = i > 0 ? ((_grid.DefaultCellStyle.BackColor.IsEmpty ? BackColor : _grid.DefaultCellStyle.BackColor).GetBrightness() < 0.5f ? Theme.Dark.LabelColour(i) : Theme.Light.LabelColour(i)) : Color.Empty;
                if (shown != Color.Empty)
                {
                    e.CellStyle.ForeColor = shown;
                }
            }
        };
        foreach (DataGridViewColumn c in _grid.Columns)
        {
            c.SortMode = DataGridViewColumnSortMode.Programmatic;
        }
        _grid.ColumnHeaderMouseClick += (_, e) => SortBy(e.ColumnIndex);

        foreach (FilterRule r in set.Rules)
        {
            AddRow(r);
        }
        if (newRule != null)
        {
            int i = AddRow(newRule, atTop: true);
            _grid.CurrentCell = _grid.Rows[i].Cells[newRule.Kind == FilterKind.Capcode ? ColLabel : 3];
        }
        else
        {
            // Ready to type: an empty line at the top (left out on Save if nothing is typed in it).
            AddEmptyRowAtTop(edit: false);
        }
        if (showRule != null)
        {
            // Opened from a page's "Show this rule": jump to the rule that matched it and select it.
            // Runs after everything else that happens on Shown (column widths, the empty top line), and matches
            // the rule by its contents too: the page may have been matched before the rules file was reloaded,
            // so it can hold an older copy of the same rule (MrBungle, 2026-12-23).
            Shown += (_, _) => BeginInvoke(() =>
            {
                DataGridViewRow? hit = _grid.Rows.Cast<DataGridViewRow>().FirstOrDefault(r => ReferenceEquals(r.Tag, showRule))
                    ?? _grid.Rows.Cast<DataGridViewRow>().FirstOrDefault(r => r.Tag is FilterRule f && SameRule(f, showRule));
                if (hit == null || !hit.Visible)
                {
                    return;
                }
                _grid.ClearSelection();
                _grid.CurrentCell = hit.Cells[showRule.Kind == FilterKind.Capcode ? 2 : 3];
                hit.Selected = true;
                _grid.FirstDisplayedScrollingRowIndex = Math.Max(0, hit.Index - 3);
                _grid.Focus();
            });
        }

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(6) };
        var save = new Button { Text = "Save", Width = 90 };
        var close = new Button { Text = "Close", Width = 90, DialogResult = DialogResult.Cancel };
        var delete = new Button { Text = "Delete selected", AutoSize = true };
        var dedupe = new Button { Text = "Remove duplicates", AutoSize = true };
        dedupe.Click += (_, _) => RemoveDuplicates();
        var add = new Button { Text = "Add new rule", AutoSize = true };
        add.Click += (_, _) => AddEmptyRowAtTop(edit: true);
        KeyPreview = true;
        KeyDown += (_, e) =>
        {
            if (e.Control && e.KeyCode == Keys.F)
            {
                _find.Focus();
                _find.SelectAll();
                e.Handled = e.SuppressKeyPress = true;
            }
            else if (e.Control && e.KeyCode == Keys.N)
            {
                AddEmptyRowAtTop(edit: true);
                e.Handled = e.SuppressKeyPress = true;
            }
        };
        var up = new Button { Text = "Move up", AutoSize = true };
        var down = new Button { Text = "Move down", AutoSize = true };
        up.Click += (_, _) => MoveSelected(-1);
        down.Click += (_, _) => MoveSelected(+1);
        buttons.Controls.Add(close);
        buttons.Controls.Add(save);
        buttons.Controls.Add(delete);
        buttons.Controls.Add(dedupe);
        buttons.Controls.Add(down);
        buttons.Controls.Add(up);
        buttons.Controls.Add(add);
        _ruleOrder = new Button { Text = "Back to rule order", AutoSize = true, Visible = false };
        _ruleOrder.Click += (_, _) => RestoreRuleOrder();
        buttons.Controls.Add(_ruleOrder);
        _orderButtons.AddRange(new[] { up, down });
        delete.Click += (_, _) =>
        {
            foreach (DataGridViewRow row in _grid.SelectedRows)
            {
                if (!row.IsNewRow)
                {
                    _grid.Rows.Remove(row);
                }
            }
        };
        var savedTimer = new System.Windows.Forms.Timer { Interval = 1500 };
        savedTimer.Tick += (_, _) =>
        {
            savedTimer.Stop();
            save.Text = "Save";
        };
        FormClosed += (_, _) => savedTimer.Dispose();
        save.Click += (_, _) =>
        {
            Apply();
            Saved?.Invoke();
            save.Text = "Saved";
            savedTimer.Stop();
            savedTimer.Start();
        };
        Shown += (_, _) => MarkDuplicates();
        // Every column can be resized (MrBungle 2026-12-15: a Fill Label column squeezed Hits / Last hit / Colour and
        // made them impossible to drag wider). Fit the small columns to their contents once, give Label the rest.
        Shown += (_, _) => FitColumns();
        AcceptButton = save;
        CancelButton = close;

        Controls.Add(_grid);
        Controls.Add(buttons);
        // Find (Ctrl+F): shows only the rules whose capcode, text or label contain what you type.
        var findBar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(4, 2, 4, 2), WrapContents = false };
        findBar.Controls.Add(new Label { Text = "Find:", AutoSize = true, Margin = new Padding(3, 7, 3, 3) });
        findBar.Controls.Add(_find);
        var clearFind = new Button { Text = "Clear", AutoSize = true };
        clearFind.Click += (_, _) => { _find.Text = ""; _find.Focus(); };
        findBar.Controls.Add(clearFind);
        findBar.Controls.Add(_findCount);
        _find.TextChanged += (_, _) => ApplyFind();
        Controls.Add(findBar);
        var helpPanel = new Panel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        helpPanel.Controls.Add(help);
        void FitHelp() => help.MaximumSize = new Size(Math.Max(200, ClientSize.Width), 0);
        Resize += (_, _) => FitHelp();
        Load += (_, _) => FitHelp();
        Controls.Add(helpPanel);
    }

    private void FitColumns()
    {
        foreach (int c in new[] { 2, ColExact, ColHits, ColHits + 1, ColColour, ColEmail })
        {
            _grid.AutoResizeColumn(c, DataGridViewAutoSizeColumnMode.AllCells);
            _grid.Columns[c].Width += c == ColColour ? 26 : 10;
        }
        int used = _grid.RowHeadersWidth + SystemInformation.VerticalScrollBarWidth + 4;
        foreach (DataGridViewColumn col in _grid.Columns)
        {
            if (col.Visible && col.Index != ColLabel)
            {
                used += col.Width;
            }
        }
        _grid.Columns[ColLabel].Width = Math.Max(160, _grid.ClientSize.Width - used);
    }

    private void ApplyFind()
    {
        _grid.EndEdit();
        string q = _find.Text.Trim();
        _grid.CurrentCell = null;
        int shown = 0, total = 0;
        foreach (DataGridViewRow row in _grid.Rows)
        {
            bool empty = IsEmptyRow(row) && row.Tag == null;
            if (!empty)
            {
                total++;
            }
            bool match = q.Length == 0 || empty
                || Contains(row.Cells[2].Value, q) || Contains(row.Cells[3].Value, q) || Contains(row.Cells[ColLabel].Value, q);
            row.Visible = match;
            if (match && !empty)
            {
                shown++;
            }
        }
        _findCount.Text = q.Length == 0 ? "" : $"{shown} of {total} rules";
        foreach (Button b in _orderButtons)
        {
            b.Enabled = q.Length == 0 && _sortColumn < 0;
        }
    }

    private static bool Contains(object? cell, string q) =>
        (cell as string ?? "").Contains(q, StringComparison.OrdinalIgnoreCase);

    private void SortBy(int column)
    {
        _grid.EndEdit();
        if (column == _sortColumn && _sortDescending)
        {
            RestoreRuleOrder();
            return;
        }
        if (_sortColumn < 0)
        {
            StampRuleOrder();
        }
        _sortDescending = column == _sortColumn;
        _sortColumn = column;
        // Hits and Last hit start with the biggest / newest; everything else starts A-Z.
        bool startHigh = column == ColHits || column == ColHits + 1 || column == ColExact || column == ColEmail;
        bool desc = startHigh ? !_sortDescending : _sortDescending;
        _grid.Sort(new RowComparer(column, desc));
        foreach (DataGridViewColumn c in _grid.Columns)
        {
            c.HeaderCell.SortGlyphDirection = SortOrder.None;
        }
        _grid.Columns[column].HeaderCell.SortGlyphDirection = desc ? SortOrder.Descending : SortOrder.Ascending;
        SetSortedUi(true);
    }

    // Writes each row's place in the rule list into the hidden Order column.
    private void StampRuleOrder()
    {
        for (int i = 0; i < _grid.Rows.Count; i++)
        {
            _grid.Rows[i].Cells[ColOrder].Value = (double)i;
        }
    }

    private void RestoreRuleOrder()
    {
        if (_sortColumn < 0)
        {
            return;
        }
        _grid.Sort(new RowComparer(ColOrder, false));
        foreach (DataGridViewColumn c in _grid.Columns)
        {
            c.HeaderCell.SortGlyphDirection = SortOrder.None;
        }
        _sortColumn = -1;
        _sortDescending = false;
        SetSortedUi(false);
    }

    private double MinOrder()
    {
        double min = 0;
        foreach (DataGridViewRow r in _grid.Rows)
        {
            if (r.Cells[ColOrder].Value is double d && d < min)
            {
                min = d;
            }
        }
        return min;
    }

    private void SetSortedUi(bool sorted)
    {
        foreach (Button b in _orderButtons)
        {
            b.Enabled = !sorted && _find.Text.Trim().Length == 0;
        }
        if (_ruleOrder != null)
        {
            _ruleOrder.Visible = sorted;
        }
    }

    private sealed class RowComparer : System.Collections.IComparer
    {
        private readonly int _col;
        private readonly bool _desc;

        public RowComparer(int col, bool desc)
        {
            _col = col;
            _desc = desc;
        }

        public int Compare(object? x, object? y)
        {
            var a = (DataGridViewRow)x!;
            var b = (DataGridViewRow)y!;
            int c = _col == ColHits
                ? Hits(a).CompareTo(Hits(b))
                : CompareValues(a.Cells[_col].Value, b.Cells[_col].Value);
            if (_desc)
            {
                c = -c;
            }
            // Ties keep the rule order, so groups (all Ignore, all Favorite...) stay in rule order inside.
            return c != 0 ? c : CompareValues(a.Cells[ColOrder].Value, b.Cells[ColOrder].Value);
        }

        // A rule that never hit shows an empty cell: that counts as 0.
        private static long Hits(DataGridViewRow r) => long.TryParse(r.Cells[ColHits].Value?.ToString(), out long n) ? n : 0;

        private static int CompareValues(object? p, object? q)
        {
            if (p is double dp && q is double dq)
            {
                return dp.CompareTo(dq);
            }
            if (p is bool bp || q is bool)
            {
                return (p is true).CompareTo(q is true);
            }
            string sp = p?.ToString() ?? "", sq = q?.ToString() ?? "";
            // Numbers (Hits, capcodes) compare as numbers; empty cells go last.
            bool np = long.TryParse(sp, out long lp), nq = long.TryParse(sq, out long lq);
            if (np && nq)
            {
                return lp.CompareTo(lq);
            }
            if (sp.Length == 0 || sq.Length == 0)
            {
                return sp.Length == 0 ? (sq.Length == 0 ? 0 : 1) : -1;
            }
            return string.Compare(sp, sq, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static bool IsEmptyRow(DataGridViewRow row) =>
        string.IsNullOrWhiteSpace(row.Cells[2].Value as string) && string.IsNullOrEmpty(row.Cells[3].Value as string);

    private static bool SameRule(FilterRule a, FilterRule b) =>
        a.Kind == b.Kind && a.Reject == b.Reject &&
        string.Equals(a.Capcode.Trim(), b.Capcode.Trim(), StringComparison.OrdinalIgnoreCase) &&
        string.Equals(a.Text, b.Text, StringComparison.Ordinal) &&
        string.Equals(a.Label.Trim(), b.Label.Trim(), StringComparison.Ordinal);

    // Puts an empty rule (Favorite, by text) at the top and puts the cursor in its Text cell.
    // Reuses the top line if it is already empty, so clicking twice doesn't stack up blank lines.
    private void AddEmptyRowAtTop(bool edit)
    {
        _grid.EndEdit();
        if (_grid.Rows.Count == 0 || _grid.Rows[0].Tag != null || !IsEmptyRow(_grid.Rows[0]))
        {
            // New rules typed by hand start as Text rules, cursor in Text (capcode rules come from right-click on a page).
            _grid.Rows.Insert(0, Favorite, ByText, "", "", false, "", "", "", Theme.LabelColourNames[0], false, MinOrder() - 1);
        }
        _grid.FirstDisplayedScrollingRowIndex = 0;
        _grid.ClearSelection();
        _grid.CurrentCell = _grid.Rows[0].Cells[3];
        _grid.Rows[0].Selected = true;
        if (edit)
        {
            _grid.Focus();
            _grid.BeginEdit(true);
        }
    }

    private int AddRow(FilterRule r, bool atTop = false)
    {
        int i = atTop ? 0 : _grid.Rows.Count - (_grid.AllowUserToAddRows ? 1 : 0);
        _grid.Rows.Insert(i,
            r.Reject ? Ignore : r.MonitorOnly ? MonitorOnly : Favorite,
            r.Kind == FilterKind.Capcode ? ByCapcode : ByText,
            r.Capcode,
            r.Text,
            r.MatchExact,
            r.Label,
            r.Hits > 0 ? r.Hits.ToString(CultureInfo.InvariantCulture) : "",
            r.LastHit?.ToString("yyyy-MM-dd HH:mm:ss") ?? "",
            Theme.LabelColourNames[Math.Clamp(r.ColourIndex, 0, Theme.LabelColourNames.Length - 1)],
            r.Notify);
        _grid.Rows[i].Tag = r;
        return i;
    }

    // Two rules are duplicates when they would match exactly the same pages. With "first match wins"
    // a later copy can never fire, so it is only clutter (the first one, and its place in the list, is kept).
    private string RowKey(DataGridViewRow row)
    {
        string action = row.Cells[0].Value as string ?? "";
        string kind = row.Cells[1].Value as string ?? "";
        string capcode = (row.Cells[2].Value as string ?? "").Trim();
        string text = System.Text.RegularExpressions.Regex.Replace((row.Cells[3].Value as string ?? "").Trim(), @"\s+", " ").ToUpperInvariant();
        bool exact = row.Cells[ColExact].Value is bool b && b;
        return $"{kind}|{capcode}|{text}|{exact}";
    }

    private List<DataGridViewRow> FindDuplicates()
    {
        var seen = new HashSet<string>();
        var dups = new List<DataGridViewRow>();
        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (row.IsNewRow)
            {
                continue;
            }
            string key = RowKey(row);
            if (key == "||||False" || key.EndsWith("|||False"))
            {
                continue;
            }
            if (!seen.Add(key))
            {
                dups.Add(row);
            }
        }
        return dups;
    }

    private void MarkDuplicates()
    {
        _grid.EndEdit();
        List<DataGridViewRow> dups = FindDuplicates();
        foreach (DataGridViewRow row in _grid.Rows)
        {
            row.DefaultCellStyle.BackColor = Color.Empty;
            row.DefaultCellStyle.ForeColor = Color.Empty;
        }
        foreach (DataGridViewRow row in dups)
        {
            row.DefaultCellStyle.BackColor = Color.FromArgb(255, 235, 160);
            row.DefaultCellStyle.ForeColor = Color.Black;
        }
        Text = dups.Count == 0 ? "Favorites and ignore rules"
            : $"Favorites and ignore rules - {dups.Count} duplicate rule(s) marked yellow (they can never fire)";
    }

    private void RemoveDuplicates()
    {
        _grid.EndEdit();
        RestoreRuleOrder();
        List<DataGridViewRow> dups = FindDuplicates();
        foreach (DataGridViewRow row in dups)
        {
            _grid.Rows.Remove(row);
        }
        MarkDuplicates();
        MessageBox.Show(this, dups.Count == 0 ? "No duplicate rules found." : $"Removed {dups.Count} duplicate rule(s). The first copy of each was kept. Press Save to keep this.", Text);
    }

    private void MoveSelected(int step)
    {
        _grid.EndEdit();
        if (_sortColumn >= 0)
        {
            return; // Move up/down only makes sense in rule order (the buttons are greyed while sorted).
        }
        if (_grid.CurrentRow == null || _grid.CurrentRow.IsNewRow)
        {
            return;
        }
        int from = _grid.CurrentRow.Index;
        int to = from + step;
        int last = _grid.Rows.Count - (_grid.AllowUserToAddRows ? 2 : 1);
        if (to < 0 || to > last)
        {
            return;
        }
        DataGridViewRow row = _grid.Rows[from];
        int col = _grid.CurrentCell?.ColumnIndex ?? 0;
        _grid.Rows.RemoveAt(from);
        _grid.Rows.Insert(to, row);
        _grid.ClearSelection();
        _grid.CurrentCell = _grid.Rows[to].Cells[col];
        _grid.Rows[to].Selected = true;
    }

    // True when the user added a new Ignore rule in this session of the editor.
    public bool AddedIgnoreRule { get; private set; }

    private void Apply()
    {
        _grid.EndEdit();
        RestoreRuleOrder();
        var rules = new List<FilterRule>();
        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (row.IsNewRow)
            {
                continue;
            }
            string capcode = (row.Cells[2].Value as string ?? "").Trim();
            string text = row.Cells[3].Value as string ?? "";
            if (capcode.Length == 0 && text.Length == 0)
            {
                continue;
            }
            FilterRule r = row.Tag as FilterRule ?? new FilterRule();
            bool isNew = row.Tag == null;
            row.Tag = r;
            r.Reject = (row.Cells[0].Value as string) == Ignore;
            r.MonitorOnly = (row.Cells[0].Value as string) == MonitorOnly;
            r.Kind = (row.Cells[1].Value as string) == ByText ? FilterKind.Text : FilterKind.Capcode;
            if (r.Kind == FilterKind.Capcode && capcode.Length == 0)
            {
                r.Kind = FilterKind.Text;
            }
            // Text typed into the Capcode column of a text rule (or letters in a capcode rule) belongs in Text.
            if (r.Kind == FilterKind.Text && text.Length == 0)
            {
                text = capcode;
                capcode = "";
            }
            else if (r.Kind == FilterKind.Capcode && capcode.Any(c => !char.IsDigit(c) && c != '?'))
            {
                r.Kind = FilterKind.Text;
                text = text.Length == 0 ? capcode : text;
                capcode = "";
            }
            if (r.Reject && isNew)
            {
                AddedIgnoreRule = true;
            }
            r.Capcode = capcode;
            r.Text = text;
            r.MatchExact = row.Cells[ColExact].Value is bool exact && exact;
            r.Label = row.Cells[ColLabel].Value as string ?? "";
            r.Notify = row.Cells[ColEmail].Value is bool notify && notify;
            r.ColourIndex = Math.Max(0, Array.IndexOf(Theme.LabelColourNames, row.Cells[ColColour].Value as string ?? ""));
            rules.Add(r);
        }
        _set.Rules.Clear();
        _set.Rules.AddRange(rules);
    }
}
