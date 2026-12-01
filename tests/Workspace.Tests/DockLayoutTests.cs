using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using Workspace.Layout;
using Workspace.Settings;

namespace Workspace.Tests;

public class DockLayoutTests
{
    private static LayoutNode Default() => DockLayout.Defaults()[0].Root!;
    private static readonly Rect Screen = new(0, 0, 1600, 900);

    private static Rect RectOf(LayoutNode root, string id)
    {
        var arrangement = DockLayout.Arrange(root, Screen, 8);
        return arrangement.RectOf(DockLayout.PanelOf(root, id)!)!.Value;
    }

    [Fact]
    public void Default_matches_the_original_arrangement()
    {
        var root = Default();
        var priorities = RectOf(root, ContentIds.Priorities);
        var discussions = RectOf(root, ContentIds.Discussions);
        var stage = RectOf(root, ContentIds.Stage);
        var dock = RectOf(root, ContentIds.Dock);
        var feed = RectOf(root, ContentIds.Feed);

        Assert.True(priorities.Bottom < discussions.Top);                 // priorities over discussions
        Assert.Equal(priorities.Left, discussions.Left);
        Assert.True(priorities.Right < stage.Left && stage.Right < feed.Left); // left | center | right
        Assert.Equal(DockLayout.DockHeight, dock.Height);                  // fixed-height strip
        Assert.Equal(stage.Left, dock.Left);
        Assert.Equal(Screen.Bottom, dock.Bottom, 3);                       // strip at the bottom of the center
        Assert.Equal(5, DockLayout.Panels(root).Count());
    }

    [Fact]
    public void Dropping_on_the_top_bar_makes_tabs_and_removes_the_emptied_panel()
    {
        var root = Default();
        var feedPanel = DockLayout.PanelOf(root, ContentIds.Feed)!;
        var prioritiesPanel = DockLayout.PanelOf(root, ContentIds.Priorities)!;

        root = DockLayout.Move(root, ContentIds.Feed, prioritiesPanel, DropZone.Tabs);

        Assert.Equal([ContentIds.Priorities, ContentIds.Feed], prioritiesPanel.Tabs);
        Assert.Equal(ContentIds.Feed, prioritiesPanel.Active);
        Assert.DoesNotContain(feedPanel, DockLayout.Panels(root));
        Assert.Equal(4, DockLayout.Panels(root).Count());
    }

    [Fact]
    public void Dropping_on_the_bottom_half_takes_half_the_height()
    {
        var root = Default();
        var stagePanel = DockLayout.PanelOf(root, ContentIds.Stage)!;
        var before = RectOf(root, ContentIds.Stage);

        root = DockLayout.Move(root, ContentIds.Feed, stagePanel, DropZone.Bottom);

        var stage = RectOf(root, ContentIds.Stage);
        var feed = RectOf(root, ContentIds.Feed);
        Assert.Equal(stage.Left, feed.Left);
        Assert.True(feed.Top > stage.Top);
        Assert.Equal(stage.Height, feed.Height, 1);                         // the two halves are equal
        Assert.True(stage.Height < before.Height * 0.6);
        // stage sits in a vertical split with the dock already, so the feed joined it as a sibling (no extra nesting)
        Assert.Same(DockLayout.ParentOf(root, stagePanel), DockLayout.ParentOf(root, DockLayout.PanelOf(root, ContentIds.Feed)!));
    }

    [Fact]
    public void Dropping_on_a_side_of_a_vertical_stack_nests_a_new_row_split()
    {
        var root = Default();
        var discussions = DockLayout.PanelOf(root, ContentIds.Discussions)!;

        root = DockLayout.Move(root, ContentIds.Feed, discussions, DropZone.Right);

        var parent = DockLayout.ParentOf(root, discussions)!;
        Assert.Equal(SplitOrientation.Horizontal, parent.Orientation);
        Assert.Equal([ContentIds.Discussions, ContentIds.Feed], parent.Children.SelectMany(c => c.Tabs));
    }

    [Fact]
    public void Splitting_a_single_tab_panel_with_itself_does_nothing()
    {
        var root = Default();
        var stagePanel = DockLayout.PanelOf(root, ContentIds.Stage)!;
        var json = JsonSerializer.Serialize(root);

        var after = DockLayout.Move(root, ContentIds.Stage, stagePanel, DropZone.Left);

        Assert.Equal(json, JsonSerializer.Serialize(after));
    }

