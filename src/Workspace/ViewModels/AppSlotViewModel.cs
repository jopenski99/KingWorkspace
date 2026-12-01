using System.ComponentModel;
using System.Diagnostics;
using System.Windows.Media;
using Workspace.Infrastructure;
using Workspace.Interop;
using Workspace.Settings;

namespace Workspace.ViewModels;

/// <summary>dock.launch / openExternal: a work-bar or dock button that starts an external app.</summary>
public sealed class AppSlotViewModel : ObservableObject
{
    private static readonly string[] ConsoleApps = ["cmd.exe", "powershell.exe", "pwsh.exe", "wt.exe"];

    private readonly AppSlotSettings _settings;
    private readonly string? _browser;

    public AppSlotViewModel(AppSlotSettings settings, string? browser = null, bool monochrome = false)
    {
        _settings = settings;
        _browser = browser;
        Abbr = settings.Abbr;
        Name = settings.Name.Length > 0 ? settings.Name : settings.Abbr;
        Target = settings.Target.Trim();

        var shellPath = string.IsNullOrWhiteSpace(settings.Icon) ? Target : settings.Icon;
        // Explicit "glyph:x" first, then the Windows icon for the target, then a built-in brand mark by name.
        Icon = BrandGlyphs.TryGet(settings.Icon?.StartsWith("glyph:", StringComparison.OrdinalIgnoreCase) == true ? settings.Icon : null)
               ?? (monochrome ? ShellIcons.TryGet(shellPath, BrandGlyphs.LogoColor) : ShellIcons.TryGet(shellPath))
               ?? BrandGlyphs.TryGet(Name);
    }

    public string Abbr { get; }
    public string Name { get; }
    public string Target { get; }
    public ImageSource? Icon { get; }
    public bool HasIcon => Icon is not null;

    /// <summary>"terminal", "explorer", "window", or null for a separate window.</summary>
    public string? Embed => string.IsNullOrWhiteSpace(_settings.Embed) ? null : _settings.Embed.Trim().ToLowerInvariant();

    public bool IsEmbedded => Embed is not null;

    /// <summary>Console apps, the embedded Explorer, or any slot that already has a folder can have one set.</summary>
    public bool CanSetDirectory =>
        _settings.WorkingDirectory is not null || Embed == "explorer"
        || ConsoleApps.Contains(Path.GetFileName(Target), StringComparer.OrdinalIgnoreCase);

    public string? WorkingDirectory
    {
        get => _settings.WorkingDirectory;
        set
        {
            if (_settings.WorkingDirectory == value) return;
            _settings.WorkingDirectory = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ToolTipText));
        }
    }

    public string ToolTipText => string.IsNullOrWhiteSpace(WorkingDirectory) ? Name : $"{Name}\n{WorkingDirectory}";

    /// <summary>Returns null on success, or a message for the status line.</summary>
    public string? Launch()
    {
        if (Target.Length == 0) return $"{Name}: no target yet. Set it in {SettingsStore.FilePath}";

        try
        {
            Process.Start(CreateStartInfo(Target, _browser, WorkingDirectory))?.Dispose();
            return null;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            return $"Could not start {Name}: {ex.Message}";
        }
    }

    internal static ProcessStartInfo CreateStartInfo(string target, string? browser = null, string? workingDirectory = null)
    {
        // Web shortcuts open in the configured browser (Brave) rather than the Windows default.
        var isWeb = target.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                    || target.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        if (isWeb && !string.IsNullOrWhiteSpace(browser) && File.Exists(browser))
        {
            var info = new ProcessStartInfo(browser) { UseShellExecute = false };
            info.ArgumentList.Add(target);
            return info;
        }

        // Start-menu apps (packaged or not) launch through Explorer's AppsFolder.
        if (target.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
            return new ProcessStartInfo("explorer.exe", $"\"{target}\"") { UseShellExecute = false };

        // Exes start in the slot's folder when set (cmd → project folder), otherwise in their own folder
        // so relative config files (e.g. CCTV Viewer's go2rtc.yaml) resolve.
        if (File.Exists(target))
        {
            var dir = !string.IsNullOrWhiteSpace(workingDirectory) && Directory.Exists(workingDirectory)
                ? workingDirectory
                : Path.GetDirectoryName(target)!;
            return new ProcessStartInfo(target) { UseShellExecute = true, WorkingDirectory = dir };
        }

        // URLs and protocol URIs (https://, ms-settings:) go to their registered handler.
        return new ProcessStartInfo(target) { UseShellExecute = true };
    }
}
