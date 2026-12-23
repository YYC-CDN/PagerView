// Produced by MrBungle
// 2026-12-21

using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace PagerScope.App;

// One frequency at one transmitter site, from the FCC's public license database (ULS).
public sealed class FccRecord
{
    public string Callsign = "";
    public char Status;          // A active, E expired, C cancelled, T terminated
    public string Service = "";  // CD paging, GS private carrier paging (929-930 MHz), ...
    public string Expires = "";
    public string Licensee = "";
    public double Mhz;
    public double PowerW;
    public double ErpW;
    public string Address = "";
    public string City = "";
    public string State = "";
    public double Lat = double.NaN;
    public double Lon = double.NaN;
    public double HeightM;

    // The company that runs the license today. The FCC keeps the name on the license (often a company that was
    // bought long ago, like Arch Wireless or Metrocall), so known paging mergers are mapped to today's carrier.
    // Blank when we don't know (MrBungle, 2026-12-22).
    public string Carrier => _carrier ??= FccData.CarrierFor(Licensee);
    private string? _carrier;

    public string StatusText => Status switch
    {
        'A' => "Active",
        'E' => "Expired",
        'C' => "Cancelled",
        'T' => "Terminated",
        _ => Status.ToString(),
    };

    public string ServiceText => Service switch
    {
        "CD" => "Paging",
        "GS" => "Private paging",
        "CR" => "Rural radio",
        "CB" => "Basic exchange",
        "CG" => "General mobile",
        _ => Service,
    };
}

// Downloads the FCC's weekly paging license files and keeps a small searchable copy in %AppData%\PagerView\fcc.
// l_paging.zip holds the Part 22 paging licenses (152/158/454/459/931 MHz). The 929-930 MHz private carrier
// paging licenses (service GS: Spok, American Messaging and friends) are in l_LMcomm.zip, so that is read too
// and only its GS licenses are kept.
public static class FccData
{
    private const string BaseUrl = "https://data.fcc.gov/download/pub/uls/complete/";
    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PagerView", "fcc");
    private static string IndexPath => Path.Combine(Folder, "paging-licenses.txt");

    private static List<FccRecord>? _records;

    public static bool HasData => File.Exists(IndexPath);

    public static DateTime? DataDate => HasData ? File.GetLastWriteTime(IndexPath) : null;

    public static List<FccRecord> Records => _records ??= Load();

    // Downloads both files, builds the index and removes the downloads again. progress gets a plain status line and
    // the overall percent done (-1 while sorting, when there is no way to tell).
    public static async Task UpdateAsync(Action<string, int> progress, CancellationToken cancel)
    {
        Directory.CreateDirectory(Folder);
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("PagerView/" + Branding.Version);
        string paging = Path.Combine(Folder, "l_paging.zip");
        string comm = Path.Combine(Folder, "l_LMcomm.zip");
        try
        {
            // The paging file is about 7 MB and the 929 MHz one about 80 MB: share the bar out roughly by size.
            await DownloadAsync(http, "l_paging.zip", paging, "Downloading paging licenses (file 1 of 2)", 0, 8, progress, cancel);
            await DownloadAsync(http, "l_LMcomm.zip", comm, "Downloading 929 MHz paging licenses (file 2 of 2)", 8, 95, progress, cancel);
            progress("Sorting out the paging frequencies...", -1);
            var lines = new List<string>();
            await Task.Run(() =>
            {
                lines.AddRange(Extract(paging, _ => true, cancel));
                lines.AddRange(Extract(comm, service => service == "GS", cancel));
            }, cancel);
            string tmp = IndexPath + ".new";
            await File.WriteAllLinesAsync(tmp, lines, Encoding.UTF8, cancel);
            File.Move(tmp, IndexPath, overwrite: true);
            _records = null;
            progress($"Done: {lines.Count:N0} frequencies.", 100);
        }
        finally
        {
            TryDelete(paging);
            TryDelete(comm);
        }
    }

