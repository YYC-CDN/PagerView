// Produced by MrBungle
// 2026-12-13

using System.IO.Compression;
using System.Text.Json;

namespace PagerScope.App;

// Backup and restore (0.10.7, MrBungle 2026-12-13): one zip with everything PagerView remembers, i.e. every file in
// %AppData%\PagerView (settings, favorites and ignore rules, statistics, dongle serials, email setup). Page logs
// in Documents\PagerView are not included (they can be large and nothing is lost if they stay where they are).
// A rules file kept outside %AppData% (Settings.FiltersPath) goes in as rules-file.ini and is put back there.
internal static class Backup
{
    public static string AppDataFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PagerView");

    public static string BackupFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "PagerView", "Backups");

    private const string ExternalRules = "rules-file.ini";
    private const string Marker = "pagerview-backup.txt";

    public static string DefaultName(string what = "backup") => $"PagerView-{what}-{DateTime.Now:yyyy-MM-dd-HHmm}.zip";

    // Returns how many files went in.
    public static int Create(string zipPath, string filtersPath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(zipPath))!);
        string temp = zipPath + ".tmp";
        File.Delete(temp);
        int count = 0;
        using (ZipArchive zip = ZipFile.Open(temp, ZipArchiveMode.Create))
        {
            ZipArchiveEntry info = zip.CreateEntry(Marker);
            using (var w = new StreamWriter(info.Open()))
            {
                w.WriteLine($"PagerView {Branding.Version} backup, made {DateTime.Now:yyyy-MM-dd HH:mm:ss} on {Environment.MachineName}.");
                w.WriteLine("Restore it with File > Restore from a backup... in PagerView.");
            }
            if (Directory.Exists(AppDataFolder))
            {
                foreach (string file in Directory.GetFiles(AppDataFolder))
                {
                    if (file.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    zip.CreateEntryFromFile(file, Path.GetFileName(file), CompressionLevel.Optimal);
                    count++;
                }
            }
            if (!string.IsNullOrWhiteSpace(filtersPath) && File.Exists(filtersPath)
                && !string.Equals(Path.GetDirectoryName(Path.GetFullPath(filtersPath)), Path.GetFullPath(AppDataFolder), StringComparison.OrdinalIgnoreCase))
            {
                zip.CreateEntryFromFile(filtersPath, ExternalRules, CompressionLevel.Optimal);
                count++;
            }
        }
        File.Move(temp, zipPath, true);
        return count;
    }

    // Automatic backups made when PagerView closes (0.10.8). Only the newest AutoKeep are kept; manual and
    // before-restore backups are never deleted.
    public const int AutoKeep = 10;

    public static void CreateAuto(string filtersPath)
    {
        Directory.CreateDirectory(BackupFolder);
        Create(Path.Combine(BackupFolder, DefaultName("auto")), filtersPath);
        string[] old = Directory.GetFiles(BackupFolder, "PagerView-auto-*.zip")
            .OrderByDescending(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)
            .Skip(AutoKeep)
            .ToArray();
        foreach (string f in old)
        {
            try
            {
                File.Delete(f);
            }
            catch (Exception)
            {
            }
        }
    }

    // Throws with a readable message if the zip is not a PagerView backup.
    public static void Check(string zipPath)
    {
        using ZipArchive zip = ZipFile.OpenRead(zipPath);
        if (zip.GetEntry(Marker) == null && zip.GetEntry("settings.json") == null)
        {
            throw new InvalidDataException("This zip is not a PagerView backup (it has no settings.json).");
        }
    }

    // Runs at start-up, before any settings are loaded (the old PagerView has closed by then).
    // The current files are backed up first, so a restore can always be undone.
    public static void Restore(string zipPath)
    {
        Check(zipPath);
        Directory.CreateDirectory(BackupFolder);
        Create(Path.Combine(BackupFolder, DefaultName("before-restore")), new AppSettings().FiltersPath);
        Directory.CreateDirectory(AppDataFolder);
        using ZipArchive zip = ZipFile.OpenRead(zipPath);
        foreach (ZipArchiveEntry e in zip.Entries)
        {
            // Only plain file names: nothing in a zip can write outside the settings folder.
            if (e.Name.Length == 0 || e.FullName != e.Name || e.Name == Marker || e.Name == ExternalRules)
            {
                continue;
            }
            e.ExtractToFile(Path.Combine(AppDataFolder, e.Name), true);
        }
        ZipArchiveEntry? rules = zip.GetEntry(ExternalRules);
        if (rules != null)
        {
            string path = RestoredFiltersPath();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            rules.ExtractToFile(path, true);
        }
    }

    private static string RestoredFiltersPath()
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppDataFolder, "settings.json")));
            if (doc.RootElement.TryGetProperty("FiltersPath", out JsonElement p) && p.GetString() is string s && s.Length > 0)
            {
                return s;
            }
        }
        catch (Exception)
        {
        }
        return Path.Combine(AppDataFolder, "filters.ini");
    }
}
