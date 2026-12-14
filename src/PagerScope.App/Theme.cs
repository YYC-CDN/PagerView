// Produced by MrBungle
// 2026-12-10

using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace PagerScope.App;

// Light and dark colour schemes. The dark one follows the SDR# look: charcoal panels, light grey text.
public sealed class Theme
{
    // Saved in settings: "Dark", "Windows95" or "Vista".
    public string Name { get; private init; } = "";
    public bool IsDark { get; private init; }
    // Vista (Aero) look: white lists, soft blue gradients, light blue selection with black text.
    public bool IsVista { get; private init; }
    // The Windows 95 day theme (sunken 3D frames, navy highlights with white text).
    public bool IsClassic => !IsDark && !IsVista;
    public Color Back { get; private init; }
    public Color Panel { get; private init; }
    public Color Text { get; private init; }
    public Color DimText { get; private init; }
    public Color Border { get; private init; }
    public Color InputBack { get; private init; }
    public Color GridBack { get; private init; }
    public Color GridLine { get; private init; }
    public Color HeaderBack { get; private init; }
    public Color Selection { get; private init; }
    public Color SelectionText { get; private init; }
    public Color MenuHover { get; private init; }
    public Color DamagedBack { get; private init; }
    public Color NumericText { get; private init; }
    public Color ToneText { get; private init; }
    public Color SyncBack { get; private init; }
    public Color WarnBack { get; private init; }
    public Color Splitter { get; private init; }
    public Color PaneTitle { get; private init; }
    public Color PaneTitleText { get; private init; }
    // Background of the Stopped / Searching light when it isn't green or yellow.
    public Color StatusBack { get; private init; }

    // Day theme = Windows 95, at MrBungle's request (2026-12-11, "a bit more grey"): silver 3D face, grey
    // lists and boxes, navy selection with white text, flat navy title bars, sunken frames.
    private static readonly Color ClassicFace = Color.FromArgb(192, 192, 192);

    public static readonly Theme Light = new()
    {
        Name = "Windows95",
        IsDark = false,
        Back = ClassicFace,
        Panel = ClassicFace,
        Text = Color.Black,
        // Darker than before: MrBungle found the page text too faint on the grey (2026-12-11).
        DimText = Color.FromArgb(40, 40, 40),
        Border = Color.FromArgb(128, 128, 128),
        // Lists and boxes grey too, a shade lighter than the face (MrBungle: "still too white", "more grey").
        InputBack = Color.FromArgb(212, 212, 212),
        GridBack = Color.FromArgb(204, 204, 204),
        GridLine = Color.FromArgb(172, 172, 172),
        HeaderBack = ClassicFace,
        Selection = Color.FromArgb(0, 0, 128),
        SelectionText = Color.White,
        MenuHover = Color.FromArgb(0, 0, 128),
        DamagedBack = Color.FromArgb(226, 196, 192),
        // Numeric pages in plain black too (they are most of the traffic), tone-only a dark grey.
        NumericText = Color.Black,
        ToneText = Color.FromArgb(48, 48, 48),
        SyncBack = Color.FromArgb(0, 160, 0),
        WarnBack = Color.FromArgb(255, 255, 128),
        Splitter = ClassicFace,
        PaneTitle = Color.FromArgb(0, 0, 128),
        PaneTitleText = Color.White,
        StatusBack = ClassicFace
    };

    // Vista theme (MrBungle, 2026-12-11, from the mockup): Aero blues, white lists, glossy title bars.
    public static readonly Theme Vista = new()
    {
        Name = "Vista",
        IsDark = false,
        IsVista = true,
        Back = Color.FromArgb(240, 244, 249),
        Panel = Color.FromArgb(233, 239, 247),
        Text = Color.Black,
        DimText = Color.FromArgb(70, 70, 70),
        Border = Color.FromArgb(160, 185, 215),
        InputBack = Color.White,
        GridBack = Color.White,
        GridLine = Color.FromArgb(226, 233, 242),
        HeaderBack = Color.FromArgb(238, 243, 250),
        Selection = Color.FromArgb(204, 232, 255),
        SelectionText = Color.Black,
        MenuHover = Color.FromArgb(205, 225, 250),
        DamagedBack = Color.FromArgb(255, 224, 224),
        NumericText = Color.FromArgb(0, 40, 110),
        ToneText = Color.FromArgb(90, 90, 90),
        SyncBack = Color.FromArgb(60, 170, 80),
        WarnBack = Color.FromArgb(255, 240, 150),
        Splitter = Color.FromArgb(214, 226, 241),
        PaneTitle = Color.FromArgb(60, 110, 175),
        PaneTitleText = Color.White,
        StatusBack = Color.FromArgb(233, 239, 247)
    };

