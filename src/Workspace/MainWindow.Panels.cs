using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Workspace.Assistant;
using Workspace.Layout;
using Workspace.Settings;
using Workspace.ViewModels;
using Workspace.Views;

namespace Workspace;

/// <summary>
/// The panel workspace. The active layout's tree (DockLayout) is arranged into rectangles; contents sit permanently on
/// DockCanvas and are only repositioned (never re-parented, so embedded native windows survive every move).
/// Frames, tab headers and splitters are rebuilt around them whenever the structure changes.
///
/// Drag a tab by its header: drop on another panel's top bar to join its tabs, or on its body to take the half
/// nearest the pointer. The drag uses mouse capture (not OLE drag-and-drop) so it works over native windows, and the
/// preview is a transparent popup window so it shows above them.
/// </summary>
public partial class MainWindow
{
    private const double Gap = 8;
    private const double HeaderHeight = 30;
    private const double BodyPadding = 10;

    private readonly Dictionary<string, FrameworkElement> _contents = new();
    private readonly Dictionary<string, AppPanelSpec> _apps = new();
    private readonly Dictionary<LayoutNode, Border> _frames = new();
    private readonly Dictionary<LayoutNode, FrameworkElement> _headers = new();
    private readonly List<(LayoutNode Split, int Index, Thumb Thumb)> _thumbs = new();
    private readonly List<UIElement> _chrome = new();
    private List<LayoutPreset> _layouts = new();
    private LayoutPreset _active = new();
    private Arrangement _arrangement = new();

    // drag state
    private string? _pressedTab;
    private Point _pressPoint;
    private bool _dragging;
    private (LayoutNode Panel, DropZone Zone)? _dropTarget;
    private Popup? _preview;

    private LayoutNode Root
    {
        get => _active.Root!;
        set => _active.Root = value;
    }

    private void InitializeTiles()
    {
        _contents[ContentIds.Priorities] = PrioritiesView;
        _contents[ContentIds.Discussions] = NotesView;
        _contents[ContentIds.Stage] = StageContent;
        _contents[ContentIds.Feed] = FeedContent;
        _contents[ContentIds.Dock] = DockContent;
        foreach (var content in _contents.Values) Panel.SetZIndex(content, 1);

        // At most one assistant; a stray second one (hand-edited settings) is dropped.
        _settings.AppPanels.RemoveAll(s => IsAssistant(s) && s != _settings.AppPanels.First(IsAssistant));
        foreach (var spec in _settings.AppPanels.Where(s => s.Id.StartsWith(ContentIds.AppPrefix)).ToList())
            AddAppContent(spec, IsAssistant(spec) ? DueBriefing() : null);

        _layouts = _settings.Layouts is { Count: > 0 } saved ? saved : DockLayout.Defaults();
        _active = _layouts.FirstOrDefault(l => string.Equals(l.Name, _settings.ActiveLayout, StringComparison.OrdinalIgnoreCase))
                  ?? _layouts[0];
        Root = DockLayout.Normalize(_active.Root, _apps.Keys);
        if (_settings.AssistantEnabled && AssistantSpec() is null && Directory.Exists(_vm.WorkspaceRoot))
            StartAssistant(DueBriefing());
        else if (AssistantSpec() is { } assistant)
            PutAssistantOnStage(assistant.Id); // the tab you see first on every start, even if it was dragged away

        _vm.Launcher.Requested += request => OpenAppTab(request, newPanel: false);
        _vm.AssistantRequested += AskAssistant;
        _vm.StageRequested += () => Activate(ContentIds.Stage);
        _vm.NowPlaying.PanelRequested += OpenNowPlayingPanel;
        DockCanvas.SizeChanged += (_, _) => Relayout();
        DockCanvas.PreviewMouseMove += OnCanvasMouseMove;
        DockCanvas.PreviewMouseLeftButtonUp += OnCanvasMouseUp;
        DockCanvas.LostMouseCapture += (_, _) => { if (_dragging) EndDrag(drop: false); };
        Render();
    }

    // --- Rendering -------------------------------------------------------------------------------

