using System.Windows;
using System.Windows.Media;

namespace Workspace.Themes;

/// <summary>
/// theme.apply: writes a palette into the application's brush resources. XAML uses DynamicResource for these keys,
/// so a theme switch repaints everything already on screen. Brushes are replaced (and frozen), never mutated.
/// </summary>
public static class ThemeManager
{
    public static ThemePalette Current { get; private set; } = ThemeCatalog.TokyoNight;

    public static void Apply(ResourceDictionary resources, ThemePalette theme, double panelOpacity, string? windowBackground = null,
        string? highlight = null, string? focus = null)
    {
        var p = theme.FilledFrom(ThemeCatalog.TokyoNight);
        Current = p;
        PanelAlpha = (byte)Math.Round(Math.Clamp(panelOpacity, 0.5, 1.0) * 255);
        var panelAlpha = PanelAlpha;

        Set(resources, "WindowFallbackBrush", ThemePalette.TryParse(windowBackground, out _) ? windowBackground : p.Window);
        Set(resources, "PanelBrush", p.Panel, panelAlpha);
        Set(resources, "SurfaceBrush", p.Surface, 0xCC);
        Set(resources, "MenuBrush", p.Surface);
        Set(resources, "SurfaceHoverBrush", p.SurfaceHover);
        Set(resources, "RowHoverBrush", p.RowHover, 0x66);
        Set(resources, "SelectionBrush", ThemePalette.TryParse(highlight, out _) ? highlight : p.Selection);
        Set(resources, "LineBrush", p.Line);
        Set(resources, "TextBrush", p.Text);
        Set(resources, "MutedBrush", p.Muted);
        Set(resources, "AccentBrush", p.Accent);
        Set(resources, "DropPreviewBrush", p.Accent, 0x38);
        Set(resources, "FocusItemBrush", ThemePalette.TryParse(focus, out _) ? focus : p.FocusItem);
        Set(resources, "DoneBrush", p.Done);
        Set(resources, "OnAccentBrush", p.OnAccent);
        Set(resources, "ThumbBrush", p.Thumb);
        Set(resources, "DangerBrush", p.Danger);
        Set(resources, "EditorBrush", p.Panel, 0x66);
        Set(resources, "TerminalBackgroundBrush", p.TerminalBackground);
    }

    /// <summary>Alpha of panel fills (panelOpacity), for per-component backgrounds.</summary>
    public static byte PanelAlpha { get; private set; } = 0xE6;

    /// <summary>A frozen brush for "#RRGGBB", or null when the value is empty or invalid.</summary>
    public static SolidColorBrush? TryBrush(string? hex, byte alpha = 0xFF)
    {
        if (!ThemePalette.TryParse(hex, out _)) return null;
        var brush = new SolidColorBrush(ToColor(hex, alpha));
        brush.Freeze();
        return brush;
    }

    public static Color ToColor(string? hex, byte alpha = 0xFF) =>
        ThemePalette.TryParse(hex, out var c) ? Color.FromArgb(alpha, c.R, c.G, c.B) : Colors.Magenta;

    private static void Set(ResourceDictionary resources, string key, string? hex, byte alpha = 0xFF)
    {
        var brush = new SolidColorBrush(ToColor(hex, alpha));
        brush.Freeze();
        resources[key] = brush;
    }
}
