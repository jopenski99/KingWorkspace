using System.Windows.Input;
using System.Windows.Media;
using Workspace.Infrastructure;
using Workspace.Settings;
using Workspace.Themes;

namespace Workspace.ViewModels;

/// <summary>One theme in the picker, with a few swatches to recognise it by.</summary>
public sealed record ThemeChoice(string Name, IReadOnlyList<Brush> Swatches)
{
    public override string ToString() => Name; // screen readers and UI Automation read the theme name
}

/// <summary>
/// theme.pick: the Appearance popup. Every change is written to settings and applied at once (the window repaints
/// and restyles running terminals through <see cref="Changed"/>).
/// </summary>
/// <summary>One day chip in the briefing-days picker. Toggling it edits settings.briefingDays in place.</summary>
public sealed class BriefingDayChoice(DayOfWeek day, List<DayOfWeek> days) : ObservableObject
{
    public DayOfWeek Day { get; } = day;
    public string Label { get; } = day.ToString()[..3];

    public bool IsSelected
    {
        get => days.Contains(Day);
        set
        {
            if (value == IsSelected) return;
            if (value) days.Add(Day); else days.Remove(Day);
            days.Sort((a, b) => ((int)a + 6) % 7 - ((int)b + 6) % 7); // Monday first, as shown
            OnPropertyChanged();
        }
    }

    public override string ToString() => Day.ToString(); // screen readers read the full day name
}

public sealed class AppearanceViewModel : ObservableObject
{
    public const string SameAsTheme = "Same as theme";
    private static readonly string[] MonoCandidates =
        ["Cascadia Mono", "Cascadia Code", "JetBrains Mono", "Fira Code", "Consolas", "Hack", "Source Code Pro", "Lucida Console"];

    private readonly AppSettings _settings;

    public AppearanceViewModel(AppSettings settings)
    {
        _settings = settings;
        var installed = Fonts.SystemFontFamilies.Select(f => f.Source).ToHashSet(StringComparer.OrdinalIgnoreCase);
        FontChoices = MonoCandidates.Where(installed.Contains)
            .Append(settings.TerminalFontFamily)
            .Where(f => !string.IsNullOrWhiteSpace(f))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        SmallerCommand = new RelayCommand(() => FontSize -= 1);
        LargerCommand = new RelayCommand(() => FontSize += 1);
        OpenSettingsCommand = new RelayCommand(() => OpenSettingsRequested?.Invoke());
        MoreSettingsCommand = new RelayCommand(() => MoreSettingsRequested?.Invoke());
        settings.BriefingDays ??= [];
        BriefingDays = Enumerable.Range(0, 7).Select(i => (DayOfWeek)((i + 1) % 7)) // Monday … Sunday
            .Select(d => new BriefingDayChoice(d, settings.BriefingDays)).ToList();
        Reload();
    }

    public event Action? Changed;
    public event Action? OpenSettingsRequested;
    public event Action? MoreSettingsRequested;

    public IReadOnlyList<ThemeChoice> Themes { get; private set; } = [];
    public IReadOnlyList<string> TerminalColorChoices { get; private set; } = [];

    /// <summary>Installed monospace fonts worth offering (plus whatever settings.json names).</summary>
    public IReadOnlyList<string> FontChoices { get; }

    /// <summary>Days the assistant briefs you on yesterday when the workspace opens.</summary>
    public IReadOnlyList<BriefingDayChoice> BriefingDays { get; }

    public ICommand SmallerCommand { get; }
    public ICommand LargerCommand { get; }
    public ICommand OpenSettingsCommand { get; }
    public ICommand MoreSettingsCommand { get; }

    public string SettingsPath => SettingsStore.FilePath;

    /// <summary>Re-reads themes (custom ones may have been added to settings.json by hand).</summary>
    public void Reload()
    {
        var all = ThemeCatalog.All(_settings.CustomThemes);
        Themes = all.Select(t => new ThemeChoice(t.Name, new[] { t.Panel, t.Accent, t.FocusItem, t.Done, t.Danger }
            .Select(c => (Brush)Frozen(ThemeManager.ToColor(c))).ToList())).ToList();
        TerminalColorChoices = all.Select(t => t.Name).Prepend(SameAsTheme).ToList();
        OnPropertyChanged(nameof(Themes));
        OnPropertyChanged(nameof(TerminalColorChoices));
        OnPropertyChanged(nameof(SelectedTheme));
        OnPropertyChanged(nameof(TerminalColors));
        OnPropertyChanged(nameof(FontFamily));
        OnPropertyChanged(nameof(FontSize));
    }

    public ThemeChoice? SelectedTheme
    {
        get => Themes.FirstOrDefault(t => Same(t.Name, ThemeCatalog.Resolve(_settings.Theme, _settings.CustomThemes).Name));
        set
        {
            if (value is null || Same(value.Name, _settings.Theme)) return;
            _settings.Theme = value.Name;
            OnPropertyChanged();
            Changed?.Invoke();
        }
    }

    public string TerminalColors
    {
        get => string.IsNullOrWhiteSpace(_settings.TerminalColors) ? SameAsTheme : _settings.TerminalColors;
        set
        {
            var next = value is null || value == SameAsTheme ? null : value;
            if (Same(next ?? "", _settings.TerminalColors ?? "")) return;
            _settings.TerminalColors = next;
            OnPropertyChanged();
            Changed?.Invoke();
        }
    }

    public string FontFamily
    {
        get => _settings.TerminalFontFamily;
        set
        {
            if (string.IsNullOrWhiteSpace(value) || Same(value, _settings.TerminalFontFamily)) return;
            _settings.TerminalFontFamily = value;
            OnPropertyChanged();
            Changed?.Invoke();
        }
    }

    public double FontSize
    {
        get => _settings.TerminalFontSize;
        set
        {
            var next = Math.Clamp(Math.Round(value), 8, 24);
            if (next == _settings.TerminalFontSize) return;
            _settings.TerminalFontSize = next;
            OnPropertyChanged();
            Changed?.Invoke();
        }
    }

    private static SolidColorBrush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private static bool Same(string a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