    /// <summary>Rebuilds frames, headers and splitters for the current tree, then positions everything.</summary>
    private void Render()
    {
        foreach (var element in _chrome) DockCanvas.Children.Remove(element);
        _chrome.Clear();
        _frames.Clear();
        _headers.Clear();
        _thumbs.Clear();

        _arrangement = Arrange();
        foreach (var (panel, _) in _arrangement.Panels)
        {
            var frame = new Border { Style = (Style)FindResource("Panel"), Padding = new Thickness(0) };
            AddChrome(frame, 0);
            _frames[panel] = frame;

            if (panel.IsFixed) continue;
            var header = BuildHeader(panel);
            AddChrome(header, 2);
            _headers[panel] = header;
        }

        foreach (var splitter in _arrangement.Splitters.Where(s => s.Resizable))
        {
            var thumb = BuildSplitter(splitter);
            AddChrome(thumb, 3);
            _thumbs.Add((splitter.Split, splitter.Index, thumb));
        }

        Position();
        LayoutButton.Content = $"▦  {_active.Name}";
    }

    private void AddChrome(UIElement element, int z)
    {
        Panel.SetZIndex(element, z);
        DockCanvas.Children.Add(element);
        _chrome.Add(element);
    }

    /// <summary>Re-arranges after a resize without rebuilding (keeps an in-progress splitter drag alive).</summary>
    private void Relayout()
    {
        _arrangement = Arrange();
        Position();
    }

    private Arrangement Arrange() =>
        DockLayout.Arrange(Root, new Rect(0, 0, Math.Max(0, DockCanvas.ActualWidth), Math.Max(0, DockCanvas.ActualHeight)), Gap);

    private void Position()
    {
        var placed = new HashSet<string>();
        foreach (var (panel, rect) in _arrangement.Panels)
        {
            if (_frames.TryGetValue(panel, out var frame))
            {
                Place(frame, rect);
                PaintFrame(frame, panel.Active);
            }
            if (_headers.TryGetValue(panel, out var header))
                Place(header, new Rect(rect.X + 6, rect.Y + 4, Math.Max(0, rect.Width - 12), HeaderHeight - 6));

            var body = panel.IsFixed
                ? Inset(rect, 6, 6, 6, 6)
                : Inset(rect, BodyPadding, HeaderHeight, BodyPadding, BodyPadding);
            foreach (var id in panel.Tabs)
            {
                if (!_contents.TryGetValue(id, out var content)) continue;
                Place(content, body);
                content.Visibility = id == panel.Active ? Visibility.Visible : Visibility.Collapsed;
                placed.Add(id);
            }
        }

        foreach (var (id, content) in _contents)
            if (!placed.Contains(id)) content.Visibility = Visibility.Collapsed;

        foreach (var (split, index, thumb) in _thumbs)
            if (_arrangement.Splitters.FirstOrDefault(s => s.Split == split && s.Index == index) is { } s)
                Place(thumb, s.Rect);
    }

    private static Rect Inset(Rect r, double left, double top, double right, double bottom) =>
        new(r.X + left, r.Y + top, Math.Max(0, r.Width - left - right), Math.Max(0, r.Height - top - bottom));

    private static void Place(FrameworkElement element, Rect rect)
    {
        Canvas.SetLeft(element, rect.X);
        Canvas.SetTop(element, rect.Y);
        element.Width = rect.Width;
        element.Height = rect.Height;
    }

    private string TitleOf(string id) =>
        _apps.TryGetValue(id, out var spec) ? spec.Name
        : _settings.TabNames.TryGetValue(id, out var custom) ? custom
        : ContentIds.Title(id);

    /// <summary>The tab whose name is being edited in its header (right-click → Rename), or null.</summary>
    private string? _renaming;

    private void BeginRename(string id)
    {
        Activate(id);
        _renaming = id;
        Render();
    }

    /// <summary>Blank resets a built-in tab to its default name; an app tab keeps its old one.</summary>
    private void CommitRename(string id, string? typed)
    {
        if (_renaming != id) return;
        _renaming = null;
        var name = ContentIds.CleanTitle(typed);
        var before = TitleOf(id);

        if (_apps.TryGetValue(id, out var spec))
        {
            if (name is not null) spec.Name = name;
        }
        else if (name is null || name == ContentIds.Title(id))
        {
            _settings.TabNames.Remove(id);
        }
        else
        {
            _settings.TabNames[id] = name;
        }

        Render();
        if (TitleOf(id) == before) return;
        SaveLayouts();
        SettingsStore.Save(_settings);
        _vm.ShowStatus($"Renamed {before} to {TitleOf(id)}");
    }

