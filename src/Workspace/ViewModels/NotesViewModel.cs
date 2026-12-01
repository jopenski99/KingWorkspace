using System.Collections.ObjectModel;
using System.Windows.Input;
using Workspace.Infrastructure;
using Workspace.Vault;

namespace Workspace.ViewModels;

/// <summary>
/// Discussion notes: one folder per project/initiative, one file per session.
/// Lists file names only and pages in more on scroll (lazy loading).
/// </summary>
public sealed class NotesViewModel : ObservableObject
{
    private const int PageSize = 15;

    private readonly SessionStore _store;
    private readonly Action<string> _status;
    private readonly Action<SessionInfo> _open;
    public const string SummaryHeading = "## Summary";

    private readonly Func<string, Func<string, string>, bool> _applyToOpenEditor;
    private readonly Action<string> _closeNotesUnder;
    private bool _isSummaryMode;
    private string? _preferredProject;
    private ProjectInfo? _selectedProject;
    private SessionInfo? _selectedSession;
    private string _newSessionTitle = "";
    private string _captureText = "";
    private string _newProjectName = "";
    private bool _isAddingProject;
    private bool _hasMore;

    public NotesViewModel(SessionStore store, string? preferredProject, Action<string> status,
        Action<SessionInfo> open, Func<string, Func<string, string>, bool> applyToOpenEditor, Action<string> closeNotesUnder)
    {
        _closeNotesUnder = closeNotesUnder;
        _store = store;
        _preferredProject = preferredProject;
        _status = status;
        _open = open;
        _applyToOpenEditor = applyToOpenEditor;
        OpenSessionCommand = new RelayCommand(p => { if (p is SessionInfo s) _open(s); });
    }

    public string ProjectsRoot => _store.ProjectsRoot;
    public ObservableCollection<ProjectInfo> Projects { get; } = new();
    public ObservableCollection<SessionInfo> Sessions { get; } = new();
    public ICommand OpenSessionCommand { get; }

    public ProjectInfo? SelectedProject
    {
        get => _selectedProject;
        set
        {
            if (!Set(ref _selectedProject, value)) return;
            if (value is not null) _preferredProject = value.Name;
            LoadSessions(reset: true);
            OnPropertyChanged(nameof(CaptureTarget));
        }
    }

    public SessionInfo? SelectedSession
    {
        get => _selectedSession;
        set
        {
            if (Set(ref _selectedSession, value)) OnPropertyChanged(nameof(CaptureTarget));
        }
    }

    /// <summary>Notes mode appends bullets at the end; Summary mode adds free text under "## Summary" near the top.</summary>
    public bool IsSummaryMode
    {
        get => _isSummaryMode;
        set
        {
            if (Set(ref _isSummaryMode, value)) OnPropertyChanged(nameof(CaptureTarget));
        }
    }

    public string CaptureTarget
    {
        get
        {
            var mode = IsSummaryMode ? "Summary" : "Notes";
            if (SelectedSession is { } s) return $"{mode} → {s.Title}";
            return SelectedProject is null ? "Add a project with + to start" : $"{mode} → new session on first capture";
        }
    }

    public string NewSessionTitle { get => _newSessionTitle; set => Set(ref _newSessionTitle, value); }
    public string CaptureText { get => _captureText; set => Set(ref _captureText, value); }
    public string NewProjectName { get => _newProjectName; set => Set(ref _newProjectName, value); }
    public bool IsAddingProject { get => _isAddingProject; set => Set(ref _isAddingProject, value); }
    public bool HasMore { get => _hasMore; private set => Set(ref _hasMore, value); }

    /// <summary>Re-reads projects and the loaded sessions, keeping the current selection where possible.</summary>
    public void Refresh()
    {
        var keepProject = SelectedProject?.Name ?? _preferredProject;
        var keepSession = SelectedSession?.FilePath;
        var take = Math.Max(PageSize, Sessions.Count);

        IReadOnlyList<ProjectInfo> projects;
        try
        {
            projects = _store.ListProjects();
        }
        catch (IOException ex)
        {
            _status($"Could not list projects: {ex.Message}");
            return;
        }

        Projects.Clear();
        foreach (var p in projects) Projects.Add(p);

        _selectedProject = Projects.FirstOrDefault(p => string.Equals(p.Name, keepProject, StringComparison.OrdinalIgnoreCase))
                           ?? Projects.FirstOrDefault();
        OnPropertyChanged(nameof(SelectedProject));
        LoadSessions(reset: true, take, keepSession);
        OnPropertyChanged(nameof(CaptureTarget));
    }

