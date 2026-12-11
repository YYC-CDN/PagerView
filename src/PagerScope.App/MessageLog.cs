// Produced by MrBungle
// 2026-12-10

using System.Text;
using PagerScope.Core;

namespace PagerScope.App;

// Appends each decoded message to a daily tab-separated text file.
public sealed class MessageLog
{
    public string Folder { get; set; } = "";

    public string? LastError { get; private set; }

    public void Write(PagerMessage m, string label)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            string path = Path.Combine(Folder, "pages-" + m.Time.ToString("yyyy-MM-dd") + ".txt");
            string line = string.Join('\t',
                m.Time.ToString("yyyy-MM-dd HH:mm:ss"),
                m.Protocol,
                m.CapcodeText,
                m.Type.ToString(),
                m.Detail,
                m.HasErrors ? "ERR" : "",
                label.Replace('\t', ' '),
                m.Text.Replace('\t', ' '),
                // Added in 0.9.3, after the text so older readers still see the same first 8 columns.
                m.FrequencyHz > 0 ? (m.FrequencyHz / 1e6).ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture) : "");
            File.AppendAllText(path, line + Environment.NewLine, Encoding.UTF8);
            LastError = null;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
        }
    }

    // Reads one line written by Write back into a page (null if the line is not a page line).
    public static PagerMessage? ParseLine(string line)
    {
        string[] f = line.TrimEnd('\r').Split('\t');
        if (f.Length < 8 || !DateTime.TryParseExact(f[0], "yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out DateTime time))
        {
            return null;
        }
        if (!long.TryParse(f[2], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out long capcode))
        {
            return null;
        }
        Enum.TryParse(f[3], out PageType type);
        double.TryParse(f.Length > 8 ? f[8] : "", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double mhz);
        return new PagerMessage
        {
            Time = time,
            Protocol = f[1],
            Capcode = capcode,
            LongAddress = f[2].Length >= 9,
            Type = type,
            Detail = f[4],
            HasErrors = f[5] == "ERR",
            Text = f[7],
            FrequencyHz = mhz * 1e6,
        };
    }

    // Every logged page from 'from' up to (not including) 'to', oldest first. The log may be open for writing.
    public static List<PagerMessage> Read(string folder, DateTime from, DateTime to)
    {
        var pages = new List<PagerMessage>();
        for (DateTime day = from.Date; day <= to.Date; day = day.AddDays(1))
        {
            string path = Path.Combine(folder, "pages-" + day.ToString("yyyy-MM-dd") + ".txt");
            if (!File.Exists(path))
            {
                continue;
            }
            try
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var sr = new StreamReader(fs, Encoding.UTF8);
                string? line;
                while ((line = sr.ReadLine()) != null)
                {
                    if (ParseLine(line) is PagerMessage m && m.Time >= from && m.Time < to)
                    {
                        pages.Add(m);
                    }
                }
            }
            catch (IOException)
            {
            }
        }
        return pages;
    }
}
