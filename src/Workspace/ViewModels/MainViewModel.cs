using System.Windows.Input;
using System.Windows.Threading;
using Workspace.Infrastructure;
using Workspace.Settings;
using Workspace.Vault;

namespace Workspace.ViewModels;

public sealed record Shortcut(string Keys, string Description);

public sealed class HomeStageViewModel
{
    public HomeStageViewModel(string workspaceRoot) => WorkspaceRoot = workspaceRoot;

    public string WorkspaceRoot { get; }

    public IReadOnlyList<Shortcut> Shortcuts { get; } =
    [
        new("Ctrl+1", "Add a priority (Enter = task, Ctrl+Enter = focus item)"),
        new("Space / Del", "Toggle task done / archive selected priority"),
        new("Alt+↑ / Alt+↓", "Reorder selected priority"),
        new("Ctrl+2", "Quick capture (Shift+Enter = new line)"),
        new("Ctrl+M", "In capture: switch Notes / Summary"),
        new("Ctrl+3", "Open / focus the assistant (Claude Code in the vault)"),
        new("Ctrl+N", "New discussion session"),
        new("Ctrl+T", "In a note: caret line → priority task"),
        new("Ctrl+`", "Bring the latest app tab forward"),
        new("Drag a tab", "Top bar of a panel = add as tab · body = split in half"),
        new("Esc", "Close the note"),
    ];
}

public sealed class MainViewModel : ObservableObject
{
    private readonly SessionStore _sessions;
    private readonly DispatcherTimer _clock;
    private readonly DispatcherTimer _statusTimer;
    private readonly VaultWatcher? _watcher;
    private object _stage;
    private string _timeText = "";
    private string _dateText = "";
    private string _statusText = "";

    public MainViewModel(AppSettings settings, Dispatcher dispatcher)
    {
        WorkspaceRoot = Path.Combine(settings.VaultPath, settings.WorkspaceFolder);
        var vaultFound = Directory.Exists(settings.VaultPath);
        if (vaultFound) Directory.CreateDirectory(WorkspaceRoot);

        _sessions = new SessionStore(WorkspaceRoot);
        Priorities = new PrioritiesViewModel(new PrioritiesStore(WorkspaceRoot), ShowStatus, OpenLink);
        Notes = new NotesViewModel(_sessions, settings.LastProject, ShowStatus, OpenSession, TryApplyToOpenEditor, CloseNotesUnder);
        Home = new HomeStageViewModel(WorkspaceRoot);
        Launcher = new AppLauncherViewModel(settings, ShowStatus);
        NowPlaying = new NowPlayingViewModel(dispatcher);
        SystemMeter = new SystemMeterViewModel();
        _stage = Home;
        _ = AttachMediaAsync();

        GoHomeCommand = new RelayCommand(GoHome);
        WorkApps = settings.WorkApps.Select(s => new AppSlotViewModel(s, settings.WebBrowser, settings.MonochromeIcons)).ToList();
        DockApps = settings.DockApps.Select(s => new AppSlotViewModel(s, settings.WebBrowser, settings.MonochromeIcons)).ToList();
        AppCommand = new RelayCommand(p => { if (p is AppSlotViewModel a) OpenSlot(a); });
        OpenExternalCommand = new RelayCommand(p =>
        {
            if (p is AppSlotViewModel a && a.Launch() is { } error) ShowStatus(error);
        });

        _statusTimer = new DispatcherTimer(TimeSpan.FromSeconds(5), DispatcherPriority.Background,
            (_, _) => { StatusText = ""; _statusTimer!.Stop(); }, dispatcher) { IsEnabled = false };
        _clock = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => Tick(), dispatcher);
        Tick();

