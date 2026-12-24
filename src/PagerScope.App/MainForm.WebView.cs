// Produced by MrBungle
// 2026-12-23

using System.Text;
using PagerScope.Core;
using QRCoder;

namespace PagerScope.App;

// Phone and tablet view (View > Phone and tablet view...): PagerView serves a read-only live page on the home
// network. Scan the QR code with a phone or iPad and the newest pages, favorites and channel status show up
// in its browser, updated every couple of seconds. Nothing is installed on the phone.
public sealed partial class MainForm
{
    private WebView? _web;
    private volatile string _webJson = "{\"v\":0,\"running\":false,\"today\":0,\"last\":\"\",\"channels\":[],\"fav\":[],\"all\":[]}";
    private volatile int _webVersion;
    private string _webBody = "";
    private DateTime _webBuiltUtc;
    private Form? _webForm;

    private void InitWebView()
    {
        if (_settings.WebViewKey.Length < 8)
        {
            _settings.WebViewKey = WebView.NewKey();
            _settings.Save();
        }
        AddSetting("General", new SettingHeading("Phone and tablet view"));
        AddSetting("General", new SettingToggle("Show pages on a phone or tablet on your home Wi-Fi",
            "PagerView serves a read-only page with the newest pages, favorites and channel status. Open it by scanning the QR code " +
            "(View > Phone and tablet view). Only devices on your home network with the link can see it.",
            () => _settings.WebViewEnabled, SetWebViewEnabled));
        AddSetting("General", new SettingButtons("", null, new (Func<string>, Action)[] { (() => "Show the QR code...", ShowWebViewWindow) }));
        if (_settings.WebViewEnabled)
        {
            StartWebView(quiet: true);
        }
        FormClosed += (_, _) => _web?.Dispose();
    }

    private void SetWebViewEnabled(bool on)
    {
        _settings.WebViewEnabled = on;
        _settings.Save();
        if (_settingsForm is { IsDisposed: false } sf)
        {
            BeginInvoke(sf.RefreshAll);
        }
        if (on)
        {
            StartWebView(quiet: false);
        }
        else
        {
            _web?.Dispose();
            _web = null;
            _statusText.Text = "Phone and tablet view is off.";
        }
    }

    private void StartWebView(bool quiet)
    {
        _web?.Dispose();
        _web = new WebView(_settings.WebViewPort, _settings.WebViewKey, () => WebViewPage.Html, WebData);
        if (!_web.Start())
        {
            string error = _web.Error ?? "";
            _web = null;
            _statusText.Text = "Phone and tablet view could not start: " + error;
            if (!quiet)
            {
                MessageBox.Show(this, "The phone and tablet view could not start.\n\n" + error, Text);
            }
            return;
        }
        _webBuiltUtc = DateTime.MinValue;
        if (!quiet)
        {
            _statusText.Text = "Phone and tablet view is on: " + WebViewLink();
        }
    }

    private string WebViewLink()
    {
        string host = WebView.LocalAddress() ?? Environment.MachineName;
        return $"http://{host}:{_settings.WebViewPort}/?k={_settings.WebViewKey}";
    }

    // Called on the server's thread: hands out the snapshot the main timer last built.
    private string WebData(string query)
    {
        int v = -1;
        foreach (string part in query.Split('&'))
        {
            if (part.StartsWith("v=") && int.TryParse(part[2..], out int n))
            {
                v = n;
            }
        }
        return v == _webVersion ? $"{{\"v\":{v},\"same\":true}}" : _webJson;
    }

    // From the main timer: rebuild the snapshot once a second while a phone has asked for it lately.
    private void UpdateWebView()
    {
        if (_web == null || (DateTime.UtcNow - _web.LastRequestUtc).TotalSeconds > 60 || (DateTime.UtcNow - _webBuiltUtc).TotalSeconds < 1)
        {
            return;
        }
        _webBuiltUtc = DateTime.UtcNow;
        var fav = new List<Entry>();
        var all = new List<Entry>();
        int today = 0;
        DateTime day = DateTime.Today;
        DateTime? last = null;
        for (int i = _all.Count - 1; i >= 0; i--)
        {
            Entry e = _all[i];
            if (e.Hidden != null || !Passes(e))
            {
                continue;
            }
            if (e.Message.Time >= day)
            {
                today++;
            }
            last ??= e.Message.Time;
            if (e.InFavPane)
            {
                if (fav.Count < 300) fav.Add(e);
            }
            else if (all.Count < 300)
            {
                all.Add(e);
            }
            if (e.Message.Time < day && fav.Count >= 300 && all.Count >= 300)
            {
                break;
            }
        }
        var sb = new StringBuilder();
        sb.Append(",\"running\":").Append(_running ? "true" : "false");
        sb.Append(",\"today\":").Append(today);
        sb.Append(",\"last\":").Append(WebView.Json(last?.ToString("h:mm tt") ?? ""));
        sb.Append(",\"channels\":[");
        DateTime hourAgo = DateTime.UtcNow.AddHours(-1);
        bool firstCh = true;
        foreach (double hz in _settings.Channels.OrderBy(h => h))
        {
            long k = ChannelKey(hz);
            int count = _carrierPages.TryGetValue(k, out Queue<DateTime>? q) ? q.Count(t => t >= hourAgo) : 0;
            if (!firstCh) sb.Append(',');
            firstCh = false;
            sb.Append("{\"f\":").Append(WebView.Json(k.ToString())).Append(",\"name\":").Append(WebView.Json(ChannelName(hz)))
              .Append(",\"count\":").Append(count).Append(",\"quiet\":").Append(_carrierQuiet.Contains(k) ? "true" : "false").Append('}');
        }
        sb.Append(']');
        AppendPages(sb, "fav", fav);
        AppendPages(sb, "all", all);
        string body = sb.ToString();
        if (body != _webBody)
        {
            _webBody = body;
            int v = _webVersion + 1;
            _webJson = "{\"v\":" + v + body + "}";
            _webVersion = v;
        }
    }

