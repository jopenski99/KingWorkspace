using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using Workspace.Interop;
using Workspace.Layout;
using Workspace.Themes;
using Workspace.Settings;
using Workspace.ViewModels;
using Workspace.Views;

namespace Workspace;

/// <summary>theme.pick: the header's Theme button and its Appearance popup (themes, terminal font, size, colors).</summary>
public partial class MainWindow
{
    private Popup? _appearance;
    private AppearanceViewModel? _appearanceVm;

    private void ThemeButton_Click(object sender, RoutedEventArgs e)
    {
        if (_appearance is null)
        {
            _appearanceVm = new AppearanceViewModel(_settings);
            _appearanceVm.Changed += ApplyAppearance;
            _appearanceVm.OpenSettingsRequested += OpenSettingsFile;
            _appearanceVm.MoreSettingsRequested += () => { _appearance!.IsOpen = false; OpenSettingsWindow(); };
            // A popup is its own window, so it shows above terminal and Explorer tabs.
            _appearance = new Popup
            {
                PlacementTarget = ThemeButton,
                Placement = PlacementMode.Bottom,
                StaysOpen = false,
                AllowsTransparency = true,
                Child = new AppearancePanel { DataContext = _appearanceVm, Margin = new Thickness(0, 6, 0, 0) },
            };
        }
        else
        {
            _appearanceVm!.Reload();
        }
        _appearance.IsOpen = true;
    }

    /// <summary>Repaints the workspace, restyles running terminals and saves the choice.</summary>
    private void ApplyAppearance()
    {
        App.ApplyTheme(Application.Current.Resources, _settings);
        ApplyComponentColors();
        foreach (var content in _contents.Values) EmbeddedContent.Restyle(content);
        Render(); // tab headers are built in code from the current brushes
        SettingsStore.Save(_settings);
        var style = EmbeddedContent.Style;
        _vm.ShowStatus($"Theme: {_settings.Theme} · terminals: {style.FontFamily} {style.FontSize} pt, {style.Colors.Name} colors");
    }

    private void OpenSettingsFile()
    {
        SettingsStore.Save(_settings);
        try
        {
            Process.Start(new ProcessStartInfo(SettingsStore.FilePath) { UseShellExecute = true })?.Dispose();
            _vm.ShowStatus("Edit customThemes, save, then reopen Theme to see them (some changes need a restart)");
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            _vm.ShowStatus($"Could not open {SettingsStore.FilePath}: {ex.Message}");
        }
    }

    // --- Settings window -------------------------------------------------------------------------

    private SettingsWindow? _settingsWindow;

    private void SettingsButton_Click(object sender, RoutedEventArgs e) => OpenSettingsWindow();

    private void OpenSettingsWindow()
    {
        if (_settingsWindow is { IsLoaded: true })
        {
            _settingsWindow.Activate();
            return;
        }
        var vm = new SettingsViewModel(_settings);
        vm.Changed += ApplyAppearance;
        vm.BackdropChanged += ApplyBackdrop;
        vm.Status += _vm.ShowStatus;
        vm.ProjectsChanged += _vm.Launcher.Refresh;
        _settingsWindow = new SettingsWindow { Owner = this, DataContext = vm };
        _settingsWindow.Show();
    }

    private void ApplyBackdrop()
    {
        var kind = Enum.TryParse<BackdropKind>(_settings.Backdrop, ignoreCase: true, out var k) ? k : BackdropKind.Mica;
        WindowBackdrop.TryApply(this, kind);
        SettingsStore.Save(_settings);
    }

    // --- Per-component colors --------------------------------------------------------------------

    /// <summary>Panel fills per content id (priorities, stage, …), from settings.componentColors.</summary>
    private readonly Dictionary<string, Brush> _componentFills = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// component.colors: paints the header and each built-in panel with its own background, text and accent, on top of
    /// the theme. Text and accent are local resource overrides, so DynamicResource lookups inside the panel pick them up.
    /// </summary>
    private void ApplyComponentColors()
    {
        _componentFills.Clear();
        foreach (var id in ContentIds.Core)
        {
            var colors = ColorsFor(id);
            if (ThemeManager.TryBrush(colors?.Background, ThemeManager.PanelAlpha) is { } fill) _componentFills[id] = fill;
            if (_contents.TryGetValue(id, out var content)) Override(content, colors);
        }

        var header = ColorsFor(ComponentKeys.Header);
        HeaderFrame.Background = ThemeManager.TryBrush(header?.Background, ThemeManager.PanelAlpha) ?? Brushes.Transparent;
        Override(HeaderFrame, header);
        Position();
    }

    /// <summary>The active-tab color for a panel's tab: its component highlight, else the app-wide selection color.</summary>
    private Brush HighlightFor(string id) =>
        ThemeManager.TryBrush(ColorsFor(id)?.Highlight) ?? (Brush)FindResource("SelectionBrush");

    private ComponentColors? ColorsFor(string id) =>
        _settings.ComponentColors.TryGetValue(id, out var c) && !c.IsEmpty ? c : null;

    private void PaintFrame(Border frame, string? activeId)
    {
        if (activeId is not null && _componentFills.TryGetValue(activeId, out var fill)) frame.Background = fill;
        else frame.ClearValue(Border.BackgroundProperty); // back to the Panel style's PanelBrush
    }

    private static void Override(FrameworkElement element, ComponentColors? colors)
    {
        var text = ThemeManager.TryBrush(colors?.Text);
        var muted = ThemeManager.TryBrush(colors?.Text, 0xA0);
        var accent = ThemeManager.TryBrush(colors?.Accent);
        SetOrRemove(element.Resources, "TextBrush", text);
        SetOrRemove(element.Resources, "MutedBrush", muted);
        SetOrRemove(element.Resources, "AccentBrush", accent);
        SetOrRemove(element.Resources, "SelectionBrush", ThemeManager.TryBrush(colors?.Highlight));
        SetOrRemove(element.Resources, "FocusItemBrush", ThemeManager.TryBrush(colors?.Focus));
        if (text is not null) element.SetValue(TextElement.ForegroundProperty, text);
        else element.ClearValue(TextElement.ForegroundProperty);
    }

    private static void SetOrRemove(ResourceDictionary resources, string key, Brush? brush)
    {
        if (brush is null) resources.Remove(key);
        else resources[key] = brush;
    }
}

/// <summary>Ids in settings.componentColors besides the panel content ids (priorities, discussions, stage, feed, dock).</summary>
public static class ComponentKeys
{
    public const string Header = "header";

    public static readonly (string Id, string Title)[] All =
    [
        (Header, "Header bar"),
        (ContentIds.Priorities, "Priorities"),
        (ContentIds.Discussions, "Discussions"),
        (ContentIds.Stage, "Main stage"),
        (ContentIds.Feed, "Work feed"),
        (ContentIds.Dock, "Dock"),
    ];
}