    public static Theme ByName(string? name) => name switch
    {
        "Windows95" => Light,
        "Vista" => Vista,
        _ => Dark
    };

    public static readonly Theme Dark = new()
    {
        Name = "Dark",
        IsDark = true,
        Back = Color.FromArgb(37, 37, 38),
        Panel = Color.FromArgb(45, 45, 48),
        Text = Color.FromArgb(220, 220, 220),
        DimText = Color.FromArgb(160, 160, 160),
        Border = Color.FromArgb(70, 70, 74),
        InputBack = Color.FromArgb(30, 30, 30),
        GridBack = Color.FromArgb(24, 24, 24),
        GridLine = Color.FromArgb(48, 48, 48),
        HeaderBack = Color.FromArgb(45, 45, 48),
        Selection = Color.FromArgb(38, 79, 120),
        SelectionText = Color.White,
        MenuHover = Color.FromArgb(62, 62, 64),
        DamagedBack = Color.FromArgb(72, 32, 32),
        NumericText = Color.FromArgb(120, 180, 255),
        ToneText = Color.FromArgb(130, 130, 130),
        SyncBack = Color.FromArgb(40, 150, 70),
        WarnBack = Color.FromArgb(110, 90, 20),
        Splitter = Color.FromArgb(63, 63, 70),
        PaneTitle = Color.FromArgb(50, 50, 54),
        PaneTitleText = Color.FromArgb(220, 220, 220),
        StatusBack = Color.FromArgb(50, 50, 54)
    };

    // The classic 16-colour Windows palette that PDW labels use, indexed 1..16; 0 means "no colour set".
    private static readonly Color[] LabelColours =
    {
        Color.Empty,
        Color.FromArgb(0, 0, 0), Color.FromArgb(128, 0, 0), Color.FromArgb(0, 128, 0), Color.FromArgb(128, 128, 0),
        Color.FromArgb(0, 0, 128), Color.FromArgb(128, 0, 128), Color.FromArgb(0, 128, 128), Color.FromArgb(128, 128, 128),
        Color.FromArgb(192, 192, 192), Color.FromArgb(255, 0, 0), Color.FromArgb(0, 160, 0), Color.FromArgb(160, 140, 0),
        Color.FromArgb(0, 0, 255), Color.FromArgb(200, 0, 200), Color.FromArgb(0, 150, 170), Color.FromArgb(60, 60, 60)
    };

    // Names for the rules window, same order as LabelColours (0 = none).
    public static readonly string[] LabelColourNames =
    {
        "(none)", "Black", "Maroon", "Green", "Olive", "Navy", "Purple", "Teal", "Grey",
        "Silver", "Red", "Bright green", "Gold", "Blue", "Magenta", "Aqua", "Dark grey"
    };

    // A label colour that stays readable on this theme's background.
    public Color LabelColour(int index)
    {
        if (index <= 0 || index >= LabelColours.Length)
        {
            return Color.Empty;
        }
        Color c = LabelColours[index];
        float brightness = c.GetBrightness();
        if (IsDark && brightness < 0.55f)
        {
            // Mix towards white so dark blues and reds show on the charcoal background.
            return Color.FromArgb((c.R + 2 * 235) / 3, (c.G + 2 * 235) / 3, (c.B + 2 * 235) / 3);
        }
        if (!IsDark)
        {
            // Darken until it reads clearly on this theme's list background (contrast 4.5:1 or better).
            for (int i = 0; i < 12 && Contrast(c, GridBack) < 4.5; i++)
            {
                c = Color.FromArgb(c.R * 4 / 5, c.G * 4 / 5, c.B * 4 / 5);
            }
        }
        return c;
    }

