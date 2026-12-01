namespace Workspace.Settings;

/// <summary>One saved path that a relocation changes.</summary>
public sealed record PathChange(string Where, string From, string To);

/// <summary>
/// settings.relocate: moves every saved path under one folder to another (e.g. D:\dev\… → F:\Dev\… after copying the
/// dev files to another drive): the default working folder, quick-launch projects, app panels (working folder and
/// command line) and top-bar / dock buttons (target, icon, working folder). The vault path is left alone; it has its
/// own setting.
/// </summary>
public static class PathRelocation
{
    /// <summary>The changes relocating <paramref name="from"/> to <paramref name="to"/> would make. Nothing is changed.</summary>
    public static IReadOnlyList<PathChange> Preview(AppSettings settings, string from, string to) => Run(settings, from, to, apply: false);

    /// <summary>Relocates and returns what changed.</summary>
    public static IReadOnlyList<PathChange> Apply(AppSettings settings, string from, string to) => Run(settings, from, to, apply: true);

    /// <summary>
    /// The same folder as <paramref name="to"/> on another drive (D:\dev\x for F:\Dev\x) when saved paths still use
    /// it: what you most likely copied from. Null when there is none.
    /// </summary>
    public static string? SuggestFrom(AppSettings settings, string? to)
    {
        var target = Normalize(to);
        if (target.Length < 3 || target[1] != ':') return null;
        return Enumerable.Range('A', 26).Select(c => $"{(char)c}{target[1..]}")
            .Where(from => char.ToUpperInvariant(from[0]) != char.ToUpperInvariant(target[0]))
            .Select(from => (From: from, Count: Preview(settings, from, target).Count))
            .Where(x => x.Count > 0)
            .OrderByDescending(x => x.Count)
            .Select(x => x.From)
            .FirstOrDefault();
    }

    /// <summary>
    /// <paramref name="path"/> with the <paramref name="from"/> prefix replaced by <paramref name="to"/>, or null when it is
    /// not under <paramref name="from"/>. Case-insensitive; only whole folder names match (D:\dev does not match D:\devtools).
    /// </summary>
    public static string? Rebase(string? path, string from, string to)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        from = Normalize(from);
        to = Normalize(to);
        if (from.Length == 0 || to.Length == 0 || string.Equals(from, to, StringComparison.Ordinal)) return null;

        var at = path.IndexOf(from, StringComparison.OrdinalIgnoreCase);
        // At the start (C:\…) or after a quote inside a command line ("C:\…\x.exe" --flag).
        if (at < 0 || (at > 0 && path[at - 1] != '"')) return null;
        var end = at + from.Length;
        if (end < path.Length && path[end] is not ('\\' or '/' or '"' or ' ')) return null;
        return path[..at] + to + path[end..];
    }

    private static string Normalize(string? folder) => (folder ?? "").Trim().Trim('"').TrimEnd('\\', '/');

    private static IReadOnlyList<PathChange> Run(AppSettings s, string from, string to, bool apply)
    {
        var changes = new List<PathChange>();

        string? Move(string where, string? value)
        {
            if (Rebase(value, from, to) is not { } next) return value;
            changes.Add(new PathChange(where, value!, next));
            return apply ? next : value;
        }

        s.DefaultWorkingDirectory = Move("Default working folder", s.DefaultWorkingDirectory);
        foreach (var p in s.TerminalProjects) p.Path = Move($"Quick launch · {p.Name}", p.Path)!;
        foreach (var a in s.AppPanels)
        {
            a.WorkingDirectory = Move($"Panel · {a.Name}", a.WorkingDirectory);
            a.CommandLine = Move($"Panel · {a.Name} (command)", a.CommandLine)!;
        }
        foreach (var slot in s.WorkApps.Concat(s.DockApps))
        {
            slot.Target = Move($"Button · {slot.Name}", slot.Target)!;
            slot.Icon = Move($"Button · {slot.Name} (icon)", slot.Icon);
            slot.WorkingDirectory = Move($"Button · {slot.Name} (folder)", slot.WorkingDirectory);
        }
        return changes;
    }
}
