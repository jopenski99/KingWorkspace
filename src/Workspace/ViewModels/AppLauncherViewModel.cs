using System.Windows.Input;
using Microsoft.Win32;
using Workspace.Infrastructure;
using Workspace.Settings;

namespace Workspace.ViewModels;

/// <summary>What a panel tab hosts.</summary>
public enum TabKind
{
    /// <summary>Console program (Claude Code, cmd) in the Windows Terminal control.</summary>
    Terminal,
    /// <summary>Embedded Explorer file view.</summary>
    Explorer,
    /// <summary>An external app's window adopted into the tab (CCTV Viewer).</summary>
    App,
}

/// <summary>A request to open an app as a panel tab. Single-instance apps are focused (or moved) instead of duplicated.</summary>
public sealed record AppTabRequest(TabKind Kind, string Name, string CommandLine, string? WorkingDirectory, bool SingleInstance);

/// <summary>
/// terminal.open / dock.launch: turns "start Claude Code here" and dock clicks into app-tab requests.
/// The window places them: as a tab in the main stage's panel by default, from where they can be dragged anywhere.
/// </summary>
public sealed class AppLauncherViewModel
{
    private readonly AppSettings _settings;
    private readonly string _claude;
    private readonly Action<string> _status;

    public AppLauncherViewModel(AppSettings settings, Action<string> status)
    {
        _settings = settings;
        _claude = string.IsNullOrWhiteSpace(settings.ClaudeCommand) ? "claude" : settings.ClaudeCommand;
        _status = status;
        Refresh();
        OpenCommand = new RelayCommand(p => { if (p is TerminalProject t) OpenClaude(t.Name, t.Path); });
        OpenFolderCommand = new RelayCommand(OpenFolder);
    }

    /// <summary>Quick-launch folders for Claude Code on the start page.</summary>
    public System.Collections.ObjectModel.ObservableCollection<TerminalProject> Launchers { get; } = new();

    /// <summary>Re-reads the quick-launch folders after they are edited in Settings.</summary>
    public void Refresh()
    {
        Launchers.Clear();
        foreach (var p in _settings.TerminalProjects.Where(p => p.Name.Length > 0 && p.Path.Length > 0))
            Launchers.Add(new TerminalProject { Name = p.Name, Path = p.Path });
    }
    public ICommand OpenCommand { get; }
    public ICommand OpenFolderCommand { get; }

    public event Action<AppTabRequest>? Requested;

    public void OpenClaude(string name, string path) => OpenTerminal(name, path, _claude);

    public void OpenTerminal(string name, string path, string commandLine)
    {
        if (!Directory.Exists(path))
        {
            _status($"Folder not found: {path}");
            return;
        }
        Requested?.Invoke(new AppTabRequest(TabKind.Terminal, name, commandLine, path, SingleInstance: false));
    }

    public void Request(AppTabRequest request) => Requested?.Invoke(request);

    /// <summary>The tab request for an embeddable dock/bar app, or null (with a status message) if it can't open in a panel.</summary>
    public AppTabRequest? RequestFor(AppSlotViewModel slot)
    {
        switch (slot.Embed)
        {
            case "terminal":
                var dir = Directory.Exists(slot.WorkingDirectory)
                    ? slot.WorkingDirectory!
                    : _settings.ResolveWorkingDirectory();
                return new AppTabRequest(TabKind.Terminal, $"{slot.Abbr} · {Path.GetFileName(dir.TrimEnd('\\'))}", slot.Target, dir, false);
            case "explorer":
                return new AppTabRequest(TabKind.Explorer, "Explorer", "explorer", slot.WorkingDirectory, true);
            case "window":
                if (File.Exists(slot.Target))
                    return new AppTabRequest(TabKind.App, slot.Name, slot.Target, Path.GetDirectoryName(slot.Target), true);
                _status($"{slot.Name}: exe not found at {slot.Target}");
                return null;
            default:
                _status($"{slot.Name} can't run inside a panel");
                return null;
        }
    }

    private void OpenFolder()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Start Claude Code in folder",
            InitialDirectory = _settings.ResolveWorkingDirectory(),
        };
        if (dialog.ShowDialog() == true) OpenClaude(Path.GetFileName(dialog.FolderName.TrimEnd('\\')), dialog.FolderName);
    }
}