    private static double Luminance(Color c)
    {
        static double L(int v)
        {
            double x = v / 255.0;
            return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * L(c.R) + 0.7152 * L(c.G) + 0.0722 * L(c.B);
    }

    private static double Contrast(Color a, Color b)
    {
        double la = Luminance(a), lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    // The theme last applied; the hand-painted Vista parts check it.
    public static Theme Current { get; private set; } = Dark;

    public void Apply(Control root)
    {
        Current = this;
        ApplyOne(root);
        foreach (Control child in root.Controls)
        {
            Apply(child);
        }
        if (root is Form form)
        {
            SetDarkTitleBar(form, this);
        }
    }

    private void ApplyOne(Control c)
    {
        switch (c)
        {
            case DataGridView grid:
                ApplyGrid(grid);
                break;
            case MenuStrip or StatusStrip or ToolStrip:
                var strip = (ToolStrip)c;
                strip.Renderer = new ThemeRenderer(this);
                strip.BackColor = Panel;
                strip.ForeColor = Text;
                ApplyItems(strip.Items);
                break;
            case TextBox box:
                box.BackColor = InputBack;
                box.ForeColor = Text;
                box.BorderStyle = IsClassic ? BorderStyle.Fixed3D : BorderStyle.FixedSingle;
                break;
            case NumericUpDown num:
                num.BackColor = InputBack;
                num.ForeColor = Text;
                break;
            case TrackBar bar:
                bar.BackColor = Back;
                if (IsVista && VistaStyle.InBand(bar))
                {
                    try
                    {
                        bar.BackColor = Color.Transparent;
                    }
                    catch (ArgumentException)
                    {
                        bar.BackColor = Color.FromArgb(228, 237, 248);
                    }
                }
                break;
            case ComboBox combo:
                combo.BackColor = InputBack;
                combo.ForeColor = Text;
                combo.FlatStyle = IsDark ? FlatStyle.Flat : FlatStyle.Standard;
                break;
            case Button button:
                button.FlatStyle = IsDark ? FlatStyle.Flat : FlatStyle.Standard;
                button.BackColor = IsDark ? Color.FromArgb(62, 62, 66) : IsVista ? SystemColors.Control : Back;
                button.ForeColor = Text;
                // Windows 95: not the Windows 10/11 visual style, which gives the classic raised grey button.
                // Vista: the normal Windows button with its soft gradient.
                button.UseVisualStyleBackColor = IsVista;
                button.FlatAppearance.BorderColor = Border;
                // Tall enough for the text at any Windows scaling, so captions are not clipped at the bottom.
                int need = TextRenderer.MeasureText("Ag", button.Font).Height + 10;
                if (button.Height < need)
                {
                    button.MinimumSize = new Size(button.MinimumSize.Width, need);
                    button.Height = need;
                }
                button.Padding = Padding.Empty;
                VistaStyle.Attach(button);
                button.Invalidate();
                break;
            case SplitContainer split:
                split.BackColor = Splitter;
                split.Panel1.BackColor = Back;
                split.Panel2.BackColor = Back;
                break;
            case LevelMeter meter:
                meter.Theme = this;
                break;
            default:
                if (c.Tag as string == "pane-title")
                {
                    c.BackColor = PaneTitle;
                    c.ForeColor = PaneTitleText;
                }
                else if (c.Tag as string != "keep-colour")
                {
                    // Vista: labels and sub-panels on a toolbar band are see-through, so the gradient shows.
                    bool seeThrough = IsVista && (c is Label || c is System.Windows.Forms.Panel) && VistaStyle.InBand(c);
                    c.BackColor = seeThrough ? Color.Transparent : Back;
                    c.ForeColor = Text;
                }
                c.Invalidate();
                break;
        }
    }

    public void ApplyItems(ToolStripItemCollection items)
    {
        foreach (ToolStripItem item in items)
        {
            item.ForeColor = Text;
            if (item is ToolStripDropDownItem drop)
            {
                drop.DropDown.BackColor = Panel;
                drop.DropDown.ForeColor = Text;
                drop.DropDown.Renderer = new ThemeRenderer(this);
                ApplyItems(drop.DropDownItems);
            }
        }
    }

    public void ApplyMenu(ContextMenuStrip menu)
    {
        menu.Renderer = new ThemeRenderer(this);
        menu.BackColor = Panel;
        menu.ForeColor = Text;
        ApplyItems(menu.Items);
    }

    public void ApplyGrid(DataGridView grid)
    {
        grid.EnableHeadersVisualStyles = false;
        grid.BackgroundColor = GridBack;
        grid.GridColor = GridLine;
        grid.BorderStyle = IsDark ? BorderStyle.None : IsVista ? BorderStyle.FixedSingle : BorderStyle.Fixed3D;
        grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        grid.DefaultCellStyle.BackColor = GridBack;
        grid.DefaultCellStyle.ForeColor = Text;
        grid.DefaultCellStyle.SelectionBackColor = Selection;
        grid.DefaultCellStyle.SelectionForeColor = SelectionText;
        grid.ColumnHeadersDefaultCellStyle.BackColor = HeaderBack;
        grid.ColumnHeadersDefaultCellStyle.ForeColor = Text;
        grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = HeaderBack;
        grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = Text;
        grid.ColumnHeadersBorderStyle = IsClassic ? DataGridViewHeaderBorderStyle.Raised : DataGridViewHeaderBorderStyle.Single;
        grid.RowHeadersDefaultCellStyle.BackColor = HeaderBack;
        grid.RowHeadersDefaultCellStyle.ForeColor = Text;
        grid.RowHeadersDefaultCellStyle.SelectionBackColor = Selection;
        if (grid.ContextMenuStrip != null)
        {
            ApplyMenu(grid.ContextMenuStrip);
        }
        VistaStyle.Attach(grid);
        grid.Invalidate();
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    // Windows 10 1809+ can draw a dark title bar; older systems ignore the request.
    private static void SetDarkTitleBar(Form form, Theme theme)
    {
        if (!form.IsHandleCreated)
        {
            form.HandleCreated += (_, _) => SetDarkTitleBar(form, theme);
            return;
        }
        try
        {
            // Dark title bar in BOTH themes: Windows 10 can't colour an app's title bar, and MrBungle doesn't
            // want a white one in the day theme (2026-12-11). Windows 11 then paints it navy below.
            int value = 1;
            if (DwmSetWindowAttribute(form.Handle, 20, ref value, sizeof(int)) != 0)
            {
                DwmSetWindowAttribute(form.Handle, 19, ref value, sizeof(int));
            }
            // Windows 11: day theme gets a Windows 98 navy title bar with white text (MrBungle, 2026-12-11).
            // COLORREF is 0x00BBGGRR; 0xFFFFFFFF puts the Windows default back. Windows 10 ignores these.
            // Vista: an Aero steel-blue title bar.
            int caption = theme.IsDark ? unchecked((int)0xFFFFFFFF) : theme.IsVista ? 0x008C643C : 0x00800000;
            int captionText = theme.IsDark ? unchecked((int)0xFFFFFFFF) : 0x00FFFFFF;
            DwmSetWindowAttribute(form.Handle, 35, ref caption, sizeof(int));
            DwmSetWindowAttribute(form.Handle, 36, ref captionText, sizeof(int));
        }
        catch (Exception)
        {
            // Not available on this version of Windows.
        }
    }

    private sealed class ThemeRenderer : ToolStripProfessionalRenderer
    {
        private readonly Theme _t;

        public ThemeRenderer(Theme t) : base(new ThemeColours(t))
        {
            _t = t;
            RoundedEdges = false;
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? _t.Text : _t.DimText;
            if (_t.IsClassic && e.Item.Enabled && (e.Item.Selected || e.Item.Pressed))
            {
                // Classic navy highlight needs white text.
                e.TextColor = Color.White;
            }
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = _t.Text;
            base.OnRenderArrow(e);
        }
    }

    private sealed class ThemeColours : ProfessionalColorTable
    {
        private readonly Theme _t;

        public ThemeColours(Theme t)
        {
            _t = t;
            UseSystemColors = false;
        }

        private bool D => _t.IsDark;
        private bool V => _t.IsVista;
        public override Color MenuStripGradientBegin => V ? Color.FromArgb(252, 253, 255) : _t.Panel;
        public override Color MenuStripGradientEnd => V ? Color.FromArgb(225, 233, 243) : _t.Panel;
        public override Color ToolStripDropDownBackground => _t.Panel;
        public override Color ImageMarginGradientBegin => _t.Panel;
        public override Color ImageMarginGradientMiddle => _t.Panel;
        public override Color ImageMarginGradientEnd => _t.Panel;
        public override Color MenuItemSelected => _t.MenuHover;
        public override Color MenuItemSelectedGradientBegin => V ? Color.FromArgb(232, 242, 254) : _t.MenuHover;
        public override Color MenuItemSelectedGradientEnd => V ? Color.FromArgb(196, 220, 248) : _t.MenuHover;
        public override Color MenuItemPressedGradientBegin => _t.MenuHover;
        public override Color MenuItemPressedGradientMiddle => _t.MenuHover;
        public override Color MenuItemPressedGradientEnd => _t.MenuHover;
        public override Color MenuItemBorder => V ? Color.FromArgb(125, 162, 206) : _t.Border;
        public override Color MenuBorder => _t.Border;
        public override Color SeparatorDark => _t.Border;
        public override Color SeparatorLight => D ? _t.Border : Color.White;
        public override Color CheckBackground => D ? Color.FromArgb(0, 122, 204) : base.CheckBackground;
        public override Color CheckSelectedBackground => D ? Color.FromArgb(0, 122, 204) : base.CheckSelectedBackground;
        public override Color CheckPressedBackground => D ? Color.FromArgb(0, 122, 204) : base.CheckPressedBackground;
        public override Color StatusStripGradientBegin => V ? Color.FromArgb(240, 245, 251) : _t.Panel;
        public override Color StatusStripGradientEnd => V ? Color.FromArgb(214, 226, 241) : _t.Panel;
        public override Color ToolStripBorder => _t.Panel;
    }
}

// A wide signal-level bar with a peak marker, a target zone and a percentage readout.
public sealed class LevelMeter : Control
{
    private float _value;
    private float _peak;
    private DateTime _peakTime;
    private Theme _theme = Theme.Light;

    public LevelMeter()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Height = 22;
        Width = 360;
    }

    public Theme Theme
    {
        get => _theme;
        set
        {
            _theme = value;
            Invalidate();
        }
    }

    // Draws the bar red (for example on overload).
    public bool Alert { get; set; }

    // Text drawn on the bar instead of the percentage (for example "18 dB SNR").
    public string? Caption { get; set; }

    // 0..1 of full scale.
    public float Value
    {
        get => _value;
        set
        {
            float v = Math.Clamp(value, 0f, 1f);
            DateTime now = DateTime.UtcNow;
            if (v >= _peak || now - _peakTime > TimeSpan.FromSeconds(2))
            {
                _peak = v;
                _peakTime = now;
            }
            if (Math.Abs(v - _value) > 0.002f)
            {
                _value = v;
                Invalidate();
            }
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (_theme.IsVista)
        {
            PaintVista(e.Graphics);
            return;
        }
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.None;
        var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var back = new SolidBrush(_theme.InputBack))
        {
            g.FillRectangle(back, bounds);
        }

        // The 20%..90% zone is where the decoder is happiest.
        int zoneStart = (int)(bounds.Width * 0.2f);
        int zoneEnd = (int)(bounds.Width * 0.9f);
        using (var zone = new SolidBrush(_theme.IsDark ? Color.FromArgb(34, 48, 34) : Color.FromArgb(190, 210, 190)))
        {
            g.FillRectangle(zone, zoneStart, 1, zoneEnd - zoneStart, bounds.Height - 1);
        }

        int fill = (int)(bounds.Width * _value);
        if (fill > 0)
        {
            Color c = Alert || _value > 0.95f ? Color.FromArgb(220, 60, 50) : _value < 0.2f ? Color.FromArgb(220, 170, 40) : Color.FromArgb(60, 180, 90);
            using var bar = new LinearGradientBrush(new Rectangle(0, 0, Math.Max(1, fill), bounds.Height), ControlPaint.Light(c, 0.3f), c, LinearGradientMode.Vertical);
            g.FillRectangle(bar, 1, 3, fill - 1, bounds.Height - 5);
        }

        using (var tick = new Pen(_theme.Border))
        {
            for (int i = 1; i < 10; i++)
            {
                int x = bounds.Width * i / 10;
                g.DrawLine(tick, x, bounds.Height - 4, x, bounds.Height - 1);
            }
        }
        int px = (int)(bounds.Width * _peak);
        if (px > 1)
        {
            using var peak = new Pen(_theme.Text, 2);
            g.DrawLine(peak, px, 2, px, bounds.Height - 2);
        }
        if (_theme.IsDark)
        {
            using var border = new Pen(_theme.Border);
            g.DrawRectangle(border, bounds);
        }
        else
        {
            ControlPaint.DrawBorder3D(g, ClientRectangle, Border3DStyle.Sunken);
        }
        string text = Caption ?? $"{_value * 100:0}%";
        TextRenderer.DrawText(g, text, Font, bounds, _theme.Text, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }

    // Vista: a rounded glass trough with the shiny green Vista progress-bar fill.
    private void PaintVista(Graphics g)
    {
        VistaStyle.PaintParent(g, this);
        var r = new Rectangle(0, 1, Width - 1, Height - 3);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (GraphicsPath trough = VistaStyle.Round(r, 4))
        {
            using (var back = new LinearGradientBrush(r, Color.FromArgb(232, 236, 242), Color.FromArgb(252, 253, 255), LinearGradientMode.Vertical))
            {
                g.FillPath(back, trough);
            }
            Region old = g.Clip;
            g.SetClip(trough, CombineMode.Intersect);
            int zoneStart = (int)(r.Width * 0.2f);
            int zoneEnd = (int)(r.Width * 0.9f);
            using (var zone = new SolidBrush(Color.FromArgb(60, 120, 200, 120)))
            {
                g.FillRectangle(zone, zoneStart, r.Top, zoneEnd - zoneStart, r.Height);
            }
            int fill = (int)(r.Width * _value);
            if (fill > 2)
            {
                Color c = Alert || _value > 0.95f ? Color.FromArgb(214, 48, 38) : _value < 0.2f ? Color.FromArgb(222, 170, 20) : Color.FromArgb(38, 176, 56);
                VistaStyle.Glass(g, new Rectangle(r.Left + 1, r.Top + 1, fill - 1, r.Height - 2), c, 3, ControlPaint.Dark(c, 0.15f));
                g.SmoothingMode = SmoothingMode.AntiAlias;
            }
            using (var tick = new Pen(Color.FromArgb(120, 120, 145, 180)))
            {
                for (int i = 1; i < 10; i++)
                {
                    int x = r.Width * i / 10;
                    g.DrawLine(tick, x, r.Bottom - 4, x, r.Bottom - 1);
                }
            }
            int px = (int)(r.Width * _peak);
            if (px > 1)
            {
                using var peak = new Pen(Color.FromArgb(30, 50, 80), 2);
                g.DrawLine(peak, px, r.Top + 2, px, r.Bottom - 2);
            }
            g.Clip = old;
            using (var border = new Pen(Color.FromArgb(140, 170, 205)))
            {
                g.DrawPath(border, trough);
            }
        }
        g.SmoothingMode = SmoothingMode.None;
        string text = Caption ?? $"{_value * 100:0}%";
        var tr = new Rectangle(r.Left, r.Top, r.Width - 6, r.Height);
        TextRenderer.DrawText(g, text, Font, new Rectangle(tr.X + 1, tr.Y + 1, tr.Width, tr.Height), Color.FromArgb(150, 255, 255, 255), TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, text, Font, tr, Color.FromArgb(20, 40, 60), TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
}