    [Fact]
    public void A_tab_can_be_pulled_out_of_its_own_panel_into_a_split()
    {
        var root = Default();
        var priorities = DockLayout.PanelOf(root, ContentIds.Priorities)!;
        root = DockLayout.Move(root, ContentIds.Feed, priorities, DropZone.Tabs);

        root = DockLayout.Move(root, ContentIds.Feed, priorities, DropZone.Top);

        Assert.Equal([ContentIds.Priorities], priorities.Tabs);
        Assert.True(RectOf(root, ContentIds.Feed).Top < RectOf(root, ContentIds.Priorities).Top);
    }

    [Fact]
    public void Removing_the_last_tab_collapses_a_split_left_with_one_child()
    {
        var root = Default();
        // leave the left column with only discussions: its split collapses into a plain panel
        root = DockLayout.Move(root, ContentIds.Priorities, DockLayout.PanelOf(root, ContentIds.Stage)!, DropZone.Tabs);

        var discussions = DockLayout.PanelOf(root, ContentIds.Discussions)!;
        Assert.Same(root, DockLayout.ParentOf(root, discussions)); // directly under the root row now
    }

    [Fact]
    public void Open_on_new_panel_appends_a_column_on_the_right()
    {
        var root = Default();

        root = DockLayout.InsertRight(root, LayoutNode.Panel("app:cmd1"));

        var cmd = RectOf(root, "app:cmd1");
        Assert.True(cmd.Left > RectOf(root, ContentIds.Feed).Right);
        Assert.Equal(Screen.Right, cmd.Right, 1);
    }

    [Fact]
    public void Resize_moves_space_between_neighbours_and_respects_the_minimum()
    {
        var root = Default();
        var arrangement = DockLayout.Arrange(root, Screen, 8);
        var leftGap = arrangement.Splitters.First(s => s.Split == root && s.Index == 0);
        var before = RectOf(root, ContentIds.Priorities).Width;

        DockLayout.Resize(leftGap, 100);
        Assert.Equal(before + 100, RectOf(root, ContentIds.Priorities).Width, 1);

        DockLayout.Resize(DockLayout.Arrange(root, Screen, 8).Splitters.First(s => s.Split == root && s.Index == 0), -5000);
        Assert.Equal(DockLayout.MinPanelSize, RectOf(root, ContentIds.Priorities).Width, 1);
    }

    [Fact]
    public void The_dock_strip_cannot_be_resized_or_dropped_on()
    {
        var root = Default();
        var arrangement = DockLayout.Arrange(root, Screen, 8);
        var stageDockGap = arrangement.Splitters.Single(s => s.Split == DockLayout.ParentOf(root, DockLayout.PanelOf(root, ContentIds.Dock)!));
        Assert.False(stageDockGap.Resizable);

        var dock = DockLayout.PanelOf(root, ContentIds.Dock)!;
        var after = DockLayout.Move(root, ContentIds.Feed, dock, DropZone.Tabs);
        Assert.Equal([ContentIds.Dock], dock.Tabs);
        Assert.Same(root, after);
    }

    [Theory]
    [InlineData(500, 10, DropZone.Tabs)]    // in the 30px top bar
    [InlineData(500, 280, DropZone.Bottom)]
    [InlineData(500, 60, DropZone.Top)]
    [InlineData(20, 150, DropZone.Left)]
    [InlineData(980, 150, DropZone.Right)]
    public void ZoneAt_uses_top_bar_then_nearest_edge(double x, double y, DropZone expected) =>
        Assert.Equal(expected, DockLayout.ZoneAt(new Rect(0, 0, 1000, 300), new Point(x, y), 30));

    [Fact]
    public void Neighbor_finds_adjacent_panels_and_skips_the_dock()
    {
        var root = Default();
        var arrangement = DockLayout.Arrange(root, Screen, 8);
        var stage = DockLayout.PanelOf(root, ContentIds.Stage)!;

        Assert.Equal([ContentIds.Feed], DockLayout.Neighbor(arrangement, stage, Direction.Right)!.Tabs);
        Assert.Null(DockLayout.Neighbor(arrangement, stage, Direction.Down)); // only the fixed dock is below
        Assert.Equal([ContentIds.Discussions],
            DockLayout.Neighbor(arrangement, DockLayout.PanelOf(root, ContentIds.Priorities)!, Direction.Down)!.Tabs);
    }

