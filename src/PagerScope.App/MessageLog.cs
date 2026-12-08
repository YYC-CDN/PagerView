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
                m.Text.Replace('\t', ' '));
            File.AppendAllText(path, line + Environment.NewLine, Encoding.UTF8);
            LastError = null;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
        }
    }
}
