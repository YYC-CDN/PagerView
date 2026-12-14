// Produced by MrBungle
// 2026-12-13

using System.Diagnostics;

namespace PagerScope.App;

// File > Back up settings and rules... / Restore from a backup... (0.10.7, MrBungle 2026-12-13). See Backup.cs.
public sealed partial class MainForm
{
    private void BackUpSettings()
    {
        SaveSettingsFromControls();
        _settings.Save();
        _stats?.Save();
        if (_filtersDirty)
        {
            SaveFilters();
        }
        Directory.CreateDirectory(Backup.BackupFolder);
        using var dlg = new SaveFileDialog
        {
            Title = "Back up PagerView settings and rules",
            Filter = "PagerView backup (*.zip)|*.zip",
            InitialDirectory = Backup.BackupFolder,
            FileName = Backup.DefaultName(),
        };
        if (dlg.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }
        try
        {
            int n = Backup.Create(dlg.FileName, _settings.FiltersPath);
            MessageBox.Show(this, $"Backed up {n} files to\n{dlg.FileName}\n\nSettings, saved frequencies, favorites and ignore rules, dongles, statistics and email setup are all in it. "
                + "Page logs stay in Documents\\PagerView.", "Backup", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "The backup couldn't be made.\n\n" + ex.Message, "Backup", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void RestoreSettings()
    {
        using var dlg = new OpenFileDialog
        {
            Title = "Restore PagerView from a backup",
            Filter = "PagerView backup (*.zip)|*.zip",
            InitialDirectory = Directory.Exists(Backup.BackupFolder) ? Backup.BackupFolder : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        };
        if (dlg.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }
        try
        {
            Backup.Check(dlg.FileName);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "That file can't be restored.\n\n" + ex.Message, "Restore", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (MessageBox.Show(this, $"Restore everything from\n{Path.GetFileName(dlg.FileName)}?\n\n"
                + "Your current settings and rules are replaced, and PagerView restarts to load them. "
                + "They're backed up first (Documents\\PagerView\\Backups, \"before-restore\"), so you can go back.",
                "Restore", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
        {
            return;
        }
        try
        {
            // The new copy waits for this one to close, then restores before it loads any settings.
            var psi = new ProcessStartInfo(Environment.ProcessPath ?? Application.ExecutablePath) { UseShellExecute = false, WorkingDirectory = AppContext.BaseDirectory };
            psi.ArgumentList.Add("--wait-pid");
            psi.ArgumentList.Add(Environment.ProcessId.ToString());
            psi.ArgumentList.Add("--restore");
            psi.ArgumentList.Add(dlg.FileName);
            Process.Start(psi);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "PagerView couldn't restart to restore.\n\n" + ex.Message, "Restore", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        // Closing saves as usual; the new copy restores only after this one has gone, so nothing is overwritten.
        Close();
    }
}