    public void LoadMore()
    {
        if (HasMore) LoadSessions(reset: false);
    }

    public void AddProject()
    {
        var name = NewProjectName.Trim();
        IsAddingProject = false;
        NewProjectName = "";
        if (name.Length == 0) return;

        try
        {
            var project = _store.CreateProject(name);
            _preferredProject = project.Name;
            SelectedProject = null;
            Refresh();
            _status($"Project added: {project.Name}");
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            _status($"Could not add project: {ex.Message}");
        }
    }

    public void CreateSession()
    {
        if (SelectedProject is null)
        {
            _status("Pick or add a project first");
            return;
        }

        var title = NewSessionTitle.Trim();
        var session = TryCreateSession(title.Length == 0 ? SessionNaming.DefaultTitle : title);
        if (session is null) return;
        NewSessionTitle = "";
        _open(session);
    }

    public void Capture()
    {
        Func<string, string>? transform;
        if (IsSummaryMode)
        {
            var block = NoteText.NormalizeBlock(CaptureText);
            transform = block is null
                ? null
                : text => NoteText.InsertIntoSection(text, SummaryHeading, block, SessionNaming.NotesHeading);
        }
        else
        {
            var lines = NoteText.FormatCaptureLines(CaptureText);
            transform = lines.Count == 0 ? null : text => NoteText.AppendLines(text, lines);
        }

        if (transform is null) return;
        if (SelectedProject is null)
        {
            _status("Pick or add a project first");
            return;
        }

        var target = SelectedSession ?? TryCreateSession("Quick capture");
        if (target is null) return;

        try
        {
            if (!_applyToOpenEditor(target.FilePath, transform)) _store.Update(target.FilePath, transform);
            CaptureText = "";
        }
        catch (IOException ex)
        {
            _status($"Could not write note: {ex.Message}");
        }
    }

    public int CountSessions(ProjectInfo project) => _store.CountSessions(project);

    /// <summary>Recycle Bin delete; selection moves to the neighbouring session.</summary>
    public void DeleteSession(SessionInfo session)
    {
        var index = Sessions.IndexOf(session);
        var next = index >= 0 && index + 1 < Sessions.Count ? Sessions[index + 1]
                 : index > 0 ? Sessions[index - 1]
                 : null;
        try
        {
            _closeNotesUnder(session.FilePath);
            _store.DeleteSession(session);
            LoadSessions(reset: true, Math.Max(PageSize, Sessions.Count), next?.FilePath);
            _status($"Moved to Recycle Bin: {session.Title}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            _status($"Could not delete session: {ex.Message}");
        }
    }

    public void DeleteProject(ProjectInfo project)
    {
        try
        {
            _closeNotesUnder(project.Folder);
            _store.DeleteProject(project);
            if (string.Equals(_preferredProject, project.Name, StringComparison.OrdinalIgnoreCase)) _preferredProject = null;
            if (SelectedProject == project) SelectedProject = null;
            Refresh();
            _status($"Moved to Recycle Bin: project {project.Name}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException or InvalidOperationException)
        {
            _status($"Could not remove project: {ex.Message}");
        }
    }

    private SessionInfo? TryCreateSession(string title)
    {
        try
        {
            var session = _store.CreateSession(SelectedProject!, title, DateTime.Now);
            LoadSessions(reset: true, PageSize, session.FilePath);
            return session;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _status($"Could not create session: {ex.Message}");
            return null;
        }
    }

    private void LoadSessions(bool reset, int take = PageSize, string? keepPath = null)
    {
        if (reset) Sessions.Clear();
        if (SelectedProject is null)
        {
            HasMore = false;
            SelectedSession = null;
            return;
        }

        IReadOnlyList<SessionInfo> page;
        try
        {
            page = _store.ListSessions(SelectedProject, Sessions.Count, take + 1);
        }
        catch (IOException ex)
        {
            _status($"Could not list sessions: {ex.Message}");
            return;
        }

        HasMore = page.Count > take;
        foreach (var s in page.Take(take)) Sessions.Add(s);

        if (reset)
            SelectedSession = Sessions.FirstOrDefault(s => keepPath is not null && PathUtil.Same(s.FilePath, keepPath))
                              ?? Sessions.FirstOrDefault();
    }
}
