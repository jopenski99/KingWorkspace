using System.Text.Json;

namespace Workspace.Settings;

public sealed class AppSettings
{
    public string VaultPath { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Workspace Vault");
    public string WorkspaceFolder { get; set; } = "Workspace";

    /// <summary>Mica, Acrylic or None.</summary>
    public string Backdrop { get; set; } = "Mica";

    /// <summary>Panel opacity over the backdrop, 0.5–1.0.</summary>
    public double PanelOpacity { get; set; } = 0.9;

    /// <summary>Color theme by name: a built-in (Tokyo Night, Catppuccin Mocha, Gruvbox Dark, Nord, Dracula, Rosé Pine) or one of CustomThemes.</summary>
    public string Theme { get; set; } = Themes.ThemeCatalog.DefaultName;

    /// <summary>Your own themes. Give each a name and only the "#RRGGBB" colors you want to change; baseOn picks the built-in for the rest.</summary>
    public List<Themes.ThemePalette> CustomThemes { get; set; } = new();

    /// <summary>Font for terminal tabs (Claude Code, cmd). Must be installed; monospace.</summary>
    public string TerminalFontFamily { get; set; } = "Cascadia Mono";

    /// <summary>Terminal font size in points, 8–24.</summary>
    public double TerminalFontSize { get; set; } = 11;

    /// <summary>Terminal colors from another theme by name. Null = same as Theme.</summary>
    public string? TerminalColors { get; set; }

    /// <summary>
    /// Your own terminal colors on top of TerminalColors: terminalBackground, terminalForeground, terminalSelection
    /// and ansi (16 colors; "" keeps that slot). Only the colors you set change. Null = none.
    /// </summary>
    public Themes.ThemePalette? TerminalPalette { get; set; }

    /// <summary>Terminal cursor: Bar, Block or Underline, each blinking unless prefixed "Steady" (e.g. SteadyBlock).</summary>
    public string TerminalCursor { get; set; } = "BlinkingBar";

    /// <summary>Rounded corners of terminal tabs, in pixels (0 = square, max 30).</summary>
    public int TerminalCornerRadius { get; set; } = 15;

    /// <summary>Space between the terminal's edge and its text, in pixels (0–30).</summary>
    public int TerminalPadding { get; set; } = 10;

    /// <summary>Window background "#RRGGBB" behind the panels, shown when backdrop is None. Null = the theme's.</summary>
    public string? WindowBackground { get; set; }

    /// <summary>Highlight "#RRGGBB" for active tabs, selected rows and hovered menu items. Null = the theme's selection color.</summary>
    public string? HighlightColor { get; set; }

    /// <summary>Color of the bars beside focus items and the Summary toggle. Null = the theme's.</summary>
    public string? FocusColor { get; set; }

    /// <summary>
    /// Per-component colors on top of the theme, by id: window, header, priorities, discussions, stage, feed, dock.
    /// Each may set background, text and accent ("#RRGGBB"); anything left out follows the theme.
    /// </summary>
    public Dictionary<string, ComponentColors> ComponentColors { get; set; } = new();

    /// <summary>
    /// Default working folder: where "Folder…" starts, and where cmd and other console tabs open when their own folder
    /// is missing. Null = the first quick-launch project.
    /// </summary>
    public string? DefaultWorkingDirectory { get; set; }

    /// <summary>DefaultWorkingDirectory if it exists, else the first quick-launch project that does, else your user folder.</summary>
    public string ResolveWorkingDirectory() =>
        new[] { DefaultWorkingDirectory }.Concat(TerminalProjects.Select(p => (string?)p.Path))
            .FirstOrDefault(d => !string.IsNullOrWhiteSpace(d) && Directory.Exists(d))
        ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public string? LastProject { get; set; }

    /// <summary>Named panel arrangements (Alt+1, Alt+2, … in this order). Null = built-in Default/Focus/Meeting.</summary>
    public List<Layout.LayoutPreset>? Layouts { get; set; }

    public string ActiveLayout { get; set; } = "Default";

    /// <summary>Apps opened on their own panel. Shared by all layouts; reopened on start.</summary>
    public List<Layout.AppPanelSpec> AppPanels { get; set; } = new();

    /// <summary>Your names for the built-in tabs (priorities, discussions, stage, feed), by id. App tabs keep theirs in AppPanels.</summary>
    public Dictionary<string, string> TabNames { get; set; } = new();

    public bool Maximized { get; set; }

    /// <summary>Browser exe for http(s) shortcuts. Empty = Windows default browser.</summary>
    public string WebBrowser { get; set; } = @"C:\Program Files\BraveSoftware\Brave-Browser\Application\brave.exe";

    /// <summary>Tint bar and dock icons to the logo color (#C0CAF5). False = original app colors.</summary>
    public bool MonochromeIcons { get; set; } = true;

    public List<AppSlotSettings> WorkApps { get; set; } = AppSlotDefaults.Work();
    public List<AppSlotSettings> DockApps { get; set; } = AppSlotDefaults.Dock();

    /// <summary>Command started in each terminal tab. Resolved through PATH.</summary>
    public string ClaudeCommand { get; set; } = "claude";

    /// <summary>
    /// The assistant: a Claude Code tab in the vault's Workspace folder, opened as the first tab of the main stage, for
    /// meeting summaries and priority updates. False after you close its tab; reopening it sets it back.
    /// </summary>
    public bool AssistantEnabled { get; set; } = true;

    /// <summary>Command for the assistant tab. Empty = ClaudeCommand. E.g. "claude --permission-mode acceptEdits".</summary>
    public string AssistantCommand { get; set; } = "";

    /// <summary>Date (yyyy-MM-dd) the assistant last got the automatic "summarize yesterday" prompt; once a day.</summary>
    public string? AssistantBriefedOn { get; set; }

    /// <summary>
    /// Days the assistant briefs you on yesterday when the workspace opens: it reads Briefings/yyyy-MM-dd.md if that
    /// was already written, otherwise it writes it. Empty = never. Set from the Theme popup.
    /// </summary>
    public List<DayOfWeek> BriefingDays { get; set; } = Assistant.AssistantPrompts.DefaultBriefingDays();

    /// <summary>Quick-launch folders for Claude Code tabs (editable in Settings → Folders).</summary>
    public List<TerminalProject> TerminalProjects { get; set; } =
    [
        new() { Name = "Home", Path = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) },
    ];
}

