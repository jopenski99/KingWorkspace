using System.Collections.ObjectModel;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using Workspace.Infrastructure;
using Workspace.Layout;
using Workspace.Settings;
using Workspace.Themes;

namespace Workspace.ViewModels;

/// <summary>
/// One color you can set: a "#RRGGBB" box over a theme default. Empty means "follow the theme"; the swatch then shows
/// the theme's color. Writes go straight to settings through the setter it was built with.
/// </summary>
public sealed class ColorField : ObservableObject
{
    private readonly Func<string?> _get;
    private readonly Action<string?> _set;
    private readonly Action _changed;
    private string _text;
    private string? _fallback;

    public ColorField(string label, Func<string?> get, Action<string?> set, Func<string?> fallback, Action changed)
    {
        Label = label;
        _get = get;
        _set = set;
        _changed = changed;
        _text = get() ?? "";
        FallbackSource = fallback;
        _fallback = fallback();
        ClearCommand = new RelayCommand(() => Text = "");
        PickCommand = new RelayCommand(p =>
        {
            if (p is string hex) Text = hex;
            IsPickerOpen = false;
        });
    }

    private bool _isPickerOpen;

    public string Label { get; }
    public Func<string?> FallbackSource { get; }

    /// <summary>The quick-pick swatches under the color box are showing.</summary>
    public bool IsPickerOpen { get => _isPickerOpen; set => Set(ref _isPickerOpen, value); }
    public ICommand ClearCommand { get; }
    public ICommand PickCommand { get; }

    /// <summary>What you typed. Applied as soon as it is a valid color, or cleared when empty.</summary>
    public string Text
    {
        get => _text;
        set
        {
            if (!Set(ref _text, value ?? "")) return;
            var t = _text.Trim();
            if (t.Length == 0) Commit(null);
            else if (ThemePalette.TryParse(t, out var c)) Commit($"#{c.R:X2}{c.G:X2}{c.B:X2}");
            OnPropertyChanged(nameof(IsInvalid));
        }
    }

    public bool IsSet => ThemePalette.TryParse(_get(), out _);
    public bool IsInvalid => _text.Trim().Length > 0 && !ThemePalette.TryParse(_text, out _);

    /// <summary>Your color, or the theme's when you have not set one.</summary>
    public Brush Swatch => ThemeManager.TryBrush(IsSet ? _get() : _fallback) ?? Brushes.Transparent;

    public string Placeholder => _fallback is null ? "theme" : $"theme {_fallback}";

    /// <summary>After a theme switch: the default shown under an empty box changes.</summary>
    public void RefreshFallback()
    {
        _fallback = FallbackSource();
        OnPropertyChanged(nameof(Swatch));
        OnPropertyChanged(nameof(Placeholder));
    }

    /// <summary>Settings were changed elsewhere (reset): show the stored value again.</summary>
    public void Reload()
    {
        _text = _get() ?? "";
        OnPropertyChanged(nameof(Text));
        OnPropertyChanged(nameof(IsInvalid));
        OnPropertyChanged(nameof(IsSet));
        RefreshFallback();
    }

    private void Commit(string? value)
    {
        if (string.Equals(_get(), value, StringComparison.OrdinalIgnoreCase)) return;
        _set(value);
        OnPropertyChanged(nameof(IsSet));
        OnPropertyChanged(nameof(Swatch));
        _changed();
    }
}

/// <summary>One part of the workspace (header, a panel) with its own background, text and accent.</summary>
public sealed class ComponentColorGroup(string id, string title, IReadOnlyList<ColorField> fields, ICommand reset)
{
    public string Id { get; } = id;
    public string Title { get; } = title;
    public IReadOnlyList<ColorField> Fields { get; } = fields;
    public ICommand ResetCommand { get; } = reset;
}

/// <summary>An editable quick-launch folder row.</summary>
public sealed class ProjectRow : ObservableObject
{
    private string _name;
    private string _path;
    private readonly Action _changed;

    public ProjectRow(string name, string path, Action changed, Action<ProjectRow> remove)
    {
        _name = name;
        _path = path;
        _changed = changed;
        RemoveCommand = new RelayCommand(() => remove(this));
        BrowseCommand = new RelayCommand(Browse);
    }

