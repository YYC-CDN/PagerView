// Produced by MrBungle
// 2026-12-10

using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace PagerScope.App;

// A small spectrum + waterfall for the SDR's whole band, SDR#-style: a tuning line marks the frequency
// being decoded; click anywhere or drag the line to tune (snapped to the FLEX 12.5 kHz grid). Dragging
// elsewhere pans, the mouse wheel zooms around the pointer, right-click adds or removes extra channels.
public sealed class WaterfallControl : Control
{
    public sealed record Marker(double FrequencyHz, bool Synced, bool Monitored, string Name = "");

    // One control can draw the spectrum, the waterfall, or both; two linked instances with a splitter
    // between them give the SDR#-style layout with a draggable divider.
    public bool ShowSpectrum { get; init; } = true;

    public bool ShowWaterfall { get; init; } = true;

    private int SpectrumHeight => !ShowSpectrum ? 0 : ShowWaterfall ? 44 : Math.Max(10, Height - AxisHeight);

    // Tall enough for the label font at any Windows scaling (14 px cut the numbers off).
    private int AxisHeight => ShowSpectrum ? AxisFont.Height + 5 : 0;

    private static readonly Font AxisFont = new("Segoe UI", 7.5f);

    // Raised when this control's zoom or pan changes, so a linked control can follow.
    public event Action<double, double>? ViewChanged;

    public void FollowView(double low, double high)
    {
        if (Math.Abs(low - _viewLowHz) < 1 && Math.Abs(high - _viewHighHz) < 1)
        {
            return;
        }
        _viewLowHz = low;
        _viewHighHz = high;
        RedrawAll();
    }
    private const int HistoryRows = 160;
    private readonly List<float[]> _history = new();
    private Bitmap? _fall;
    private readonly int[] _palette = BuildPalette();
    private double _viewLowHz = -1.2e6;
    private double _viewHighHz = 1.2e6;
    private Point _dragStart;
    private double _dragLow, _dragHigh;
    private bool _dragging;
    private bool _draggingLine;
    private double _dragExcessHz;

    // Dragging past the edge of what the dongle can see asks for the dongle to be retuned by this much (SDR#-style).
    public event Action<double>? CentreShiftRequested;
    private bool _moved;
    private float[]? _last;
    private Theme _theme = Theme.Dark;
    private readonly ToolTip _markerTip = new() { InitialDelay = 150, ReshowDelay = 100, AutoPopDelay = 8000, ShowAlways = true };
    private string _markerTipText = "";
    private double _markerTipHz = double.NaN;
    private bool _markerTipShown;

    public WaterfallControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Tag = "keep-colour";
        Height = 150;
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

    public double CenterHz { get; set; } = 930e6;

    public double SampleRate { get; set; } = 2.4e6;

    // Colour scale: the floor is the dB level drawn black, the range how many dB above it reach full colour.
    public float FloorDb { get; set; } = -95;

    public float RangeDb { get; set; } = 50;

    public IReadOnlyList<Marker> Markers { get; set; } = Array.Empty<Marker>();

    // Which dongle each stretch of the band comes from (0.10.6, MrBungle 2026-12-12): the serial number is written
    // faintly in the lower left of each dongle's section of the waterfall.
    public readonly record struct Section(double LowHz, double HighHz, string Text);
    public IReadOnlyList<Section> Sections { get; set; } = Array.Empty<Section>();

    // Snap for new channels: FLEX channels sit on a 12.5 kHz grid.
    public double ChannelStepHz { get; set; } = 12_500;

    // Width of the shaded band drawn around each channel (the decoder's filter width).
    public double BandwidthHz { get; set; } = 25_000;

    // The tuning line (absolute Hz); NaN = none.
    public double TunedHz { get; set; } = double.NaN;

    // Raised when the user clicks or drags the tuning line to a new frequency (snapped).
    public event Action<double>? TuneRequested;

    public event Action<double>? ChannelAddRequested;

    public event Action<double>? ChannelRemoveRequested;

    public event Action<double>? ChannelMonitorRequested;

    public double ViewSpanHz => _viewHighHz - _viewLowHz;

    public double ViewCenterHz => (_viewHighHz + _viewLowHz) / 2;

    // The real frequency in the middle of what is shown.
    public double ViewCenterRealHz => Real(CenterHz + ViewCenterHz);

