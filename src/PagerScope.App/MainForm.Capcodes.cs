// Produced by MrBungle
// 2026-12-15

using PagerScope.Core;

namespace PagerScope.App;

// Favorites > Capcode directory... and right-click > Name this capcode... (0.10.8, MrBungle 2026-12-15).
public sealed partial class MainForm
{
    private CapcodeDirectory _capcodes = CapcodeDirectory.Load(CapcodeDirectory.DefaultPath);

    // What the Label column shows: the matching rule's label first, else the capcode's name from the directory.
    private string LabelFor(Entry e) =>
        e.Favorite?.Label is string l && l.Length > 0 ? l : _capcodes.NameOf(e.Message.Capcode) ?? "";

    private void SaveCapcodes()
    {
        try
        {
            _capcodes.Save(CapcodeDirectory.DefaultPath);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "The capcode directory couldn't be saved.\n\n" + ex.Message, "Capcode directory", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    // Names show in the Label column, so switch it on the first time a name is added.
    private void CapcodesChanged()
    {
        SaveCapcodes();
        if (_capcodes.Count > 0 && !_showLabel.Checked)
        {
            _showLabel.Checked = true;
        }
        RebuildGrid();
    }

    private void NameCapcode(PagerMessage m)
    {
        string current = _capcodes.Find(m.Capcode)?.Name ?? "";
        string? name = Prompt("Name this capcode", $"Name for capcode {m.CapcodeText} (leave empty to remove it):", current);
        if (name == null)
        {
            return;
        }
        _capcodes.Set(m.Capcode, name, _capcodes.Find(m.Capcode)?.Notes ?? "");
        CapcodesChanged();
    }

    private void EditCapcodes()
    {
        using var form = new Form
        {
            Text = "Capcode directory",
            Icon = Branding.AppIcon,
            StartPosition = FormStartPosition.CenterScreen,
            Size = new Size(720, 520),
            MinimumSize = new Size(520, 320),
            Font = new Font("Segoe UI", 9f),
            MinimizeBox = false,
            ShowInTaskbar = false
        };
        WindowMemory.Attach(form, "Capcodes");
        var help = new Label
        {
            Dock = DockStyle.Top,
            Height = 48,
            Padding = new Padding(10, 8, 10, 0),
            UseMnemonic = false,
            Text = "Give capcodes a name (who they are). The name shows in the Label column when no rule label applies. "
                   + "Import a CSV (Capcode,Name,Notes): listed capcodes are updated, new ones added."
        };
        var grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            AllowUserToAddRows = true,
            AllowUserToDeleteRows = true,
            RowHeadersVisible = false,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
        };
        grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Capcode", FillWeight = 20 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Name", FillWeight = 40 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Notes", FillWeight = 40 });
        void Fill(CapcodeDirectory d)
        {
            grid.Rows.Clear();
            foreach (CapcodeDirectory.Entry e in d.Entries)
            {
                grid.Rows.Add(e.Capcode.ToString(e.Capcode > 9999999 ? "D9" : "D7"), e.Name, e.Notes);
            }
        }
        CapcodeDirectory FromGrid()
        {
            grid.EndEdit();
            var d = new CapcodeDirectory();
            foreach (DataGridViewRow row in grid.Rows)
            {
                if (row.IsNewRow || !CapcodeDirectory.TryParseCapcode(row.Cells[0].Value?.ToString() ?? "", out long cap))
                {
                    continue;
                }
                d.Set(cap, row.Cells[1].Value?.ToString() ?? "", row.Cells[2].Value?.ToString() ?? "");
            }
            return d;
        }
        Fill(_capcodes);

        var status = new Label { Dock = DockStyle.Bottom, Height = 22, Padding = new Padding(10, 3, 10, 0), ForeColor = _theme.DimText, UseMnemonic = false,
            Text = $"{_capcodes.Count} capcode(s). Saved in {CapcodeDirectory.DefaultPath}" };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 40, Padding = new Padding(6) };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Width = 80 };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Width = 80 };
        var import = new Button { Text = "Import CSV...", AutoSize = true };
        var export = new Button { Text = "Export CSV...", AutoSize = true };
        var delete = new Button { Text = "Delete selected", AutoSize = true, Margin = new Padding(3, 3, 24, 3) };
        import.Click += (_, _) =>
        {
            using var dlg = new OpenFileDialog { Filter = "CSV or text files (*.csv;*.txt)|*.csv;*.txt|All files (*.*)|*.*", Title = "Import capcode names" };
            if (dlg.ShowDialog(form) != DialogResult.OK)
            {
                return;
            }
            try
            {
                CapcodeDirectory d = FromGrid();
                (int added, int updated) = d.Import(dlg.FileName);
                Fill(d);
                status.Text = $"Imported: {added} added, {updated} updated. {d.Count} capcode(s) in all. Press OK to keep it.";
            }
            catch (Exception ex)
            {
                MessageBox.Show(form, "That file couldn't be read.\n\n" + ex.Message, "Import", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        };
        export.Click += (_, _) =>
        {
            using var dlg = new SaveFileDialog { Filter = "CSV file (*.csv)|*.csv", FileName = "capcodes.csv", Title = "Export capcode names" };
            if (dlg.ShowDialog(form) == DialogResult.OK)
            {
                try
                {
                    FromGrid().Save(dlg.FileName);
                    status.Text = "Exported to " + dlg.FileName;
                }
                catch (Exception ex)
                {
                    MessageBox.Show(form, ex.Message, "Export", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        };
        delete.Click += (_, _) =>
        {
            foreach (DataGridViewRow row in grid.SelectedRows.Cast<DataGridViewRow>().Where(r => !r.IsNewRow).ToList())
            {
                grid.Rows.Remove(row);
            }
        };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);
        buttons.Controls.Add(delete);
        buttons.Controls.Add(export);
        buttons.Controls.Add(import);
        form.Controls.Add(grid);
        form.Controls.Add(status);
        form.Controls.Add(buttons);
        form.Controls.Add(help);
        form.CancelButton = cancel;
        _theme.Apply(form);
        if (form.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }
        _capcodes = FromGrid();
        CapcodesChanged();
    }
}
