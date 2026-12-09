using System.Diagnostics;
using System.Runtime.InteropServices;

namespace PagerScope.App;

// "Report a problem / send feedback": the user sees and edits everything before it goes anywhere.
// Sending opens a pre-filled GitHub issue in their browser; nothing is sent in the background.
public sealed class ReportForm : Form
{
    private const string IssuesUrl = "https://github.com/YYC-CDN/PagerView/issues/new";
    private readonly TextBox _what = new() { Multiline = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical, Font = new Font("Segoe UI", 10f) };
    private readonly TextBox _details = new() { Multiline = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Both, WordWrap = false, Font = new Font("Consolas", 9f) };
    private readonly bool _crash;

    public ReportForm(Theme theme, string? crash = null)
    {
        _crash = crash != null;
        Text = _crash ? "PagerView hit a problem" : "Report a problem or send feedback";
        Icon = Branding.AppIcon;
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(640, 560);
        MinimumSize = new Size(480, 400);
        Font = new Font("Segoe UI", 9f);

        var intro = new Label
        {
            Dock = DockStyle.Top, Height = 52, Padding = new Padding(8, 8, 8, 0), UseMnemonic = false,
            Text = (_crash ? "Sorry, something went wrong. " : "") +
                   "Describe what happened or what you'd like, then press \"Send on GitHub\". It opens a new GitHub issue in your browser " +
                   "with this text filled in; you can still change it there. Nothing is sent until you submit it."
        };
        var whatLabel = new Label { Text = "What happened / your feedback:", Dock = DockStyle.Top, Height = 22, Padding = new Padding(8, 4, 0, 0) };
        var whatPanel = new Panel { Dock = DockStyle.Top, Height = 140, Padding = new Padding(8, 0, 8, 4) };
        whatPanel.Controls.Add(_what);
        var detailsLabel = new Label { Text = "Details that will be included (edit or delete anything):", Dock = DockStyle.Top, Height = 22, Padding = new Padding(8, 4, 0, 0) };
        var detailsPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8, 0, 8, 4) };
        detailsPanel.Controls.Add(_details);
        _details.Text = BuildDetails(crash);

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(6) };
        var send = new Button { Text = "Send on GitHub", AutoSize = true };
        var copy = new Button { Text = "Copy to clipboard", AutoSize = true };
        var close = new Button { Text = "Close", AutoSize = true, DialogResult = DialogResult.Cancel };
        send.Click += (_, _) => Send();
        copy.Click += (_, _) => { Clipboard.SetText(ReportText()); copy.Text = "Copied"; };
        buttons.Controls.Add(close);
        buttons.Controls.Add(send);
        buttons.Controls.Add(copy);
        CancelButton = close;

        Controls.Add(detailsPanel);
        Controls.Add(detailsLabel);
        Controls.Add(whatPanel);
        Controls.Add(whatLabel);
        Controls.Add(intro);
        Controls.Add(buttons);
        theme.Apply(this);
    }

    private static string BuildDetails(string? crash)
    {
        var lines = new List<string>
        {
            $"PagerView {Branding.Version}",
            $"Windows: {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})",
            $".NET: {RuntimeInformation.FrameworkDescription}",
        };
        string err = crash ?? LastErrors();
        if (err.Length > 0)
        {
            lines.Add("");
            lines.Add(crash != null ? "Error:" : "Last logged error:");
            lines.Add(err);
        }
        return Scrub(string.Join("\r\n", lines));
    }

    // The newest entry of Documents\PagerView\errors.txt, if any.
    private static string LastErrors()
    {
        try
        {
            string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "PagerView", "errors.txt");
            if (!File.Exists(path))
            {
                return "";
            }
            string all = File.ReadAllText(path).TrimEnd();
            int at = all.LastIndexOf("\r\n\r\n", StringComparison.Ordinal);
            return at >= 0 ? all[(at + 4)..] : all;
        }
        catch (Exception)
        {
            return "";
        }
    }

    // Keep the Windows user name and machine name out of the report.
    private static string Scrub(string text)
    {
        foreach (string s in new[] { Environment.UserName, Environment.MachineName })
        {
            if (!string.IsNullOrWhiteSpace(s) && s.Length > 1)
            {
                text = text.Replace(s, "<user>", StringComparison.OrdinalIgnoreCase);
            }
        }
        return text;
    }

    private string ReportText() => (_what.Text.Trim().Length > 0 ? _what.Text.Trim() : "(no description)") + "\r\n\r\n```\r\n" + _details.Text.Trim() + "\r\n```";

    private void Send()
    {
        string title = _what.Text.Trim().Split('\n')[0].Trim();
        if (title.Length == 0)
        {
            title = _crash ? "Crash report" : "Feedback";
        }
        if (title.Length > 80)
        {
            title = title[..80];
        }
        string body = ReportText();
        // Browsers and GitHub cut very long links, so keep the body to a safe size.
        if (body.Length > 6000)
        {
            body = body[..6000] + "\r\n...(cut)\r\n```";
        }
        string url = $"{IssuesUrl}?title={Uri.EscapeDataString((_crash ? "[crash] " : "") + title)}&body={Uri.EscapeDataString(body)}";
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Could not open the browser: " + ex.Message + "\n\nUse \"Copy to clipboard\" and paste it into an email or GitHub instead.", Text);
        }
    }
}
