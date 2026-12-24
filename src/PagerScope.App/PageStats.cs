// Produced by MrBungle
// 2026-12-11

using System.Globalization;
using System.Text;
using System.Text.Json;
using PagerScope.Core;

namespace PagerScope.App;

// View > Statistics (like PDW's): how many pages were decoded this hour and today, per mode and speed,
// split into numeric / alpha / other (tone-only and binary). Every decoded page counts, shown or hidden,
// as in PDW. Today's counts are kept in %AppData%\PagerView\stats.json so a restart doesn't zero them.
// Optionally writes one line per finished hour to Documents\PagerView\statistics-yyyy-MM.txt.
public sealed class PageStats
{
    public static readonly string[] Modes = { "POCSAG 512", "POCSAG 1200", "POCSAG 2400", "FLEX 1600", "FLEX 3200", "FLEX 6400" };
    public const int Numeric = 0, Alpha = 1, Other = 2;

    public sealed class Data
    {
        public string Day { get; set; } = "";
        public int Hour { get; set; } = -1;
        public Dictionary<string, int[]> HourCounts { get; set; } = new();
        public Dictionary<string, int[]> DayCounts { get; set; } = new();
        public int[] PagesByHour { get; set; } = new int[24];
        public int Favorites { get; set; }
        public int Rejected { get; set; }
        public int Damaged { get; set; }
        public int Repeats { get; set; }
        public int Tests { get; set; }
        public int Unreadable { get; set; }
        // Per frequency (MrBungle, 2026-12-12: which frequency is the busiest). Key = Hz rounded to 100 Hz.
        public Dictionary<string, int> FreqDay { get; set; } = new();
        public Dictionary<string, int> FreqHour { get; set; } = new();
        public Dictionary<string, int> FreqShown { get; set; } = new();
        // Text (alpha) pages per frequency today: [clean as received, repaired by the decoder, still damaged] (0.10.11).
        public Dictionary<string, int[]> FreqText { get; set; } = new();
        // Pages per hour today for each frequency (0.10.11), for the chart when a frequency is picked.
        public Dictionary<string, int[]> FreqByHour { get; set; } = new();
    }

    public static string FreqKey(double hz) => ((long)Math.Round(hz / 100.0) * 100).ToString(CultureInfo.InvariantCulture);

    private static void Bump(Dictionary<string, int> counts, string key) =>
        counts[key] = counts.TryGetValue(key, out int n) ? n + 1 : 1;

    private static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PagerView", "stats.json");

    public Data D { get; private set; } = new();
    public DateTime StartedAt { get; } = DateTime.Now;
    public string LogFolder { get; set; } = "";
    public Func<bool> WriteHourlyFile { get; set; } = () => false;

