using System.Windows.Media;

namespace Workspace.Interop;

/// <summary>
/// Monochrome vector marks for web shortcuts that have no installed app (so no Windows icon).
/// Paths: Simple Icons v13.21.0 (CC0, https://simpleicons.org), 24x24 viewBox. Trademarks belong to their owners.
/// Drawn in the King Workspace logo color so they sit quietly in the dark bar.
/// </summary>
internal static class BrandGlyphs
{
    /// <summary>The theme's text color, set at startup (icons already made keep their tint until restart).</summary>
    public static Color LogoColor { get; set; } = Color.FromRgb(0xC0, 0xCA, 0xF5);

    private static readonly Dictionary<string, string> Paths = new(StringComparer.OrdinalIgnoreCase)
    {
        ["github"] = "M12 .297c-6.63 0-12 5.373-12 12 0 5.303 3.438 9.8 8.205 11.385.6.113.82-.258.82-.577 0-.285-.01-1.04-.015-2.04-3.338.724-4.042-1.61-4.042-1.61C4.422 18.07 3.633 17.7 3.633 17.7c-1.087-.744.084-.729.084-.729 1.205.084 1.838 1.236 1.838 1.236 1.07 1.835 2.809 1.305 3.495.998.108-.776.417-1.305.76-1.605-2.665-.3-5.466-1.332-5.466-5.930 0-1.31.465-2.38 1.235-3.22-.135-.303-.54-1.523.105-3.176 0 0 1.005-.322 3.3 1.23.96-.267 1.98-.399 3-.405 1.02.006 2.04.138 3 .405 2.28-1.552 3.285-1.23 3.285-1.23.645 1.653.24 2.873.12 3.176.765.84 1.23 1.91 1.23 3.22 0 4.61-2.805 5.625-5.475 5.92.42.36.81 1.096.81 2.22 0 1.606-.015 2.896-.015 3.286 0 .315.21.69.825.57C20.565 22.092 24 17.592 24 12.297c0-6.627-5.373-12-12-12",
        ["jira"] = "M11.571 11.513H0a5.218 5.218 0 0 0 5.232 5.215h2.13v2.057A5.215 5.215 0 0 0 12.575 24V12.518a1.005 1.005 0 0 0-1.005-1.005zm5.723-5.756H5.736a5.215 5.215 0 0 0 5.215 5.214h2.129v2.058a5.218 5.218 0 0 0 5.215 5.214V6.758a1.001 1.001 0 0 0-1.001-1.001zM23.013 0H11.455a5.215 5.215 0 0 0 5.215 5.215h2.129v2.057A5.215 5.215 0 0 0 24 12.483V1.005A1.001 1.001 0 0 0 23.013 0Z",
        ["confluence"] = "M.87 18.257c-.248.382-.53.875-.763 1.245a.764.764 0 0 0 .255 1.04l4.965 3.054a.764.764 0 0 0 1.058-.26c.199-.332.454-.763.733-1.221 1.967-3.247 3.945-2.853 7.508-1.146l4.957 2.337a.764.764 0 0 0 1.028-.382l2.364-5.346a.764.764 0 0 0-.382-1 599.851 599.851 0 0 1-4.965-2.361C10.911 10.970 5.224 11.185.87 18.257zM23.131 5.743c.249-.405.531-.875.764-1.250a.764.764 0 0 0-.256-1.034L18.675.404a.764.764 0 0 0-1.058.26c-.195.335-.451.763-.734 1.225-1.966 3.246-3.945 2.850-7.508 1.146L4.437.694a.764.764 0 0 0-1.027.382L1.046 6.422a.764.764 0 0 0 .382 1c1.039.49 3.105 1.467 4.965 2.361 6.698 3.246 12.392 3.029 16.738-4.040z",
    };

    /// <summary>"glyph:github" or a plain name ("GitHub"). Null when there is no mark for it.</summary>
    public static ImageSource? TryGet(string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        var name = key.StartsWith("glyph:", StringComparison.OrdinalIgnoreCase) ? key[6..] : key;
        if (!Paths.TryGetValue(name.Trim(), out var data)) return null;

        var brush = new SolidColorBrush(LogoColor);
        brush.Freeze();
        // F1 = nonzero fill rule, which is what SVG uses by default.
        var drawing = new GeometryDrawing(brush, null, Geometry.Parse("F1 " + data));
        var image = new DrawingImage(drawing);
        image.Freeze();
        return image;
    }
}
