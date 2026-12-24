// Produced by MrBungle
// 2026-12-10

using System.Text.Json;

namespace PagerScope.App;

public sealed class AppSettings
{
    public string DeviceName { get; set; } = "";
    public int SampleRate { get; set; } = 48000;
    public bool HideTone { get; set; }
    public bool HideNumeric { get; set; } = true;
    public bool GroupSamePage { get; set; } = true;
    public bool UsageCountAsked { get; set; }
    public bool UsageCountAllowed { get; set; }
    // 0.10.8: the anonymous "app started" count can be switched off in Settings > General > Privacy. On by default.
    public bool SendStartCount { get; set; } = true;
    // 0.10.8: Settings > Backup > back up automatically when PagerView closes. Off by default (MrBungle 2026-12-14).
    public bool AutoBackupOnExit { get; set; }
    // 0.10.8: Settings > Pages > Tidy up email pages (Google Voice links and footer). On by default.
    public bool TidyEmailPages { get; set; } = true;
    // 0.10.8: restart the radio when a dongle stops sending samples (PDW 5.5.3-style receiver recovery). On by default.
    public bool RecoverDongles { get; set; } = true;
    // 0.10.12: lower a dongle's gain a step at a time while its ADC stays in the red (overload). On by default.
    public bool OverloadBackoff { get; set; } = true;
    // 0.10.10: warn when nothing at all has been decoded for this many minutes while listening (0 = off), e.g. a dead
    // antenna or LNA, which still sends noise so receiver recovery can't see it. Optionally as an email/text alert too.
    public int QuietWarnMinutes { get; set; } = 30;
    public bool QuietWarnEmail { get; set; }
    public bool CarrierQuietWarn { get; set; } = true;
    public bool CarrierQuietEmail { get; set; }

