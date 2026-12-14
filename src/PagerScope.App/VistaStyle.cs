// Produced by MrBungle
// 2026-12-11

using System.Drawing.Drawing2D;
using System.Runtime.CompilerServices;

namespace PagerScope.App;

// The hand-painted parts of the Vista theme (MrBungle, 2026-12-11: "make this awesome and realistic"):
// glossy toolbar bands, Aero buttons, glass meters and Explorer-style list highlights.
// Everything here only draws while the Vista theme is active; the other themes are untouched.
public static class VistaStyle
{
    // Panels painted as Vista toolbar bands. Their labels and sub-panels go transparent to show it.
    private static readonly HashSet<Control> Bands = new();

    public static bool On => Theme.Current.IsVista;

    public static GraphicsPath Round(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        float d = Math.Max(1f, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
        path.AddArc(r.Left, r.Top, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    // Paints whatever is behind a control (the band gradient), so rounded corners blend in.
    public static void PaintParent(Graphics g, Control c)
    {
        try
        {
            ButtonRenderer.DrawParentBackground(g, c.ClientRectangle, c);
        }
        catch (Exception)
        {
            using var b = new SolidBrush(c.Parent?.BackColor is { A: 255 } pc ? pc : Theme.Current.Back);
            g.FillRectangle(b, c.ClientRectangle);
        }
    }

    // ---- Toolbar bands -------------------------------------------------------------------------

    public static void RegisterBand(Control band, bool toolbar)
    {
        if (!Bands.Add(band))
        {
            return;
        }
        band.Paint += (_, e) =>
        {
            if (On)
            {
                PaintBand(e.Graphics, band.ClientRectangle, toolbar);
            }
        };
        band.Resize += (_, _) => band.Invalidate(true);
    }

    public static void PaintBand(Graphics g, Rectangle r, bool toolbar)
    {
        if (r.Width <= 0 || r.Height <= 0)
        {
            return;
        }
        Color top = toolbar ? Color.FromArgb(250, 252, 255) : Color.FromArgb(248, 251, 255);
        Color bottom = toolbar ? Color.FromArgb(193, 212, 236) : Color.FromArgb(210, 225, 243);
        using (var brush = new LinearGradientBrush(r, top, bottom, LinearGradientMode.Vertical))
        {
            // A soft "glass" step a third of the way down, like the Vista Explorer command bar.
            var blend = new ColorBlend(4)
            {
                Colors = new[] { top, Color.FromArgb(234, 241, 250), Color.FromArgb(216, 229, 245), bottom },
                Positions = new[] { 0f, 0.42f, 0.43f, 1f }
            };
            brush.InterpolationColors = blend;
            g.FillRectangle(brush, r);
        }
        using var edge = new Pen(Color.FromArgb(160, 185, 215));
        if (toolbar)
        {
            g.DrawLine(edge, r.Left, r.Bottom - 1, r.Right, r.Bottom - 1);
            using var shine = new Pen(Color.White);
            g.DrawLine(shine, r.Left, r.Top, r.Right, r.Top);
        }
        else
        {
            g.DrawRectangle(edge, r.Left, r.Top, r.Width - 1, r.Height - 1);
        }
    }

    // True when the control sits on a band (not the band itself).
    public static bool InBand(Control c)
    {
        for (Control? p = c.Parent; p != null; p = p.Parent)
        {
            if (Bands.Contains(p))
            {
                return true;
            }
        }
        return false;
    }

    // ---- Glass shapes --------------------------------------------------------------------------

    // A glossy rounded shape in one colour: lighter top half with a white shine, deeper bottom half.
    public static void Glass(Graphics g, Rectangle r, Color c, float radius, Color? border = null)
    {
        if (r.Width <= 2 || r.Height <= 2)
        {
            return;
        }
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using GraphicsPath path = Round(r, radius);
        using (var body = new LinearGradientBrush(r, ControlPaint.Light(c, 0.35f), ControlPaint.Dark(c, 0.08f), LinearGradientMode.Vertical))
        {
            g.FillPath(body, path);
        }
        Region old = g.Clip;
        g.SetClip(path, CombineMode.Intersect);
        var topHalf = new Rectangle(r.Left, r.Top, r.Width, Math.Max(1, r.Height / 2));
        using (var shine = new LinearGradientBrush(new Rectangle(topHalf.Left, topHalf.Top - 1, topHalf.Width, topHalf.Height + 2),
            Color.FromArgb(190, 255, 255, 255), Color.FromArgb(60, 255, 255, 255), LinearGradientMode.Vertical))
        {
            g.FillRectangle(shine, topHalf);
        }
        // A faint glow along the bottom edge, as Aero glass has.
        var glow = new Rectangle(r.Left, r.Bottom - r.Height / 3, r.Width, r.Height / 3);
        using (var bottomGlow = new LinearGradientBrush(new Rectangle(glow.Left, glow.Top - 1, glow.Width, glow.Height + 2),
            Color.FromArgb(0, 255, 255, 255), Color.FromArgb(70, 255, 255, 255), LinearGradientMode.Vertical))
        {
            g.FillRectangle(bottomGlow, glow);
        }
        g.Clip = old;
        using (var edge = new Pen(border ?? ControlPaint.Dark(c, 0.25f)))
        {
            g.DrawPath(edge, path);
        }
        g.SmoothingMode = SmoothingMode.None;
    }

    // Two-tone Vista button face (top half and bottom half gradients) inside a rounded border.
    private static void Face(Graphics g, Rectangle r, Color t0, Color t1, Color b0, Color b1, Color border, float radius)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using GraphicsPath path = Round(r, radius);
        Region old = g.Clip;
        g.SetClip(path, CombineMode.Intersect);
        int mid = r.Top + r.Height / 2;
        using (var top = new LinearGradientBrush(new Rectangle(r.Left, r.Top - 1, r.Width, mid - r.Top + 2), t0, t1, LinearGradientMode.Vertical))
        {
            g.FillRectangle(top, r.Left, r.Top, r.Width, mid - r.Top);
        }
        using (var bottom = new LinearGradientBrush(new Rectangle(r.Left, mid - 1, r.Width, r.Bottom - mid + 2), b0, b1, LinearGradientMode.Vertical))
        {
            g.FillRectangle(bottom, r.Left, mid, r.Width, r.Bottom - mid + 1);
        }
        g.Clip = old;
        using (var inner = Round(new RectangleF(r.Left + 1, r.Top + 1, r.Width - 2, r.Height - 2), Math.Max(1, radius - 1)))
        using (var hi = new Pen(Color.FromArgb(150, 255, 255, 255)))
        {
            g.DrawPath(hi, inner);
        }
        using (var edge = new Pen(border))
        {
            g.DrawPath(edge, path);
        }
        g.SmoothingMode = SmoothingMode.None;
    }

    // ---- Buttons -------------------------------------------------------------------------------

    private sealed class ButtonState
    {
        public bool Hover;
        public bool Down;
        public Color Tint = Color.Empty;
    }

    private static readonly ConditionalWeakTable<Button, ButtonState> Buttons = new();

    // A coloured glossy pill (Start green / Stop red); Color.Empty for the normal silver button.
    public static void SetTint(Button b, Color tint)
    {
        Attach(b);
        Buttons.GetOrCreateValue(b).Tint = tint;
        b.Invalidate();
    }

    public static void Attach(Button b)
    {
        if (Buttons.TryGetValue(b, out _))
        {
            return;
        }
        ButtonState s = Buttons.GetOrCreateValue(b);
        b.MouseEnter += (_, _) => { s.Hover = true; b.Invalidate(); };
        b.MouseLeave += (_, _) => { s.Hover = false; s.Down = false; b.Invalidate(); };
        b.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) { s.Down = true; b.Invalidate(); } };
        b.MouseUp += (_, _) => { s.Down = false; b.Invalidate(); };
        b.EnabledChanged += (_, _) => b.Invalidate();
        b.Paint += (_, e) =>
        {
            if (On)
            {
                PaintButton(e.Graphics, b, s);
            }
        };
    }