    public string Name { get => _name; set { if (Set(ref _name, value ?? "")) _changed(); } }
    public string Path
    {
        get => _path;
        set
        {
            if (!Set(ref _path, value ?? "")) return;
            OnPropertyChanged(nameof(Exists));
            _changed();
        }
    }
    public bool Exists => Directory.Exists(_path);
    public ICommand RemoveCommand { get; }
    public ICommand BrowseCommand { get; }

    private void Browse()
    {
        var dialog = new OpenFolderDialog { Title = $"Folder for {Name}" };
        if (Directory.Exists(_path)) dialog.InitialDirectory = _path;
        if (dialog.ShowDialog() != true) return;
        Path = dialog.FolderName;
        if (string.IsNullOrWhiteSpace(Name)) Name = System.IO.Path.GetFileName(dialog.FolderName.TrimEnd('\\'));
    }
}

/// <summary>
/// settings.window: folders (default working folder, quick-launch projects, moving saved paths to another drive),
/// background, terminal colors and per-component colors. Every change is saved and applied at once.
/// </summary>
public sealed class SettingsViewModel : ObservableObject
{
    public static readonly string[] AnsiNames =
    [
        "Black", "Red", "Green", "Yellow", "Blue", "Magenta", "Cyan", "White",
        "Bright black", "Bright red", "Bright green", "Bright yellow", "Bright blue", "Bright magenta", "Bright cyan", "Bright white",
    ];

    /// <summary>Quick picks under each color box: vivid and neutral tones that read well on dark panels.</summary>
    public static IReadOnlyList<string> Presets { get; } =
    [
        "#000000", "#0A0A0F", "#11111B", "#16161E", "#1A1B26", "#1E1E2E", "#24283B", "#2E3440", "#3B4252", "#414868",
        "#565F89", "#737AA2", "#A9B1D6", "#C0CAF5", "#E0DEF4", "#FFFFFF",
        "#F7768E", "#FF5555", "#FF3355", "#E06C75", "#FF9E64", "#FFB86C", "#E0AF68", "#F1FA8C",
        "#FFD866", "#9ECE6A", "#50FA7B", "#39FF88", "#A6E3A1", "#73DACA", "#2AC3DE", "#00E5FF",
        "#7DCFFF", "#7AA2F7", "#61AFEF", "#3D8BFF", "#BB9AF7", "#BD93F9", "#C678DD", "#FF79C6",
        "#FF3DCB", "#F5C2E7",
    ];

    public static IReadOnlyList<string> Sections { get; } = ["Folders", "Background", "Terminal", "Components"];
    public static IReadOnlyList<string> BackdropChoices { get; } = ["Mica", "Acrylic", "None"];

    private readonly AppSettings _settings;
    private string _section = Sections[0];
    private string _relocateFrom = "";
    private string _relocateTo = "";
    private IReadOnlyList<PathChange> _preview = [];

    public SettingsViewModel(AppSettings settings)
    {
        _settings = settings;

        BrowseDefaultCommand = new RelayCommand(BrowseDefault);
        AddProjectCommand = new RelayCommand(() => Projects.Add(NewRow("", "")));
        ApplyRelocationCommand = new RelayCommand(_ => ApplyRelocation(), _ => _preview.Count > 0);
        ResetTerminalCommand = new RelayCommand(ResetTerminal);
        ResetAllComponentsCommand = new RelayCommand(ResetAllComponents);
        OpacityDownCommand = new RelayCommand(() => PanelOpacity -= 0.05);
        OpacityUpCommand = new RelayCommand(() => PanelOpacity += 0.05);
        CornerDownCommand = new RelayCommand(() => CornerRadius -= 1);
        CornerUpCommand = new RelayCommand(() => CornerRadius += 1);
        PaddingDownCommand = new RelayCommand(() => TerminalPadding -= 2);
        PaddingUpCommand = new RelayCommand(() => TerminalPadding += 2);

        foreach (var p in settings.TerminalProjects) Projects.Add(NewRow(p.Name, p.Path));

        WindowBackground = new ColorField("Window background", () => _settings.WindowBackground,
            v => _settings.WindowBackground = v, () => Theme().Window, OnColorChanged);
        Highlight = new ColorField("Highlight", () => _settings.HighlightColor,
            v => _settings.HighlightColor = v, () => Theme().Selection, OnColorChanged);
        FocusColor = new ColorField("Focus bar", () => _settings.FocusColor,
            v => _settings.FocusColor = v, () => Theme().FocusItem, OnColorChanged);

        TerminalFields =
        [
            Terminal("Background", p => p.TerminalBackground, (p, v) => p.TerminalBackground = v, t => t.TerminalBackground),
            Terminal("Text", p => p.TerminalForeground, (p, v) => p.TerminalForeground = v, t => t.TerminalForeground),
            Terminal("Selection", p => p.TerminalSelection, (p, v) => p.TerminalSelection = v, t => t.TerminalSelection),
        ];
        AnsiFields = Enumerable.Range(0, 16).Select(AnsiField).ToList();

        Components = Workspace.ComponentKeys.All.Select(c => new ComponentColorGroup(c.Id, c.Title,
            ComponentFields(c.Id), new RelayCommand(() => ResetComponent(c.Id)))).ToList();

        // Prefill "move saved paths" for the common case: the default folder was copied from another drive.
        _relocateTo = settings.DefaultWorkingDirectory ?? "";
        _relocateFrom = PathRelocation.SuggestFrom(settings, _relocateTo) ?? "";
        UpdatePreview();
    }

