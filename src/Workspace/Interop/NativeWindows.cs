using System.Runtime.InteropServices;

namespace Workspace.Interop;

/// <summary>Win32 window helpers shared by the native hosts (Explorer view, adopted app windows).</summary>
internal static class NativeWindows
{
    public const int WsChild = 0x40000000;
    public const int WsVisible = 0x10000000;
    public const int WsClipChildren = 0x02000000;
    public const int WsClipSiblings = 0x04000000;
    public const long WsPopup = 0x80000000L;
    public const long WsCaption = 0x00C00000L;
    public const long WsThickFrame = 0x00040000L;
    public const long WsSysMenu = 0x00080000L;
    public const long WsMinimizeBox = 0x00020000L;
    public const long WsMaximizeBox = 0x00010000L;
    public const long WsExAppWindow = 0x00040000L;
    public const long WsExToolWindow = 0x00000080L;
    public const int GwlStyle = -16;
    public const int GwlExStyle = -20;
    public const uint GwOwner = 4;
    public const uint WmClose = 0x0010;
    public const int SwShow = 5;
    public const uint SwpNoZOrder = 0x0004;
    public const uint SwpFrameChanged = 0x0020;
    public const uint SwpShowWindow = 0x0040;

    private const int SsBlackRect = 0x4; // static control filled with the (dark) frame color instead of white

    /// <summary>A plain dark child window to parent native content into.</summary>
    public static IntPtr CreateContainer(IntPtr parent) =>
        CreateWindowEx(0, "static", "", WsChild | WsVisible | WsClipChildren | WsClipSiblings | SsBlackRect,
            0, 0, 100, 100, parent, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);

    public static (int Width, int Height) ClientSize(IntPtr hwnd)
    {
        GetClientRect(hwnd, out var r);
        return (r.Right - r.Left, r.Bottom - r.Top);
    }

    /// <summary>Thickness of a window's non-client frame (title bar, borders) on each side, in pixels.</summary>
    public static Rect FrameMargins(IntPtr hwnd)
    {
        GetWindowRect(hwnd, out var window);
        GetClientRect(hwnd, out var client);
        var origin = new Point { X = 0, Y = 0 };
        ClientToScreen(hwnd, ref origin);
        return new Rect(
            origin.X - window.Left,
            origin.Y - window.Top,
            window.Right - (origin.X + client.Right),
            window.Bottom - (origin.Y + client.Bottom));
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Point
    {
        public int X, Y;
    }

    [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr hwnd, ref Point point);

    /// <summary>Largest visible, unowned, titled top-level window of a process (its main window).</summary>
    public static IntPtr FindMainWindow(int processId)
    {
        IntPtr best = IntPtr.Zero;
        long bestArea = 0;
        EnumWindows((hwnd, _) =>
        {
            GetWindowThreadProcessId(hwnd, out var pid);
            if (pid != processId || !IsWindowVisible(hwnd) || GetWindow(hwnd, GwOwner) != IntPtr.Zero) return true;
            if (GetWindowTextLength(hwnd) == 0) return true;
            GetWindowRect(hwnd, out var r);
            long area = (long)(r.Right - r.Left) * (r.Bottom - r.Top);
            if (area > bestArea)
            {
                bestArea = area;
                best = hwnd;
            }
            return true;
        }, IntPtr.Zero);
        return best;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Rect
    {
        public int Left, Top, Right, Bottom;
        public Rect(int l, int t, int r, int b) { Left = l; Top = t; Right = r; Bottom = b; }
    }

    public delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern IntPtr CreateWindowEx(int exStyle, string className, string windowName, int style,
        int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    [DllImport("user32.dll")] public static extern bool DestroyWindow(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr hwnd, int x, int y, int w, int h, bool repaint);
    [DllImport("user32.dll")] public static extern IntPtr SetParent(IntPtr child, IntPtr parent);
    public const int SW_RESTORE = 9;
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hwnd, int cmd);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
    [DllImport("user32.dll")] public static extern int GetWindowTextLength(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int processId);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);
}
