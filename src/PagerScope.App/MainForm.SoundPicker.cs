// Produced by MrBungle
// 2026-12-23

namespace PagerScope.App;

// Favorites > Favorite sound > Pick a Windows sound...: lists every sound Windows has installed
// (C:\Windows\Media and its theme folders). Clicking or arrowing onto one plays it; "Use this sound" keeps it.
public sealed partial class MainForm
{
    private const string WindowsMedia = @"C:\Windows\Media";

    private static List<(string Name, string Path)> WindowsSounds()
    {
        var list = new List<(string, string)>();
        try
        {
            foreach (string f in Directory.EnumerateFiles(WindowsMedia, "*.wav", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(WindowsMedia, f);
                string folder = Path.GetDirectoryName(rel) ?? "";
                string name = Path.GetFileNameWithoutExtension(f);
                list.Add((folder.Length > 0 ? $"{name}  ({folder})" : name, f));
            }
        }
        catch (Exception)
        {
            // No Media folder or no access: the list just has the exclamation entry.
        }
        list.Sort((a, b) =>
        {
            bool aSub = a.Item1.Contains('('), bSub = b.Item1.Contains('(');
            return aSub != bSub ? (aSub ? 1 : -1) : string.Compare(a.Item1, b.Item1, StringComparison.CurrentCultureIgnoreCase);
        });
        return list;
    }

    private void PickWindowsSound()
    {
        var sounds = WindowsSounds();
        using var form = new Form
        {
            Text = "Pick a favorite sound",
            Icon = Branding.AppIcon,
            StartPosition = FormStartPosition.CenterScreen,
            FormBorderStyle = FormBorderStyle.Sizable,
            MinimizeBox = false,
            ShowInTaskbar = false,
            Font = new Font("Segoe UI", 9.5f),
            ClientSize = new Size(420, 520),
            MinimumSize = new Size(320, 300),
        };
        var note = new Label { Dock = DockStyle.Top, Height = 30, Padding = new Padding(10, 8, 10, 0), Text = "Click a sound to hear it. Every sound Windows has installed is here." };
        var listBox = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, BorderStyle = BorderStyle.FixedSingle };
        listBox.Items.Add("Windows exclamation (the default beep)");
        foreach (var s in sounds)
        {
            listBox.Items.Add(s.Name);
        }
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 46, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
        var cancel = new Button { Text = "Cancel", Width = 90, DialogResult = DialogResult.Cancel };
        var use = new Button { Text = "Use this sound", Width = 120, DialogResult = DialogResult.OK };
        var play = new Button { Text = "Play", Width = 80 };
        bottom.Controls.AddRange(new Control[] { cancel, use, play });
        string PathAt(int i) => i <= 0 ? "" : sounds[i - 1].Path;

        System.Media.SoundPlayer? preview = null;
        void Preview()
        {
            try
            {
                preview?.Stop();
                preview?.Dispose();
                preview = null;
                string p = PathAt(listBox.SelectedIndex);
                if (p.Length == 0)
                {
                    System.Media.SystemSounds.Exclamation.Play();
                    return;
                }
                preview = new System.Media.SoundPlayer(p);
                preview.Play();
            }
            catch (Exception)
            {
                System.Media.SystemSounds.Exclamation.Play();
            }
        }
        // Select the current sound first, without playing it.
        int current = sounds.FindIndex(s => string.Equals(s.Path, _settings.FavoriteSound, StringComparison.OrdinalIgnoreCase));
        listBox.SelectedIndex = current >= 0 ? current + 1 : 0;
        listBox.SelectedIndexChanged += (_, _) => Preview();
        listBox.DoubleClick += (_, _) => { form.DialogResult = DialogResult.OK; };
        play.Click += (_, _) => Preview();
        form.AcceptButton = use;
        form.CancelButton = cancel;
        form.Controls.Add(listBox);
        form.Controls.Add(note);
        form.Controls.Add(bottom);
        _theme.Apply(form);
        form.Shown += (_, _) => listBox.Focus();
        var result = form.ShowDialog(this);
        preview?.Stop();
        preview?.Dispose();
        if (result == DialogResult.OK && listBox.SelectedIndex >= 0)
        {
            SetFavoriteSound(PathAt(listBox.SelectedIndex));
        }
    }
}
