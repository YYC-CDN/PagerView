// Produced by MrBungle
// 2026-12-10

namespace PagerScope.App;

/// <summary>Logo, icon and the start-up splash screen.</summary>
internal static class Branding
{
    public const string Version = "0.10.0";

    private static Icon? _icon;

    public static Icon? AppIcon
    {
        get
        {
            if (_icon == null)
            {
                using var s = typeof(Branding).Assembly.GetManifestResourceStream("PagerView.ico");
                if (s != null) _icon = new Icon(s);
            }
            return _icon;
        }
    }

    public static Image? SplashBackground()
    {
        var s = typeof(Branding).Assembly.GetManifestResourceStream("splash-bg.jpg");
        return s == null ? null : Image.FromStream(s);
    }

    public static Image? Logo()
    {
        var s = typeof(Branding).Assembly.GetManifestResourceStream("logo.png");
        return s == null ? null : Image.FromStream(s);
    }
}

/// <summary>Borderless window shown while the main window is being built.</summary>
internal sealed class SplashForm : Form
{
    private readonly Image? _logo = Branding.Logo();
    private readonly Image? _background = Branding.SplashBackground();
    private string _status = "Starting...";
    private readonly float _scale = 1f;

    public SplashForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = true;
        TopMost = true;
        // Twice the old 520 x 260 (Rob: the splash was tiny).
        // Drawn at 1040 x 520 and scaled with the Windows display scaling, but never wider than 80% of the screen.
        Rectangle screen = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1366, 728);
        // 0.8: Rob found the doubled splash a bit too big (2026-12-11), so 832 x 416 at 100% scaling.
        _scale = Math.Min(DeviceDpi / 96f * 0.8f, Math.Min(screen.Width * 0.8f / 1040f, screen.Height * 0.8f / 520f));
        Size = new Size((int)(1040 * _scale), (int)(520 * _scale));
        BackColor = Color.FromArgb(12, 20, 18);
        DoubleBuffered = true;
        Text = "PagerView";
        Icon = Branding.AppIcon;
    }

    public void SetStatus(string text)
    {
        _status = text;
        Invalidate();
        Update();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        g.ScaleTransform(_scale, _scale);
        // Rob's "Glowing Pager in a Moody Hospital Corridor" (made with an image generator, 2026-12-11),
        // with the right side darkened for the title (assets/splash-bg.jpg). The old logo is the fallback.
        if (_background != null)
        {
            g.DrawImage(_background, 0, 0, 1040, 520);
        }
        else if (_logo != null)
        {
            g.DrawImage(_logo, 48, 60, 400, 400);
        }
        using var title = new Font("Segoe UI", 64f, FontStyle.Bold, GraphicsUnit.Pixel);
        using var sub = new Font("Segoe UI", 22f, FontStyle.Regular, GraphicsUnit.Pixel);
        using var small = new Font("Consolas", 15f, FontStyle.Bold, GraphicsUnit.Pixel);
        using var green = new SolidBrush(Color.FromArgb(190, 255, 200));
        using var dim = new SolidBrush(Color.FromArgb(140, 210, 160));
        using var faint = new SolidBrush(Color.FromArgb(110, 190, 140));
        using var shadow = new SolidBrush(Color.FromArgb(170, 0, 0, 0));
        void Text(string t, Font f, Brush b, float x, float y)
        {
            g.DrawString(t, f, shadow, x + 2, y + 2);
            g.DrawString(t, f, b, x, y);
        }
        Text("PagerView", title, green, 605, 140);
        Text("FLEX & POCSAG pager decoder", sub, dim, 615, 235);
        Text("v" + Branding.Version + "   by MrBungle", sub, dim, 615, 270);
        Text(_status, small, faint, 615, 455);
        g.ResetTransform();
        using var border = new Pen(Color.FromArgb(60, 200, 140), 2);
        g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _logo?.Dispose();
            _background?.Dispose();
        }
        base.Dispose(disposing);
    }
}