    [Fact]
    public void Normalize_repairs_a_broken_tree()
    {
        var broken = LayoutNode.Split(SplitOrientation.Horizontal,
            (LayoutNode.Panel(ContentIds.Stage, "unknown", ContentIds.Stage), 1),
            (LayoutNode.Panel(), 1),
            (LayoutNode.Panel(ContentIds.Feed, ContentIds.Dock), -3));

        var root = DockLayout.Normalize(broken, ["app:x"]);

        var tabs = DockLayout.Panels(root).SelectMany(p => p.Tabs).ToList();
        Assert.Equal(ContentIds.Core.Append("app:x").Order(), tabs.Order());          // every content once
        Assert.Equal([ContentIds.Dock], DockLayout.PanelOf(root, ContentIds.Dock)!.Tabs); // dock alone
        Assert.True(DockLayout.PanelOf(root, ContentIds.Dock)!.IsFixed);
        Assert.DoesNotContain(DockLayout.Panels(root), p => p.Tabs.Count == 0);
    }

    [Fact]
    public void Old_settings_without_a_tree_get_the_default_arrangement()
    {
        var root = DockLayout.Normalize(null, []);
        Assert.Equal(5, DockLayout.Panels(root).Count());
    }

    [Fact]
    public void Layouts_and_app_panels_round_trip_through_settings_json()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Converters = { new JsonStringEnumConverter() },
        };
        var root = DockLayout.InsertRight(Default(), LayoutNode.Panel("app:abc"));
        var settings = new AppSettings
        {
            Layouts = [new LayoutPreset { Name = "Mine", Root = root }],
            ActiveLayout = "Mine",
            AppPanels = [new AppPanelSpec { Id = "app:abc", Kind = "terminal", Name = "cmd · Main", CommandLine = "cmd.exe", WorkingDirectory = @"D:\dev" }],
        };

        var json = JsonSerializer.Serialize(settings, options);
        var back = JsonSerializer.Deserialize<AppSettings>(json, options)!;

        Assert.Contains("\"orientation\":\"Horizontal\"", json); // readable enum names in settings.json
        Assert.Equal("cmd · Main", back.AppPanels.Single().Name);
        var restored = DockLayout.Normalize(back.Layouts![0].Root, back.AppPanels.Select(a => a.Id).ToList());
        Assert.NotNull(DockLayout.PanelOf(restored, "app:abc"));
        Assert.Equal(6, DockLayout.Panels(restored).Count());
    }

    [Theory]
    [InlineData("  Inbox  ", "Inbox")]
    [InlineData("Meeting\r\nnotes\tQ4", "Meeting notes Q4")]
    [InlineData("   ", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Typed_tab_names_are_trimmed_to_one_line(string? typed, string? expected) =>
        Assert.Equal(expected, ContentIds.CleanTitle(typed));

    [Fact]
    public void Typed_tab_names_are_capped()
    {
        var name = ContentIds.CleanTitle(new string('x', 100));
        Assert.Equal(ContentIds.MaxTitleLength, name!.Length);
    }

    [Fact]
    public void Custom_tab_names_round_trip_through_settings_json_with_their_ids_intact()
    {
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        var settings = new AppSettings { TabNames = { [ContentIds.Stage] = "Desk", [ContentIds.Feed] = "Inbox" } };

        var back = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(settings, options), options)!;

        Assert.Equal("Desk", back.TabNames[ContentIds.Stage]);
        Assert.Equal("Inbox", back.TabNames[ContentIds.Feed]);
    }

    [Fact]
    public void Place_on_stage_moves_a_tab_from_the_feed_to_the_front_of_the_stage_panel()
    {
        const string app = "app:assist";
        var root = DockLayout.Normalize(Default(), [app]);
        var feed = DockLayout.PanelOf(root, ContentIds.Feed)!;
        root = DockLayout.RemoveContent(root, app);
        feed.Tabs.Insert(0, app);
        feed.Active = app;

        root = DockLayout.PlaceOnStage(root, app);

        var stage = DockLayout.PanelOf(root, ContentIds.Stage)!;
        Assert.Equal([app, ContentIds.Stage], stage.Tabs);
        Assert.Equal(app, stage.Active);
        Assert.DoesNotContain(app, DockLayout.PanelOf(root, ContentIds.Feed)!.Tabs);
        Assert.Equal(ContentIds.Feed, DockLayout.PanelOf(root, ContentIds.Feed)!.Active);
    }

    [Fact]
    public void Place_on_stage_reactivates_a_tab_already_there_without_duplicating_it()
    {
        const string app = "app:assist";
        var root = DockLayout.PlaceOnStage(DockLayout.Normalize(Default(), [app]), app);
        DockLayout.PanelOf(root, ContentIds.Stage)!.Active = ContentIds.Stage;

        root = DockLayout.PlaceOnStage(root, app);

        var stage = DockLayout.PanelOf(root, ContentIds.Stage)!;
        Assert.Single(stage.Tabs, app);
        Assert.Equal(app, stage.Active);
    }
}
