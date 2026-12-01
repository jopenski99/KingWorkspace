using System.Globalization;

namespace Workspace.Themes;

/// <summary>
/// theme.palette: one color theme for the whole workspace (panels, text, accents) and its terminals.
/// Colors are "#RRGGBB" strings so custom themes can be written by hand in settings.json (customThemes).
/// A custom theme only needs the colors it changes; the rest come from <see cref="BaseOn"/> (default Tokyo Night).
/// </summary>
public sealed class ThemePalette
{
    public string Name { get; set; } = "";

    /// <summary>Custom themes: the built-in theme that fills in any color left out.</summary>
    public string? BaseOn { get; set; }

    // Workspace
    public string? Window { get; set; }       // behind the panels when there is no Mica
    public string? Panel { get; set; }        // panel fill (panelOpacity is applied on top)
    public string? Surface { get; set; }      // inputs, buttons, menus
    public string? SurfaceHover { get; set; }
    public string? RowHover { get; set; }
    public string? Selection { get; set; }
    public string? Line { get; set; }         // borders
    public string? Text { get; set; }
    public string? Muted { get; set; }
    public string? Accent { get; set; }
    public string? FocusItem { get; set; }    // focus items in Priorities
    public string? Done { get; set; }
    public string? OnAccent { get; set; }     // text on an accent fill
    public string? Thumb { get; set; }        // scrollbars
    public string? Danger { get; set; }       // delete / close

    // Terminals
    public string? TerminalBackground { get; set; }
    public string? TerminalForeground { get; set; }
    public string? TerminalSelection { get; set; }

    /// <summary>16 ANSI colors: black, red, green, yellow, blue, magenta, cyan, white, then the bright eight.</summary>
    public List<string>? Ansi { get; set; }

    /// <summary>This theme with every missing color taken from <paramref name="fallback"/>.</summary>
    public ThemePalette FilledFrom(ThemePalette fallback) => new()
    {
        Name = Name,
        Window = Pick(Window, fallback.Window),
        Panel = Pick(Panel, fallback.Panel),
        Surface = Pick(Surface, fallback.Surface),
        SurfaceHover = Pick(SurfaceHover, fallback.SurfaceHover),
        RowHover = Pick(RowHover, fallback.RowHover),
        Selection = Pick(Selection, fallback.Selection),
        Line = Pick(Line, fallback.Line),
        Text = Pick(Text, fallback.Text),
        Muted = Pick(Muted, fallback.Muted),
        Accent = Pick(Accent, fallback.Accent),
        FocusItem = Pick(FocusItem, fallback.FocusItem),
        Done = Pick(Done, fallback.Done),
        OnAccent = Pick(OnAccent, fallback.OnAccent),
        Thumb = Pick(Thumb, fallback.Thumb),
        Danger = Pick(Danger, fallback.Danger),
        TerminalBackground = Pick(TerminalBackground, Pick(Panel, fallback.TerminalBackground)),
        TerminalForeground = Pick(TerminalForeground, Pick(Text, fallback.TerminalForeground)),
        TerminalSelection = Pick(TerminalSelection, Pick(Selection, fallback.TerminalSelection)),
        Ansi = Enumerable.Range(0, 16)
            .Select(i => Ansi is { } a && i < a.Count && TryParse(a[i], out _) ? a[i] : fallback.Ansi![i])
            .ToList(),
    };

    /// <summary>
    /// This theme's terminal colors with <paramref name="overrides"/> on top: its terminal background, foreground,
    /// selection and any valid ANSI slot ("" or a bad value keeps the theme's). Workspace colors are untouched.
    /// </summary>
    public ThemePalette WithTerminalOverrides(ThemePalette? overrides)
    {
        var p = FilledFrom(ThemeCatalog.TokyoNight);
        if (overrides is null) return p;
        p.TerminalBackground = Pick(overrides.TerminalBackground, p.TerminalBackground);
        p.TerminalForeground = Pick(overrides.TerminalForeground, p.TerminalForeground);
        p.TerminalSelection = Pick(overrides.TerminalSelection, p.TerminalSelection);
        if (overrides.Ansi is { } a)
            p.Ansi = p.Ansi!.Select((c, i) => i < a.Count && TryParse(a[i], out _) ? a[i] : c).ToList();
        return p;
    }

    private static string? Pick(string? value, string? fallback) => TryParse(value, out _) ? value : fallback;

