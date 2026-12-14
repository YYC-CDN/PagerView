// Produced by MrBungle
// 2026-12-12
using System.Drawing.Drawing2D;

namespace PagerScope.App;

// Touch mode's own look (0.10.5): dark, rounded, big. These controls paint themselves and are skipped by the
// normal themes (Tag "keep-colour").
internal static class TouchStyle
{
    public static readonly Color Back = Color.FromArgb(13, 17, 23);
    public static readonly Color Panel = Color.FromArgb(22, 27, 34);
    public static readonly Color Button = Color.FromArgb(31, 38, 48);
    public static readonly Color Border = Color.FromArgb(43, 52, 64);
    public static readonly Color Text = Color.FromArgb(230, 237, 243);
    public static readonly Color Muted = Color.FromArgb(154, 167, 180);
    public static readonly Color Green = Color.FromArgb(46, 160, 67);
    public static readonly Color Red = Color.FromArgb(201, 60, 55);
    public static readonly Color Blue = Color.FromArgb(31, 111, 235);
    public static readonly Color BlueDim = Color.FromArgb(31, 58, 95);
    public static readonly Color Readout = Color.FromArgb(87, 227, 137);
    public static readonly Color Cyan = Color.FromArgb(127, 212, 255);
    public static readonly Color Amber = Color.FromArgb(242, 204, 96);
    public static readonly Color Row = Color.FromArgb(13, 17, 23);
    public static readonly Color RowAlt = Color.FromArgb(16, 21, 28);
    public static readonly Color Line = Color.FromArgb(29, 37, 48);

    public static GraphicsPath Round(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 1)
        {
            p.AddRectangle(r);
            return p;
        }
        p.AddArc(r.Left, r.Top, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}

internal enum TouchIcon { None, Waterfall, Channels, Dongle, Stats, Rules, ZoomIn, ZoomOut, Newest, Exit, Menu, Settings }

internal class TouchButton : Control
{
    private bool _down;

    public TouchButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        Tag = "keep-colour";
        Font = new Font("Segoe UI", 12f, FontStyle.Bold);
        Cursor = Cursors.Hand;
        BackColor = TouchStyle.Panel;
        ForeColor = TouchStyle.Text;
    }

    public Color Fill { get; set; } = TouchStyle.Button;
    public Color Edge { get; set; } = TouchStyle.Border;
    public float Radius { get; set; } = 12;
    public TouchIcon Icon { get; set; }
    public bool Checked { get => _checked; set { _checked = value; Invalidate(); } }
    private bool _checked;

