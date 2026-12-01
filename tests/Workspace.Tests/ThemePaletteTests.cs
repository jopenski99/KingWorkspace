using Workspace.Themes;

namespace Workspace.Tests;

public class ThemePaletteTests
{
    private static readonly string[] Keys =
    [
        nameof(ThemePalette.Window), nameof(ThemePalette.Panel), nameof(ThemePalette.Surface), nameof(ThemePalette.SurfaceHover),
        nameof(ThemePalette.RowHover), nameof(ThemePalette.Selection), nameof(ThemePalette.Line), nameof(ThemePalette.Text),
        nameof(ThemePalette.Muted), nameof(ThemePalette.Accent), nameof(ThemePalette.FocusItem), nameof(ThemePalette.Done),
        nameof(ThemePalette.OnAccent), nameof(ThemePalette.Thumb), nameof(ThemePalette.Danger),
        nameof(ThemePalette.TerminalBackground), nameof(ThemePalette.TerminalForeground), nameof(ThemePalette.TerminalSelection),
    ];

    [Fact]
    public void Every_built_in_theme_defines_every_color_and_16_ansi_colors()
    {
        foreach (var theme in ThemeCatalog.BuiltIn)
        {
            foreach (var key in Keys)
            {
                var value = (string?)typeof(ThemePalette).GetProperty(key)!.GetValue(theme);
                Assert.True(ThemePalette.TryParse(value, out _), $"{theme.Name}.{key} = {value}");
            }
            Assert.Equal(16, theme.Ansi!.Count);
            Assert.All(theme.Ansi, c => Assert.True(ThemePalette.TryParse(c, out _), $"{theme.Name} ansi {c}"));
        }
    }

    [Fact]
    public void Built_in_names_are_unique()
    {
        var names = ThemeCatalog.BuiltIn.Select(t => t.Name.ToLowerInvariant()).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
    }

    [Theory]
    [InlineData("#7AA2F7", 0x7A, 0xA2, 0xF7)]
    [InlineData("7aa2f7", 0x7A, 0xA2, 0xF7)]
    [InlineData("  #000000 ", 0, 0, 0)]
    public void Parses_hex_colors(string hex, byte r, byte g, byte b)
    {
        Assert.True(ThemePalette.TryParse(hex, out var c));
        Assert.Equal((r, g, b), c);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("#FFF")]
    [InlineData("#GG0000")]
    [InlineData("#11223344")]
    public void Rejects_bad_colors(string? hex) => Assert.False(ThemePalette.TryParse(hex, out _));

    [Fact]
    public void Custom_theme_fills_missing_colors_from_its_base()
    {
        var custom = new ThemePalette { Name = "Mine", BaseOn = "Nord", Accent = "#FF0000", Text = "oops" };
        var mine = ThemeCatalog.Resolve("mine", [custom]);
        var nord = ThemeCatalog.Resolve("Nord", null);

        Assert.Equal("#FF0000", mine.Accent);
        Assert.Equal(nord.Text, mine.Text); // a typo falls back instead of breaking the theme
        Assert.Equal(nord.Panel, mine.Panel);
        Assert.Equal(nord.Ansi, mine.Ansi);
    }

    [Fact]
    public void Custom_theme_with_a_built_in_name_replaces_it()
    {
        var all = ThemeCatalog.All([new ThemePalette { Name = "Dracula", Accent = "#123456" }]);
        Assert.Single(all, t => t.Name == "Dracula");
        Assert.Equal("#123456", all.Single(t => t.Name == "Dracula").Accent);
        Assert.Equal(ThemeCatalog.BuiltIn.Count, all.Count);
    }

    [Fact]
    public void Unknown_theme_name_falls_back_to_tokyo_night()
    {
        Assert.Equal(ThemeCatalog.DefaultName, ThemeCatalog.Resolve("Solarized Nope", null).Name);
        Assert.Equal(ThemeCatalog.DefaultName, ThemeCatalog.Resolve(null, null).Name);
    }

    [Fact]
    public void Terminal_colors_default_to_the_themes_panel_and_text()
    {
        var filled = new ThemePalette { Name = "x", Panel = "#101010", Text = "#EEEEEE" }.FilledFrom(ThemeCatalog.TokyoNight);
        Assert.Equal("#101010", filled.TerminalBackground);
        Assert.Equal("#EEEEEE", filled.TerminalForeground);
    }
}
