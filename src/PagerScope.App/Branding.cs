// Produced by MrBungle
// 2026-12-10

namespace PagerScope.App;

/// <summary>Logo, icon and the start-up splash screen.</summary>
internal static class Branding
{
    public const string Version = "0.9.7";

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
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        using (var border = new Pen(Color.FromArgb(60, 200, 140), 3))
        {
            g.DrawRectangle(border, 1, 1, Width - 3, Height - 3);
        }
        g.ScaleTransform(_scale, _scale);
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        if (_logo != null) g.DrawImage(_logo, 48, 60, 400, 400);
        using var title = new Font("Segoe UI", 80f, FontStyle.Bold, GraphicsUnit.Pixel);
        using var sub = new Font("Segoe UI", 29f, FontStyle.Regular, GraphicsUnit.Pixel);
        using var small = new Font("Consolas", 20f, FontStyle.Regular, GraphicsUnit.Pixel);
        using var green = new SolidBrush(Color.FromArgb(190, 255, 220));
        using var dim = new SolidBrush(Color.FromArgb(90, 170, 130));
        g.DrawString("PagerView", title, green, 480, 110);
        g.DrawString("FLEX & POCSAG pager decoder", sub, dim, 492, 230);
        g.DrawString("v" + Branding.Version + "   by MrBungle", sub, dim, 492, 280);
        g.DrawString(_status, small, dim, 492, 400);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _logo?.Dispose();
        base.Dispose(disposing);
    }
}