    // Combined waterfall with dongles far apart (0.10.6, MrBungle 2026-12-12): the stretches the dongles cover, in real
    // Hz, sorted and not overlapping. They are drawn side by side with the empty gaps squeezed out, so inside this
    // control "frequency" is a virtual one that runs on across each gap. Empty = no gaps (virtual = real).
    public IReadOnlyList<(double Low, double High)> Segments { get; set; } = Array.Empty<(double, double)>();

    // Real frequency -> virtual (a frequency inside a gap lands on the edge of the stretch before it).
    public double Virt(double real)
    {
        if (Segments.Count < 2)
        {
            return real;
        }
        double v = Segments[0].Low;
        foreach ((double low, double high) in Segments)
        {
            if (real < low)
            {
                return v;
            }
            if (real <= high)
            {
                return v + (real - low);
            }
            v += high - low;
        }
        return v;
    }

    // Virtual frequency -> real.
    public double Real(double virt)
    {
        if (Segments.Count < 2)
        {
            return virt;
        }
        double v = Segments[0].Low;
        foreach ((double low, double high) in Segments)
        {
            double len = high - low;
            if (virt <= v + len)
            {
                return low + Math.Max(0, virt - v);
            }
            v += len;
        }
        return Segments[^1].High;
    }

    public void ResetView()
    {
        SetView(-SampleRate / 2, SampleRate / 2);
    }