    private static void PaintButton(Graphics g, Button b, ButtonState s)
    {
        PaintParent(g, b);
        var r = new Rectangle(0, 0, b.Width - 1, b.Height - 1);
        bool tinted = s.Tint != Color.Empty;
        Color text;
        if (tinted)
        {
            Color c = s.Tint;
            if (s.Down)
            {
                c = ControlPaint.Dark(c, 0.1f);
            }
            else if (s.Hover)
            {
                c = ControlPaint.Light(c, 0.25f);
            }
            Glass(g, r, c, 6);
            text = Color.White;
        }
        else if (!b.Enabled)
        {
            Face(g, r, Color.FromArgb(244, 244, 244), Color.FromArgb(244, 244, 244), Color.FromArgb(244, 244, 244), Color.FromArgb(244, 244, 244), Color.FromArgb(173, 178, 181), 3);
            text = Color.FromArgb(131, 131, 131);
        }
        else if (s.Down)
        {
            Face(g, r, Color.FromArgb(229, 244, 252), Color.FromArgb(196, 229, 246), Color.FromArgb(152, 209, 239), Color.FromArgb(104, 179, 219), Color.FromArgb(44, 98, 139), 3);
            text = Color.Black;
        }
        else if (s.Hover)
        {
            Face(g, r, Color.FromArgb(234, 246, 253), Color.FromArgb(217, 240, 252), Color.FromArgb(190, 230, 253), Color.FromArgb(167, 217, 245), Color.FromArgb(60, 127, 177), 3);
            text = Color.Black;
        }
        else
        {
            Face(g, r, Color.FromArgb(242, 242, 242), Color.FromArgb(235, 235, 235), Color.FromArgb(221, 221, 221), Color.FromArgb(207, 207, 207), b.Focused ? Color.FromArgb(60, 127, 177) : Color.FromArgb(112, 112, 112), 3);
            text = Color.Black;
        }
        var flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
        if (tinted)
        {
            // A soft dark shadow under white text, for the glossy coloured buttons.
            TextRenderer.DrawText(g, b.Text, b.Font, new Rectangle(1, 1, b.Width, b.Height), Color.FromArgb(70, 0, 0, 0), flags);
        }
        TextRenderer.DrawText(g, b.Text, b.Font, new Rectangle(0, 0, b.Width, b.Height), text, flags);
    }

