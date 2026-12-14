// Produced by MrBungle
// 2026-12-12
using System.Runtime.InteropServices;

namespace PagerScope.App;

// Windows touch gestures (WM_GESTURE): finger pan and pinch-zoom. Windows sends these instead of mouse
// drags when a finger moves on the screen; taps still arrive as normal mouse clicks.
internal static class Gestures
{
    public const int WM_GESTURE = 0x0119;
    public const int GID_BEGIN = 1, GID_END = 2, GID_ZOOM = 3, GID_PAN = 4;
    public const int GF_BEGIN = 1, GF_INERTIA = 2, GF_END = 4;

    [StructLayout(LayoutKind.Sequential)]
    private struct GESTUREINFO
    {
        public uint cbSize;
        public uint dwFlags;
        public uint dwID;
        public IntPtr hwndTarget;
        public short x;
        public short y;
        public uint dwInstanceID;
        public uint dwSequenceID;
        public ulong ullArguments;
        public uint cbExtraArgs;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetGestureInfo(IntPtr hGestureInfo, ref GESTUREINFO pGestureInfo);

    [DllImport("user32.dll")]
    private static extern bool CloseGestureInfoHandle(IntPtr hGestureInfo);

    public readonly record struct Info(int Id, int Flags, Point Screen, ulong Arguments);

    // Reads a WM_GESTURE message. Returns false when it can't be read (then let Windows handle it).
    public static bool TryRead(ref Message m, out Info info)
    {
        info = default;
        try
        {
            var gi = new GESTUREINFO { cbSize = (uint)Marshal.SizeOf<GESTUREINFO>() };
            if (!GetGestureInfo(m.LParam, ref gi))
            {
                return false;
            }
            info = new Info((int)gi.dwID, (int)gi.dwFlags, new Point(gi.x, gi.y), gi.ullArguments);
            return true;
        }
        catch
        {
            return false;
        }
    }

    // Call after handling a gesture yourself (instead of passing it on to Windows).
    public static void Done(ref Message m)
    {
        try
        {
            CloseGestureInfoHandle(m.LParam);
        }
        catch
        {
        }
        m.Result = IntPtr.Zero;
    }
}

// The page lists: a finger dragged up or down scrolls the list (Windows doesn't do it for this control).
internal sealed class TouchGrid : DataGridView
{
    private int _lastY;
    private double _carry;

    // Double-buffered: big lists repaint without flicker or stalls when windows move over them.
    public TouchGrid()
    {
        DoubleBuffered = true;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Gestures.WM_GESTURE && Gestures.TryRead(ref m, out Gestures.Info g) && g.Id == Gestures.GID_PAN)
        {
            if ((g.Flags & Gestures.GF_BEGIN) != 0)
            {
                _lastY = g.Screen.Y;
                _carry = 0;
            }
            else if (RowCount > 0)
            {
                _carry += _lastY - g.Screen.Y;
                _lastY = g.Screen.Y;
                int rowH = Math.Max(8, RowTemplate.Height);
                int rows = (int)(_carry / rowH);
                if (rows != 0)
                {
                    _carry -= rows * rowH;
                    try
                    {
                        int first = Math.Clamp(FirstDisplayedScrollingRowIndex + rows, 0, RowCount - 1);
                        FirstDisplayedScrollingRowIndex = first;
                    }
                    catch (InvalidOperationException)
                    {
                    }
                }
            }
            Gestures.Done(ref m);
            return;
        }
        base.WndProc(ref m);
    }
}
