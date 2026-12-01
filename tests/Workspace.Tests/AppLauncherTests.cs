using Workspace.Layout;
using Workspace.Settings;
using Workspace.ViewModels;

namespace Workspace.Tests;

public class AppLauncherTests
{
    private static (AppLauncherViewModel Launcher, List<AppTabRequest> Requests, List<string> Status) NewLauncher()
    {
        var status = new List<string>();
        var launcher = new AppLauncherViewModel(new AppSettings { TerminalProjects = [] }, status.Add);
        var requests = new List<AppTabRequest>();
        launcher.Requested += requests.Add;
        return (launcher, requests, status);
    }

    private static AppSlotViewModel Dock(string abbr) => new(AppSlotDefaults.Dock().Single(s => s.Abbr == abbr));

    [Fact]
    public void Claude_opens_as_a_terminal_tab_request_in_the_folder()
    {
        var (launcher, requests, _) = NewLauncher();

        launcher.OpenClaude("Orion", Path.GetTempPath());

        var r = Assert.Single(requests);
        Assert.Equal(TabKind.Terminal, r.Kind);
        Assert.Equal("claude", r.CommandLine);
        Assert.False(r.SingleInstance);
    }

    [Fact]
    public void Missing_folder_is_reported_not_opened()
    {
        var (launcher, requests, status) = NewLauncher();
        launcher.OpenTerminal("x", @"Z:\missing\folder", "cmd.exe");
        Assert.Empty(requests);
        Assert.Contains(status, s => s.StartsWith("Folder not found"));
    }

    [Fact]
    public void Dock_apps_map_to_tab_requests()
    {
        var (launcher, _, _) = NewLauncher();

        var cmd = launcher.RequestFor(Dock("cmd"))!;
        var explorer = launcher.RequestFor(Dock("e"))!;

        Assert.Equal(TabKind.Terminal, cmd.Kind);
        Assert.StartsWith("cmd · ", cmd.Name);
        Assert.False(cmd.SingleInstance);                // as many cmd panels as you like
        Assert.Equal(TabKind.Explorer, explorer.Kind);
        Assert.True(explorer.SingleInstance);            // reuse/move the one Explorer view
    }

    [Fact]
    public void Non_embeddable_apps_get_no_request()
    {
        var (launcher, _, status) = NewLauncher();
        Assert.Null(launcher.RequestFor(Dock("br")));
        Assert.Contains(status, s => s.Contains("can't run inside a panel"));
    }

    [Fact]
    public void An_app_moved_to_its_own_panel_can_be_moved_back_into_the_main_stage_tabs()
    {
        var root = DockLayout.Defaults()[0].Root!;
        var stagePanel = DockLayout.PanelOf(root, ContentIds.Stage)!;
        stagePanel.Tabs.Add("app:cmd");            // opened normally: a tab next to the main stage

        root = DockLayout.InsertRight(DockLayout.RemoveContent(root, "app:cmd"), LayoutNode.Panel("app:cmd"));
        Assert.Equal(6, DockLayout.Panels(root).Count());

        root = DockLayout.Move(root, "app:cmd", stagePanel, DropZone.Tabs);

        Assert.Equal([ContentIds.Stage, "app:cmd"], stagePanel.Tabs);
        Assert.Equal(5, DockLayout.Panels(root).Count()); // the extra panel is gone again
    }
}
