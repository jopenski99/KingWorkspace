using System.Collections.Concurrent;
using System.Text;
using Workspace.Infrastructure;

namespace Workspace.Vault;

/// <summary>
/// All writes into the vault go through here: atomic replace (so Obsidian never reads a half-written file)
/// and a record of our own writes so the watcher can ignore the echo.
/// </summary>
public static class VaultFiles
{
    private static readonly TimeSpan OwnWriteWindow = TimeSpan.FromSeconds(2);
    private static readonly ConcurrentDictionary<string, DateTime> OwnWrites = new(StringComparer.OrdinalIgnoreCase);
    private static readonly UTF8Encoding Utf8NoBom = new(false);

    public static string Read(string path) => File.ReadAllText(path);

    public static void Write(string path, string content)
    {
        var full = PathUtil.Normalize(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        OwnWrites[full] = DateTime.UtcNow;

        var tmp = full + ".tmp";
        File.WriteAllText(tmp, content.Replace("\r\n", "\n"), Utf8NoBom);
        if (File.Exists(full)) File.Replace(tmp, full, null);
        else File.Move(tmp, full);

        OwnWrites[full] = DateTime.UtcNow;
    }

    public static bool IsOwnWrite(string path) =>
        OwnWrites.TryGetValue(PathUtil.Normalize(path), out var at) && DateTime.UtcNow - at < OwnWriteWindow;
}