/// <summary>
/// One button in the top work bar or bottom dock.
/// Target: an exe path, a URI (https://, ms-settings:), or "shell:AppsFolder\&lt;AppID&gt;" for Start-menu apps.
/// Icon: optional shell path for the icon; defaults to Target. Leave both empty to show the label only.
/// </summary>
public sealed class AppSlotSettings
{
    public string Abbr { get; set; } = "";
    public string Name { get; set; } = "";
    public string Target { get; set; } = "";
    public string? Icon { get; set; }

    /// <summary>Folder the app starts in (e.g. cmd). Set from the button's right-click menu.</summary>
    public string? WorkingDirectory { get; set; }

    /// <summary>
    /// Open inside the main stage instead of a separate window:
    /// "terminal" (console app in a terminal tab), "explorer" (embedded Explorer view),
    /// "window" (start the exe and adopt its window into a tab). Null = separate window.
    /// </summary>
    public string? Embed { get; set; }
}

public static class AppSlotDefaults
{
    private const string Apps = @"shell:AppsFolder\";

    public static List<AppSlotSettings> Work() =>
    [
        new() { Abbr = "t", Name = "Teams", Target = Apps + "MSTeams_8wekyb3d8bbwe!MSTeams" },
        // Web shortcuts until the API-backed tiles exist.
        new() { Abbr = "gh", Name = "GitHub", Target = "https://github.com" },
        new() { Abbr = "j", Name = "Jira", Target = "https://start.atlassian.com" },
        new() { Abbr = "c", Name = "Confluence", Target = "https://start.atlassian.com" },
        new() { Abbr = "o", Name = "Outlook", Target = Apps + "Microsoft.OutlookForWindows_8wekyb3d8bbwe!Microsoft.OutlookforWindows" },
    ];

    public static AppSlotSettings Cmd() => new()
    {
        Abbr = "cmd",
        Name = "Command Prompt",
        Target = Path.Combine(Environment.SystemDirectory, "cmd.exe"),
        WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        Embed = "terminal",
    };

    public static List<AppSlotSettings> Dock() =>
    [
        new() { Abbr = "tm", Name = "Task Manager", Target = Apps + "Microsoft.AutoGenerated.{923DD477-5846-686B-A659-0FCCD73851A8}" },
        new() { Abbr = "e", Name = "File Explorer", Target = Apps + "Microsoft.Windows.Explorer", Embed = "explorer" },
        Cmd(),
        new() { Abbr = "br", Name = "Brave", Target = Apps + "Brave" },
        new() { Abbr = "s", Name = "Settings", Target = Apps + "windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel" },
        new() { Abbr = "cl", Name = "Claude", Target = Apps + "Claude_pzs8sxrjxfjjc!Claude" },
    ];
}

/// <summary>Colors for one part of the workspace. Null or invalid values follow the theme.</summary>
public sealed class ComponentColors
{
    public string? Background { get; set; }
    public string? Text { get; set; }
    public string? Accent { get; set; }
    /// <summary>Active tab and selected row (the theme's selection color).</summary>
    public string? Highlight { get; set; }
    /// <summary>Bars beside focus items (Priorities) and the Summary toggle.</summary>
    public string? Focus { get; set; }

    public bool IsEmpty =>
        string.IsNullOrWhiteSpace(Background) && string.IsNullOrWhiteSpace(Text) && string.IsNullOrWhiteSpace(Accent)
        && string.IsNullOrWhiteSpace(Highlight) && string.IsNullOrWhiteSpace(Focus);
}

public sealed class TerminalProject
{
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
}

public static class SettingsStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    public static string FilePath { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Workspace", "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Options) ?? new AppSettings();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // Unreadable settings fall back to defaults; the file is rewritten on exit.
        }

        var defaults = new AppSettings();
        Save(defaults);
        return defaults;
    }

    public static void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(settings, Options));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Not fatal: layout and last project just won't persist this time.
        }
    }
}