// Help > About PagerView (Rob, 2026-12-11): the splash picture with the about text on it.
// Click the GitHub link to open it; click anywhere else, or press Esc / Enter, to close.
internal sealed class AboutForm : Form
{
    private readonly Image? _background = Branding.SplashBackground();
    private readonly float _scale;
    private readonly string _url;
    private RectangleF _linkRect;
    private bool _overLink;

    public AboutForm(string url)
    {
        _url = url;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = false;
        KeyPreview = true;
        Rectangle screen = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1366, 728);
        // Same size as the splash (832 x 416 at 100% scaling).
        _scale = Math.Min(DeviceDpi / 96f * 0.8f, Math.Min(screen.Width * 0.8f / 1040f, screen.Height * 0.8f / 520f));
        Size = new Size((int)(1040 * _scale), (int)(520 * _scale));
        BackColor = Color.FromArgb(12, 20, 18);
        DoubleBuffered = true;
        Text = "About PagerView";
        Icon = Branding.AppIcon;
        KeyDown += (_, e) =>
        {
            if (e.KeyCode is Keys.Escape or Keys.Enter or Keys.Space)
            {
                Close();
            }
        };
        MouseMove += (_, e) =>
        {
            bool over = _linkRect.Contains(e.X / _scale, e.Y / _scale);
            if (over != _overLink)
            {
                _overLink = over;
                Cursor = over ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        };
        MouseUp += (_, e) =>
        {
            if (e.Button != MouseButtons.Left)
            {
                return;
            }
            if (_linkRect.Contains(e.X / _scale, e.Y / _scale))
            {
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(_url) { UseShellExecute = true });
                }
                catch
                {
                    // No browser to open it with.
                }
            }
            Close();
        };
        Deactivate += (_, _) => Close();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        g.ScaleTransform(_scale, _scale);
        if (_background != null)
        {
            g.DrawImage(_background, 0, 0, 1040, 520);
        }
        using var title = new Font("Segoe UI", 64f, FontStyle.Bold, GraphicsUnit.Pixel);
        using var sub = new Font("Segoe UI", 22f, FontStyle.Regular, GraphicsUnit.Pixel);
        using var body = new Font("Segoe UI", 17f, FontStyle.Regular, GraphicsUnit.Pixel);
        using var link = new Font("Segoe UI", 17f, _overLink ? FontStyle.Underline : FontStyle.Regular, GraphicsUnit.Pixel);
        using var small = new Font("Consolas", 15f, FontStyle.Bold, GraphicsUnit.Pixel);
        using var green = new SolidBrush(Color.FromArgb(190, 255, 200));
        using var dim = new SolidBrush(Color.FromArgb(140, 210, 160));
        using var faint = new SolidBrush(Color.FromArgb(110, 190, 140));
        using var linkBrush = new SolidBrush(_overLink ? Color.FromArgb(200, 255, 255) : Color.FromArgb(120, 220, 230));
        using var shadow = new SolidBrush(Color.FromArgb(170, 0, 0, 0));
        void Text(string t, Font f, Brush b, float x, float y)
        {
            g.DrawString(t, f, shadow, x + 2, y + 2);
            g.DrawString(t, f, b, x, y);
        }
        Text("PagerView", title, green, 605, 80);
        Text("FLEX & POCSAG pager decoder", sub, dim, 615, 175);
        Text("v" + Branding.Version + "   by MrBungle", sub, dim, 615, 210);
        Text("Copyright (C) 2026 MrBungle", body, dim, 615, 270);
        Text("Free software under the GNU General", body, dim, 615, 298);
        Text("Public License v3 or later (LICENSE.txt).", body, dim, 615, 322);
        Text("It comes with NO WARRANTY.", body, dim, 615, 346);
        string shown = _url.Replace("https://", "");
        SizeF size = g.MeasureString(shown, link);
        _linkRect = new RectangleF(615, 385, size.Width, size.Height);
        Text(shown, link, linkBrush, 615, 385);
        Text("Click or press Esc to close", small, faint, 615, 455);
        g.ResetTransform();
        using var border = new Pen(Color.FromArgb(60, 200, 140), 2);
        g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _background?.Dispose();
        }
        base.Dispose(disposing);
    }
}