    /// <summary>Colors, backdrop opacity or fonts changed: repaint, restyle terminals, save.</summary>
    public event Action? Changed;
    /// <summary>Mica / Acrylic / None changed.</summary>
    public event Action? BackdropChanged;
    /// <summary>Quick-launch folders changed: refresh the start page.</summary>
    public event Action? ProjectsChanged;
    public event Action<string>? Status;

    public string Section { get => _section; set => Set(ref _section, value ?? Sections[0]); }

    // --- Folders ---------------------------------------------------------------------------------

    public string DefaultWorkingDirectory
    {
        get => _settings.DefaultWorkingDirectory ?? "";
        set
        {
            var next = string.IsNullOrWhiteSpace(value) ? null : value.Trim().Trim('"');
            if (string.Equals(next, _settings.DefaultWorkingDirectory, StringComparison.OrdinalIgnoreCase)) return;
            _settings.DefaultWorkingDirectory = next;
            OnPropertyChanged();
            OnPropertyChanged(nameof(DefaultExists));
            OnPropertyChanged(nameof(EffectiveDefault));
            Save();
            if (next is not null && PathRelocation.SuggestFrom(_settings, next) is { } from)
            {
                _relocateFrom = from;
                _relocateTo = next;
                OnPropertyChanged(nameof(RelocateFrom));
                OnPropertyChanged(nameof(RelocateTo));
                UpdatePreview();
            }
        }
    }

    public bool DefaultExists => _settings.DefaultWorkingDirectory is null || Directory.Exists(_settings.DefaultWorkingDirectory);
    public string EffectiveDefault => $"In use: {_settings.ResolveWorkingDirectory()}";

    public ObservableCollection<ProjectRow> Projects { get; } = new();

    public string RelocateFrom { get => _relocateFrom; set { if (Set(ref _relocateFrom, value ?? "")) UpdatePreview(); } }
    public string RelocateTo { get => _relocateTo; set { if (Set(ref _relocateTo, value ?? "")) UpdatePreview(); } }
    public IReadOnlyList<PathChange> RelocationPreview => _preview;
    public string RelocationSummary => _preview.Count switch
    {
        0 when _relocateFrom.Trim().Length == 0 => "Type the old folder (e.g. D:\\dev) and the new one (e.g. F:\\Dev).",
        0 => "No saved paths are under that folder.",
        1 => "1 saved path will move:",
        var n => $"{n} saved paths will move:",
    };

    public ICommand BrowseDefaultCommand { get; }
    public ICommand AddProjectCommand { get; }
    public ICommand ApplyRelocationCommand { get; }

    // --- Background ------------------------------------------------------------------------------

    public string Backdrop
    {
        get => BackdropChoices.FirstOrDefault(b => string.Equals(b, _settings.Backdrop, StringComparison.OrdinalIgnoreCase)) ?? "Mica";
        set
        {
            if (value is null || string.Equals(value, _settings.Backdrop, StringComparison.OrdinalIgnoreCase)) return;
            _settings.Backdrop = value;
            OnPropertyChanged();
            BackdropChanged?.Invoke();
        }
    }

    public double PanelOpacity
    {
        get => _settings.PanelOpacity;
        set
        {
            var next = Math.Round(Math.Clamp(value, 0.5, 1.0), 2);
            if (next == _settings.PanelOpacity) return;
            _settings.PanelOpacity = next;
            OnPropertyChanged();
            OnPropertyChanged(nameof(PanelOpacityText));
            OnColorChanged();
        }
    }