    private static async Task DownloadAsync(HttpClient http, string name, string path, string what, int fromPct, int toPct,
        Action<string, int> progress, CancellationToken cancel)
    {
        using HttpResponseMessage resp = await http.GetAsync(BaseUrl + name, HttpCompletionOption.ResponseHeadersRead, cancel);
        resp.EnsureSuccessStatusCode();
        long total = resp.Content.Headers.ContentLength ?? 0;
        await using Stream src = await resp.Content.ReadAsStreamAsync(cancel);
        await using FileStream dst = File.Create(path);
        var buffer = new byte[1 << 16];
        long done = 0;
        int read;
        DateTime lastReport = DateTime.MinValue;
        while ((read = await src.ReadAsync(buffer, cancel)) > 0)
        {
            await dst.WriteAsync(buffer.AsMemory(0, read), cancel);
            done += read;
            if ((DateTime.UtcNow - lastReport).TotalMilliseconds > 300)
            {
                lastReport = DateTime.UtcNow;
                int pct = total > 0 ? fromPct + (int)((toPct - fromPct) * done / total) : fromPct;
                progress(total > 0
                    ? $"{what}: {done / 1048576.0:0.0} of {total / 1048576.0:0.0} MB"
                    : $"{what}: {done / 1048576.0:0.0} MB", pct);
            }
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    // ULS .dat files are pipe-separated, one record per line. Field numbers below are from the FCC's
    // public_access_database_definitions (HD, EN, LO, FR record types).
    private static IEnumerable<string> Extract(string zipPath, Func<string, bool> keepService, CancellationToken cancel)
    {
        using ZipArchive zip = ZipFile.OpenRead(zipPath);
        var hd = new Dictionary<string, string[]>();
        foreach (string[] f in Rows(zip, "HD.dat", cancel))
        {
            if (f.Length > 8 && keepService(f[6]))
            {
                hd[f[1]] = f;
            }
        }
        var names = new Dictionary<string, string>();
        foreach (string[] f in Rows(zip, "EN.dat", cancel))
        {
            if (f.Length > 7 && f[5] == "L" && hd.ContainsKey(f[1]))
            {
                names[f[1]] = f[7];
            }
        }
        var sites = new Dictionary<(string, string), string[]>();
        foreach (string[] f in Rows(zip, "LO.dat", cancel))
        {
            if (f.Length > 26 && hd.ContainsKey(f[1]))
            {
                sites[(f[1], f[8])] = f;
            }
        }
        var seen = new HashSet<(string, string, string)>();
        foreach (string[] f in Rows(zip, "FR.dat", cancel))
        {
            if (f.Length <= 16 || !hd.TryGetValue(f[1], out string[]? h) || !seen.Add((f[1], f[6], f[10])))
            {
                continue;
            }
            sites.TryGetValue((f[1], f[6]), out string[]? lo);
            double lat = double.NaN, lon = double.NaN, height = 0;
            if (lo != null)
            {
                lat = Dms(lo[19], lo[20], lo[21], lo[22]);
                lon = Dms(lo[23], lo[24], lo[25], lo[26]);
                // 38 = height of the support structure, 39 = overall height, in metres (37 is the tower's ASR number).
                for (int i = 38; i < Math.Min(lo.Length, 40); i++)
                {
                    height = Math.Max(height, Num(lo[i]));
                }
            }
            yield return string.Join('\t',
                h[4], h[5], h[6], h[8],
                Clean(names.GetValueOrDefault(f[1], "")),
                f[10], f[15], f[16],
                Clean(lo?[11] ?? ""), Clean(lo?[12] ?? ""), lo?[14] ?? "",
                double.IsNaN(lat) ? "" : lat.ToString("0.00000", CultureInfo.InvariantCulture),
                double.IsNaN(lon) ? "" : lon.ToString("0.00000", CultureInfo.InvariantCulture),
                height is > 0 and < 700 ? height.ToString("0.0", CultureInfo.InvariantCulture) : "");
        }
    }

    private static IEnumerable<string[]> Rows(ZipArchive zip, string name, CancellationToken cancel)
    {
        ZipArchiveEntry? e = zip.GetEntry(name);
        if (e == null)
        {
            yield break;
        }
        using var r = new StreamReader(e.Open(), Encoding.Latin1);
        string? line;
        int n = 0;
        while ((line = r.ReadLine()) != null)
        {
            if ((++n & 0xFFFF) == 0)
            {
                cancel.ThrowIfCancellationRequested();
            }
            yield return line.Split('|');
        }
    }

    private static string Clean(string s) => s.Replace('\t', ' ').Trim();

    private static double Num(string s) =>
        double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : 0;

    private static double Dms(string d, string m, string s, string dir)
    {
        if (!double.TryParse(d, NumberStyles.Float, CultureInfo.InvariantCulture, out double deg))
        {
            return double.NaN;
        }
        double v = deg + Num(m) / 60 + Num(s) / 3600;
        return dir is "S" or "W" ? -v : v;
    }

    private static List<FccRecord> Load()
    {
        var list = new List<FccRecord>();
        if (!HasData)
        {
            return list;
        }
        foreach (string line in File.ReadLines(IndexPath, Encoding.UTF8))
        {
            string[] f = line.Split('\t');
            if (f.Length < 14)
            {
                continue;
            }
            list.Add(new FccRecord
            {
                Callsign = f[0],
                Status = f[1].Length > 0 ? f[1][0] : '?',
                Service = f[2],
                Expires = f[3],
                Licensee = f[4],
                Mhz = Num(f[5]),
                PowerW = Num(f[6]),
                ErpW = Num(f[7]),
                Address = f[8],
                City = f[9],
                State = f[10],
                Lat = f[11].Length > 0 ? Num(f[11]) : double.NaN,
                Lon = f[12].Length > 0 ? Num(f[12]) : double.NaN,
                HeightM = Num(f[13]),
            });
        }
        return list;
    }

    // Great-circle distance in miles.
    // Known paging company histories: Arch (which took over PageNet and MobileMedia) merged with Metrocall
    // (which had bought PageMart/WebLink Wireless) into USA Mobility, renamed Spok in 2014. Verizon's paging
    // (the old AirTouch Paging) went to American Messaging in 2004.
    private static readonly (System.Text.RegularExpressions.Regex Pattern, string Carrier)[] CarrierMap =
    {
        (new(@"\bSPOK\b|USA MOBILITY|ARCH WIRELESS|ARCH COMMUNICATIONS|METROCALL|PAGEMART|WEBLINK WIRELESS|PAGING NETWORK|PAGENET|MOBILEMEDIA|MOBILE COMMUNICATIONS CORP", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled), "Spok"),
        (new(@"AMERICAN MESSAGING|AMS SPECTRUM|AIRTOUCH PAGING", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled), "American Messaging"),
        (new(@"SKYTEL", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled), "SkyTel"),
    };

    public static string CarrierFor(string licensee)
    {
        foreach ((System.Text.RegularExpressions.Regex pattern, string carrier) in CarrierMap)
        {
            if (pattern.IsMatch(licensee))
            {
                return carrier;
            }
        }
        return "";
    }

    public static double Miles(double lat1, double lon1, double lat2, double lon2)
    {
        const double r = 3958.8;
        double dLat = (lat2 - lat1) * Math.PI / 180, dLon = (lon2 - lon1) * Math.PI / 180;
        double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                   Math.Cos(lat1 * Math.PI / 180) * Math.Cos(lat2 * Math.PI / 180) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * r * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }
}