    // ---- Glass status light (Stopped / Searching / Decoding) ---------------------------------

    public static void AttachGlassLabel(Label label)
    {
        label.Paint += (_, e) =>
        {
            if (!On)
            {
                return;
            }
            Graphics g = e.Graphics;
            PaintParent(g, label);
            Color c = label.BackColor.A == 255 ? label.BackColor : Theme.Current.StatusBack;
            Glass(g, new Rectangle(0, 0, label.Width - 1, label.Height - 1), c, 5, ControlPaint.Dark(c, 0.3f));
            TextRenderer.DrawText(g, label.Text, label.Font, label.ClientRectangle, label.ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        };
    }

    // ---- Explorer-style lists ------------------------------------------------------------------

    private sealed class GridState
    {
        public int HoverRow = -1;
    }

    private static readonly ConditionalWeakTable<DataGridView, GridState> Grids = new();

    public static void Attach(DataGridView grid)
    {
        if (Grids.TryGetValue(grid, out _))
        {
            return;
        }
        GridState s = Grids.GetOrCreateValue(grid);
        grid.CellMouseEnter += (_, e) =>
        {
            if (e.RowIndex != s.HoverRow)
            {
                int old = s.HoverRow;
                s.HoverRow = e.RowIndex;
                if (On)
                {
                    InvalidateRowSafe(grid, old);
                    InvalidateRowSafe(grid, s.HoverRow);
                }
            }
        };
        grid.MouseLeave += (_, _) =>
        {
            int old = s.HoverRow;
            s.HoverRow = -1;
            if (On)
            {
                InvalidateRowSafe(grid, old);
            }
        };
        grid.RowPrePaint += (_, e) =>
        {
            if (!On || e.RowIndex < 0)
            {
                return;
            }
            bool selected = (e.State & DataGridViewElementStates.Selected) != 0;
            bool hover = e.RowIndex == s.HoverRow;
            if (!selected && !hover)
            {
                return;
            }
            // Explorer highlight: rounded, pale blue gradient with a soft blue edge, black text.
            int width = Math.Min(e.RowBounds.Width, grid.Columns.GetColumnsWidth(DataGridViewElementStates.Visible) + (grid.RowHeadersVisible ? grid.RowHeadersWidth : 0) - grid.HorizontalScrollingOffset);
            var r = new Rectangle(e.RowBounds.Left + 1, e.RowBounds.Top, Math.Max(4, Math.Min(width, grid.ClientSize.Width) - 3), e.RowBounds.Height - 1);
            // The grid repaints only the cells inside ClipBounds but does not clip the Graphics, so clip it
            // here; otherwise the highlight wipes out the text of cells that are not being repainted.
            Region oldClip = e.Graphics.Clip;
            e.Graphics.SetClip(e.ClipBounds, CombineMode.Intersect);
            Color back = grid.Rows[e.RowIndex].DefaultCellStyle.BackColor;
            using (var bg = new SolidBrush(back.IsEmpty ? grid.DefaultCellStyle.BackColor : back))
            {
                e.Graphics.FillRectangle(bg, e.RowBounds);
            }
            if (selected)
            {
                bool focused = grid.Focused;
                Face(e.Graphics, r,
                    focused ? Color.FromArgb(241, 248, 254) : Color.FromArgb(248, 248, 248),
                    focused ? Color.FromArgb(218, 236, 252) : Color.FromArgb(235, 235, 235),
                    focused ? Color.FromArgb(207, 230, 252) : Color.FromArgb(229, 229, 229),
                    focused ? Color.FromArgb(193, 220, 252) : Color.FromArgb(217, 217, 217),
                    focused ? Color.FromArgb(125, 162, 206) : Color.FromArgb(185, 185, 185), 3);
            }
            else
            {
                Face(e.Graphics, r, Color.FromArgb(250, 251, 253), Color.FromArgb(240, 246, 253), Color.FromArgb(236, 243, 253), Color.FromArgb(229, 239, 252), Color.FromArgb(184, 214, 251), 3);
            }
            e.Graphics.Clip = oldClip;
            e.PaintParts &= ~(DataGridViewPaintParts.Background | DataGridViewPaintParts.SelectionBackground | DataGridViewPaintParts.Focus);
        };
        grid.CellPainting += (_, e) =>
        {
            if (!On || e.RowIndex != -1 || e.Graphics == null)
            {
                return;
            }
            // Column headers: the white-to-blue Vista header gradient with thin separators.
            Rectangle r = e.CellBounds;
            using (var brush = new LinearGradientBrush(new Rectangle(r.Left, r.Top - 1, Math.Max(1, r.Width), r.Height + 2),
                Color.FromArgb(255, 255, 255), Color.FromArgb(228, 236, 246), LinearGradientMode.Vertical))
            {
                e.Graphics.FillRectangle(brush, r);
            }
            using (var line = new Pen(Color.FromArgb(213, 222, 235)))
            {
                e.Graphics.DrawLine(line, r.Right - 1, r.Top + 3, r.Right - 1, r.Bottom - 4);
                e.Graphics.DrawLine(line, r.Left, r.Bottom - 1, r.Right, r.Bottom - 1);
            }
            e.Paint(r, DataGridViewPaintParts.ContentForeground);
            e.Handled = true;
        };
        grid.Enter += (_, _) => { if (On) { grid.Invalidate(); } };
        grid.Leave += (_, _) => { if (On) { grid.Invalidate(); } };
    }

    private static void InvalidateRowSafe(DataGridView grid, int row)
    {
        if (row >= 0 && row < grid.RowCount)
        {
            grid.InvalidateRow(row);
        }
    }
}
