// Produced by MrBungle
// 2026-12-23

using PagerScope.Core;

namespace PagerScope.App;

// View > Find in the lists... (Ctrl+F): jumps to the next page on screen whose message, capcode, label or
// frequency contains the text. F3 / Shift+F3 find the next / previous one. For older pages, Search history (Ctrl+H).
public sealed partial class MainForm
{
    private Form? _findForm;
    private string _findText = "";
    private DataGridView? _findGrid;

    private void ShowFind()
    {
        if (_findForm is { IsDisposed: false })
        {
            _findForm.Activate();
            return;
        }
        var form = new Form
        {
            Text = "Find in the lists",
            Icon = Branding.AppIcon,
            StartPosition = FormStartPosition.CenterScreen,
            FormBorderStyle = FormBorderStyle.FixedToolWindow,
            ShowInTaskbar = false,
            Font = new Font("Segoe UI", 9.5f),
            ClientSize = new Size(470, 112),
            KeyPreview = true,
        };
        var box = new TextBox { Location = new Point(12, 12), Width = 446, Text = _findText, PlaceholderText = "Words, capcode, label or frequency" };
        var where = new ComboBox { Location = new Point(12, 46), Width = 180, DropDownStyle = ComboBoxStyle.DropDownList };
        where.Items.AddRange(new object[] { "Pages (top list)", "Favorites" });
        where.SelectedIndex = _findGrid == _favGrid ? 1 : 0;
        var prev = new Button { Text = "Previous", Location = new Point(204, 44), Width = 80 };
        var next = new Button { Text = "Next", Location = new Point(290, 44), Width = 80, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold) };
        var close = new Button { Text = "Close", Location = new Point(378, 44), Width = 80 };
        var note = new Label { Location = new Point(12, 82), AutoSize = true, Text = "F3 finds the next one, Shift+F3 the one before. Older pages: Search history (Ctrl+H)." };
        void Go(int step)
        {
            _findText = box.Text.Trim();
            _findGrid = where.SelectedIndex == 1 ? _favGrid : _grid;
            note.Text = FindStep(step) ?? "F3 finds the next one, Shift+F3 the one before. Older pages: Search history (Ctrl+H).";
        }
        next.Click += (_, _) => Go(+1);
        prev.Click += (_, _) => Go(-1);
        close.Click += (_, _) => form.Close();
        form.AcceptButton = next;
        form.CancelButton = close;
        form.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.F3)
            {
                Go(e.Shift ? -1 : +1);
                e.Handled = true;
            }
        };
        form.Controls.AddRange(new Control[] { box, where, prev, next, close, note });
        _theme.Apply(form);
        _findForm = form;
        form.Show(this);
        box.SelectAll();
        box.Focus();
    }

    // F3 / Shift+F3 from the main window.
    private void FindAgain(int step)
    {
        if (_findText.Length == 0)
        {
            ShowFind();
            return;
        }
        string? msg = FindStep(step);
        if (msg != null)
        {
            _statusText.Text = msg;
        }
    }

    // Moves the selection to the next matching row; returns a note when nothing matched.
    private string? FindStep(int step)
    {
        DataGridView grid = _findGrid ?? _grid;
        if (_findText.Length == 0 || grid.Rows.Count == 0)
        {
            return _findText.Length == 0 ? "Type something to find." : "That list is empty.";
        }
        int n = grid.Rows.Count;
        int start = grid.CurrentCell?.RowIndex ?? (step > 0 ? -1 : n);
        for (int k = 1; k <= n; k++)
        {
            int i = ((start + step * k) % n + n) % n;
            DataGridViewRow row = grid.Rows[i];
            if (!row.Visible || !RowMatches(row, _findText))
            {
                continue;
            }
            grid.ClearSelection();
            grid.CurrentCell = row.Cells[Math.Max(0, grid.Columns.Cast<DataGridViewColumn>().FirstOrDefault(c => c.Visible)?.Index ?? 0)];
            row.Selected = true;
            if (i < grid.FirstDisplayedScrollingRowIndex || i >= grid.FirstDisplayedScrollingRowIndex + grid.DisplayedRowCount(false))
            {
                grid.FirstDisplayedScrollingRowIndex = Math.Max(0, i - 2);
            }
            return null;
        }
        return $"\"{_findText}\" isn't in that list. Older pages: Search history (Ctrl+H).";
    }

    private static bool RowMatches(DataGridViewRow row, string text)
    {
        if (row.Tag is PagerMessage m && m.Text.Contains(text, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        foreach (DataGridViewCell c in row.Cells)
        {
            if (c.Value?.ToString()?.Contains(text, StringComparison.OrdinalIgnoreCase) == true)
            {
                return true;
            }
        }
        return false;
    }
}