    private void CancelRename()
    {
        if (_renaming is null) return;
        _renaming = null;
        Render();
    }

    private TextBox BuildRenameBox(string id)
    {
        var box = new TextBox
        {
            Text = TitleOf(id),
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            MinWidth = 120,
            MaxLength = ContentIds.MaxTitleLength,
            Padding = new Thickness(2, 0, 2, 0),
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "Enter to save · Esc to cancel · blank = default name",
        };
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { CommitRename(id, box.Text); e.Handled = true; }
        };
        box.LostKeyboardFocus += (_, _) => CommitRename(id, box.Text); // no-op once Enter/Esc already ended it
        box.Loaded += (_, _) =>
        {
            box.Focus();
            Keyboard.Focus(box);
            box.SelectAll();
        };
        return box;
    }

    private FrameworkElement BuildHeader(LayoutNode panel)
    {
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent, ClipToBounds = true };
        foreach (var id in panel.Tabs)
        {
            var active = id == panel.Active;
            FrameworkElement label = id == _renaming
                ? BuildRenameBox(id)
                : new TextBlock
                {
                    Text = TitleOf(id).ToUpperInvariant(),
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = (Brush)FindResource(active ? "TextBrush" : "MutedBrush"),
                };
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(label);

            if (_apps.ContainsKey(id))
            {
                var close = new Button
                {
                    Style = (Style)FindResource("GhostButton"),
                    Content = "✕",
                    FontSize = 10,
                    Padding = new Thickness(5, 0, 5, 0),
                    Margin = new Thickness(6, 0, 0, 0),
                    ToolTip = "Close (ends the app)",
                };
                close.Click += (_, _) => CloseApp(id);
                content.Children.Add(close);
            }

            var tab = new Border
            {
                Child = content,
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(10, 2, _apps.ContainsKey(id) ? 2 : 10, 2),
                Margin = new Thickness(0, 0, 4, 0),
                Background = active ? HighlightFor(id) : Brushes.Transparent,
                Cursor = Cursors.SizeAll,
                ToolTip = "Drag onto another panel: top bar = add as tab, body = split · right-click for options",
                ContextMenu = BuildTabMenu(id),
            };
            tab.PreviewMouseLeftButtonDown += (_, e) =>
            {
                if (e.OriginalSource is DependencyObject d &&
                    (FindAncestor<Button>(d) is not null || FindAncestor<TextBox>(d) is not null)) return; // close button, rename box
                _pressedTab = id;
                _pressPoint = e.GetPosition(DockCanvas);
            };
            bar.Children.Add(tab);
        }
        return bar;
    }

    private ContextMenu BuildTabMenu(string id)
    {
        var menu = new ContextMenu();
        var rename = new MenuItem { Header = "Rename…" };
        rename.Click += (_, _) => BeginRename(id);
        menu.Items.Add(rename);

        if (!_apps.ContainsKey(id) && _settings.TabNames.ContainsKey(id))
        {
            var reset = new MenuItem { Header = $"Reset name to \"{ContentIds.Title(id)}\"" };
            reset.Click += (_, _) =>
            {
                _renaming = id;
                CommitRename(id, null);
            };
            menu.Items.Add(reset);
        }

        var toRight = new MenuItem { Header = "Move to a new panel on the right" };
        toRight.Click += (_, _) =>
        {
            Root = DockLayout.InsertRight(DockLayout.RemoveContent(Root, id), LayoutNode.Panel(id));
            Render();
        };
        menu.Items.Add(toRight);

        if (_apps.TryGetValue(id, out var app) && IsAssistant(app))
        {
            var brief = new MenuItem { Header = "Summarize yesterday's discussions" };
            brief.Click += (_, _) => AskAssistant(BriefingPrompt(DateTime.Today));
            menu.Items.Add(brief);
        }

        if (_apps.ContainsKey(id))
        {
            var close = new MenuItem { Header = "Close" };
            close.SetResourceReference(ForegroundProperty, "DangerBrush");
            close.Click += (_, _) => CloseApp(id);
            menu.Items.Add(close);
        }
        return menu;
    }

    private Thumb BuildSplitter(SplitterRect splitter)
    {
        var template = new ControlTemplate(typeof(Thumb));
        var fill = new FrameworkElementFactory(typeof(Border));
        fill.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        template.VisualTree = fill;

        var horizontal = splitter.Split.Orientation == SplitOrientation.Horizontal;
        var thumb = new Thumb { Template = template, Cursor = horizontal ? Cursors.SizeWE : Cursors.SizeNS, Focusable = false };
        var split = splitter.Split;
        var index = splitter.Index;
        thumb.DragDelta += (_, e) =>
        {
            if (_arrangement.Splitters.FirstOrDefault(s => s.Split == split && s.Index == index) is not { } current) return;
            DockLayout.Resize(current, horizontal ? e.HorizontalChange : e.VerticalChange);
            Relayout();
        };
        return thumb;
    }

    private void Activate(string id)
    {
        if (DockLayout.PanelOf(Root, id) is not { } panel || panel.Active == id) return;
        panel.Active = id;
        Render();
    }

    // --- Drag a tab ------------------------------------------------------------------------------

    private void OnCanvasMouseMove(object sender, MouseEventArgs e)
    {
        if (_pressedTab is null) return;
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            _pressedTab = null;
            return;
        }

        var p = e.GetPosition(DockCanvas);
        if (!_dragging)
        {
            var moved = p - _pressPoint;
            if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            _dragging = true;
            DockCanvas.CaptureMouse();
        }
        UpdateDrop(p);
    }

    private void OnCanvasMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_dragging)
        {
            EndDrag(drop: true);
            e.Handled = true;
        }
        else if (_pressedTab is { } id)
        {
            _pressedTab = null;
            Activate(id);
        }
    }

    /// <summary>Esc during a drag cancels it.</summary>
    private bool CancelDrag()
    {
        if (!_dragging) return false;
        EndDrag(drop: false);
        return true;
    }

    private void UpdateDrop(Point p)
    {
        _dropTarget = null;
        var source = _pressedTab is null ? null : DockLayout.PanelOf(Root, _pressedTab);
        var hit = _arrangement.Panels.FirstOrDefault(r => !r.Panel.IsFixed && r.Rect.Contains(p));
        if (hit is null || source is null)
        {
            ShowPreview(null, "");
            return;
        }

        var zone = DockLayout.ZoneAt(hit.Rect, p, HeaderHeight);
        var pointless = hit.Panel == source && (zone == DropZone.Tabs || source.Tabs.Count == 1);
        if (pointless)
        {
            ShowPreview(null, "");
            return;
        }

        _dropTarget = (hit.Panel, zone);
        var label = zone == DropZone.Tabs ? $"Add as tab in {TitleOf(hit.Panel.Active ?? "")}" : $"Split: {zone.ToString().ToLowerInvariant()} half";
        ShowPreview(zone == DropZone.Tabs ? hit.Rect : DockLayout.PreviewRect(hit.Rect, zone), label);
    }

    private void EndDrag(bool drop)
    {
        var id = _pressedTab;
        var target = _dropTarget;
        _dragging = false;
        _pressedTab = null;
        _dropTarget = null;
        ShowPreview(null, "");
        if (DockCanvas.IsMouseCaptured) DockCanvas.ReleaseMouseCapture();

        if (!drop || id is null || target is not { } t) return;
        Root = DockLayout.Move(Root, id, t.Panel, t.Zone);
        Render();
        _vm.ShowStatus(t.Zone == DropZone.Tabs ? $"{TitleOf(id)} added as a tab" : $"{TitleOf(id)} moved to the {t.Zone.ToString().ToLowerInvariant()} half");
    }

    private void ShowPreview(Rect? rect, string label)
    {
        if (rect is not { } r)
        {
            if (_preview is not null) _preview.IsOpen = false;
            return;
        }

        if (_preview is null)
        {
            var text = new TextBlock
            {
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            text.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            var frame = new Border { BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(8), IsHitTestVisible = false, Child = text };
            frame.SetResourceReference(Border.BackgroundProperty, "DropPreviewBrush");
            frame.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
            _preview = new Popup
            {
                AllowsTransparency = true,
                Placement = PlacementMode.Relative,
                PlacementTarget = DockCanvas,
                IsHitTestVisible = false,
                Focusable = false,
                Child = frame,
            };
        }

        var border = (Border)_preview.Child;
        border.Width = Math.Max(1, r.Width);
        border.Height = Math.Max(1, r.Height);
        ((TextBlock)border.Child).Text = label;
        _preview.HorizontalOffset = r.X;
        _preview.VerticalOffset = r.Y;
        _preview.IsOpen = true;
    }

    private static T? FindAncestor<T>(DependencyObject? d) where T : DependencyObject
    {
        while (d is not null and not T) d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        return d as T;
    }

    // --- App panels ------------------------------------------------------------------------------

    /// <param name="firstMessage">Assistant only: sent as Claude Code's first message (not saved with the tab).</param>
    private void AddAppContent(AppPanelSpec spec, string? firstMessage = null)
    {
        FrameworkElement element;
        if (spec.Kind == NowPlayingKind)
        {
            element = new Views.NowPlayingPanel { DataContext = _vm.NowPlaying };
        }
        else if (IsAssistant(spec))
        {
            // Always the current command and vault folder, so a settings change applies on the next start.
            spec.Kind = "terminal";
            spec.CommandLine = AssistantCommand;
            spec.WorkingDirectory = _vm.WorkspaceRoot;
            element = EmbeddedContent.Create(TabKind.Terminal, spec.Name,
                AssistantPrompts.CommandLine(AssistantCommand, firstMessage), spec.WorkingDirectory);
        }
        else
        {
            element = EmbeddedContent.Create(EmbeddedContent.KindFromEmbed(spec.Kind), spec.Name, spec.CommandLine, spec.WorkingDirectory);
        }
        element.Visibility = Visibility.Collapsed;
        Panel.SetZIndex(element, 1);
        DockCanvas.Children.Add(element);
        _contents[spec.Id] = element;
        _apps[spec.Id] = spec;
    }

    /// <summary>Panel kind for the Now Playing tab (no process behind it; it shares the header's view model).</summary>
    private const string NowPlayingKind = "media";

    /// <summary>
    /// Header Now Playing → Open on new panel. Only one such tab exists: if it is already open it moves to a new
    /// panel on the right, like a single-instance app.
    /// </summary>
    private void OpenNowPlayingPanel()
    {
        if (_apps.Values.FirstOrDefault(a => a.Kind == NowPlayingKind) is { } open)
        {
            Root = DockLayout.InsertRight(DockLayout.RemoveContent(Root, open.Id), LayoutNode.Panel(open.Id));
            Render();
            return;
        }

        var spec = new AppPanelSpec
        {
            Id = ContentIds.AppPrefix + Guid.NewGuid().ToString("N")[..8],
            Kind = NowPlayingKind,
            Name = "Now playing",
            CommandLine = "",
        };
        AddAppContent(spec);
        _settings.AppPanels.Add(spec);
        Root = DockLayout.InsertRight(Root, LayoutNode.Panel(spec.Id));
        Render();
        _vm.ShowStatus("Now playing opened on a new panel. Drag its tab to place it");
    }

    // --- Assistant (Claude Code in the vault, first tab of the main stage) -----------------------

    private static bool IsAssistant(AppPanelSpec spec) => spec.Role == AssistantPrompts.Role;

    private AppPanelSpec? AssistantSpec() => _apps.Values.FirstOrDefault(IsAssistant);

    private string AssistantCommand =>
        string.IsNullOrWhiteSpace(_settings.AssistantCommand)
            ? (string.IsNullOrWhiteSpace(_settings.ClaudeCommand) ? "claude" : _settings.ClaudeCommand)
            : _settings.AssistantCommand;

    /// <summary>
    /// The automatic briefing on yesterday, the first time the assistant starts on one of the briefing days
    /// (settings: briefingDays). Reads Briefings/yyyy-MM-dd.md when it was already written, otherwise writes it.
    /// </summary>
    private string? DueBriefing()
    {
        var today = DateTime.Today;
        var stamp = today.ToString("yyyy-MM-dd");
        if (_settings.AssistantBriefedOn == stamp || _settings.BriefingDays?.Contains(today.DayOfWeek) != true) return null;
        _settings.AssistantBriefedOn = stamp;
        return BriefingPrompt(today);
    }

    private string BriefingPrompt(DateTime today) =>
        AssistantPrompts.Briefing(today, File.Exists(Path.Combine(_vm.WorkspaceRoot, AssistantPrompts.BriefingPath(today))));

    /// <summary>
    /// Note buttons and the start page: types the message into the running assistant, or (re)starts it with the
    /// message as its first prompt. Null = just open or focus it.
    /// </summary>
    private void AskAssistant(string? prompt)
    {
        _settings.AssistantEnabled = true;
        if (AssistantSpec() is { } spec && _contents.TryGetValue(spec.Id, out var element))
        {
            if (prompt is null || EmbeddedContent.TrySubmit(element, prompt))
            {
                Activate(spec.Id);
                if (prompt is not null) _vm.ShowStatus("Sent to the assistant");
                return;
            }
            RemoveApp(spec.Id); // Claude Code has exited: start a fresh one below
        }

        StartAssistant(prompt ?? DueBriefing());
        Render();
        _vm.ShowStatus(prompt is null ? "Assistant started in the vault" : "Assistant started with your request");
    }

    /// <summary>Creates the assistant tab as the first, active tab of the main stage's panel, in every layout.</summary>
    private void StartAssistant(string? firstMessage)
    {
        var spec = new AppPanelSpec
        {
            Id = ContentIds.AppPrefix + Guid.NewGuid().ToString("N")[..8],
            Role = AssistantPrompts.Role,
            Name = AssistantPrompts.DefaultName,
        };
        AddAppContent(spec, firstMessage);
        _settings.AppPanels.Add(spec);
        PutAssistantOnStage(spec.Id);
    }

    private void PutAssistantOnStage(string id)
    {
        foreach (var layout in _layouts.Where(l => l.Root is not null && l != _active))
            layout.Root = DockLayout.PlaceOnStage(layout.Root!, id);
        Root = DockLayout.PlaceOnStage(Root, id);
    }

    /// <summary>Right-click a dock app → Open on new panel.</summary>
    private void OpenSlotOnNewPanel(AppSlotViewModel slot)
    {
        if (_vm.Launcher.RequestFor(slot) is { } request) OpenAppTab(request, newPanel: true);
    }

    /// <summary>
    /// Every app (Claude Code, cmd, Explorer, CCTV…) is a normal panel tab: by default added to the panel that holds
    /// the main stage, or on a new panel at the right. A single-instance app that is already open is brought forward
    /// (or moved to the new panel) instead of being started twice.
    /// </summary>
    private void OpenAppTab(AppTabRequest request, bool newPanel)
    {
        var embed = EmbeddedContent.EmbedFromKind(request.Kind);
        if (request.SingleInstance && _apps.Values.FirstOrDefault(a => a.Kind == embed &&
                (embed == "explorer" || string.Equals(a.CommandLine, request.CommandLine, StringComparison.OrdinalIgnoreCase))) is { } open)
        {
            if (newPanel)
            {
                Root = DockLayout.InsertRight(DockLayout.RemoveContent(Root, open.Id), LayoutNode.Panel(open.Id));
                Render();
                _vm.ShowStatus($"{open.Name} moved to a new panel");
            }
            else
            {
                Activate(open.Id);
            }
            return;
        }

        var spec = new AppPanelSpec
        {
            Id = ContentIds.AppPrefix + Guid.NewGuid().ToString("N")[..8],
            Kind = embed,
            Name = UniqueName(request.Name),
            CommandLine = request.CommandLine,
            WorkingDirectory = request.WorkingDirectory,
        };
        AddAppContent(spec);
        _settings.AppPanels.Add(spec);

        if (newPanel)
        {
            Root = DockLayout.InsertRight(Root, LayoutNode.Panel(spec.Id));
        }
        else
        {
            var host = DockLayout.PanelOf(Root, ContentIds.Stage) ?? DockLayout.Panels(Root).First(p => !p.IsFixed);
            host.Tabs.Add(spec.Id);
            host.Active = spec.Id;
        }
        Render();
        _vm.ShowStatus(newPanel
            ? $"{spec.Name} opened on a new panel. Drag its tab to place it"
            : $"{spec.Name} opened. Drag its tab to move it to any panel");
    }

    private string UniqueName(string name)
    {
        var taken = _apps.Values.Select(a => a.Name).ToHashSet();
        if (!taken.Contains(name)) return name;
        for (var n = 2; ; n++)
            if (!taken.Contains($"{name} {n}")) return $"{name} {n}";
    }

    /// <summary>Ctrl+`: bring the most recently opened app tab forward.</summary>
    private void FocusLatestApp()
    {
        if (_settings.AppPanels.LastOrDefault(a => _apps.ContainsKey(a.Id)) is { } latest) Activate(latest.Id);
        else _vm.ShowStatus("No app tabs open yet. Start Claude Code from the main stage");
    }

    private void CloseApp(string id)
    {
        if (RemoveApp(id) is not { } spec) return;
        if (IsAssistant(spec)) _settings.AssistantEnabled = false; // stays closed until reopened from a note or the start page
        Render();
        _vm.ShowStatus(IsAssistant(spec)
            ? "Closed the assistant. Reopen it from the start page or a note's Assistant buttons"
            : $"Closed {spec.Name}");
    }

    /// <summary>Ends the app and removes its tab from every layout (no re-render).</summary>
    private AppPanelSpec? RemoveApp(string id)
    {
        if (!_apps.Remove(id, out var spec)) return null;
        foreach (var layout in _layouts)
            if (layout.Root is not null) layout.Root = DockLayout.RemoveContent(layout.Root, id);
        _settings.AppPanels.RemoveAll(a => a.Id == id);

        if (_contents.Remove(id, out var element))
        {
            EmbeddedContent.Close(element);
            DockCanvas.Children.Remove(element);
        }
        return spec;
    }

    private void CloseAllApps()
    {
        foreach (var id in _apps.Keys)
            if (_contents.TryGetValue(id, out var element)) EmbeddedContent.Close(element);
    }

    // --- Layouts ---------------------------------------------------------------------------------

    private void SaveLayouts()
    {
        _settings.Layouts = _layouts;
        _settings.ActiveLayout = _active.Name;
    }

    private void SwitchLayout(int index)
    {
        if (index < 0 || index >= _layouts.Count) return;
        _active = _layouts[index];
        Root = DockLayout.Normalize(_active.Root, _apps.Keys);
        Render();
        _vm.ShowStatus($"Layout: {_active.Name}");
    }

    private void ResetActiveLayout()
    {
        _active.Root = DockLayout.Normalize(DockLayout.DefaultFor(_active.Name).Root, _apps.Keys);
        Render();
        _vm.ShowStatus($"Layout reset: {_active.Name}");
    }

    private void SwapFocusedTile(Direction direction)
    {
        var focused = _contents.FirstOrDefault(c => c.Value.IsKeyboardFocusWithin).Key;
        if (focused is null || DockLayout.PanelOf(Root, focused) is not { } panel)
        {
            _vm.ShowStatus("Click into a panel first, then Alt+Shift+Arrow swaps it with its neighbour");
            return;
        }
        if (DockLayout.Neighbor(_arrangement, panel, direction) is not { } neighbor) return;
        DockLayout.SwapPanels(panel, neighbor);
        Render();
    }

    private void LayoutButton_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = LayoutButton, Placement = PlacementMode.Bottom };
        for (var i = 0; i < _layouts.Count; i++)
        {
            var index = i;
            var name = _layouts[i] == _active ? $"●  {_layouts[i].Name}" : $"    {_layouts[i].Name}";
            var item = new MenuItem { Header = i < 9 ? $"{name}      Alt+{i + 1}" : name };
            item.Click += (_, _) => SwitchLayout(index);
            menu.Items.Add(item);
        }

        var reset = new MenuItem { Header = $"    Reset \"{_active.Name}\" to its original arrangement", Margin = new Thickness(0, 6, 0, 0) };
        reset.Click += (_, _) => ResetActiveLayout();
        menu.Items.Add(reset);
        menu.IsOpen = true;
    }
}
