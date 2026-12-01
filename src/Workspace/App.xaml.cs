using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Workspace.Settings;

namespace Workspace;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandledException;
        ClearInheritedClaudeSessionMarkers();
        Interop.DarkMode.FollowWindowsSetting();

        var settings = SettingsStore.Load();
        ApplyTheme(Resources, settings);

        var window = new MainWindow(settings);
        MainWindow = window;
        window.Show();
    }

    /// <summary>
    /// If the dashboard itself was started from a Claude Code session, these markers would make every terminal tab
    /// think it is a child session (transcript saving off). Tabs should be independent top-level sessions.
    /// User configuration variables (other CLAUDE_CODE_* settings) are left alone.
    /// </summary>
    private static void ClearInheritedClaudeSessionMarkers()
    {
        foreach (var name in new[] { "CLAUDECODE", "CLAUDE_CODE_ENTRYPOINT", "CLAUDE_CODE_CHILD_SESSION" })
            Environment.SetEnvironmentVariable(name, null);
    }

    /// <summary>Workspace colors and the terminal style from settings. Also called on a theme or font change.</summary>
    public static void ApplyTheme(ResourceDictionary resources, AppSettings settings)
    {
        var theme = Themes.ThemeCatalog.Resolve(settings.Theme, settings.CustomThemes);
        Themes.ThemeManager.Apply(resources, theme, settings.PanelOpacity, settings.WindowBackground, settings.HighlightColor,
            settings.FocusColor);
        Interop.BrandGlyphs.LogoColor = Themes.ThemeManager.ToColor(theme.FilledFrom(Themes.ThemeCatalog.TokyoNight).Text);

        var terminalColors = (string.IsNullOrWhiteSpace(settings.TerminalColors)
            ? theme
            : Themes.ThemeCatalog.Resolve(settings.TerminalColors, settings.CustomThemes))
            .WithTerminalOverrides(settings.TerminalPalette);
        var font = string.IsNullOrWhiteSpace(settings.TerminalFontFamily) ? "Cascadia Mono" : settings.TerminalFontFamily.Trim();
        Views.EmbeddedContent.Style = new Views.TerminalStyle(font, Math.Clamp(settings.TerminalFontSize, 8, 24), terminalColors,
            Views.TerminalThemes.Cursor(settings.TerminalCursor), Math.Clamp(settings.TerminalCornerRadius, 0, 30),
            Math.Clamp(settings.TerminalPadding, 0, 30));
        resources["TerminalBackgroundBrush"] = Themes.ThemeManager.TryBrush(terminalColors.TerminalBackground)
                                               ?? resources["TerminalBackgroundBrush"];
    }

    /// <summary>
    /// Keeps the workspace alive (and any unsaved note in memory) instead of crashing on a stray error.
    /// The full error goes to %APPDATA%\Workspace\error.log; the dialog is shown later, because showing it
    /// right here can itself fail when the error happened while WPF had dispatcher processing suspended.
    /// </summary>
    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        try
        {
            var log = Path.Combine(Path.GetDirectoryName(SettingsStore.FilePath)!, "error.log");
            File.AppendAllText(log, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {e.Exception}\n\n");
        }
        catch (IOException)
        {
            // Logging is best effort.
        }

        var message = e.Exception.Message;
        Dispatcher.BeginInvoke(() =>
            MessageBox.Show(message + "\n\nDetails were written to error.log next to settings.json.",
                "King Workspace error", MessageBoxButton.OK, MessageBoxImage.Warning),
            DispatcherPriority.Background);
    }
}
