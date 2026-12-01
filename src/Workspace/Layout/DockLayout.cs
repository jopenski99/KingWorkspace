using System.Text.Json.Serialization;
using System.Windows;

namespace Workspace.Layout;

public enum SplitOrientation
{
    /// <summary>Children side by side (columns).</summary>
    Horizontal,
    /// <summary>Children stacked (rows).</summary>
    Vertical,
}

/// <summary>Where a dragged tab lands on a panel.</summary>
public enum DropZone
{
    /// <summary>Panel top bar: become another tab in that panel.</summary>
    Tabs,
    Left,
    Right,
    Top,
    Bottom,
}

public enum Direction
{
    Left,
    Right,
    Up,
    Down,
}

/// <summary>
/// A node of the layout tree: either a split (row/column of children with size ratios) or a panel (one or more tabs).
/// One class with a Type field keeps the JSON in settings readable and easy to hand-edit.
/// </summary>
public sealed class LayoutNode
{
    public string Type { get; set; } = "panel";

    // split
    public SplitOrientation Orientation { get; set; }
    public List<LayoutNode> Children { get; set; } = new();
    public List<double> Ratios { get; set; } = new();

    // panel
    public List<string> Tabs { get; set; } = new();
    public string? Active { get; set; }

    /// <summary>Fixed height in pixels when inside a vertical split (the dock strip). Not resizable.</summary>
    public double? FixedSize { get; set; }

    [JsonIgnore] public bool IsPanel => Type != "split";
    [JsonIgnore] public bool IsFixed => FixedSize is not null;

    public static LayoutNode Panel(params string[] tabs) => new() { Type = "panel", Tabs = tabs.ToList(), Active = tabs.FirstOrDefault() };

    public static LayoutNode Split(SplitOrientation orientation, params (LayoutNode Node, double Ratio)[] children) => new()
    {
        Type = "split",
        Orientation = orientation,
        Children = children.Select(c => c.Node).ToList(),
        Ratios = children.Select(c => c.Ratio).ToList(),
    };
}

/// <summary>A named arrangement of the workspace (Alt+1, Alt+2, …).</summary>
public sealed class LayoutPreset
{
    public string Name { get; set; } = "Default";
    public LayoutNode? Root { get; set; }
}

/// <summary>An app opened on its own panel (cmd, Explorer, CCTV Viewer…). Saved so panels come back after a restart.</summary>
public sealed class AppPanelSpec
{
    public string Id { get; set; } = "";
    public string Kind { get; set; } = "terminal"; // terminal | explorer | window
    public string Name { get; set; } = "";
    public string CommandLine { get; set; } = "";
    public string? WorkingDirectory { get; set; }

    /// <summary>"assistant" for the vault assistant Claude Code tab; null for ordinary app tabs.</summary>
    public string? Role { get; set; }
}

public static class ContentIds
{
    public const string Priorities = "priorities";
    public const string Discussions = "discussions";
    public const string Stage = "stage";
    public const string Feed = "feed";
    public const string Dock = "dock";
    public const string AppPrefix = "app:";

    public static readonly string[] Core = [Priorities, Discussions, Stage, Feed, Dock];

    public static string Title(string id) => id switch
    {
        Priorities => "Priorities",
        Discussions => "Discussions",
        Stage => "Main stage",
        Feed => "Work feed",
        Dock => "Dock",
        _ => id,
    };

    public const int MaxTitleLength = 40;