    // Phone and tablet view (0.10.11): a read-only web page on the home network.
    public bool WebViewEnabled { get; set; }
    public int WebViewPort { get; set; } = 8765;
    // Secret part of the link (in the QR code) so other devices on the network can't just browse to it.
    public string WebViewKey { get; set; } = "";
    // 0.10.10: Radio > FCC license search. Past searches, the state filter, active-only, and an optional
    // "lat, lon" to measure distance from (kept only in this settings file).
    public List<string> FccHistory { get; set; } = new();
    public string FccState { get; set; } = "";
    public bool FccActiveOnly { get; set; } = true;
    public string FccHome { get; set; } = "";
    // 0.10.10: each window's last size and table column widths (WindowMemory), keyed by window.
    public Dictionary<string, string> WindowSizes { get; set; } = new();
    // 0.10.10: pages deleted one by one ("time|capcode"), so a restart doesn't bring them back from the log (kept 13 h).
    public List<string> DeletedPages { get; set; } = new();
    public bool CheckUpdatesAtStart { get; set; } = true;
    public bool AutoStart { get; set; }
    public bool ShowHidden { get; set; }
    public bool DecodePocsag { get; set; } = true;
    // 0.10.2: one FFT slices the window for every channel (Radio > Shared front end). On by default.
    public bool SharedFrontEnd { get; set; } = true;
    // 0.10.2: Radio > Decode everything in the window (every 12.5 kHz step each dongle covers).
    public bool ScanAll { get; set; }
    // With more than one dongle, the waterfall shows all of them side by side (0.10.4, MrBungle 2026-12-12).
    public bool CombinedWaterfall { get; set; } = true;
    /// <summary>Set once 0.9.2 has switched POCSAG on for older settings files.</summary>
    public bool PocsagDefaultApplied { get; set; } = true;
    public int SamePageMinutes { get; set; } = 10;
    public string SkippedUpdateVersion { get; set; } = "";
    public bool HideUnreadable { get; set; } = true;
    public bool HideErrors { get; set; }
    public bool HideTests { get; set; } = true;
    public bool DropDuplicates { get; set; } = true;
    public bool AutoScroll { get; set; } = true;
    public bool LogToFile { get; set; } = true;
    public int ReportRange { get; set; }
    // Bring back the last 12 hours of pages from the log when PagerView starts (since 0.9.4).
    public bool RestorePages { get; set; } = true;
    public bool UseRuleColours { get; set; } = true;
    public bool StatsToFile { get; set; }
    // Sound for a new favorite: a .wav path, or "" for the Windows exclamation sound.
    public string FavoriteSound { get; set; } = @"C:\Windows\Media\Speech Disambiguation.wav";
    // View > Message font (the two page lists). Consolas keeps capcodes and times lined up.
    public string MessageFontName { get; set; } = "Consolas";
    public PagerView.Alerts.EmailSettings Email { get; set; } = new();
    public float MessageFontSize { get; set; } = 9.5f;
    // View > Message font > Option 1-3 (MrBungle, 2026-12-12: Verdana 10 is his favourite). "Name|size", changeable with Save current font as.
    public List<string> FontOptions { get; set; } = new() { "Verdana|10", "Cascadia Mono|10", "Segoe UI|10" };
    public DateTime? MessagesClearedAt { get; set; }
    public DateTime? FavoritesClearedAt { get; set; }
    public bool ReportGrouped { get; set; } = true;
    public string LogFolder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "PagerView");
    public string Filter { get; set; } = "";
    public string FiltersPath { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PagerView", "filters.ini");
    public bool FiltersImportOffered { get; set; }
    public bool BeepOnFavorite { get; set; } = true;
    public bool UseIgnoreRules { get; set; } = true;
    public bool DarkTheme { get; set; } = true;
    // "Dark", "Windows95" or "Vista"; empty in settings from before 0.9.8 (then DarkTheme decides).
    public string ThemeName { get; set; } = "";
    public double SplitRatio { get; set; } = 0.65;
    public bool ShowCapcode { get; set; } = true;
    public bool ShowType { get; set; }
    public bool ShowLabel { get; set; }
    public bool ShowScope { get; set; } = true;
    public bool ShowFrequency { get; set; }
    public bool ShowFrequencyName { get; set; }

    // Radio (RTL-SDR) input.
    public string Source { get; set; } = "sdr"; // "sdr" or "audio"
    public int SdrIndex { get; set; }
    // Extra dongles and per-dongle gain / PPM / Bias-T (since 0.9.9). Matched by USB serial, or by position
    // when two dongles share a serial.
    public List<DongleSetting> Dongles { get; set; } = new();
    public int SdrSampleRate { get; set; } = 2_400_000;
    public double BandwidthHz { get; set; } = 25_000;
    public double CenterHz { get; set; } = 930_300_000;
    public List<double> Channels { get; set; } = new() { 929_662_500 };
    public double MonitorHz { get; set; } = 929_662_500;
    public int GainTenths { get; set; } = -1; // -1 = automatic
    public bool DigitalAgc { get; set; }
    public bool BiasTee { get; set; }
    public int Ppm { get; set; }
    public float FloorDb { get; set; } = -95;
    public float RangeDb { get; set; } = 50;
    public bool ShowRadio { get; set; } = true;
    public int RadioHeight { get; set; } = 190;
    public List<string> CollapsedGroups { get; set; } = new() { "DISPLAY" };
    public int SpectrumHeight { get; set; } = 80;
    public int SliderWidth { get; set; } = 220;
    public List<SavedFrequency> SavedFrequencies { get; set; } = new();
    public bool NewestFirst { get; set; } = true;
    public Dictionary<string, int> ColumnWidths { get; set; } = new();
    public int[] Window { get; set; } = Array.Empty<int>(); // x, y, width, height
    public bool WindowMaximized { get; set; }

    private static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PagerView", "settings.json");

    public static AppSettings Load()
    {
        MigrateFromPagerScope();
        try
        {
            if (File.Exists(FilePath))
            {
                var json = File.ReadAllText(FilePath);
                var s = JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
                // 0.9.2: POCSAG is on by default. Switch it on once for settings saved by older versions.
                if (!json.Contains("\"PocsagDefaultApplied\"")) { s.DecodePocsag = true; s.PocsagDefaultApplied = true; }
                return s;
            }
        }
        catch (Exception)
        {
            // A damaged settings file falls back to defaults.
        }
        return new AppSettings();
    }

    // The program was called PagerScope up to version 0.2: bring its settings and rules across once.
    private static void MigrateFromPagerScope()
    {
        try
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string oldDir = Path.Combine(appData, "PagerScope");
            string newDir = Path.Combine(appData, "PagerView");
            if (File.Exists(FilePath) || !Directory.Exists(oldDir))
            {
                return;
            }
            Directory.CreateDirectory(newDir);
            string oldFilters = Path.Combine(oldDir, "filters.ini");
            if (File.Exists(oldFilters))
            {
                File.Copy(oldFilters, Path.Combine(newDir, "filters.ini"), overwrite: false);
            }
            string oldSettings = Path.Combine(oldDir, "settings.json");
            if (File.Exists(oldSettings))
            {
                // Old default locations point at the new folders; anything the user chose is kept.
                string json = File.ReadAllText(oldSettings)
                    .Replace(JsonEncodedText.Encode(oldFilters).ToString(), JsonEncodedText.Encode(Path.Combine(newDir, "filters.ini")).ToString())
                    .Replace(JsonEncodedText.Encode(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "PagerScope")).ToString(),
                             JsonEncodedText.Encode(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "PagerView")).ToString());
                File.WriteAllText(FilePath, json);
            }
        }
        catch (Exception)
        {
            // Starting fresh is fine if the old files cannot be read.
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception)
        {
            // Settings are a convenience; failing to save them must not stop the program.
        }
    }
}

public sealed class DongleSetting
{
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    // Use this dongle too when the channels don't fit in one (the Input menu's dongle is always used).
    public bool Use { get; set; }
    public int GainTenths { get; set; } = -1;
    public int Ppm { get; set; }
    public bool BiasTee { get; set; }
}

public sealed class SavedFrequency
{
    public double Hz { get; set; }
    public string Name { get; set; } = "";

    public override string ToString() => (Hz / 1e6).ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture) + (Name.Length > 0 ? "  " + Name : "");
}
