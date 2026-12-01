using Workspace.Settings;
using Workspace.ViewModels;

namespace Workspace.Tests;

public class AppSlotTests
{
    [Fact]
    public void Start_menu_apps_launch_through_explorer()
    {
        var info = AppSlotViewModel.CreateStartInfo(@"shell:AppsFolder\MSTeams_8wekyb3d8bbwe!MSTeams");

        Assert.Equal("explorer.exe", info.FileName);
        Assert.Equal("\"shell:AppsFolder\\MSTeams_8wekyb3d8bbwe!MSTeams\"", info.Arguments);
    }

    [Fact]
    public void Exe_starts_in_its_own_folder()
    {
        var exe = Path.Combine(Path.GetTempPath(), $"ws-{Guid.NewGuid():N}.exe");
        File.WriteAllText(exe, "");
        try
        {
            var info = AppSlotViewModel.CreateStartInfo(exe);
            Assert.True(info.UseShellExecute);
            Assert.Equal(Path.GetDirectoryName(exe), info.WorkingDirectory);
        }
        finally
        {
            File.Delete(exe);
        }
    }

    [Fact]
    public void Urls_use_shell_execute()
    {
        var info = AppSlotViewModel.CreateStartInfo("https://example.atlassian.net/jira");
        Assert.True(info.UseShellExecute);
        Assert.Equal("https://example.atlassian.net/jira", info.FileName);
    }

    [Fact]
    public void Urls_open_in_configured_browser_when_it_exists()
    {
        var browser = Path.Combine(Path.GetTempPath(), $"ws-browser-{Guid.NewGuid():N}.exe");
        File.WriteAllText(browser, "");
        try
        {
            var info = AppSlotViewModel.CreateStartInfo("https://github.com", browser);
            Assert.Equal(browser, info.FileName);
            Assert.Equal(["https://github.com"], info.ArgumentList);
            Assert.False(info.UseShellExecute);

            var fallback = AppSlotViewModel.CreateStartInfo("https://github.com", @"C:\missing\brave.exe");
            Assert.Equal("https://github.com", fallback.FileName);
            Assert.True(fallback.UseShellExecute);
        }
        finally
        {
            File.Delete(browser);
        }
    }

    [Fact]
    public void Empty_target_reports_instead_of_launching()
    {
        var slot = new AppSlotViewModel(new AppSlotSettings { Abbr = "x", Name = "Something" });

        Assert.False(slot.HasIcon);
        Assert.StartsWith("Something: no target yet", slot.Launch());
    }

    [Theory]
    [InlineData("GitHub")]
    [InlineData("Jira")]
    [InlineData("Confluence")]
    public void Web_shortcuts_get_a_brand_mark_that_fills_the_24px_box(string name)
    {
        var slot = new AppSlotViewModel(new AppSlotSettings { Abbr = "?", Name = name, Target = "https://example.com" });

        var image = Assert.IsType<System.Windows.Media.DrawingImage>(slot.Icon);
        Assert.InRange(image.Drawing.Bounds.Width, 20, 24.5);
        Assert.InRange(image.Drawing.Bounds.Height, 20, 24.5);
    }

    [Fact]
    public void Tint_keeps_alpha_and_maps_brightness_onto_logo_color()
    {
        // Pbgra32: opaque white, opaque black, fully transparent.
        byte[] px = [255, 255, 255, 255, 0, 0, 0, 255, 0, 0, 0, 0];
        var src = System.Windows.Media.Imaging.BitmapSource.Create(3, 1, 96, 96,
            System.Windows.Media.PixelFormats.Pbgra32, null, px, 12);

        var tinted = Workspace.Interop.ShellIcons.Tint(src, Workspace.Interop.BrandGlyphs.LogoColor);
        var outPx = new byte[12];
        tinted.CopyPixels(outPx, 12, 0);

        Assert.Equal([0xF5, 0xCA, 0xC0, 255], outPx[0..4]);               // white -> full logo color (BGRA)
        Assert.Equal([110, 91, 86, 255], outPx[4..8]);                    // black -> 45% of logo color
        Assert.Equal([0, 0, 0, 0], outPx[8..12]);                         // transparent stays transparent
    }

    [Fact]
    public void Defaults_match_requested_layout()
    {
        Assert.Equal(["t", "gh", "j", "c", "o"], AppSlotDefaults.Work().Select(s => s.Abbr));
        Assert.Equal(["tm", "e", "cmd", "br", "s", "cl"], AppSlotDefaults.Dock().Select(s => s.Abbr));
    }

    [Fact]
    public void Cmd_starts_in_its_default_directory_and_can_change_it()
    {
        var cmd = AppSlotDefaults.Cmd();
        Assert.Equal(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), cmd.WorkingDirectory);

        var slot = new AppSlotViewModel(cmd);
        Assert.True(slot.CanSetDirectory);

        var folder = Path.GetTempPath().TrimEnd('\\');
        slot.WorkingDirectory = folder;
        Assert.Equal(folder, cmd.WorkingDirectory); // written back to settings
        Assert.Contains(folder, slot.ToolTipText);

        var info = AppSlotViewModel.CreateStartInfo(cmd.Target, null, slot.WorkingDirectory);
        Assert.Equal(folder, info.WorkingDirectory);

        var missing = AppSlotViewModel.CreateStartInfo(cmd.Target, null, @"Z:\does\not\exist");
        Assert.Equal(Path.GetDirectoryName(cmd.Target), missing.WorkingDirectory); // falls back instead of failing
    }

    [Fact]
    public void Gui_apps_without_a_folder_do_not_offer_set_directory()
    {
        var slot = new AppSlotViewModel(new AppSlotSettings { Abbr = "br", Name = "Brave", Target = @"shell:AppsFolder\Brave" });
        Assert.False(slot.CanSetDirectory);
    }

    [Fact]
    public void Default_dock_offers_panels_for_explorer_and_cmd_only()
    {
        var embedded = AppSlotDefaults.Dock().Select(s => new AppSlotViewModel(s)).Where(s => s.IsEmbedded).Select(s => s.Name);
        Assert.Equal(["File Explorer", "Command Prompt"], embedded);
    }}