    // Touch (0.10.5): pinch to zoom around the fingers, drag a finger to pan. Taps still tune (they arrive as clicks).
    private double _pinchDist;
    private int _panX;

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Gestures.WM_GESTURE && Gestures.TryRead(ref m, out Gestures.Info g) && (g.Id == Gestures.GID_ZOOM || g.Id == Gestures.GID_PAN))
        {
            Point at = PointToClient(g.Screen);
            if (g.Id == Gestures.GID_ZOOM)
            {
                double dist = Math.Max(1, (double)(g.Arguments & 0xFFFFFFFF));
                if ((g.Flags & Gestures.GF_BEGIN) == 0 && _pinchDist > 0)
                {
                    Zoom(dist / _pinchDist, OffsetAt(at.X));
                }
                _pinchDist = dist;
            }
            else
            {
                if ((g.Flags & Gestures.GF_BEGIN) == 0)
                {
                    double hzPerPixel = (_viewHighHz - _viewLowHz) / Math.Max(1, Width);
                    double shift = -(at.X - _panX) * hzPerPixel;
                    SetView(_viewLowHz + shift, _viewHighHz + shift);
                }
                _panX = at.X;
            }
            Gestures.Done(ref m);
            return;
        }
        base.WndProc(ref m);
    }

    public void Zoom(double factor, double aroundOffsetHz = double.NaN)
    {
        double mid = double.IsNaN(aroundOffsetHz) ? (_viewLowHz + _viewHighHz) / 2 : aroundOffsetHz;
        double low = mid - (mid - _viewLowHz) / factor;
        double high = mid + (_viewHighHz - mid) / factor;
        SetView(low, high);
    }

    // Shows a span around a frequency (absolute Hz).
    public void ShowAround(double frequencyHz, double spanHz)
    {
        double mid = Virt(frequencyHz) - CenterHz;
        SetView(mid - spanHz / 2, mid + spanHz / 2);
    }

    private void SetView(double low, double high)
    {
        double half = SampleRate / 2;
        double span = Math.Clamp(high - low, 20_000, SampleRate);
        double mid = (low + high) / 2;
        mid = Math.Clamp(mid, -half + span / 2, half - span / 2);
        _viewLowHz = mid - span / 2;
        _viewHighHz = mid + span / 2;
        RedrawAll();
        ViewChanged?.Invoke(_viewLowHz, _viewHighHz);
    }

    // One row of dB values across the full band (0 Hz in the middle). Call on the UI thread.
    public void AddRow(float[] db)
    {
        _last = db;
        _history.Add(db);
        if (_history.Count > HistoryRows)
        {
            _history.RemoveAt(0);
        }
        EnsureBitmap();
        if (_fall == null)
        {
            return;
        }
        ScrollAndDraw(db);
        Invalidate();
    }

    public void Clear()
    {
        _history.Clear();
        _last = null;
        RedrawAll();
    }

    public void RedrawAll()
    {
        _fall?.Dispose();
        _fall = null;
        EnsureBitmap();
        if (_fall != null)
        {
            foreach (float[] row in _history)
            {
                ScrollAndDraw(row);
            }
        }
        Invalidate();
    }

    private int FallHeight => Math.Max(1, Height - SpectrumHeight - AxisHeight);

    private void EnsureBitmap()
    {
        // IsDisposed: the radio timer can still push a row into a waterfall that the dongle layout just replaced.
        if (IsDisposed || !ShowWaterfall || Width < 4 || Height < SpectrumHeight + AxisHeight + 4)
        {
            return;
        }
        if (_fall == null || _fall.Width != Width || _fall.Height != FallHeight)
        {
            _fall?.Dispose();
            _fall = null;
            try
            {
                // GDI+ can refuse a bitmap ("Parameter is not valid") mid-resize, while minimised or when
                // short of memory: skip this frame and try again on the next one instead of logging a crash.
                var bmp = new Bitmap(Width, FallHeight, PixelFormat.Format32bppRgb);
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Black);
                }
                _fall = bmp;
            }
            catch (ArgumentException)
            {
            }
            catch (OutOfMemoryException)
            {
            }
        }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        RedrawAll();
    }

    private void ScrollAndDraw(float[] db)
    {
        Bitmap bmp = _fall!;
        int w = bmp.Width, h = bmp.Height;
        BitmapData data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppRgb);
        try
        {
            int stride = data.Stride;
            var pixels = new int[stride / 4 * h];
            Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            // Move everything down one row, then draw the new row at the top.
            Array.Copy(pixels, 0, pixels, stride / 4, pixels.Length - stride / 4);
            float[] line = Resample(db, w);
            for (int x = 0; x < w; x++)
            {
                pixels[x] = Colour(line[x]);
            }
            Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
        }
        finally
        {
            bmp.UnlockBits(data);
        }
    }

    // Maximum of the FFT bins under each pixel of the current view.
    private float[] Resample(float[] db, int width)
    {
        var line = new float[width];
        int n = db.Length;
        double binHz = SampleRate / n;
        for (int x = 0; x < width; x++)
        {
            double f0 = _viewLowHz + (_viewHighHz - _viewLowHz) * x / width;
            double f1 = _viewLowHz + (_viewHighHz - _viewLowHz) * (x + 1) / width;
            int b0 = (int)Math.Floor(f0 / binHz + n / 2.0);
            int b1 = Math.Max(b0, (int)Math.Floor(f1 / binHz + n / 2.0) - 1);
            float max = float.MinValue;
            for (int b = Math.Max(0, b0); b <= Math.Min(n - 1, b1); b++)
            {
                max = Math.Max(max, db[b]);
            }
            line[x] = max == float.MinValue ? -200 : max;
        }
        return line;
    }

    private int Colour(float db)
    {
        float t = (db - FloorDb) / Math.Max(1, RangeDb);
        int i = (int)Math.Clamp(t * 255, 0, 255);
        return _palette[i];
    }

    // Black, deep blue, cyan, yellow, red, white: the usual SDR waterfall look.
    private static int[] BuildPalette()
    {
        (float T, Color C)[] stops =
        {
            (0f, Color.FromArgb(0, 0, 0)), (0.2f, Color.FromArgb(0, 0, 120)), (0.45f, Color.FromArgb(0, 170, 220)),
            (0.65f, Color.FromArgb(240, 230, 0)), (0.85f, Color.FromArgb(240, 40, 0)), (1f, Color.FromArgb(255, 255, 255))
        };
        var p = new int[256];
        for (int i = 0; i < 256; i++)
        {
            float t = i / 255f;
            int k = 0;
            while (k < stops.Length - 2 && t > stops[k + 1].T)
            {
                k++;
            }
            float u = (t - stops[k].T) / (stops[k + 1].T - stops[k].T);
            Color a = stops[k].C, b = stops[k + 1].C;
            p[i] = Color.FromArgb((int)(a.R + (b.R - a.R) * u), (int)(a.G + (b.G - a.G) * u), (int)(a.B + (b.B - a.B) * u)).ToArgb();
        }
        return p;
    }

    private double OffsetAt(int x) => _viewLowHz + (_viewHighHz - _viewLowHz) * x / Math.Max(1, Width);

    private float XOf(double frequencyHz) => (float)((Virt(frequencyHz) - CenterHz - _viewLowHz) / (_viewHighHz - _viewLowHz) * Width);

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        // The spectrum is an instrument: dark in both themes (classic day theme keeps only the axis strip grey).
        Color back = Color.FromArgb(14, 14, 16);
        g.Clear(back);
        int w = Width;

        // dB grid (every 10 dB) when the spectrum has room for it.
        if (ShowSpectrum && SpectrumHeight > 60)
        {
            using var gridPen = new Pen(Color.FromArgb(38, 38, 42));
            using var gridFont = new Font("Segoe UI", 7f);
            for (int db = (int)Math.Ceiling(FloorDb / 10) * 10; db <= FloorDb + RangeDb; db += 10)
            {
                float y = SpectrumHeight - 2 - (db - FloorDb) / Math.Max(1, RangeDb) * (SpectrumHeight - 4);
                g.DrawLine(gridPen, 0, y, w, y);
                TextRenderer.DrawText(g, db.ToString(), gridFont, new Point(2, (int)y - 12), Color.FromArgb(150, 150, 150));
            }
        }

        // Spectrum line.
        if (ShowSpectrum && _last != null && w > 2)
        {
            float[] line = Resample(_last, w);
            var pts = new PointF[w];
            for (int x = 0; x < w; x++)
            {
                float t = (line[x] - FloorDb) / Math.Max(1, RangeDb);
                pts[x] = new PointF(x, SpectrumHeight - 2 - Math.Clamp(t, 0, 1) * (SpectrumHeight - 4));
            }
            using var pen = new Pen(Color.FromArgb(120, 200, 255));
            g.DrawLines(pen, pts);
        }

        // Frequency axis.
        double span = _viewHighHz - _viewLowHz;
        if (AxisHeight > 0)
        {
        using (var axisBrush = new SolidBrush(_theme.IsDark ? Color.FromArgb(28, 28, 30) : _theme.Back))
        {
            g.FillRectangle(axisBrush, 0, SpectrumHeight, w, AxisHeight);
        }
        double step = NiceStep(span / Math.Max(1, w / 90.0));
        Font font = AxisFont;
        using (var tick = new Pen(_theme.DimText))
        using (var brk = new Pen(_theme.IsDark ? Color.FromArgb(200, 255, 200, 80) : Color.FromArgb(200, 160, 100, 0), 1.5f))
        {
            // One run of labels per stretch; where a gap was squeezed out, a small break mark on the scale.
            IReadOnlyList<(double Low, double High)> runs = Segments.Count >= 2 ? Segments : new[] { (Real(CenterHz + _viewLowHz), Real(CenterHz + _viewHighHz)) };
            double viewLowReal = Real(CenterHz + _viewLowHz), viewHighReal = Real(CenterHz + _viewHighHz);
            for (int i = 0; i < runs.Count; i++)
            {
                double lo = Math.Max(runs[i].Low, viewLowReal), hi = Math.Min(runs[i].High, viewHighReal);
                if (i > 0 && runs[i].Low >= viewLowReal && runs[i].Low <= viewHighReal)
                {
                    float bx = XOf(runs[i].Low);
                    g.DrawLine(brk, bx - 3, SpectrumHeight + AxisHeight - 1, bx + 1, SpectrumHeight + 1);
                    g.DrawLine(brk, bx + 1, SpectrumHeight + AxisHeight - 1, bx + 5, SpectrumHeight + 1);
                }
                for (double f = Math.Ceiling(lo / step) * step; f < hi; f += step)
                {
                    float x = XOf(f);
                    g.DrawLine(tick, x, SpectrumHeight, x, SpectrumHeight + 3);
                    string label = (f / 1e6).ToString(step < 10_000 ? "0.0000" : step < 100_000 ? "0.000" : "0.00");
                    TextRenderer.DrawText(g, label, font, new Point((int)x + 2, SpectrumHeight + 3), _theme.DimText, TextFormatFlags.NoPadding);
                }
            }
        }
        }

        if (_fall != null)
        {
            g.DrawImageUnscaled(_fall, 0, SpectrumHeight + AxisHeight);
        }

        // Channel markers: green while that channel has FLEX sync.
        using var markerFont = new Font("Segoe UI", 7.5f, FontStyle.Bold);
        foreach (Marker m in Markers)
        {
            if (!double.IsNaN(TunedHz) && Math.Abs(m.FrequencyHz - TunedHz) < 1000)
            {
                continue;
            }
            float x = XOf(m.FrequencyHz);
            if (x < -40 || x > w + 40)
            {
                continue;
            }
            Color c = m.Synced ? Color.FromArgb(60, 220, 90) : Color.FromArgb(240, 170, 40);
            float bw = (float)(BandwidthHz / span * w);
            using (var band = new SolidBrush(Color.FromArgb(m.Monitored ? 60 : 35, c)))
            {
                g.FillRectangle(band, x - bw / 2, 0, Math.Max(2, bw), ShowSpectrum ? SpectrumHeight : Height);
            }
            using (var pen = new Pen(c, m.Monitored ? 2 : 1) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dot })
            {
                g.DrawLine(pen, x, 0, x, Height);
            }
            TextRenderer.DrawText(g, (m.FrequencyHz / 1e6).ToString("0.0000"), markerFont, new Point((int)x + 3, 2), c);
        }
        if (!double.IsNaN(TunedHz))
        {
            float x = XOf(TunedHz);
            bool synced = Markers.Any(m => Math.Abs(m.FrequencyHz - TunedHz) < 1000 && m.Synced);
            Color c = synced ? Color.FromArgb(60, 220, 90) : Color.FromArgb(255, 70, 70);
            float bw = (float)(BandwidthHz / span * w);
            using (var band = new SolidBrush(Color.FromArgb(45, c)))
            {
                g.FillRectangle(band, x - bw / 2, 0, Math.Max(2, bw), Height);
            }
            using (var pen = new Pen(c, 2))
            {
                g.DrawLine(pen, x, 0, x, Height);
            }
            using var big = new Font("Segoe UI", 9f, FontStyle.Bold);
            string label = (TunedHz / 1e6).ToString("0.0000") + " MHz";
            Size size = TextRenderer.MeasureText(label, big);
            int lx = (int)x + 5;
            int ly = ShowWaterfall ? SpectrumHeight + AxisHeight + 2 : 16;
            if (lx + size.Width > w)
            {
                lx = (int)x - 5 - size.Width;
            }
            using (var labelBack = new SolidBrush(Color.FromArgb(170, 0, 0, 0)))
            {
                g.FillRectangle(labelBack, lx - 2, ly, size.Width + 4, size.Height);
            }
            TextRenderer.DrawText(g, label, big, new Point(lx, ly), c);
        }
        if (ShowWaterfall && Sections.Count > 0)
        {
            using var font = new Font("Segoe UI", 10f, FontStyle.Bold);
            using var text = new SolidBrush(Color.FromArgb(150, 255, 255, 255));
            using var shadow = new SolidBrush(Color.FromArgb(110, 0, 0, 0));
            for (int i = 0; i < Sections.Count; i++)
            {
                Section sec = Sections[i];
                float x0 = XOf(sec.LowHz), x1 = XOf(sec.HighHz);
                float left = Math.Max(0, x0), right = Math.Min(w, x1);
                SizeF size = g.MeasureString(sec.Text, font);
                if (right - left < size.Width + 12)
                {
                    continue;
                }
                float ty = Height - size.Height - 6;
                g.DrawString(sec.Text, font, shadow, left + 7, ty + 1);
                g.DrawString(sec.Text, font, text, left + 6, ty);
            }
        }
        if (_theme.IsDark)
        {
            using var border = new Pen(_theme.Border);
            g.DrawRectangle(border, 0, 0, w - 1, Height - 1);
        }
        else
        {
            ControlPaint.DrawBorder3D(g, ClientRectangle, Border3DStyle.Sunken);
        }
    }

    private static double NiceStep(double raw)
    {
        double p = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        foreach (double m in new[] { 1.0, 2.0, 2.5, 5.0, 10.0 })
        {
            if (m * p >= raw)
            {
                return m * p;
            }
        }
        return 10 * p;
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        Zoom(e.Delta > 0 ? 1.4 : 1 / 1.4, OffsetAt(e.X));
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        Focus();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        HideMarkerTip();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        HideMarkerTip();
        if (e.Button == MouseButtons.Left)
        {
            _dragStart = e.Location;
            _dragLow = _viewLowHz;
            _dragHigh = _viewHighHz;
            _dragExcessHz = 0;
            _moved = false;
            // Grabbing the tuning line drags the tuning; anywhere else drags the view.
            _draggingLine = !double.IsNaN(TunedHz) && Math.Abs(e.X - XOf(TunedHz)) <= 6;
            _dragging = !_draggingLine;
        }
        else if (e.Button == MouseButtons.Right)
        {
            ShowMenu(e.Location);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        bool nearLine = !double.IsNaN(TunedHz) && Math.Abs(e.X - XOf(TunedHz)) <= 6;
        Cursor = _draggingLine || nearLine ? Cursors.SizeWE : Cursors.Default;
        UpdateMarkerTip(e.Location);
        if (_draggingLine && Math.Abs(e.X - _dragStart.X) > 1)
        {
            _moved = true;
            double hz = Snap(Real(CenterHz + OffsetAt(e.X)));
            if (Math.Abs(hz - TunedHz) > 1)
            {
                TunedHz = hz;
                Invalidate();
            }
            return;
        }
        if (_dragging && Math.Abs(e.X - _dragStart.X) > 3)
        {
            _moved = true;
            double hzPerPixel = (_dragHigh - _dragLow) / Math.Max(1, Width);
            double shift = -(e.X - _dragStart.X) * hzPerPixel;
            SetView(_dragLow + shift, _dragHigh + shift);
            // Whatever the view could not move (already at the edge, or zoomed all the way out) moves the dongle instead.
            _dragExcessHz = (_dragLow + shift) - _viewLowHz;
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left)
        {
            if (_draggingLine && _moved)
            {
                TuneRequested?.Invoke(TunedHz);
            }
            else if (_dragging && _moved && Math.Abs(_dragExcessHz) >= 5_000)
            {
                CentreShiftRequested?.Invoke(Math.Round(_dragExcessHz / 5_000) * 5_000);
            }
            else if (!_moved)
            {
                // A plain click tunes there.
                double hz = Snap(Real(CenterHz + OffsetAt(e.X)));
                TunedHz = hz;
                Invalidate();
                TuneRequested?.Invoke(hz);
            }
        }
        _dragging = false;
        _draggingLine = false;
    }

    // Hovering a channel marker shows its saved name and frequency. The tuned channel is a marker too,
    // so this works for it as well.
    private void UpdateMarkerTip(Point at)
    {
        if (_dragging || _draggingLine)
        {
            HideMarkerTip();
            return;
        }
        Marker? near = null;
        double best = 7;
        foreach (Marker m in Markers)
        {
            float x = XOf(m.FrequencyHz);
            if (x < -10 || x > Width + 10)
            {
                continue;
            }
            double d = Math.Abs(at.X - x);
            if (d <= best)
            {
                best = d;
                near = m;
            }
        }
        if (near == null)
        {
            HideMarkerTip();
            return;
        }
        string mhz = (near.FrequencyHz / 1e6).ToString("0.0000") + " MHz";
        string name = near.Name.Trim();
        string text = name.Length == 0 || string.Equals(name, mhz, StringComparison.OrdinalIgnoreCase)
            ? mhz
            : name + "\n" + mhz;
        if (_markerTipShown && _markerTipHz == near.FrequencyHz && _markerTipText == text)
        {
            return;
        }
        _markerTipHz = near.FrequencyHz;
        _markerTipText = text;
        _markerTip.Show(text, this, at.X + 12, at.Y + 16, 8000);
        _markerTipShown = true;
    }

    private void HideMarkerTip()
    {
        if (_markerTipShown)
        {
            _markerTip.Hide(this);
            _markerTipShown = false;
        }
        _markerTipHz = double.NaN;
        _markerTipText = "";
    }

    // Shift held: tune freely in 100 Hz steps, for stations that are not on the 12.5 kHz grid (MrBungle, 2026-12-11).
    private double Snap(double hz)
    {
        double step = (ModifierKeys & Keys.Shift) != 0 ? 100 : ChannelStepHz;
        return Math.Round(hz / step) * step;
    }

    // Double-click: centre the tuning line on the signal under the mouse.
    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (e.Button != MouseButtons.Left || _history.Count == 0)
        {
            return;
        }
        double clicked = OffsetAt(e.X);
        double? centre = SignalCentre(clicked);
        if (centre == null)
        {
            return;
        }
        double hz = Math.Round(Real(CenterHz + centre.Value) / 100) * 100;
        TunedHz = hz;
        Invalidate();
        TuneRequested?.Invoke(hz);
    }

    // Power-weighted centre (offset from CenterHz) of the signal nearest the given offset, from the recent
    // waterfall rows (their per-bin maximum, so bursty pages show up). Null if nothing stands above the noise.
    private double? SignalCentre(double offsetHz)
    {
        int rows = Math.Min(_history.Count, 60);
        int n = _history[^1].Length;
        var peak = new float[n];
        Array.Fill(peak, float.MinValue);
        for (int r = _history.Count - rows; r < _history.Count; r++)
        {
            float[] row = _history[r];
            if (row.Length != n)
            {
                continue;
            }
            for (int b = 0; b < n; b++)
            {
                peak[b] = Math.Max(peak[b], row[b]);
            }
        }
        double binHz = SampleRate / n;
        int centreBin = (int)Math.Round(offsetHz / binHz + n / 2.0);
        int half = (int)Math.Ceiling(20_000 / binHz);
        int lo = Math.Max(0, centreBin - half), hi = Math.Min(n - 1, centreBin + half);
        if (hi <= lo)
        {
            return null;
        }
        float[] sorted = peak.Where(v => v > float.MinValue).OrderBy(v => v).ToArray();
        if (sorted.Length == 0)
        {
            return null;
        }
        float noise = sorted[sorted.Length / 2];
        int best = lo;
        for (int b = lo; b <= hi; b++)
        {
            if (peak[b] > peak[best])
            {
                best = b;
            }
        }
        float threshold = Math.Max(noise + 6, peak[best] - 15);
        if (peak[best] < noise + 6)
        {
            return null;
        }
        // Walk out from the peak while the signal stays above the threshold, then take the weighted centre.
        int a = best, z = best;
        while (a > lo && peak[a - 1] >= threshold)
        {
            a--;
        }
        while (z < hi && peak[z + 1] >= threshold)
        {
            z++;
        }
        double sum = 0, weighted = 0;
        for (int b = a; b <= z; b++)
        {
            double w = Math.Pow(10, (peak[b] - noise) / 10.0);
            sum += w;
            weighted += w * b;
        }
        double bin = weighted / sum;
        return (bin - n / 2.0) * binHz;
    }

    private void ShowMenu(Point at)
    {
        double hz = Real(CenterHz + OffsetAt(at.X));
        double tolerance = Math.Max(15_000, (_viewHighHz - _viewLowHz) / Math.Max(1, Width) * 8);
        Marker? near = Markers.OrderBy(m => Math.Abs(m.FrequencyHz - hz)).FirstOrDefault(m => Math.Abs(m.FrequencyHz - hz) < tolerance);
        var menu = new ContextMenuStrip();
        bool nearIsTuned = near != null && !double.IsNaN(TunedHz) && Math.Abs(near.FrequencyHz - TunedHz) < 1000;
        if (near != null && !nearIsTuned)
        {
            menu.Items.Add($"Tune to {near.FrequencyHz / 1e6:0.0000} MHz (signal monitor)", null, (_, _) => ChannelMonitorRequested?.Invoke(near.FrequencyHz));
            menu.Items.Add($"Stop decoding {near.FrequencyHz / 1e6:0.0000} MHz", null, (_, _) => ChannelRemoveRequested?.Invoke(near.FrequencyHz));
        }
        else if (near == null)
        {
            double snapped = Snap(hz);
            menu.Items.Add($"Also decode {snapped / 1e6:0.0000} MHz (extra channel)", null, (_, _) => ChannelAddRequested?.Invoke(snapped));
        }
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Zoom in", null, (_, _) => Zoom(2, OffsetAt(at.X)));
        menu.Items.Add("Zoom out", null, (_, _) => Zoom(0.5, OffsetAt(at.X)));
        menu.Items.Add("Show the whole band", null, (_, _) => ResetView());
        _theme.ApplyMenu(menu);
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        menu.Show(this, at);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _fall?.Dispose();
            _fall = null;
            _markerTip.Dispose();
        }
        base.Dispose(disposing);
    }
}
