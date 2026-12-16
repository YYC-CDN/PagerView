// Produced by MrBungle
// 2026-12-15

using System.Text;

namespace PagerScope.App;

// Capcode directory (0.10.8, MrBungle 2026-12-15; idea from the 2026 PDW fork): names for capcodes, kept apart
// from the rules. Shown in the Label column when no rule label applies. Stored as a plain CSV in
// %AppData%\PagerView\capcodes.csv (so backups include it): Capcode,Name,Notes.
internal sealed class CapcodeDirectory
{
    public sealed class Entry
    {
        public long Capcode { get; set; }
        public string Name { get; set; } = "";
        public string Notes { get; set; } = "";
    }

    public static string DefaultPath => Path.Combine(Backup.AppDataFolder, "capcodes.csv");

    private readonly Dictionary<long, Entry> _map = new();

    public int Count => _map.Count;

    public IEnumerable<Entry> Entries => _map.Values.OrderBy(e => e.Capcode);

    public string? NameOf(long capcode) => _map.TryGetValue(capcode, out Entry? e) && e.Name.Length > 0 ? e.Name : null;

    public Entry? Find(long capcode) => _map.TryGetValue(capcode, out Entry? e) ? e : null;

    public void Set(long capcode, string name, string notes)
    {
        name = name.Trim();
        notes = notes.Trim();
        if (name.Length == 0 && notes.Length == 0)
        {
            _map.Remove(capcode);
            return;
        }
        _map[capcode] = new Entry { Capcode = capcode, Name = name, Notes = notes };
    }

    public void Remove(long capcode) => _map.Remove(capcode);

    public void Clear() => _map.Clear();

    public static bool TryParseCapcode(string text, out long capcode)
    {
        string digits = new string(text.Where(char.IsDigit).ToArray());
        capcode = 0;
        return digits.Length is > 0 and <= 10 && long.TryParse(digits, out capcode);
    }

    public static CapcodeDirectory Load(string path)
    {
        var d = new CapcodeDirectory();
        try
        {
            if (File.Exists(path))
            {
                d.Import(path);
            }
        }
        catch (Exception)
        {
        }
        return d;
    }

    // Adds or updates every row (a capcode that is already listed gets the new name; duplicates collapse).
    // Returns (added, updated). Accepts a header row and quoted fields; extra columns are ignored.
    public (int Added, int Updated) Import(string path)
    {
        int added = 0, updated = 0;
        foreach (string line in File.ReadAllLines(path))
        {
            List<string> f = SplitCsv(line);
            if (f.Count == 0 || !TryParseCapcode(f[0], out long cap) || f[0].Trim().Any(char.IsLetter))
            {
                continue; // header or junk
            }
            string name = f.Count > 1 ? f[1] : "";
            string notes = f.Count > 2 ? string.Join(", ", f.Skip(2).Where(x => x.Trim().Length > 0)) : "";
            if (_map.ContainsKey(cap))
            {
                updated++;
            }
            else
            {
                added++;
            }
            Set(cap, name, notes);
        }
        return (added, updated);
    }

    public void Save(string path)
    {
        var sb = new StringBuilder("Capcode,Name,Notes\r\n");
        foreach (Entry e in Entries)
        {
            sb.Append(e.Capcode).Append(',').Append(Quote(e.Name)).Append(',').Append(Quote(e.Notes)).Append("\r\n");
        }
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temp = path + ".tmp";
        File.WriteAllText(temp, sb.ToString(), new UTF8Encoding(true));
        File.Move(temp, path, true);
    }

    private static string Quote(string s) => s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) < 0 ? s : "\"" + s.Replace("\"", "\"\"") + "\"";

    private static List<string> SplitCsv(string line)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(line))
        {
            return result;
        }
        var cur = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < line.Length && line[i + 1] == '"')
                {
                    cur.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    quoted = false;
                }
                else
                {
                    cur.Append(c);
                }
            }
            else if (c == '"')
            {
                quoted = true;
            }
            else if (c == ',' || c == ';' || c == '\t')
            {
                result.Add(cur.ToString().Trim());
                cur.Clear();
            }
            else
            {
                cur.Append(c);
            }
        }
        result.Add(cur.ToString().Trim());
        return result;
    }
}