    /// <summary>"#RRGGBB" or "RRGGBB" → (r, g, b). Anything else is rejected, so a typo falls back instead of crashing.</summary>
    public static bool TryParse(string? hex, out (byte R, byte G, byte B) rgb)
    {
        rgb = default;
        if (string.IsNullOrWhiteSpace(hex)) return false;
        var s = hex.Trim().TrimStart('#');
        if (s.Length != 6 || !uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v)) return false;
        rgb = ((byte)(v >> 16), (byte)(v >> 8), (byte)v);
        return true;
    }
}

/// <summary>The built-in themes, plus lookup across built-in and custom ones.</summary>
public static class ThemeCatalog
{
    public const string DefaultName = "Tokyo Night";

    public static ThemePalette TokyoNight { get; } = new()
    {
        Name = DefaultName,
        Window = "#16161E", Panel = "#1A1B26", Surface = "#24283B", SurfaceHover = "#2F3549", RowHover = "#1F2335",
        Selection = "#333D5C", Line = "#2A2E42", Text = "#C0CAF5", Muted = "#737AA2", Accent = "#7AA2F7",
        FocusItem = "#BB9AF7", Done = "#9ECE6A", OnAccent = "#1A1B26", Thumb = "#3B4261", Danger = "#F7768E",
        TerminalBackground = "#1A1B26", TerminalForeground = "#C0CAF5", TerminalSelection = "#33467C",
        Ansi =
        [
            "#15161E", "#F7768E", "#9ECE6A", "#E0AF68", "#7AA2F7", "#BB9AF7", "#7DCFFF", "#A9B1D6",
            "#414868", "#F7768E", "#9ECE6A", "#E0AF68", "#7AA2F7", "#BB9AF7", "#7DCFFF", "#C0CAF5",
        ],
    };