    protected virtual bool DrawsOwnText => false;

    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _down = true; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _down = false; Invalidate(); }
    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? TouchStyle.Panel);
        Color fill = _checked ? TouchStyle.BlueDim : Fill;
        Color edge = _checked ? TouchStyle.Blue : Edge;
        if (_down)
        {
            fill = ControlPaint.Light(fill, 0.25f);
        }
        if (!Enabled)
        {
            fill = Color.FromArgb(120, fill);
        }
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using (GraphicsPath path = TouchStyle.Round(r, Radius))
        using (var b = new SolidBrush(fill))
        using (var pen = new Pen(edge))
        {
            g.FillPath(b, path);
            g.DrawPath(pen, path);
        }
        Rectangle text = ClientRectangle;
        // Too short for icon + text (rail buttons shrink on small screens): show the text only.
        if (Icon != TouchIcon.None && (Text.Length == 0 || Height >= 58))
        {
            bool stacked = Text.Length > 0;
            float size = Math.Min(28, Height * 0.4f);
            var box = stacked
                ? new RectangleF((Width - size) / 2, Height * 0.16f, size, size)
                : new RectangleF((Width - size) / 2, (Height - size) / 2, size, size);
            DrawIcon(g, Icon, box, ForeColor);
            text = stacked ? new Rectangle(0, (int)(box.Bottom + 2), Width, Height - (int)box.Bottom - 6) : Rectangle.Empty;
        }
        if (!DrawsOwnText && Text.Length > 0 && text.Height > 0)
        {
            TextRenderer.DrawText(g, Text, Font, text, ForeColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
        }
    }

    public static void DrawIcon(Graphics g, TouchIcon icon, RectangleF b, Color c)
    {
        using var pen = new Pen(c, Math.Max(2f, b.Width / 12f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        float l = b.Left, t = b.Top, w = b.Width, h = b.Height;
        PointF P(float x, float y) => new(l + x * w, t + y * h);
        switch (icon)
        {
            case TouchIcon.Waterfall:
                for (int i = 0; i < 4; i++)
                {
                    g.DrawLine(pen, P(0.1f, 0.15f + i * 0.23f), P(0.9f, 0.15f + i * 0.23f));
                }
                break;
            case TouchIcon.Menu:
                for (int i = 0; i < 3; i++)
                {
                    g.DrawLine(pen, P(0.1f, 0.2f + i * 0.3f), P(0.9f, 0.2f + i * 0.3f));
                }
                break;
            case TouchIcon.Channels:
                g.DrawLine(pen, P(0.1f, 0.2f), P(0.9f, 0.2f));
                g.DrawLine(pen, P(0.1f, 0.5f), P(0.6f, 0.5f));
                g.DrawLine(pen, P(0.1f, 0.8f), P(0.35f, 0.8f));
                g.DrawLines(pen, new[] { P(0.7f, 0.62f), P(0.85f, 0.75f), P(0.7f, 0.88f) });
                break;
            case TouchIcon.Dongle:
                g.DrawRectangle(pen, l + 0.3f * w, t + 0.08f * h, 0.4f * w, 0.42f * h);
                g.DrawLines(pen, new[] { P(0.4f, 0.5f), P(0.4f, 0.75f), P(0.5f, 0.92f), P(0.6f, 0.75f), P(0.6f, 0.5f) });
                break;
            case TouchIcon.Stats:
                g.DrawLine(pen, P(0.2f, 0.9f), P(0.2f, 0.5f));
                g.DrawLine(pen, P(0.45f, 0.9f), P(0.45f, 0.15f));
                g.DrawLine(pen, P(0.7f, 0.9f), P(0.7f, 0.6f));
                g.DrawLine(pen, P(0.05f, 0.9f), P(0.95f, 0.9f));
                break;
            case TouchIcon.Rules:
            {
                var pts = new PointF[10];
                for (int i = 0; i < 10; i++)
                {
                    double a = -Math.PI / 2 + i * Math.PI / 5;
                    float rr = i % 2 == 0 ? 0.48f : 0.2f;
                    pts[i] = P(0.5f + rr * (float)Math.Cos(a), 0.54f + rr * (float)Math.Sin(a));
                }
                g.DrawPolygon(pen, pts);
                break;
            }
            case TouchIcon.ZoomIn:
            case TouchIcon.ZoomOut:
                g.DrawEllipse(pen, l + 0.08f * w, t + 0.08f * h, 0.58f * w, 0.58f * h);
                g.DrawLine(pen, P(0.6f, 0.6f), P(0.92f, 0.92f));
                g.DrawLine(pen, P(0.24f, 0.37f), P(0.5f, 0.37f));
                if (icon == TouchIcon.ZoomIn)
                {
                    g.DrawLine(pen, P(0.37f, 0.24f), P(0.37f, 0.5f));
                }
                break;
            case TouchIcon.Newest:
                g.DrawLine(pen, P(0.15f, 0.12f), P(0.85f, 0.12f));
                g.DrawLine(pen, P(0.5f, 0.3f), P(0.5f, 0.9f));
                g.DrawLines(pen, new[] { P(0.25f, 0.55f), P(0.5f, 0.3f), P(0.75f, 0.55f) });
                break;
            case TouchIcon.Settings:
                // A gear: ring plus eight teeth.
                g.DrawEllipse(pen, l + 0.28f * w, t + 0.28f * h, 0.44f * w, 0.44f * h);
                for (int i = 0; i < 8; i++)
                {
                    double a = i * Math.PI / 4;
                    g.DrawLine(pen, P(0.5f + 0.3f * (float)Math.Cos(a), 0.5f + 0.3f * (float)Math.Sin(a)), P(0.5f + 0.46f * (float)Math.Cos(a), 0.5f + 0.46f * (float)Math.Sin(a)));
                }
                break;
            case TouchIcon.Exit:
                g.DrawRectangle(pen, l + 0.1f * w, t + 0.15f * h, 0.8f * w, 0.7f * h);
                g.DrawLine(pen, P(0.1f, 0.33f), P(0.9f, 0.33f));
                break;
        }
    }
}

// The big frequency box: MHz in green, the channel's name underneath. Tap it to type a frequency.
internal sealed class TouchReadout : TouchButton
{
    public string Sub { get => _sub; set { if (_sub != value) { _sub = value; Invalidate(); } } }
    private string _sub = "";
    private readonly Font _big = new("Consolas", 22f, FontStyle.Bold);
    private readonly Font _small = new("Segoe UI", 9f);

    public TouchReadout()
    {
        Fill = Color.FromArgb(5, 9, 13);
    }

    protected override bool DrawsOwnText => true;

    protected override void OnPaint(PaintEventArgs e)
    {
        string text = Text;
        base.OnPaint(e);
        var top = new Rectangle(0, 2, Width, Height * 62 / 100);
        var bottom = new Rectangle(0, top.Bottom - 4, Width, Height - top.Bottom);
        TextRenderer.DrawText(e.Graphics, text, _big, top, TouchStyle.Readout, TextFormatFlags.HorizontalCenter | TextFormatFlags.Bottom | TextFormatFlags.NoPadding);
        TextRenderer.DrawText(e.Graphics, _sub, _small, bottom, TouchStyle.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.EndEllipsis);
    }
}

// A rounded bar meter with a label on the left and the reading on the right.
internal sealed class TouchMeter : Control
{
    public TouchMeter()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Tag = "keep-colour";
        Font = new Font("Segoe UI", 10f);
        BackColor = TouchStyle.Panel;
    }

    public string Label { get; set; } = "";
    public string Reading { get; set; } = "";
    public float Value { get; set; }
    public Color Bar { get; set; } = TouchStyle.Green;

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);
        int labelW = 56, readW = 150;
        TextRenderer.DrawText(g, Label, Font, new Rectangle(0, 0, labelW, Height), TouchStyle.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
        var track = new RectangleF(labelW, Height * 0.18f, Math.Max(10, Width - labelW - readW - 8), Height * 0.64f);
        using (GraphicsPath p = TouchStyle.Round(track, track.Height / 2))
        using (var b = new SolidBrush(Color.FromArgb(5, 9, 13)))
        {
            g.FillPath(b, p);
        }
        float v = Math.Clamp(Value, 0f, 1f);
        if (v > 0.01f)
        {
            var fill = new RectangleF(track.Left, track.Top, Math.Max(track.Height, track.Width * v), track.Height);
            using GraphicsPath p = TouchStyle.Round(fill, track.Height / 2);
            using var b = new SolidBrush(Bar);
            g.FillPath(b, p);
        }
        using var bold = new Font(Font, FontStyle.Bold);
        TextRenderer.DrawText(g, Reading, bold, new Rectangle((int)track.Right + 8, 0, readW, Height), TouchStyle.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
    }
}

// "FLEX sync" pill with a coloured dot.
internal sealed class TouchPill : TouchButton
{
    public Color Dot { get => _dot; set { if (_dot != value) { _dot = value; Invalidate(); } } }
    private Color _dot = TouchStyle.Muted;

    protected override bool DrawsOwnText => true;

    protected override void OnPaint(PaintEventArgs e)
    {
        string text = Text;
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var b = new SolidBrush(_dot))
        {
            e.Graphics.FillEllipse(b, 14, Height / 2 - 7, 14, 14);
        }
        TextRenderer.DrawText(e.Graphics, text, Font, new Rectangle(34, 0, Width - 40, Height), ForeColor, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
    }
}
