namespace Workspace.Infrastructure;

public static class PathUtil
{
    public static string Normalize(string path) => Path.GetFullPath(path);

    public static bool Same(string a, string b) =>
        string.Equals(Normalize(a), Normalize(b), StringComparison.OrdinalIgnoreCase);

    public static bool IsUnder(string path, string root) =>
        Normalize(path).StartsWith(Normalize(root).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
}