    public static IReadOnlyList<ThemePalette> BuiltIn { get; } =
    [
        TokyoNight,
        new()
        {
            Name = "Catppuccin Mocha",
            Window = "#11111B", Panel = "#1E1E2E", Surface = "#313244", SurfaceHover = "#45475A", RowHover = "#181825",
            Selection = "#45475A", Line = "#313244", Text = "#CDD6F4", Muted = "#7F849C", Accent = "#89B4FA",
            FocusItem = "#CBA6F7", Done = "#A6E3A1", OnAccent = "#1E1E2E", Thumb = "#585B70", Danger = "#F38BA8",
            TerminalBackground = "#1E1E2E", TerminalForeground = "#CDD6F4", TerminalSelection = "#585B70",
            Ansi =
            [
                "#45475A", "#F38BA8", "#A6E3A1", "#F9E2AF", "#89B4FA", "#F5C2E7", "#94E2D5", "#BAC2DE",
                "#585B70", "#F38BA8", "#A6E3A1", "#F9E2AF", "#89B4FA", "#F5C2E7", "#94E2D5", "#A6ADC8",
            ],
        },
        new()
        {
            Name = "Gruvbox Dark",
            Window = "#1D2021", Panel = "#282828", Surface = "#3C3836", SurfaceHover = "#504945", RowHover = "#32302F",
            Selection = "#504945", Line = "#3C3836", Text = "#EBDBB2", Muted = "#928374", Accent = "#83A598",
            FocusItem = "#D3869B", Done = "#B8BB26", OnAccent = "#282828", Thumb = "#665C54", Danger = "#FB4934",
            TerminalBackground = "#282828", TerminalForeground = "#EBDBB2", TerminalSelection = "#504945",
            Ansi =
            [
                "#282828", "#CC241D", "#98971A", "#D79921", "#458588", "#B16286", "#689D6A", "#A89984",
                "#928374", "#FB4934", "#B8BB26", "#FABD2F", "#83A598", "#D3869B", "#8EC07C", "#EBDBB2",
            ],
        },
        new()
        {
            Name = "Nord",
            Window = "#242933", Panel = "#2E3440", Surface = "#3B4252", SurfaceHover = "#434C5E", RowHover = "#3B4252",
            Selection = "#434C5E", Line = "#3B4252", Text = "#D8DEE9", Muted = "#7B88A1", Accent = "#88C0D0",
            FocusItem = "#B48EAD", Done = "#A3BE8C", OnAccent = "#2E3440", Thumb = "#4C566A", Danger = "#BF616A",
            TerminalBackground = "#2E3440", TerminalForeground = "#D8DEE9", TerminalSelection = "#434C5E",
            Ansi =
            [
                "#3B4252", "#BF616A", "#A3BE8C", "#EBCB8B", "#81A1C1", "#B48EAD", "#88C0D0", "#E5E9F0",
                "#4C566A", "#BF616A", "#A3BE8C", "#EBCB8B", "#81A1C1", "#B48EAD", "#8FBCBB", "#ECEFF4",
            ],
        },
        new()
        {
            Name = "Dracula",
            Window = "#191A21", Panel = "#282A36", Surface = "#343746", SurfaceHover = "#44475A", RowHover = "#21222C",
            Selection = "#44475A", Line = "#343746", Text = "#F8F8F2", Muted = "#6272A4", Accent = "#BD93F9",
            FocusItem = "#FF79C6", Done = "#50FA7B", OnAccent = "#282A36", Thumb = "#6272A4", Danger = "#FF5555",
            TerminalBackground = "#282A36", TerminalForeground = "#F8F8F2", TerminalSelection = "#44475A",
            Ansi =
            [
                "#21222C", "#FF5555", "#50FA7B", "#F1FA8C", "#BD93F9", "#FF79C6", "#8BE9FD", "#F8F8F2",
                "#6272A4", "#FF6E6E", "#69FF94", "#FFFFA5", "#D6ACFF", "#FF92DF", "#A4FFFF", "#FFFFFF",
            ],
        },
        new()
        {
            Name = "Rosé Pine",
            Window = "#14121F", Panel = "#191724", Surface = "#1F1D2E", SurfaceHover = "#26233A", RowHover = "#21202E",
            Selection = "#403D52", Line = "#26233A", Text = "#E0DEF4", Muted = "#908CAA", Accent = "#C4A7E7",
            FocusItem = "#EBBCBA", Done = "#9CCFD8", OnAccent = "#191724", Thumb = "#524F67", Danger = "#EB6F92",
            TerminalBackground = "#191724", TerminalForeground = "#E0DEF4", TerminalSelection = "#403D52",
            Ansi =
            [
                "#26233A", "#EB6F92", "#31748F", "#F6C177", "#9CCFD8", "#C4A7E7", "#EBBCBA", "#E0DEF4",
                "#6E6A86", "#EB6F92", "#31748F", "#F6C177", "#9CCFD8", "#C4A7E7", "#EBBCBA", "#E0DEF4",
            ],
        },
        new()
        {
            Name = "One Dark",
            Window = "#1B1D23", Panel = "#282C34", Surface = "#2C313A", SurfaceHover = "#3A3F4B", RowHover = "#2C313C", Selection = "#3E4451", Line = "#3B4048", Text = "#ABB2BF", Muted = "#7F848E", Accent = "#61AFEF", FocusItem = "#C678DD", Done = "#98C379", OnAccent = "#282C34", Thumb = "#4B5263", Danger = "#E06C75", TerminalBackground = "#282C34", TerminalForeground = "#ABB2BF", TerminalSelection = "#3E4451",
            Ansi =
            [
                "#282C34", "#E06C75", "#98C379", "#E5C07B", "#61AFEF", "#C678DD", "#56B6C2", "#ABB2BF",
                "#5C6370", "#E06C75", "#98C379", "#E5C07B", "#61AFEF", "#C678DD", "#56B6C2", "#FFFFFF",
            ],
        },
        new()
        {
            Name = "Monokai Pro",
            Window = "#19181A", Panel = "#2D2A2E", Surface = "#363337", SurfaceHover = "#403E41", RowHover = "#343136", Selection = "#49464A", Line = "#403E41", Text = "#FCFCFA", Muted = "#939293", Accent = "#FFD866", FocusItem = "#AB9DF2", Done = "#A9DC76", OnAccent = "#2D2A2E", Thumb = "#5B595C", Danger = "#FF6188", TerminalBackground = "#2D2A2E", TerminalForeground = "#FCFCFA", TerminalSelection = "#5B595C",
            Ansi =
            [
                "#2D2A2E", "#FF6188", "#A9DC76", "#FFD866", "#FC9867", "#AB9DF2", "#78DCE8", "#FCFCFA",
                "#727072", "#FF6188", "#A9DC76", "#FFD866", "#FC9867", "#AB9DF2", "#78DCE8", "#FCFCFA",
            ],
        },
        new()
        {
            Name = "Solarized Dark",
            Window = "#00212B", Panel = "#002B36", Surface = "#073642", SurfaceHover = "#0B4250", RowHover = "#06323D", Selection = "#0E4A59", Line = "#0A3A46", Text = "#93A1A1", Muted = "#657B83", Accent = "#268BD2", FocusItem = "#6C71C4", Done = "#859900", OnAccent = "#002B36", Thumb = "#2A5562", Danger = "#DC322F", TerminalBackground = "#002B36", TerminalForeground = "#93A1A1", TerminalSelection = "#0E4A59",
            Ansi =
            [
                "#073642", "#DC322F", "#859900", "#B58900", "#268BD2", "#D33682", "#2AA198", "#EEE8D5",
                "#586E75", "#CB4B16", "#93A1A1", "#B58900", "#839496", "#6C71C4", "#2AA198", "#FDF6E3",
            ],
        },
        new()
        {
            Name = "Kanagawa",
            Window = "#16161D", Panel = "#1F1F28", Surface = "#2A2A37", SurfaceHover = "#363646", RowHover = "#252530", Selection = "#2D4F67", Line = "#2A2A37", Text = "#DCD7BA", Muted = "#727169", Accent = "#7E9CD8", FocusItem = "#957FB8", Done = "#98BB6C", OnAccent = "#1F1F28", Thumb = "#54546D", Danger = "#E82424", TerminalBackground = "#1F1F28", TerminalForeground = "#DCD7BA", TerminalSelection = "#2D4F67",
            Ansi =
            [
                "#16161D", "#C34043", "#76946A", "#C0A36E", "#7E9CD8", "#957FB8", "#6A9589", "#C8C093",
                "#727169", "#E82424", "#98BB6C", "#E6C384", "#7FB4CA", "#938AA9", "#7AA89F", "#DCD7BA",
            ],
        },
        new()
        {
            Name = "Everforest Dark",
            Window = "#232A2E", Panel = "#2D353B", Surface = "#343F44", SurfaceHover = "#3D484D", RowHover = "#333C43", Selection = "#475258", Line = "#3D484D", Text = "#D3C6AA", Muted = "#859289", Accent = "#7FBBB3", FocusItem = "#D699B6", Done = "#A7C080", OnAccent = "#2D353B", Thumb = "#4F585E", Danger = "#E67E80", TerminalBackground = "#2D353B", TerminalForeground = "#D3C6AA", TerminalSelection = "#475258",
            Ansi =
            [
                "#343F44", "#E67E80", "#A7C080", "#DBBC7F", "#7FBBB3", "#D699B6", "#83C092", "#D3C6AA",
                "#5C6A72", "#E67E80", "#A7C080", "#DBBC7F", "#7FBBB3", "#D699B6", "#83C092", "#E4E1CD",
            ],
        },
        new()
        {
            Name = "GitHub Dark",
            Window = "#010409", Panel = "#0D1117", Surface = "#161B22", SurfaceHover = "#21262D", RowHover = "#161B22", Selection = "#1F3A5F", Line = "#21262D", Text = "#E6EDF3", Muted = "#7D8590", Accent = "#2F81F7", FocusItem = "#A371F7", Done = "#3FB950", OnAccent = "#0D1117", Thumb = "#30363D", Danger = "#F85149", TerminalBackground = "#0D1117", TerminalForeground = "#E6EDF3", TerminalSelection = "#264F78",
            Ansi =
            [
                "#484F58", "#FF7B72", "#3FB950", "#D29922", "#58A6FF", "#BC8CFF", "#39C5CF", "#B1BAC4",
                "#6E7681", "#FFA198", "#56D364", "#E3B341", "#79C0FF", "#D2A8FF", "#56D4DD", "#FFFFFF",
            ],
        },
        new()
        {
            Name = "Ayu Mirage",
            Window = "#171B24", Panel = "#1F2430", Surface = "#242936", SurfaceHover = "#2D3343", RowHover = "#232834", Selection = "#33415E", Line = "#2D3343", Text = "#CCCAC2", Muted = "#707A8C", Accent = "#FFCC66", FocusItem = "#D2A6FF", Done = "#87D96C", OnAccent = "#1F2430", Thumb = "#3D4455", Danger = "#F28779", TerminalBackground = "#1F2430", TerminalForeground = "#CCCAC2", TerminalSelection = "#33415E",
            Ansi =
            [
                "#171B24", "#ED8274", "#87D96C", "#FACC6E", "#6DCBFA", "#DABAFA", "#90E1C6", "#C7C7C7",
                "#686868", "#F28779", "#D5FF80", "#FFD173", "#73D0FF", "#DFBFFF", "#95E6CB", "#FFFFFF",
            ],
        },
        new()
        {
            Name = "Night Owl",
            Window = "#010E1A", Panel = "#011627", Surface = "#0B2942", SurfaceHover = "#13344F", RowHover = "#0B253A", Selection = "#1D3B53", Line = "#122D42", Text = "#D6DEEB", Muted = "#5F7E97", Accent = "#82AAFF", FocusItem = "#C792EA", Done = "#ADDB67", OnAccent = "#011627", Thumb = "#234D70", Danger = "#EF5350", TerminalBackground = "#011627", TerminalForeground = "#D6DEEB", TerminalSelection = "#1D3B53",
            Ansi =
            [
                "#011627", "#EF5350", "#22DA6E", "#ADDB67", "#82AAFF", "#C792EA", "#21C7A8", "#FFFFFF",
                "#575656", "#EF5350", "#22DA6E", "#FFEB95", "#82AAFF", "#C792EA", "#7FDBCA", "#FFFFFF",
            ],
        },
        new()
        {
            Name = "Synthwave",
            Window = "#1A1424", Panel = "#262335", Surface = "#2F2A45", SurfaceHover = "#3B3456", RowHover = "#2A2540", Selection = "#463465", Line = "#34294F", Text = "#F4EEFF", Muted = "#8A80A8", Accent = "#FF7EDB", FocusItem = "#36F9F6", Done = "#72F1B8", OnAccent = "#262335", Thumb = "#4A3F6B", Danger = "#FE4450", TerminalBackground = "#241B2F", TerminalForeground = "#F4EEFF", TerminalSelection = "#463465",
            Ansi =
            [
                "#2A2139", "#FE4450", "#72F1B8", "#FEDE5D", "#6D77B3", "#FF7EDB", "#36F9F6", "#F4EEFF",
                "#614D85", "#FF6C79", "#8CFFCC", "#FFF28A", "#9AA4FF", "#FF9CE8", "#7DFFFC", "#FFFFFF",
            ],
        },
        new()
        {
            Name = "Neon Noir",
            Window = "#000000", Panel = "#0A0A0F", Surface = "#14141C", SurfaceHover = "#1E1E2A", RowHover = "#12121A", Selection = "#2A1F4A", Line = "#1C1C28", Text = "#E8E8F0", Muted = "#7A7A90", Accent = "#00E5FF", FocusItem = "#FF3DCB", Done = "#39FF88", OnAccent = "#0A0A0F", Thumb = "#2E2E40", Danger = "#FF3355", TerminalBackground = "#050508", TerminalForeground = "#E8E8F0", TerminalSelection = "#2A1F4A",
            Ansi =
            [
                "#1A1A24", "#FF3355", "#39FF88", "#FFE14D", "#3D8BFF", "#FF3DCB", "#00E5FF", "#D0D0E0",
                "#50506A", "#FF6680", "#7DFFB0", "#FFF080", "#70AAFF", "#FF7DE0", "#66F0FF", "#FFFFFF",
            ],
        },
        new()
        {
            Name = "Material Ocean",
            Window = "#090B10", Panel = "#0F111A", Surface = "#1A1C25", SurfaceHover = "#232637", RowHover = "#151823", Selection = "#1F2233", Line = "#1A1C25", Text = "#A6ACCD", Muted = "#717CB4", Accent = "#84FFFF", FocusItem = "#C792EA", Done = "#C3E88D", OnAccent = "#0F111A", Thumb = "#2B2F40", Danger = "#F07178", TerminalBackground = "#0F111A", TerminalForeground = "#A6ACCD", TerminalSelection = "#1F2233",
            Ansi =
            [
                "#546E7A", "#F07178", "#C3E88D", "#FFCB6B", "#82AAFF", "#C792EA", "#89DDFF", "#EEFFFF",
                "#717CB4", "#FF5370", "#C3E88D", "#FFCB6B", "#82AAFF", "#C792EA", "#89DDFF", "#FFFFFF",
            ],
        },
    ];

    /// <summary>Built-in themes followed by custom ones; a custom theme with a built-in's name replaces it.</summary>
    public static IReadOnlyList<ThemePalette> All(IEnumerable<ThemePalette>? custom)
    {
        var list = BuiltIn.ToList();
        foreach (var c in custom ?? [])
        {
            if (string.IsNullOrWhiteSpace(c.Name)) continue;
            var baseTheme = Find(BuiltIn, c.BaseOn) ?? Find(BuiltIn, c.Name) ?? TokyoNight;
            var filled = c.FilledFrom(baseTheme);
            var at = list.FindIndex(t => Same(t.Name, c.Name));
            if (at >= 0) list[at] = filled;
            else list.Add(filled);
        }
        return list;
    }

    /// <summary>The named theme, or Tokyo Night when the name is unknown.</summary>
    public static ThemePalette Resolve(string? name, IEnumerable<ThemePalette>? custom) =>
        Find(All(custom), name) ?? TokyoNight;

    private static ThemePalette? Find(IEnumerable<ThemePalette> themes, string? name) =>
        string.IsNullOrWhiteSpace(name) ? null : themes.FirstOrDefault(t => Same(t.Name, name));

    private static bool Same(string a, string? b) => string.Equals(a.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);
}
