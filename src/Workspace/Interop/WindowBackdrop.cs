using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace Workspace.Interop;

public enum BackdropKind
{
    None,
    Mica,
    Acrylic,
}

/// <summary>
/// Windows 11 system backdrop via DWM. Deliberately not AllowsTransparency: that forces software
/// rendering and breaks embedded native windows (terminal, video) through the WPF airspace problem.
/// </summary>
internal static class WindowBackdrop
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaSystemBackdropType = 38; // Windows 11 22H2+
    private const int DwmsbtMainWindow = 2;          // Mica
    private const int DwmsbtTransientWindow = 3;     // Acrylic

    private const int DwmsbtNone = 1;

    /// <summary>
    /// Call from SourceInitialized, or later to switch. None (or an older Windows) paints the solid window background
    /// (WindowFallbackBrush: the theme's or your own background color). Returns false when no backdrop is shown.
    /// </summary>
    public static bool TryApply(Window window, BackdropKind kind)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return false;

        var dark = 1;
        DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int));

        var supported = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621);
        if (HwndSource.FromHwnd(hwnd)?.CompositionTarget is not { } target) return false;

        if (kind == BackdropKind.None || !supported)
        {
            if (supported)
            {
                var none = DwmsbtNone;
                DwmSetWindowAttribute(hwnd, DwmwaSystemBackdropType, ref none, sizeof(int));
                var zero = new Margins(0);
                DwmExtendFrameIntoClientArea(hwnd, ref zero);
            }
            window.SetResourceReference(Control.BackgroundProperty, "WindowFallbackBrush");
            target.BackgroundColor = SystemColors.WindowColor;
            return false;
        }

        var margins = new Margins(-1);
        if (DwmExtendFrameIntoClientArea(hwnd, ref margins) != 0) return false;

        var type = kind == BackdropKind.Acrylic ? DwmsbtTransientWindow : DwmsbtMainWindow;
        if (DwmSetWindowAttribute(hwnd, DwmwaSystemBackdropType, ref type, sizeof(int)) != 0) return false;

        window.Background = Brushes.Transparent;
        target.BackgroundColor = Colors.Transparent;
        KeepActiveLook(hwnd);
        return true;
    }

    private const int WmNcActivate = 0x0086;
    private static readonly HashSet<IntPtr> Hooked = [];

    /// <summary>
    /// DWM swaps Mica/Acrylic for a flat color whenever the window is inactive (another window, a dialog or the
    /// Settings window has focus), so the see-through look vanished after the first click elsewhere. Telling the
    /// default handler the frame is still active keeps the backdrop; WPF's IsActive still follows WM_ACTIVATE.
    /// With None the solid background makes this a no-op, so the hook stays installed.
    /// </summary>
    private static void KeepActiveLook(IntPtr hwnd)
    {
        if (!Hooked.Add(hwnd) || HwndSource.FromHwnd(hwnd) is not { } source) return;
        source.AddHook((IntPtr h, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) =>
        {
            if (msg != WmNcActivate || wParam != IntPtr.Zero) return IntPtr.Zero;
            handled = true;
            return DefWindowProc(h, msg, new IntPtr(1), lParam);
        });
        source.Disposed += (_, _) => Hooked.Remove(hwnd);
    }

    [DllImport("user32.dll")]
    private static extern IntPtr DefWindowProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins margins);

    [StructLayout(LayoutKind.Sequential)]
    private struct Margins
    {
        public int Left, Right, Top, Bottom;
        public Margins(int all) => Left = Right = Top = Bottom = all;
    }
}
