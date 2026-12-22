// Produced by MrBungle
// 2026-12-21

using System.Globalization;

namespace PagerScope.App;

// Remembers how big each window was left, and how wide its table columns were, so it opens the same way next
// time (MrBungle, 2026-12-21). Windows still open centred on the screen (the standing rule); only the size and
// the column widths come back.
public static class WindowMemory
{
    // Set once by the main window; windows opened before that simply aren't remembered.
    public static AppSettings? Settings { get; set; }

    public static void Attach(Form form, string key)
    {
        if (Settings == null)
        {
            return;
        }
        form.Load += (_, _) => RestoreSize(form, key);
        // Column widths go back after the window's own Shown work (some tables fit their columns then).
        form.Shown += (_, _) => form.BeginInvoke(() => RestoreColumns(form, key));
        form.FormClosing += (_, _) => Store(form, key);
    }

    private static void RestoreSize(Form form, string key)
    {
        if (Settings == null || !Settings.WindowSizes.TryGetValue(key, out string? saved))
        {
            return;
        }
        string[] parts = saved.Split(';');
        string[] size = parts[0].Split(',');
        if (size.Length >= 2 && int.TryParse(size[0], out int w) && int.TryParse(size[1], out int h))
        {
            Rectangle area = Screen.FromControl(form).WorkingArea;
            w = Math.Clamp(w, form.MinimumSize.Width, area.Width);
            h = Math.Clamp(h, form.MinimumSize.Height, area.Height);
            form.Size = new Size(w, h);
            form.Location = new Point(area.Left + (area.Width - w) / 2, area.Top + (area.Height - h) / 2);
            if (size.Length >= 3 && size[2] == "max")
            {
                form.WindowState = FormWindowState.Maximized;
            }
        }
    }

    private static void RestoreColumns(Form form, string key)
    {
        if (form.IsDisposed || Settings == null || !Settings.WindowSizes.TryGetValue(key, out string? saved))
        {
            return;
        }
        string[] parts = saved.Split(';');
        List<DataGridView> grids = Grids(form).ToList();
        for (int g = 0; g < grids.Count && g + 1 < parts.Length; g++)
        {
            string[] widths = parts[g + 1].Split(',');
            DataGridView grid = grids[g];
            if (widths.Length != grid.Columns.Count)
            {
                continue; // the table changed since; keep its own widths
            }
            for (int c = 0; c < widths.Length; c++)
            {
                if (int.TryParse(widths[c], out int cw) && cw >= 20 && grid.Columns[c].InheritedAutoSizeMode == DataGridViewAutoSizeColumnMode.None)
                {
                    grid.Columns[c].Width = cw;
                }
            }
        }
    }

    private static void Store(Form form, string key)
    {
        if (Settings == null)
        {
            return;
        }
        Size size = form.WindowState == FormWindowState.Normal ? form.Size : form.RestoreBounds.Size;
        var parts = new List<string>
        {
            string.Join(',', size.Width.ToString(CultureInfo.InvariantCulture), size.Height.ToString(CultureInfo.InvariantCulture),
                form.WindowState == FormWindowState.Maximized ? "max" : "normal"),
        };
        foreach (DataGridView grid in Grids(form))
        {
            parts.Add(string.Join(',', grid.Columns.Cast<DataGridViewColumn>().Select(c => c.Width.ToString(CultureInfo.InvariantCulture))));
        }
        Settings.WindowSizes[key] = string.Join(';', parts);
        Settings.Save();
    }

    private static IEnumerable<DataGridView> Grids(Control root)
    {
        foreach (Control c in root.Controls)
        {
            if (c is DataGridView g)
            {
                yield return g;
            }
            foreach (DataGridView inner in Grids(c))
            {
                yield return inner;
            }
        }
    }
}