    public string PanelOpacityText => $"{Math.Round(_settings.PanelOpacity * 100)} %";
    public ICommand OpacityDownCommand { get; }
    public ICommand OpacityUpCommand { get; }
    public ColorField WindowBackground { get; }
    public ColorField Highlight { get; }
    public ColorField FocusColor { get; }

    private List<ColorField> ComponentFields(string id)
    {
        List<ColorField> fields =
        [
            Component(id, "Background", x => x.Background, (x, v) => x.Background = v, t => t.Panel),
            Component(id, "Text", x => x.Text, (x, v) => x.Text = v, t => t.Text),
            Component(id, "Accent", x => x.Accent, (x, v) => x.Accent = v, t => t.Accent),
            Component(id, "Highlight", x => x.Highlight, (x, v) => x.Highlight = v, t => HighlightFallback(t)),
        ];
        // Only these panels show focus bars (Priorities) or the Summary toggle (Discussions).
        if (id is ContentIds.Priorities or ContentIds.Discussions)
            fields.Add(Component(id, "Focus bar", x => x.Focus, (x, v) => x.Focus = v,
                t => Themes.ThemePalette.TryParse(_settings.FocusColor, out _) ? _settings.FocusColor : t.FocusItem));
        return fields;
    }

    /// <summary>What an empty component highlight falls back to: the app-wide highlight, else the theme's.</summary>
    private string? HighlightFallback(Themes.ThemePalette theme) =>
        Themes.ThemePalette.TryParse(_settings.HighlightColor, out _) ? _settings.HighlightColor : theme.Selection;

    // --- Terminal --------------------------------------------------------------------------------

    public IReadOnlyList<string> CursorChoices { get; } = Views.TerminalThemes.CursorNames;

    public string Cursor
    {
        get => Views.TerminalThemes.Cursor(_settings.TerminalCursor).ToString();
        set
        {
            if (value is null || value == Cursor) return;
            _settings.TerminalCursor = value;
            OnPropertyChanged();
            OnColorChanged();
        }
    }