    /// <summary>A name typed for a tab (right-click → Rename): trimmed, one line, capped. Null = blank.</summary>
    public static string? CleanTitle(string? typed)
    {
        var text = string.Join(' ', (typed ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (text.Length == 0) return null;
        return text.Length <= MaxTitleLength ? text : text[..MaxTitleLength].TrimEnd();
    }
}

public sealed record PanelRect(LayoutNode Panel, Rect Rect);

/// <summary>The gap between two children of a split; dragging it moves size between them.</summary>
public sealed record SplitterRect(LayoutNode Split, int Index, Rect Rect, double PixelsPerRatio, bool Resizable);

public sealed class Arrangement
{
    public List<PanelRect> Panels { get; } = new();
    public List<SplitterRect> Splitters { get; } = new();

    public Rect? RectOf(LayoutNode panel) => Panels.FirstOrDefault(p => p.Panel == panel)?.Rect;
}

/// <summary>Pure layout operations: arranging, moving tabs, splitting, resizing. No WPF elements involved.</summary>
public static class DockLayout
{
    public const double DockHeight = 54;
    public const double MinPanelSize = 140;

    // --- Built-in layouts (same arrangement as before: priorities over discussions | stage over dock | feed) ---

    public static List<LayoutPreset> Defaults() =>
    [
        new() { Name = "Default", Root = Build(ContentIds.Priorities, ContentIds.Discussions, 340, 920, 340, 0.55) },
        new() { Name = "Focus", Root = Build(ContentIds.Priorities, ContentIds.Discussions, 260, 1100, 220, 0.6) },
        new() { Name = "Meeting", Root = Build(ContentIds.Discussions, ContentIds.Priorities, 420, 900, 260, 0.62) },
    ];

    public static LayoutPreset DefaultFor(string name)
    {
        var match = Defaults().FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) ?? Defaults()[0];
        match.Name = name;
        return match;
    }

    private static LayoutNode Build(string leftTop, string leftBottom, double left, double center, double right, double topShare) =>
        LayoutNode.Split(SplitOrientation.Horizontal,
            (LayoutNode.Split(SplitOrientation.Vertical,
                (LayoutNode.Panel(leftTop), topShare),
                (LayoutNode.Panel(leftBottom), 1 - topShare)), left),
            (LayoutNode.Split(SplitOrientation.Vertical,
                (LayoutNode.Panel(ContentIds.Stage), 1),
                (new LayoutNode { Type = "panel", Tabs = [ContentIds.Dock], Active = ContentIds.Dock, FixedSize = DockHeight }, 0)), center),
            (LayoutNode.Panel(ContentIds.Feed), right));

    // --- Queries ---

    public static IEnumerable<LayoutNode> Panels(LayoutNode root)
    {
        if (root.IsPanel) { yield return root; yield break; }
        foreach (var child in root.Children)
            foreach (var p in Panels(child)) yield return p;
    }

    public static LayoutNode? PanelOf(LayoutNode root, string contentId) => Panels(root).FirstOrDefault(p => p.Tabs.Contains(contentId));

    public static LayoutNode? ParentOf(LayoutNode root, LayoutNode node)
    {
        if (root.IsPanel) return null;
        foreach (var child in root.Children)
        {
            if (child == node) return root;
            if (ParentOf(child, node) is { } found) return found;
        }
        return null;
    }

    // --- Arrange: tree → rectangles ---

    public static Arrangement Arrange(LayoutNode root, Rect bounds, double gap)
    {
        var result = new Arrangement();
        ArrangeNode(root, null, bounds, gap, result);
        return result;
    }

    private static void ArrangeNode(LayoutNode node, LayoutNode? parent, Rect r, double gap, Arrangement result)
    {
        if (node.IsPanel)
        {
            result.Panels.Add(new PanelRect(node, r));
            return;
        }

        var n = node.Children.Count;
        if (n == 0) return;
        var horizontal = node.Orientation == SplitOrientation.Horizontal;
        var total = Math.Max(0, (horizontal ? r.Width : r.Height) - gap * (n - 1));

        // Fixed sizes (the dock strip) only apply along a vertical split.
        bool IsFixedHere(LayoutNode c) => c.IsFixed && !horizontal;
        var fixedSum = node.Children.Where(IsFixedHere).Sum(c => c.FixedSize!.Value);
        var flexTotal = Math.Max(0, total - fixedSum);
        var ratioSum = Enumerable.Range(0, n).Where(i => !IsFixedHere(node.Children[i])).Sum(i => node.Ratios[i]);
        if (ratioSum <= 0) ratioSum = 1;
        var pxPerRatio = flexTotal / ratioSum;

        var pos = horizontal ? r.X : r.Y;
        for (var i = 0; i < n; i++)
        {
            var child = node.Children[i];
            var size = IsFixedHere(child) ? Math.Min(child.FixedSize!.Value, total) : node.Ratios[i] * pxPerRatio;
            size = Math.Max(0, size);
            var childRect = horizontal ? new Rect(pos, r.Y, size, r.Height) : new Rect(r.X, pos, r.Width, size);
            ArrangeNode(child, node, childRect, gap, result);
            pos += size;

            if (i < n - 1)
            {
                var splitter = horizontal ? new Rect(pos, r.Y, gap, r.Height) : new Rect(r.X, pos, r.Width, gap);
                var resizable = !IsFixedHere(child) && !IsFixedHere(node.Children[i + 1]);
                result.Splitters.Add(new SplitterRect(node, i, splitter, pxPerRatio, resizable));
                pos += gap;
            }
        }
    }

    // --- Edits (each returns the possibly new root) ---

    /// <summary>Moves a tab onto a panel: into its tabs, or into a new half of it on one side.</summary>
    public static LayoutNode Move(LayoutNode root, string contentId, LayoutNode target, DropZone zone)
    {
        var source = PanelOf(root, contentId);
        if (source is null || target.IsFixed) return root;

        if (zone == DropZone.Tabs)
        {
            if (source == target)
            {
                target.Active = contentId;
                return root;
            }
            root = RemoveContent(root, contentId);
            target.Tabs.Add(contentId);
            target.Active = contentId;
            return root;
        }

        if (source == target && source.Tabs.Count == 1) return root; // splitting a panel with itself: nothing to do
        root = RemoveContent(root, contentId);
        return InsertBeside(root, target, LayoutNode.Panel(contentId), zone);
    }

    /// <summary>Puts a new panel next to <paramref name="target"/>, taking half of the target's space.</summary>
    public static LayoutNode InsertBeside(LayoutNode root, LayoutNode target, LayoutNode panel, DropZone zone)
    {
        var orientation = zone is DropZone.Left or DropZone.Right ? SplitOrientation.Horizontal : SplitOrientation.Vertical;
        var before = zone is DropZone.Left or DropZone.Top;
        var parent = ParentOf(root, target);

        if (parent is not null && parent.Orientation == orientation)
        {
            var i = parent.Children.IndexOf(target);
            var half = parent.Ratios[i] / 2;
            parent.Ratios[i] = half;
            var at = before ? i : i + 1;
            parent.Children.Insert(at, panel);
            parent.Ratios.Insert(at, half);
            return root;
        }

        var split = before
            ? LayoutNode.Split(orientation, (panel, 1), (target, 1))
            : LayoutNode.Split(orientation, (target, 1), (panel, 1));
        if (parent is null) return split;
        parent.Children[parent.Children.IndexOf(target)] = split;
        return root;
    }

    /// <summary>"Open on new panel": adds a column at the right edge.</summary>
    public static LayoutNode InsertRight(LayoutNode root, LayoutNode panel)
    {
        if (!root.IsPanel && root.Orientation == SplitOrientation.Horizontal && root.Children.Count > 0)
        {
            root.Children.Add(panel);
            root.Ratios.Add(root.Ratios.Average() * 0.8);
            return root;
        }
        return LayoutNode.Split(SplitOrientation.Horizontal, (root, 3), (panel, 1));
    }

    /// <summary>Removes a tab; an emptied panel disappears and a split left with one child collapses into it.</summary>
    public static LayoutNode RemoveContent(LayoutNode root, string contentId)
    {
        var panel = PanelOf(root, contentId);
        if (panel is null) return root;
        panel.Tabs.Remove(contentId);
        if (panel.Active == contentId) panel.Active = panel.Tabs.FirstOrDefault();
        return panel.Tabs.Count > 0 ? root : RemoveNode(root, panel);
    }

    private static LayoutNode RemoveNode(LayoutNode root, LayoutNode node)
    {
        if (node == root) return root;
        var parent = ParentOf(root, node)!;
        var i = parent.Children.IndexOf(node);
        parent.Children.RemoveAt(i);
        parent.Ratios.RemoveAt(i);
        if (parent.Children.Count != 1) return root;

        var only = parent.Children[0];
        if (parent == root) return only;
        var grandparent = ParentOf(root, parent)!;
        grandparent.Children[grandparent.Children.IndexOf(parent)] = only; // keeps the grandparent's ratio for that slot
        return root;
    }

    /// <summary>
    /// Makes a tab the first and active tab of the main stage's panel, moving it there from wherever it is.
    /// A tree without a stage panel (not normalized yet) only gets the tab if it is missing.
    /// </summary>
    public static LayoutNode PlaceOnStage(LayoutNode root, string contentId)
    {
        var stage = PanelOf(root, ContentIds.Stage);
        if (stage is null)
            return PanelOf(root, contentId) is null ? InsertRight(root, LayoutNode.Panel(contentId)) : root;

        if (!stage.Tabs.Contains(contentId))
        {
            root = RemoveContent(root, contentId); // never empties the stage panel: it still holds the stage
            stage.Tabs.Insert(0, contentId);
        }
        stage.Active = contentId;
        return root;
    }

    /// <summary>Exchanges the contents of two panels (keyboard swap).</summary>
    public static void SwapPanels(LayoutNode a, LayoutNode b)
    {
        (a.Tabs, b.Tabs) = (b.Tabs, a.Tabs);
        (a.Active, b.Active) = (b.Active, a.Active);
    }

    /// <summary>Drags the gap between children <paramref name="index"/> and <paramref name="index"/>+1 by a pixel delta.</summary>
    public static void Resize(SplitterRect splitter, double deltaPixels, double minPixels = MinPanelSize)
    {
        if (!splitter.Resizable || splitter.PixelsPerRatio <= 0) return;
        var ratios = splitter.Split.Ratios;
        int i = splitter.Index;
        double a = ratios[i], b = ratios[i + 1];
        var min = minPixels / splitter.PixelsPerRatio;
        if (a + b < 2 * min) return;
        var d = Math.Clamp(deltaPixels / splitter.PixelsPerRatio, min - a, b - min);
        ratios[i] = a + d;
        ratios[i + 1] = b - d;
    }

    // --- Geometry helpers for the view ---

    /// <summary>Which zone of <paramref name="panel"/> a point falls in: top bar → tabs, otherwise the nearest edge.</summary>
    public static DropZone ZoneAt(Rect panel, Point p, double headerHeight)
    {
        if (p.Y < panel.Top + headerHeight) return DropZone.Tabs;
        var body = new Rect(panel.X, panel.Y + headerHeight, panel.Width, Math.Max(1, panel.Height - headerHeight));
        double dx = (p.X - body.Left) / Math.Max(1, body.Width), dy = (p.Y - body.Top) / Math.Max(1, body.Height);
        var distances = new[] { (DropZone.Left, dx), (DropZone.Right, 1 - dx), (DropZone.Top, dy), (DropZone.Bottom, 1 - dy) };
        return distances.MinBy(d => d.Item2).Item1;
    }

    /// <summary>The area a drop would occupy, for the preview.</summary>
    public static Rect PreviewRect(Rect panel, DropZone zone) => zone switch
    {
        DropZone.Left => new Rect(panel.X, panel.Y, panel.Width / 2, panel.Height),
        DropZone.Right => new Rect(panel.X + panel.Width / 2, panel.Y, panel.Width / 2, panel.Height),
        DropZone.Top => new Rect(panel.X, panel.Y, panel.Width, panel.Height / 2),
        DropZone.Bottom => new Rect(panel.X, panel.Y + panel.Height / 2, panel.Width, panel.Height / 2),
        _ => panel,
    };

    /// <summary>The nearest non-fixed panel in a direction that overlaps on the other axis.</summary>
    public static LayoutNode? Neighbor(Arrangement arrangement, LayoutNode from, Direction direction)
    {
        if (arrangement.RectOf(from) is not { } a) return null;
        LayoutNode? best = null;
        double bestDistance = double.MaxValue, bestOverlap = 0;
        foreach (var (panel, b) in arrangement.Panels)
        {
            if (panel == from || panel.IsFixed) continue;
            double distance, overlap;
            switch (direction)
            {
                case Direction.Right: distance = b.Left - a.Right; overlap = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top); break;
                case Direction.Left: distance = a.Left - b.Right; overlap = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top); break;
                case Direction.Down: distance = b.Top - a.Bottom; overlap = Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left); break;
                default: distance = a.Top - b.Bottom; overlap = Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left); break;
            }
            if (distance < -1 || overlap <= 0) continue;
            if (distance < bestDistance - 0.5 || (Math.Abs(distance - bestDistance) <= 0.5 && overlap > bestOverlap))
            {
                best = panel;
                bestDistance = distance;
                bestOverlap = overlap;
            }
        }
        return best;
    }

    // --- Repair what was loaded from settings ---

    /// <summary>
    /// Makes a saved tree valid: unknown or duplicate tabs dropped, empty panels removed, ratios fixed, every core
    /// module and every open app present exactly once, and the dock strip alone in a fixed-height panel.
    /// </summary>
    public static LayoutNode Normalize(LayoutNode? root, IReadOnlyCollection<string> appIds)
    {
        if (root is null || (root.IsPanel && root.Tabs.Count == 0)) root = Defaults()[0].Root!;
        var known = new HashSet<string>(ContentIds.Core.Concat(appIds));
        var seen = new HashSet<string>();

        foreach (var panel in Panels(root).ToList())
        {
            panel.Type = "panel";
            panel.Tabs = panel.Tabs.Where(t => known.Contains(t) && seen.Add(t)).ToList();
            if (panel.Tabs.Contains(ContentIds.Dock) && panel.Tabs.Count > 1)
            {
                panel.Tabs.Remove(ContentIds.Dock);
                seen.Remove(ContentIds.Dock); // re-added below in its own strip
            }
            panel.FixedSize = panel.Tabs.SequenceEqual([ContentIds.Dock]) ? DockHeight : null;
            if (panel.Active is null || !panel.Tabs.Contains(panel.Active)) panel.Active = panel.Tabs.FirstOrDefault();
        }

        foreach (var empty in Panels(root).Where(p => p.Tabs.Count == 0).ToList()) root = RemoveNode(root, empty);
        FixRatios(root);

        foreach (var id in ContentIds.Core.Concat(appIds).Where(id => !seen.Contains(id)))
        {
            if (id == ContentIds.Dock)
            {
                var anchor = PanelOf(root, ContentIds.Stage) ?? Panels(root).First();
                var strip = new LayoutNode { Type = "panel", Tabs = [ContentIds.Dock], Active = ContentIds.Dock, FixedSize = DockHeight };
                root = InsertBeside(root, anchor, strip, DropZone.Bottom);
            }
            else
            {
                root = InsertRight(root, LayoutNode.Panel(id));
            }
        }
        return root;
    }

    private static void FixRatios(LayoutNode node)
    {
        if (node.IsPanel) return;
        node.Type = "split";
        while (node.Ratios.Count < node.Children.Count) node.Ratios.Add(1);
        while (node.Ratios.Count > node.Children.Count) node.Ratios.RemoveAt(node.Ratios.Count - 1);
        for (var i = 0; i < node.Ratios.Count; i++)
            if (!(node.Ratios[i] > 0) || double.IsInfinity(node.Ratios[i])) node.Ratios[i] = 1;
        foreach (var child in node.Children) FixRatios(child);
    }
}
