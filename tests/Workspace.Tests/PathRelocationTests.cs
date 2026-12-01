using Workspace.Layout;
using Workspace.Settings;
using Workspace.Themes;
using Workspace.Views;

namespace Workspace.Tests;

public class PathRelocationTests
{
    private static AppSettings Sample() => new()
    {
        DefaultWorkingDirectory = @"D:\dev\work\project",
        TerminalProjects =
        [
            new() { Name = "Orion", Path = @"D:\dev\work\project" },
            new() { Name = "Workspace", Path = @"D:\dev\work\project\personal\ws" },
            new() { Name = "Other", Path = @"C:\elsewhere" },
        ],
        AppPanels =
        [
            new() { Id = "app:1", Name = "Claude Code", CommandLine = "claude", WorkingDirectory = @"D:\DEV\work\project" },
            new() { Id = "app:2", Name = "CCTV", CommandLine = @"""D:\dev\work\project\personal\cctv\CCTV.exe"" --x", WorkingDirectory = null },
        ],
        WorkApps = [],
        DockApps =
        [
            new() { Name = "cmd", Target = @"C:\WINDOWS\system32\cmd.exe", WorkingDirectory = @"D:\dev\work\project" },
            new() { Name = "cctv", Target = @"D:\dev\work\project\personal\cctv\CCTV.exe" },
        ],
    };

    [Theory]
    [InlineData(@"D:\dev\x", @"D:\dev", @"F:\Dev", @"F:\Dev\x")]
    [InlineData(@"D:\dev", @"D:\dev\", @"F:\Dev", @"F:\Dev")]
    [InlineData(@"d:\DEV\x", @"D:\dev", @"F:\Dev", @"F:\Dev\x")]
    [InlineData(@"""D:\dev\a.exe"" -v", @"D:\dev", @"F:\Dev", @"""F:\Dev\a.exe"" -v")]
    public void Rebase_moves_paths_under_the_folder(string path, string from, string to, string expected) =>
        Assert.Equal(expected, PathRelocation.Rebase(path, from, to));

    [Theory]
    [InlineData(@"D:\devtools\x")]   // a different folder that merely starts the same
    [InlineData(@"C:\D:\dev\x")]     // not at the start
    [InlineData("claude")]
    [InlineData("")]
    public void Rebase_leaves_other_paths_alone(string path) =>
        Assert.Null(PathRelocation.Rebase(path, @"D:\dev", @"F:\Dev"));

    [Fact]
    public void Preview_lists_changes_without_applying_them()
    {
        var s = Sample();
        var changes = PathRelocation.Preview(s, @"D:\dev\work\project", @"F:\Dev\work\project");

        Assert.Equal(7, changes.Count);
        Assert.Equal(@"D:\dev\work\project", s.TerminalProjects[0].Path);
    }

    [Fact]
    public void Apply_moves_every_saved_path_but_the_vault()
    {
        var s = Sample();
        var vault = s.VaultPath;

        PathRelocation.Apply(s, @"D:\dev\work\project", @"F:\Dev\work\project");

        Assert.Equal(@"F:\Dev\work\project", s.DefaultWorkingDirectory);
        Assert.Equal(@"F:\Dev\work\project\personal\ws", s.TerminalProjects[1].Path);
        Assert.Equal(@"C:\elsewhere", s.TerminalProjects[2].Path);
        Assert.Equal(@"F:\Dev\work\project", s.AppPanels[0].WorkingDirectory);
        Assert.Equal(@"""F:\Dev\work\project\personal\cctv\CCTV.exe"" --x", s.AppPanels[1].CommandLine);
        Assert.Equal(@"C:\WINDOWS\system32\cmd.exe", s.DockApps[0].Target);
        Assert.Equal(@"F:\Dev\work\project", s.DockApps[0].WorkingDirectory);
        Assert.Equal(@"F:\Dev\work\project\personal\cctv\CCTV.exe", s.DockApps[1].Target);
        Assert.Equal(vault, s.VaultPath);
    }

    [Fact]
    public void Suggests_the_same_folder_on_the_drive_still_in_use()
    {
        var s = Sample();
        Assert.Equal(@"D:\dev\work\project", PathRelocation.SuggestFrom(s, @"F:\Dev\work\project"), ignoreCase: true);
        Assert.Null(PathRelocation.SuggestFrom(s, @"F:\Somewhere\Else"));
    }

    [Fact]
    public void Working_directory_falls_back_to_an_existing_project_folder()
    {
        var temp = Path.GetTempPath().TrimEnd('\\');
        var s = new AppSettings
        {
            DefaultWorkingDirectory = @"Z:\missing",
            TerminalProjects = [new() { Name = "t", Path = temp }],
        };
        Assert.Equal(temp, s.ResolveWorkingDirectory());

        s.DefaultWorkingDirectory = temp;
        Assert.Equal(temp, s.ResolveWorkingDirectory());
    }
}

public class TerminalColorTests
{
    [Fact]
    public void Terminal_overrides_change_only_the_colors_set()
    {
        var theme = ThemeCatalog.TokyoNight;
        var overrides = new ThemePalette
        {
            TerminalBackground = "#000000",
            Ansi = ["", "#FF0000", "bad"],
        };

        var p = theme.WithTerminalOverrides(overrides);

        Assert.Equal("#000000", p.TerminalBackground);
        Assert.Equal(theme.TerminalForeground, p.TerminalForeground);
        Assert.Equal(theme.Ansi![0], p.Ansi![0]);
        Assert.Equal("#FF0000", p.Ansi[1]);
        Assert.Equal(theme.Ansi[2], p.Ansi[2]);   // invalid keeps the theme's
        Assert.Equal(16, p.Ansi.Count);
        Assert.Equal(theme.Panel, p.Panel);        // workspace colors untouched
    }

    [Theory]
    [InlineData("SteadyBlock", "SteadyBlock")]
    [InlineData("block", "BlinkingBlock")]
    [InlineData("Underline", "BlinkingUnderline")]
    [InlineData(null, "BlinkingBar")]
    [InlineData("nonsense", "BlinkingBar")]
    public void Cursor_names_parse_with_blinking_as_default(string? name, string expected) =>
        Assert.Equal(expected, TerminalThemes.Cursor(name).ToString());

    [Fact]
    public void A_highlight_alone_keeps_component_colors()
    {
        Assert.True(new ComponentColors().IsEmpty);
        Assert.False(new ComponentColors { Highlight = "#3A2A6A" }.IsEmpty);
    }

    [Fact]
    public void There_are_more_built_in_themes_now() => Assert.True(ThemeCatalog.BuiltIn.Count >= 15);
}
