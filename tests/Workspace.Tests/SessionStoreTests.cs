using Workspace.Vault;

namespace Workspace.Tests;

public sealed class SessionStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ws-tests-" + Guid.NewGuid().ToString("N"));
    private readonly SessionStore _store;

    private readonly List<string> _recycled = new();

    // Fake recycler: records the call and deletes directly, so tests never touch the real Recycle Bin.
    public SessionStoreTests() => _store = new SessionStore(_root, (path, isDir) =>
    {
        _recycled.Add(path);
        if (isDir) Directory.Delete(path, recursive: true);
        else File.Delete(path);
    });

    [Fact]
    public void DeleteSession_recycles_file_and_removes_only_its_index_link()
    {
        var project = _store.CreateProject("Orion");
        var keep = _store.CreateSession(project, "Keep", new DateTime(2026, 11, 15, 9, 0, 0));
        var drop = _store.CreateSession(project, "Drop", new DateTime(2026, 11, 16, 9, 0, 0));
        var indexPath = Path.Combine(project.Folder, "Orion.md");
        File.AppendAllText(indexPath, $"Mentioned in prose: [[{drop.Stem}]] stays.\n");

        _store.DeleteSession(drop);

        Assert.Equal([drop.FilePath], _recycled);
        Assert.False(File.Exists(drop.FilePath));
        Assert.True(File.Exists(keep.FilePath));
        var index = File.ReadAllText(indexPath);
        Assert.Contains($"- [[{keep.Stem}]]", index);
        Assert.DoesNotContain($"- [[{drop.Stem}]]", index);
        Assert.Contains($"Mentioned in prose: [[{drop.Stem}]] stays.", index);
        Assert.Equal(["Keep"], _store.ListSessions(project, 0, 10).Select(s => s.Title));
    }

    [Fact]
    public void DeleteProject_recycles_whole_folder()
    {
        var orion = _store.CreateProject("Orion");
        _store.CreateProject("Enso Bonsai");
        _store.CreateSession(orion, "One", new DateTime(2026, 11, 16, 9, 0, 0));
        Assert.Equal(1, _store.CountSessions(orion));

        _store.DeleteProject(orion);

        Assert.Equal([orion.Folder], _recycled);
        Assert.Equal(["Enso Bonsai"], _store.ListProjects().Select(p => p.Name));
    }

    [Fact]
    public void DeleteProject_refuses_folders_outside_projects_root()
    {
        Directory.CreateDirectory(_root);
        Assert.Throws<InvalidOperationException>(() => _store.DeleteProject(new ProjectInfo("x", _root)));
        Assert.Empty(_recycled);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void CreateProject_makes_folder_and_index_note()
    {
        var project = _store.CreateProject("Enso Bonsai");

        Assert.Equal("Enso Bonsai", project.Name);
        Assert.True(Directory.Exists(Path.Combine(project.Folder, "Sessions")));
        Assert.Contains("# Enso Bonsai", File.ReadAllText(Path.Combine(project.Folder, "Enso Bonsai.md")));
        Assert.Equal(["Enso Bonsai"], _store.ListProjects().Select(p => p.Name));
    }

    [Fact]
    public void CreateSession_writes_frontmatter_and_links_from_index()
    {
        var project = _store.CreateProject("Orion");
        var session = _store.CreateSession(project, "Auth: review #2", new DateTime(2026, 11, 16, 14, 30, 0));

        Assert.Equal("2026-11-16 1430 Auth review 2", session.Stem);
        Assert.Equal("Auth review 2", session.Title);
        Assert.Equal(new DateTime(2026, 11, 16, 14, 30, 0), session.Start);

        var body = File.ReadAllText(session.FilePath);
        Assert.Contains("project: \"[[Orion]]\"", body);
        Assert.Contains("date: 2026-11-16", body);
        Assert.DoesNotContain("\r", body);

        var index = File.ReadAllText(Path.Combine(project.Folder, "Orion.md"));
        Assert.EndsWith("## Sessions\n- [[2026-11-16 1430 Auth review 2]]\n", index);
    }

    [Fact]
    public void Same_minute_same_title_gets_a_suffix()
    {
        var project = _store.CreateProject("Orion");
        var at = new DateTime(2026, 11, 16, 9, 0, 0);

        var a = _store.CreateSession(project, "Standup", at);
        var b = _store.CreateSession(project, "Standup", at);

        Assert.NotEqual(a.FilePath, b.FilePath);
        Assert.Equal("2026-11-16 0900 Standup 2", b.Stem);
    }

    [Fact]
    public void ListSessions_is_newest_first_and_pages()
    {
        var project = _store.CreateProject("Orion");
        for (var day = 1; day <= 5; day++) _store.CreateSession(project, $"Day {day}", new DateTime(2026, 11, day, 10, 0, 0));

        var first = _store.ListSessions(project, 0, 2).Select(s => s.Title).ToList();
        var rest = _store.ListSessions(project, 2, 10).Select(s => s.Title).ToList();

        Assert.Equal(["Day 5", "Day 4"], first);
        Assert.Equal(["Day 3", "Day 2", "Day 1"], rest);
    }

    [Fact]
    public void AppendLine_adds_missing_newline_first()
    {
        var path = Path.Combine(_root, "note.md");
        Directory.CreateDirectory(_root);
        File.WriteAllText(path, "# Title");

        _store.AppendLine(path, "- one");
        _store.AppendLine(path, "- two");

        Assert.Equal("# Title\n- one\n- two\n", File.ReadAllText(path));
    }

    [Fact]
    public void ResolveLink_finds_session_by_stem()
    {
        var project = _store.CreateProject("Orion");
        var session = _store.CreateSession(project, "Planning", new DateTime(2026, 11, 16, 8, 0, 0));

        Assert.Equal(session.FilePath, _store.ResolveLink(session.Stem));
        Assert.Null(_store.ResolveLink("does not exist"));
        Assert.Null(_store.ResolveLink("*"));
    }

    [Theory]
    [InlineData("a/b:c", "a b c")]
    [InlineData("  [x] | y  ", "x y")]
    [InlineData("...", "")]
    public void Sanitize_removes_unsafe_characters(string input, string expected) =>
        Assert.Equal(expected, SessionNaming.Sanitize(input));
}