    public int CornerRadius
    {
        get => _settings.TerminalCornerRadius;
        set
        {
            var next = Math.Clamp(value, 0, 30);
            if (next == _settings.TerminalCornerRadius) return;
            _settings.TerminalCornerRadius = next;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CornerRadiusText));
            OnColorChanged();
        }
    }

    public string CornerRadiusText => $"{_settings.TerminalCornerRadius} px";
    public ICommand CornerDownCommand { get; }
    public ICommand CornerUpCommand { get; }

    public int TerminalPadding
    {
        get => _settings.TerminalPadding;
        set
        {
            var next = Math.Clamp(value, 0, 30);
            if (next == _settings.TerminalPadding) return;
            _settings.TerminalPadding = next;
            OnPropertyChanged();
            OnPropertyChanged(nameof(PaddingText));
            OnColorChanged();
        }
    }

    public string PaddingText => $"{_settings.TerminalPadding} px";
    public ICommand PaddingDownCommand { get; }
    public ICommand PaddingUpCommand { get; }

    public IReadOnlyList<ColorField> TerminalFields { get; }
    public IReadOnlyList<ColorField> AnsiFields { get; }
    public ICommand ResetTerminalCommand { get; }

    // --- Components ------------------------------------------------------------------------------

    public IReadOnlyList<ComponentColorGroup> Components { get; }
    public ICommand ResetAllComponentsCommand { get; }

    // --- Internals -------------------------------------------------------------------------------

    private ThemePalette Theme() =>
        ThemeCatalog.Resolve(_settings.Theme, _settings.CustomThemes).FilledFrom(ThemeCatalog.TokyoNight);

    private ThemePalette TerminalTheme() =>
        string.IsNullOrWhiteSpace(_settings.TerminalColors)
            ? Theme()
            : ThemeCatalog.Resolve(_settings.TerminalColors, _settings.CustomThemes).FilledFrom(ThemeCatalog.TokyoNight);

    private ColorField Terminal(string label, Func<ThemePalette, string?> get, Action<ThemePalette, string?> set,
        Func<ThemePalette, string?> fallback) =>
        new(label, () => _settings.TerminalPalette is { } p ? get(p) : null,
            v => set(_settings.TerminalPalette ??= new ThemePalette { Name = "terminal" }, v),
            () => fallback(TerminalTheme()), OnColorChanged);

    private ColorField AnsiField(int i) =>
        new(AnsiNames[i],
            () => _settings.TerminalPalette?.Ansi is { } a && i < a.Count && a[i].Length > 0 ? a[i] : null,
            v =>
            {
                var p = _settings.TerminalPalette ??= new ThemePalette { Name = "terminal" };
                var a = p.Ansi ??= Enumerable.Repeat("", 16).ToList();
                while (a.Count < 16) a.Add("");
                a[i] = v ?? "";
            },
            () => TerminalTheme().Ansi![i], OnColorChanged);

    private ColorField Component(string id, string label, Func<ComponentColors, string?> get,
        Action<ComponentColors, string?> set, Func<ThemePalette, string?> fallback) =>
        new(label, () => _settings.ComponentColors.TryGetValue(id, out var c) ? get(c) : null,
            v =>
            {
                if (!_settings.ComponentColors.TryGetValue(id, out var c)) _settings.ComponentColors[id] = c = new ComponentColors();
                set(c, v);
                if (c.IsEmpty) _settings.ComponentColors.Remove(id);
            },
            () => fallback(Theme()), OnColorChanged);

    private void OnColorChanged()
    {
        Changed?.Invoke();
        // A different theme or terminal set changes the defaults shown under empty boxes.
        WindowBackground.RefreshFallback();
        Highlight.RefreshFallback();
        FocusColor.RefreshFallback();
        foreach (var f in TerminalFields.Concat(AnsiFields).Concat(Components.SelectMany(c => c.Fields))) f.RefreshFallback();
    }

    private void ResetTerminal()
    {
        _settings.TerminalPalette = null;
        foreach (var f in TerminalFields.Concat(AnsiFields)) f.Reload();
        OnColorChanged();
        Status?.Invoke("Terminal colors back to the theme's");
    }

    private void ResetComponent(string id)
    {
        if (!_settings.ComponentColors.Remove(id)) return;
        foreach (var f in Components.First(c => c.Id == id).Fields) f.Reload();
        OnColorChanged();
    }

    private void ResetAllComponents()
    {
        _settings.ComponentColors.Clear();
        foreach (var f in Components.SelectMany(c => c.Fields)) f.Reload();
        OnColorChanged();
    }

    private ProjectRow NewRow(string name, string path) => new(name, path, SyncProjects, row =>
    {
        Projects.Remove(row);
        SyncProjects();
    });

    private void SyncProjects()
    {
        _settings.TerminalProjects = Projects
            .Where(r => r.Name.Trim().Length > 0 || r.Path.Trim().Length > 0)
            .Select(r => new TerminalProject { Name = r.Name.Trim(), Path = r.Path.Trim().Trim('"') })
            .ToList();
        OnPropertyChanged(nameof(EffectiveDefault));
        Save();
        ProjectsChanged?.Invoke();
    }

    private void BrowseDefault()
    {
        var dialog = new OpenFolderDialog { Title = "Default working folder", InitialDirectory = _settings.ResolveWorkingDirectory() };
        if (dialog.ShowDialog() == true) DefaultWorkingDirectory = dialog.FolderName;
    }

    private void UpdatePreview()
    {
        _preview = _relocateFrom.Trim().Length == 0 || _relocateTo.Trim().Length == 0
            ? []
            : PathRelocation.Preview(_settings, _relocateFrom, _relocateTo);
        OnPropertyChanged(nameof(RelocationPreview));
        OnPropertyChanged(nameof(RelocationSummary));
        CommandManager.InvalidateRequerySuggested();
    }

    private void ApplyRelocation()
    {
        var changes = PathRelocation.Apply(_settings, _relocateFrom, _relocateTo);
        Save();

        Projects.Clear();
        foreach (var p in _settings.TerminalProjects) Projects.Add(NewRow(p.Name, p.Path));
        OnPropertyChanged(nameof(DefaultWorkingDirectory));
        OnPropertyChanged(nameof(DefaultExists));
        OnPropertyChanged(nameof(EffectiveDefault));
        ProjectsChanged?.Invoke();
        UpdatePreview();
        Status?.Invoke($"Moved {changes.Count} saved path(s) to {_relocateTo.Trim()}. Restart to reopen tabs and buttons there.");
    }

    private void Save() => SettingsStore.Save(_settings);
}