    private void AppendPages(StringBuilder sb, string name, List<Entry> pages)
    {
        sb.Append(",\"").Append(name).Append("\":[");
        for (int i = 0; i < pages.Count; i++)
        {
            PagerMessage m = pages[i].Message;
            string text = m.Type == PageType.Tone ? "(tone only)" : PageTidy.Clean(m.Text)
                .Replace("<CR><LF>", "\n").Replace("<LF>", "\n").Replace("<CR>", "\n").Trim();
            if (i > 0) sb.Append(',');
            sb.Append("{\"id\":").Append(WebView.Json($"{m.Time.Ticks}-{m.Capcode}"))
              .Append(",\"t\":").Append(WebView.Json(m.Time.ToString("h:mm tt")))
              .Append(",\"d\":").Append(WebView.Json(m.Time.ToString("yyyy-MM-dd")))
              .Append(",\"c\":").Append(WebView.Json(m.FrequencyHz > 0 ? ChannelName(m.FrequencyHz) : m.Protocol))
              .Append(",\"f\":").Append(WebView.Json(ChannelKey(m.FrequencyHz).ToString()))
              .Append(",\"mhz\":").Append(WebView.Json(m.FrequencyHz > 0 ? (m.FrequencyHz / 1e6).ToString("0.0000") : ""))
              .Append(",\"cap\":").Append(WebView.Json(pages[i].CapcodeCell))
              .Append(",\"text\":").Append(WebView.Json(text)).Append('}');
        }
        sb.Append(']');
    }

    // View > Phone and tablet view...: on/off, the QR code and the link.
    private void ShowWebViewWindow()
    {
        if (_webForm is { IsDisposed: false })
        {
            _webForm.Activate();
            return;
        }
        // Opening this window is the "turn it on" step (MrBungle, 2026-12-23): no box to tick first.
        if (_web == null)
        {
            SetWebViewEnabled(true);
        }
        var form = new Form
        {
            Text = "Phone and tablet view",
            Icon = Branding.AppIcon,
            StartPosition = FormStartPosition.CenterScreen,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            ShowInTaskbar = false,
            Font = new Font("Segoe UI", 10f),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(12),
        };
        // Everything stacks top to bottom and the window grows to fit, so no text is cut off at any Windows text size.
        int width = LogicalToDeviceUnits(440);
        var stack = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill };
        var on = new Label { AutoSize = true, MaximumSize = new Size(width, 0), Margin = new Padding(0, 0, 0, 8), Font = new Font(form.Font, FontStyle.Bold) };
        int qr = LogicalToDeviceUnits(280);
        var picture = new PictureBox { Size = new Size(qr, qr), SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.White, Margin = new Padding((width - qr) / 2, 0, 0, 8) };
        var link = new TextBox { Width = width, ReadOnly = true, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(0, 0, 0, 8) };
        Label Para(string text) => new() { Text = text, AutoSize = true, MaximumSize = new Size(width, 0), Margin = new Padding(0, 0, 0, 8) };
        var help1 = Para("Point your phone or iPad camera at the code and tap the link. In Safari, Share > Add to Home Screen makes it open full screen like an app.");
        var help2 = Para("The page is read-only and only works on your home network while PagerView is running. The first time, Windows may ask whether PagerView can use the network: allow it on private networks.");
        var help3 = Para("Make a new link stops old links from working (for example after showing it to someone).");
        var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 4, 0, 0) };
        var copy = new Button { Text = "Copy link", AutoSize = true };
        var renew = new Button { Text = "Make a new link", AutoSize = true };
        var off = new Button { Text = "Turn it off", AutoSize = true };
        var close = new Button { Text = "Close", AutoSize = true, MinimumSize = new Size(LogicalToDeviceUnits(90), 0), DialogResult = DialogResult.Cancel };
        buttons.Controls.AddRange(new Control[] { copy, renew, off, close });
        void Refresh()
        {
            bool live = _web != null;
            link.Text = live ? WebViewLink() : "Tick the box above to turn it on.";
            picture.Image?.Dispose();
            picture.Image = live ? MakeQr(link.Text) : null;
            picture.Visible = live;
            copy.Enabled = renew.Enabled = live;
            on.Text = live ? "On: scan this code with your phone or iPad." : "Off. The phone and tablet view is not running.";
            off.Text = live ? "Turn it off" : "Turn it on";
        }
        off.Click += (_, _) =>
        {
            SetWebViewEnabled(_web == null);
            Refresh();
        };
        copy.Click += (_, _) => Clipboard.SetText(link.Text);
        renew.Click += (_, _) =>
        {
            _settings.WebViewKey = WebView.NewKey();
            _settings.Save();
            StartWebView(quiet: false);
            Refresh();
        };
        close.Click += (_, _) => form.Close();
        form.CancelButton = close;
        stack.Controls.AddRange(new Control[] { on, picture, link, help1, help2, help3, buttons });
        form.Controls.Add(stack);
        _theme.Apply(form);
        picture.BackColor = Color.White;
        Refresh();
        form.FormClosed += (_, _) => picture.Image?.Dispose();
        _webForm = form;
        form.Show(this);
    }

    private static Image? MakeQr(string text)
    {
        try
        {
            using var gen = new QRCodeGenerator();
            using QRCodeData data = gen.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
            byte[] png = new PngByteQRCode(data).GetGraphic(10);
            using var ms = new MemoryStream(png);
            return new Bitmap(Image.FromStream(ms));
        }
        catch (Exception)
        {
            return null;
        }
    }
}
