using System.Text;

namespace Workspace.Vault;

public sealed record ProjectInfo(string Name, string Folder);

public sealed record SessionInfo(string Project, string FilePath, DateTime? Start, string Title)
{
    public string Stem => Path.GetFileNameWithoutExtension(FilePath);
    public string WhenText => Start?.ToString("ddd d MMM · HH:mm") ?? "";
}

/// <summary>
/// Vault layout:
/// <code>
/// Workspace/Projects/{Project}/{Project}.md            project index, links every session
/// Workspace/Projects/{Project}/Sessions/{stem}.md      one discussion session
/// </code>
/// </summary>
public sealed class SessionStore
{
    private const string SessionsFolder = "Sessions";

    private readonly Action<string, bool> _recycle;

    /// <param name="recycle">Removes a path (file, or directory when the flag is true). Defaults to the Windows Recycle Bin.</param>
    public SessionStore(string workspaceRoot, Action<string, bool>? recycle = null)
    {
        WorkspaceRoot = workspaceRoot;
        ProjectsRoot = Path.Combine(workspaceRoot, "Projects");
        _recycle = recycle ?? RecycleBin.Send;
    }

    /// <summary>Sends the session file to the Recycle Bin and removes its link line from the project index.</summary>
    public void DeleteSession(SessionInfo session)
    {
        var projectFolder = Path.GetDirectoryName(Path.GetDirectoryName(session.FilePath))!;
        var index = Path.Combine(projectFolder, Path.GetFileName(projectFolder) + ".md");

        if (File.Exists(session.FilePath)) _recycle(session.FilePath, false);
        if (File.Exists(index))
        {
            var text = VaultFiles.Read(index);
            var updated = NoteText.RemoveLinkLines(text, session.Stem);
            if (updated != text) VaultFiles.Write(index, updated);
        }
    }

    /// <summary>Sends the whole project folder (index + sessions) to the Recycle Bin.</summary>
    public void DeleteProject(ProjectInfo project)
    {
        if (!Infrastructure.PathUtil.IsUnder(project.Folder, ProjectsRoot))
            throw new InvalidOperationException($"Refusing to delete a folder outside {ProjectsRoot}: {project.Folder}");
        if (Directory.Exists(project.Folder)) _recycle(project.Folder, true);
    }

    public int CountSessions(ProjectInfo project)
    {
        var dir = Path.Combine(project.Folder, SessionsFolder);
        return Directory.Exists(dir) ? Directory.EnumerateFiles(dir, "*.md").Count() : 0;
    }

    public string WorkspaceRoot { get; }
    public string ProjectsRoot { get; }

    public IReadOnlyList<ProjectInfo> ListProjects()
    {
        if (!Directory.Exists(ProjectsRoot)) return [];
        return Directory.EnumerateDirectories(ProjectsRoot)
            .Select(d => new ProjectInfo(Path.GetFileName(d), d))
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public ProjectInfo CreateProject(string name)
    {
        var clean = SessionNaming.Sanitize(name);
        if (clean.Length == 0) throw new ArgumentException("Project name is empty after removing unsupported characters.");

        var project = new ProjectInfo(clean, Path.Combine(ProjectsRoot, clean));
        Directory.CreateDirectory(Path.Combine(project.Folder, SessionsFolder));
        var index = IndexPath(project);
        if (!File.Exists(index)) VaultFiles.Write(index, SessionNaming.ProjectTemplate(clean));
        return project;
    }

    /// <summary>Newest first. Reads file names only, never file contents.</summary>
    public IReadOnlyList<SessionInfo> ListSessions(ProjectInfo project, int skip, int take)
    {
        var dir = Path.Combine(project.Folder, SessionsFolder);
        if (!Directory.Exists(dir)) return [];
        return Directory.EnumerateFiles(dir, "*.md")
            .OrderByDescending(Path.GetFileNameWithoutExtension, StringComparer.Ordinal)
            .Skip(skip)
            .Take(take)
            .Select(path => Describe(project, path))
            .ToList();
    }

    public SessionInfo CreateSession(ProjectInfo project, string title, DateTime start)
    {
        var dir = Path.Combine(project.Folder, SessionsFolder);
        Directory.CreateDirectory(dir);

        var stem = SessionNaming.FileStem(start, title);
        var path = Path.Combine(dir, stem + ".md");
        for (var n = 2; File.Exists(path); n++) path = Path.Combine(dir, $"{stem} {n}.md");

        var session = Describe(project, path);
        VaultFiles.Write(path, SessionNaming.SessionTemplate(project.Name, start, session.Title));
        AppendLine(IndexPath(project), $"- [[{session.Stem}]]", SessionNaming.ProjectTemplate(project.Name));
        return session;
    }

    /// <summary>Read, transform, write back atomically.</summary>
    public void Update(string path, Func<string, string> transform)
    {
        var existing = File.Exists(path) ? VaultFiles.Read(path) : "";
        VaultFiles.Write(path, transform(existing));
    }

    public void AppendLine(string path, string line, string? templateIfMissing = null)
    {
        var existing = File.Exists(path) ? VaultFiles.Read(path) : templateIfMissing ?? "";
        var sb = new StringBuilder(existing);
        if (sb.Length > 0 && sb[^1] != '\n') sb.Append('\n');
        sb.Append(line).Append('\n');
        VaultFiles.Write(path, sb.ToString());
    }

    /// <summary>Finds the note an Obsidian wikilink points to, searching only the Workspace folder.</summary>
    public string? ResolveLink(string target)
    {
        var name = target.Split('#')[0].Trim();
        if (name.Length == 0 || name.IndexOfAny(['*', '?']) >= 0 || !Directory.Exists(WorkspaceRoot)) return null;
        return Directory.EnumerateFiles(WorkspaceRoot, Path.GetFileName(name) + ".md", SearchOption.AllDirectories)
            .FirstOrDefault();
    }

    private static string IndexPath(ProjectInfo project) => Path.Combine(project.Folder, project.Name + ".md");

    private static SessionInfo Describe(ProjectInfo project, string path)
    {
        var (start, title) = SessionNaming.ParseStem(Path.GetFileNameWithoutExtension(path));
        return new SessionInfo(project.Name, path, start, title);
    }
}
