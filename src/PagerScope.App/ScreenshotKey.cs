// Produced by MrBungle
// 2026-12-14

using System.Diagnostics;
using System.Runtime.InteropServices;

namespace PagerScope.App;

// F12 takes a screenshot even while a dialog or message box is open (0.10.8, MrBungle 2026-12-14).
// A menu shortcut only works when the main window has the focus, so this watches the keyboard instead
// and reacts only when one of PagerView's own windows is in front; F12 in other programs is left alone.
internal sealed class ScreenshotKey : IDisposable
{
    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100;
    private const int WM_KEYUP = 0x0101;
    private const int WM_SYSKEYDOWN = 0x0104;
    private const int WM_SYSKEYUP = 0x0105;
    private const int VK_F12 = 0x7B;

    private delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct KbdLlHookStruct
    {
        public int VkCode;
        public int ScanCode;
        public int Flags;
        public int Time;
        public IntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, HookProc fn, IntPtr hMod, uint threadId);

    [DllImport("user32.dll")]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(IntPtr hWnd, out Rect rect);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? name);

    private readonly HookProc _proc;
    private readonly Action _onPress;
    private readonly uint _pid = (uint)Environment.ProcessId;
    private IntPtr _hook;
    private bool _down;

    public ScreenshotKey(Action onPress)
    {
        _onPress = onPress;
        _proc = Callback;
        _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(null), 0);
    }

    public bool Active => _hook != IntPtr.Zero;

    public static bool IsOurs(IntPtr hWnd)
    {
        if (hWnd == IntPtr.Zero)
        {
            return false;
        }
        GetWindowThreadProcessId(hWnd, out uint pid);
        return pid == (uint)Environment.ProcessId;
    }

    private IntPtr Callback(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0 && Marshal.ReadInt32(lParam) == VK_F12)
        {
            int msg = (int)wParam;
            GetWindowThreadProcessId(GetForegroundWindow(), out uint pid);
            if (pid == _pid)
            {
                if (msg is WM_KEYDOWN or WM_SYSKEYDOWN)
                {
                    if (!_down)
                    {
                        _down = true;
                        try
                        {
                            _onPress();
                        }
                        catch (Exception ex)
                        {
                            Debug.WriteLine(ex);
                        }
                    }
                }
                else if (msg is WM_KEYUP or WM_SYSKEYUP)
                {
                    _down = false;
                }
                return (IntPtr)1; // eaten, so it doesn't also fire as a menu shortcut
            }
            if (msg is WM_KEYUP or WM_SYSKEYUP)
            {
                _down = false;
            }
        }
        return CallNextHookEx(_hook, code, wParam, lParam);
    }

    public void Dispose()
    {
        if (_hook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }
    }
}
