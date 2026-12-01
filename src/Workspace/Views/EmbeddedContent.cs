using System.Windows;
using System.Windows.Media;
using EasyWindowsTerminalControl;
using Microsoft.Terminal.Wpf;
using Workspace.Themes;
using Workspace.ViewModels;

namespace Workspace.Views;

/// <summary>Creates and tears down the native-backed views shared by stage tabs and app panels.</summary>
internal static class EmbeddedContent
{
    public static FrameworkElement Create(TabKind kind, string name, string commandLine, string? workingDirectory) => kind switch
    {
        TabKind.Explorer => new ExplorerTabView(workingDirectory),
        TabKind.App => new AppTabView(name, commandLine, workingDirectory),
        _ => CreateTerminal(commandLine, workingDirectory),
    };

    /// <summary>terminal.style: font and colors for every terminal tab. Set from settings before tabs are created.</summary>
    public static TerminalStyle Style { get; set; } = new("Cascadia Mono", 11, ThemeCatalog.TokyoNight, CursorStyle.BlinkingBar, 15, 10);

    private static EasyTerminalControl CreateTerminal(string commandLine, string? workingDirectory)
    {
        var terminal = new EasyTerminalControl
        {
            StartupCommandLine = commandLine,
            WorkingDirectory = workingDirectory,
            FontFamilyWhenSettingTheme = new FontFamily(Style.FontFamily),
            FontSizeWhenSettingTheme = (int)Math.Round(Style.FontSize),
            Theme = TerminalThemes.From(Style.Colors, Style.Cursor),
        };
        TerminalClipboard.Attach(terminal); // the control has no copy/paste of its own
        // Padding is filled with the terminal's own background, so the text sits inset in one rounded block.
        terminal.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "TerminalBackgroundBrush");
        terminal.Padding = new Thickness(Style.Padding);
        Interop.RoundedCorners.Apply(terminal, Style.CornerRadius);
        return terminal;
    }

    /// <summary>Applies the current <see cref="Style"/> to a running terminal tab (no-op for other tabs).</summary>
    public static void Restyle(FrameworkElement control)
    {
        if (control is not EasyTerminalControl terminal) return;
        var theme = TerminalThemes.From(Style.Colors, Style.Cursor);
        terminal.FontFamilyWhenSettingTheme = new FontFamily(Style.FontFamily);
        terminal.FontSizeWhenSettingTheme = (int)Math.Round(Style.FontSize);
        terminal.Theme = theme;
        terminal.Padding = new Thickness(Style.Padding);
        Interop.RoundedCorners.Apply(terminal, Style.CornerRadius);
        try
        {
            // Setting the same Theme value may not reapply it, so push font and colors to the live control directly.
            terminal.Terminal?.SetTheme(theme, Style.FontFamily, (short)Math.Round(Style.FontSize));
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            // Not attached yet: it picks the style up from the properties above when it starts.
        }
    }

    /// <summary>Sends a message to the program in a terminal tab. False if it isn't a terminal or the program has exited.</summary>
    public static bool TrySubmit(FrameworkElement control, string text) =>
        control is EasyTerminalControl terminal && TerminalClipboard.TrySubmit(terminal, text);

    public static TabKind KindFromEmbed(string? embed) => embed switch
    {
        "explorer" => TabKind.Explorer,
        "window" => TabKind.App,
        _ => TabKind.Terminal,
    };

    public static string EmbedFromKind(TabKind kind) => kind switch
    {
        TabKind.Explorer => "explorer",
        TabKind.App => "window",
        _ => "terminal",
    };

    /// <summary>Ends whatever it hosts: the terminal process tree, the Explorer view, or the adopted app.</summary>
    public static void Close(FrameworkElement control)
    {
        switch (control)
        {
            case EasyTerminalControl terminal: KillTerminal(terminal); break;
            case IDisposable disposable: disposable.Dispose(); break;
        }
    }

    private static void KillTerminal(EasyTerminalControl control)
    {
        try
        {
            var term = control.ConPTYTerm;
            if (term?.Process is { HasExited: false } process) process.Kill(true);
            term?.StopExternalTermOnly();
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or System.ComponentModel.Win32Exception or ObjectDisposedException)
        {
            // Process already gone.
        }
    }
}

/// <summary>Font and colors for terminal tabs.</summary>
public sealed record TerminalStyle(string FontFamily, double FontSize, ThemePalette Colors, CursorStyle Cursor, double CornerRadius, double Padding);

internal static class TerminalThemes
{
    /// <summary>Cursor names offered in settings (CursorStyle values without the default-block oddity).</summary>
    public static readonly string[] CursorNames = ["BlinkingBar", "SteadyBar", "BlinkingBlock", "SteadyBlock", "BlinkingUnderline", "SteadyUnderline"];

    /// <summary>"Bar", "SteadyBlock", … → the cursor style; unknown names give a blinking bar.</summary>
    public static CursorStyle Cursor(string? name)
    {
        var n = (name ?? "").Trim();
        if (n.Length > 0 && !n.StartsWith("Blinking", StringComparison.OrdinalIgnoreCase)
                         && !n.StartsWith("Steady", StringComparison.OrdinalIgnoreCase)) n = "Blinking" + n;
        return Enum.TryParse<CursorStyle>(n, ignoreCase: true, out var c) && CursorNames.Contains(c.ToString()) ? c : CursorStyle.BlinkingBar;
    }

    public static TerminalTheme From(ThemePalette palette, CursorStyle cursor = CursorStyle.BlinkingBar)
    {
        var p = palette.FilledFrom(ThemeCatalog.TokyoNight);
        return new TerminalTheme
        {
            DefaultBackground = Rgb(p.TerminalBackground),
            DefaultForeground = Rgb(p.TerminalForeground),
            DefaultSelectionBackground = Rgb(p.TerminalSelection),
            CursorStyle = cursor,
            ColorTable = p.Ansi!.Select(Rgb).ToArray(),
        };
    }

    /// <summary>COLORREF is 0x00BBGGRR.</summary>
    private static uint Rgb(string? hex) =>
        ThemePalette.TryParse(hex, out var c) ? (uint)(c.R | (c.G << 8) | (c.B << 16)) : 0;
}
