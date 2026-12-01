using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Workspace.Interop;

/// <summary>
/// terminal.corners: rounds a control that hosts native windows (the terminal). A WPF CornerRadius or Clip cannot cut a
/// native child window (airspace), so the WPF parts get a rounded Clip and every hosted window gets a matching window
/// region (SetWindowRgn), re-applied whenever the layout moves or resizes them.
/// </summary>
internal static class RoundedCorners
{
    private static readonly DependencyProperty RadiusProperty =
        DependencyProperty.RegisterAttached("Radius", typeof(double), typeof(RoundedCorners), new PropertyMetadata(0.0));

    private static readonly DependencyProperty HookedProperty =
        DependencyProperty.RegisterAttached("Hooked", typeof(bool), typeof(RoundedCorners), new PropertyMetadata(false));

    /// <summary>Rounds <paramref name="root"/> with <paramref name="radius"/> device-independent pixels (0 = square).</summary>
    public static void Apply(FrameworkElement root, double radius)
    {
        root.SetValue(RadiusProperty, Math.Max(0, radius));
        if (!(bool)root.GetValue(HookedProperty))
        {
            root.SetValue(HookedProperty, true);
            root.Loaded += (_, _) => Update(root);
            root.SizeChanged += (_, _) => Update(root);
            root.LayoutUpdated += (_, _) => Update(root); // the hosted window can move without the root resizing
        }
        Update(root);
    }

    private static readonly Dictionary<IntPtr, (int W, int H, int X, int Y, int R)> Applied = [];

    private static void Update(FrameworkElement root)
    {
        var radius = (double)root.GetValue(RadiusProperty);
        if (root.ActualWidth <= 0 || root.ActualHeight <= 0) return;

        var bounds = new Rect(0, 0, root.ActualWidth, root.ActualHeight);
        if (radius <= 0) root.ClearValue(UIElement.ClipProperty);
        else if (root.Clip is not RectangleGeometry clip || clip.Rect != bounds || clip.RadiusX != radius)
            root.Clip = new RectangleGeometry(bounds, radius, radius);

        if (PresentationSource.FromVisual(root) is null) return;
        var dpi = VisualTreeHelper.GetDpi(root);
        foreach (var host in Descendants<HwndHost>(root))
        {
            var handle = host.Handle;
            if (handle == IntPtr.Zero || host.ActualWidth <= 0 || !host.IsVisible) continue;

            // The root's rounded rectangle in the hosted window's own pixel coordinates.
            Point offset;
            try { offset = host.TransformToAncestor(root).Transform(new Point(0, 0)); }
            catch (InvalidOperationException) { continue; }
            var x = (int)Math.Round(-offset.X * dpi.DpiScaleX);
            var y = (int)Math.Round(-offset.Y * dpi.DpiScaleY);
            var w = (int)Math.Round(root.ActualWidth * dpi.DpiScaleX);
            var h = (int)Math.Round(root.ActualHeight * dpi.DpiScaleY);
            var r = (int)Math.Round(radius * 2 * dpi.DpiScaleX);

            // A window region interferes with the terminal's scroll and partial redraws (stale blocks while scrolling),
            // so only clip when the hosted window actually reaches into a rounded corner. With enough padding the
            // window sits inside the curve (a corner cuts in at most radius·(1 − 1/√2)) and the WPF clip is enough.
            var inset = Math.Min(Math.Min(-x, -y), Math.Min(w - (-x) - HostWidth(host, dpi), h - (-y) - HostHeight(host, dpi)));
            if (inset >= radius * dpi.DpiScaleX * (1 - 1 / Math.Sqrt(2))) r = 0;

            var key = (w, h, x, y, r);
            if (Applied.TryGetValue(handle, out var last) && last == key) continue;
            Applied[handle] = key;

            if (r == 0)
            {
                SetWindowRgn(handle, IntPtr.Zero, true);
                continue;
            }
            // +1: CreateRoundRectRgn excludes the right and bottom edges.
            var region = CreateRoundRectRgn(x, y, x + w + 1, y + h + 1, r, r);
            if (region != IntPtr.Zero && SetWindowRgn(handle, region, true) == 0) DeleteObject(region); // the window owns it on success
        }
    }

    private static int HostWidth(HwndHost host, DpiScale dpi) => (int)Math.Round(host.ActualWidth * dpi.DpiScaleX);
    private static int HostHeight(HwndHost host, DpiScale dpi) => (int)Math.Round(host.ActualHeight * dpi.DpiScaleY);

    private static IEnumerable<T> Descendants<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match) yield return match;
            else foreach (var nested in Descendants<T>(child)) yield return nested;
        }
    }

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int widthEllipse, int heightEllipse);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr handle);

    [DllImport("user32.dll")]
    private static extern int SetWindowRgn(IntPtr hwnd, IntPtr region, bool redraw);
}