    public static PageStats Load()
    {
        var s = new PageStats();
        try
        {
            if (File.Exists(FilePath) && JsonSerializer.Deserialize<Data>(File.ReadAllText(FilePath)) is Data d && d.PagesByHour.Length == 24)
            {
                s.D = d;
            }
        }
        catch
        {
            // A damaged stats file just starts fresh.
        }
        s.Roll(DateTime.Now);
        return s;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(D));
        }
        catch
        {
            // Statistics are a nice-to-have; never let them stop PagerView.
        }
    }

    // "FLEX 3200/4" -> "FLEX 3200", "POCSAG 1200" stays.
    public static string ModeOf(string protocol)
    {
        int slash = protocol.IndexOf('/');
        return (slash > 0 ? protocol[..slash] : protocol).Trim();
    }

    public static int KindOf(PageType t) => t switch
    {
        PageType.Numeric => Numeric,
        PageType.Alpha => Alpha,
        _ => Other,
    };

    // hidden: null when shown, else why it was hidden ("repeat", "test/keep-alive", "unreadable", "ignore rule ...").
    public void Add(PagerMessage m, string? hidden, bool favorite)
    {
        DateTime now = DateTime.Now;
        Roll(now);
        string mode = ModeOf(m.Protocol);
        int kind = KindOf(m.Type);
        Bump(D.HourCounts, mode, kind);
        Bump(D.DayCounts, mode, kind);
        D.PagesByHour[now.Hour]++;
        if (m.FrequencyHz > 0)
        {
            string fk = FreqKey(m.FrequencyHz);
            D.FreqDay ??= new();
            D.FreqHour ??= new();
            D.FreqShown ??= new();
            Bump(D.FreqDay, fk);
            Bump(D.FreqHour, fk);
            if (hidden == null)
            {
                Bump(D.FreqShown, fk);
            }
            D.FreqByHour ??= new();
            if (!D.FreqByHour.TryGetValue(fk, out int[]? byHour) || byHour.Length != 24)
            {
                D.FreqByHour[fk] = byHour = new int[24];
            }
            byHour[now.Hour]++;
            if (m.Type == PageType.Alpha)
            {
                D.FreqText ??= new();
                if (!D.FreqText.TryGetValue(fk, out int[]? q) || q.Length != 3)
                {
                    D.FreqText[fk] = q = new int[3];
                }
                q[m.HasErrors ? 2 : m.RepairedWords > 0 ? 1 : 0]++;
            }
        }
        if (m.HasErrors)
        {
            D.Damaged++;
        }
        if (hidden == null)
        {
            if (favorite)
            {
                D.Favorites++;
            }
        }
        else if (hidden == "repeat")
        {
            D.Repeats++;
        }
        else if (hidden == "test/keep-alive")
        {
            D.Tests++;
        }
        else if (hidden == "unreadable")
        {
            D.Unreadable++;
        }
        else if (hidden.StartsWith("ignore rule", StringComparison.Ordinal))
        {
            D.Rejected++;
        }
    }

    private static void Bump(Dictionary<string, int[]> counts, string mode, int kind)
    {
        if (!counts.TryGetValue(mode, out int[]? c) || c.Length != 3)
        {
            counts[mode] = c = new int[3];
        }
        c[kind]++;
    }

    public static int Get(Dictionary<string, int[]> counts, string mode, int kind) =>
        counts.TryGetValue(mode, out int[]? c) && c.Length == 3 ? c[kind] : 0;

    // Called every timer tick and before each count: starts a new hour / day when the clock moves on.
    public void Roll(DateTime now)
    {
        string day = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (D.Day == day && D.Hour == now.Hour)
        {
            return;
        }
        if (D.Hour >= 0 && D.Day.Length > 0)
        {
            WriteHourLine();
        }
        if (D.Day != day)
        {
            D = new Data { Day = day };
        }
        D.Hour = now.Hour;
        D.HourCounts = new();
        D.FreqHour = new();
        Save();
    }

    private void WriteHourLine()
    {
        if (!WriteHourlyFile() || LogFolder.Length == 0)
        {
            return;
        }
        try
        {
            Directory.CreateDirectory(LogFolder);
            string path = Path.Combine(LogFolder, $"statistics-{D.Day[..7]}.txt");
            bool isNew = !File.Exists(path);
            var sb = new StringBuilder();
            if (isNew)
            {
                sb.Append("Date        Hour ");
                foreach (string mode in Modes)
                {
                    sb.Append($" | {mode,-11} num  alpha other");
                }
                sb.AppendLine(" | Total");
            }
            sb.Append($"{D.Day}  {D.Hour:D2}:00");
            int total = 0;
            foreach (string mode in Modes)
            {
                int n = Get(D.HourCounts, mode, Numeric), a = Get(D.HourCounts, mode, Alpha), o = Get(D.HourCounts, mode, Other);
                total += n + a + o;
                sb.Append($" | {"",-11} {n,4} {a,5} {o,5}");
            }
            sb.AppendLine($" | {total}");
            File.AppendAllText(path, sb.ToString());
        }
        catch
        {
            // Can't write the statistics file: skip this hour.
        }
    }
}
