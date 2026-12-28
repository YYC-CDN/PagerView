// Produced by MrBungle
// 2026-12-10

using System.Globalization;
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
                m.FrequencyHz > 0 ? (m.FrequencyHz / 1e6).ToString("0.0000", CultureInfo.InvariantCulture) : "",
                // Added in 0.10.13: an incomplete preview and the later complete update of the same page
                // share an id, and the last row with that id wins when the log is read. Older readers ignore
                // the two extra columns. "I" means the page was still incomplete; "C" means it was not.
                m.PageId > 0 ? m.PageId.ToString("X16", CultureInfo.InvariantCulture) : "",
                m.PageId > 0 ? (m.IsPreview ? "I" : "C") : "");
            File.AppendAllText(path, line + Environment.NewLine, Encoding.UTF8);
            LastError = null;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
        }
    }

    // Reads one line written by Write back into a page (null if the line is not a page line).
    public static PagerMessage? ParseLine(string line) => ParseLine(line, out _);

    public static PagerMessage? ParseLine(string line, out string label)
    {
        label = "";
        string[] f = line.TrimEnd('\r').Split('\t');
        if (f.Length < 8 || !DateTime.TryParseExact(f[0], "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out DateTime time))
        {
            return null;
        }
        if (!long.TryParse(f[2], NumberStyles.None, CultureInfo.InvariantCulture, out long capcode))
        {
            return null;
        }
        label = f[6];
        Enum.TryParse(f[3], out PageType type);
        double.TryParse(f.Length > 8 ? f[8] : "", NumberStyles.Float, CultureInfo.InvariantCulture, out double mhz);
        long pageId = 0;
        if (f.Length > 9)
        {
            long.TryParse(f[9], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out pageId);
        }
        bool preview = pageId > 0 && f.Length > 10 && f[10] == "I";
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
            PageId = pageId,
            IsPreview = preview,
        };
    }

    // Every logged page from 'from' up to (not including) 'to', oldest first, with the rule label that was
    // written beside it. Split pages already in the logs are put back together by PageStitcher. Enough of
    // the older logs are read to find the head of a tail whose head is just before 'from'.
    public static List<LoggedPage> ReadRecords(string folder, DateTime from, DateTime to, Func<PagerMessage, bool>? important = null)
    {
        var result = new List<LoggedPage>();
        if (to <= from)
        {
            return result;
        }
        DateTime earliest = from > DateTime.MinValue.AddDays(1)
            ? from - TimeSpan.FromSeconds(PageStitcher.DefaultLongGapSeconds)
            : from;
        var rows = new List<LoggedPage>();
        for (DateTime day = earliest.Date; day <= to.Date; day = day.AddDays(1))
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
                    if (ParseLine(line, out string label) is PagerMessage m)
                    {
                        rows.Add(new LoggedPage { Message = m, Label = label });
                    }
                }
            }
            catch (IOException)
            {
            }
        }
        foreach (LoggedPage page in PageStitcher.Stitch(rows, important: important))
        {
            if (page.Message.Time >= from && page.Message.Time < to)
            {
                result.Add(page);
            }
        }
        return result;
    }

    // Every logged page in the range, oldest first (the rule-free shortcut used by callers that do not
    // need the labels or a rule-based long-gap decision).
    public static List<PagerMessage> Read(string folder, DateTime from, DateTime to, Func<PagerMessage, bool>? important = null)
    {
        return ReadRecords(folder, from, to, important).Select(p => p.Message).ToList();
    }
}