        if (vaultFound)
        {
            Priorities.Reload();
            Notes.Refresh();
            _watcher = new VaultWatcher(WorkspaceRoot, dispatcher);
            _watcher.Changed += OnVaultChanged;
        }
        else
        {
            StatusText = $"Vault not found: {settings.VaultPath}. Set vaultPath in {SettingsStore.FilePath}";
        }
    }

    public string WorkspaceRoot { get; }
    public PrioritiesViewModel Priorities { get; }
    public NotesViewModel Notes { get; }
    public HomeStageViewModel Home { get; }
    /// <summary>Opens Claude Code and dock apps as panel tabs (placed by the window).</summary>
    public AppLauncherViewModel Launcher { get; }
    public ICommand GoHomeCommand { get; }

    /// <summary>Header player fed by Windows' media controls (Spotify, browsers, …).</summary>
    public NowPlayingViewModel NowPlaying { get; }

    /// <summary>Header CPU / RAM meter, refreshed every 2 seconds by the clock.</summary>
    public SystemMeterViewModel SystemMeter { get; }
    /// <summary>Dock/bar click: opens inside the main stage when the slot is embeddable, otherwise a separate window.</summary>
    public ICommand AppCommand { get; }

    /// <summary>Right-click → Open in separate window.</summary>
    public ICommand OpenExternalCommand { get; }

    /// <summary>Top-right work bar (Teams, GitHub, Jira, Confluence, Outlook). Configured in settings.json.</summary>
    public IReadOnlyList<AppSlotViewModel> WorkApps { get; }

    /// <summary>Bottom dock (CCTV Viewer, Task Manager, Explorer, Brave, Settings, Claude). Configured in settings.json.</summary>
    public IReadOnlyList<AppSlotViewModel> DockApps { get; }

    public object Stage
    {
        get => _stage;
        private set => Set(ref _stage, value);
    }

    public string TimeText { get => _timeText; private set => Set(ref _timeText, value); }
    public string DateText { get => _dateText; private set => Set(ref _dateText, value); }
    public string StatusText { get => _statusText; private set => Set(ref _statusText, value); }

    public void ShowStatus(string message)
    {
        StatusText = message;
        _statusTimer.Stop();
        _statusTimer.Start();
    }

    public void Shutdown()
    {
        (Stage as NoteEditorViewModel)?.SaveNow();
        _watcher?.Dispose();
        _clock.Stop();
        NowPlaying.Dispose();
    }

    private async Task AttachMediaAsync()
    {
        if (await Interop.MediaSessions.TryCreateAsync() is { } sessions) NowPlaying.Attach(sessions);
    }

    /// <summary>Closing a note returns to the start page.</summary>
    private void GoHome()
    {
        (Stage as NoteEditorViewModel)?.SaveNow();
        Stage = Home;
    }

    /// <summary>Dock/bar click: embeddable apps open as a panel tab, others in their own window.</summary>
    private void OpenSlot(AppSlotViewModel slot)
    {
        if (slot.IsEmbedded)
        {
            if (Launcher.RequestFor(slot) is { } request) Launcher.Request(request);
            return;
        }
        if (slot.Launch() is { } error) ShowStatus(error);
    }

    private void OpenSession(SessionInfo s) => OpenNote(s.FilePath, s.Title, $"{s.Project} · {s.WhenText}");

    private void OpenLink(string target)
    {
        var path = _sessions.ResolveLink(target);
        if (path is null)
        {
            ShowStatus($"Note not found in Workspace: {target}");
            return;
        }
        OpenNote(path, Path.GetFileNameWithoutExtension(path), Path.GetRelativePath(WorkspaceRoot, path));
    }

    /// <summary>Raised when a note opens, so the window can bring the main stage tab forward if an app tab covers it.</summary>
    public event Action? StageRequested;

    /// <summary>
    /// assistant.ask: a message for the assistant Claude Code tab (vault Workspace folder), or null to just open or
    /// focus it. The window owns the tab: it types into the running session, or starts one with this as its first message.
    /// </summary>
    public event Action<string?>? AssistantRequested;

    public ICommand OpenAssistantCommand => _openAssistant ??= new RelayCommand(() => AskAssistant(null));
    private ICommand? _openAssistant;

    public void AskAssistant(string? prompt)
    {
        if (!Directory.Exists(WorkspaceRoot))
        {
            ShowStatus($"Vault folder not found: {WorkspaceRoot}");
            return;
        }
        AssistantRequested?.Invoke(prompt);
    }

    private void OpenNote(string path, string title, string subtitle)
    {
        if (Stage is NoteEditorViewModel current && !PathUtil.Same(current.FilePath, path)) current.SaveNow();
        if (Stage is not NoteEditorViewModel same || !PathUtil.Same(same.FilePath, path))
            Stage = new NoteEditorViewModel(path, title, subtitle, Priorities, ShowStatus,
                Path.GetRelativePath(WorkspaceRoot, path), AskAssistant);
        StageRequested?.Invoke();
    }

    /// <summary>Closes the editor without saving if it shows <paramref name="path"/> or a file inside that folder.</summary>
    private void CloseNotesUnder(string path)
    {
        if (Stage is not NoteEditorViewModel editor) return;
        if (!PathUtil.Same(editor.FilePath, path) && !PathUtil.IsUnder(editor.FilePath, path)) return;
        editor.Discard();
        Stage = Home;
    }

    private bool TryApplyToOpenEditor(string path, Func<string, string> transform)
    {
        if (Stage is not NoteEditorViewModel editor || !PathUtil.Same(editor.FilePath, path)) return false;
        editor.Apply(transform);
        return true;
    }

    private void OnVaultChanged(IReadOnlyCollection<string> paths)
    {
        if (paths.Any(p => PathUtil.Same(p, Priorities.FilePath))) Priorities.Reload();
        if (paths.Any(p => PathUtil.IsUnder(p, Notes.ProjectsRoot))) Notes.Refresh();
        if (Stage is NoteEditorViewModel editor && paths.Any(p => PathUtil.Same(p, editor.FilePath))) editor.OnExternalChange();
    }

    private void Tick()
    {
        var now = DateTime.Now;
        TimeText = now.ToString("HH:mm");
        DateText = now.ToString("dddd d MMMM yyyy");
        if (now.Second % 2 == 0) SystemMeter.Update();
    }
}
