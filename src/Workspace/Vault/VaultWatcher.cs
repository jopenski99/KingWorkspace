using System.Windows.Threading;

namespace Workspace.Vault;

/// <summary>
/// Watches the Workspace folder for Markdown edits made outside the app (Obsidian, Claude Code)
/// and reports them in debounced batches on the UI thread. Our own writes are filtered out.
/// </summary>
public sealed class VaultWatcher : IDisposable
{
    private readonly FileSystemWatcher _watcher;
    private readonly DispatcherTimer _debounce;
    private readonly Dispatcher _dispatcher;
    private readonly HashSet<string> _pending = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _lock = new();

    public VaultWatcher(string root, Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        _debounce = new DispatcherTimer(TimeSpan.FromMilliseconds(400), DispatcherPriority.Background, OnTick, dispatcher)
        {
            IsEnabled = false,
        };

        // No "*.md" filter: a deleted or renamed project folder only raises a folder event, which that filter would hide.
        _watcher = new FileSystemWatcher(root)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.DirectoryName,
        };
        _watcher.Changed += (_, e) => Queue(e.FullPath);
        _watcher.Created += (_, e) => Queue(e.FullPath);
        _watcher.Deleted += (_, e) => Queue(e.FullPath);
        _watcher.Renamed += (_, e) => { Queue(e.OldFullPath); Queue(e.FullPath); };
        _watcher.EnableRaisingEvents = true;
    }

    public event Action<IReadOnlyCollection<string>>? Changed;

    /// <summary>
    /// Markdown files and folders matter; our atomic-write temp files and other existing files (attachments) don't.
    /// A path that no longer exists may have been a folder, so it is kept.
    /// </summary>
    internal static bool IsRelevant(string path) =>
        !path.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)
        && (path.EndsWith(".md", StringComparison.OrdinalIgnoreCase) || !File.Exists(path));

    private void Queue(string path)
    {
        if (!IsRelevant(path) || VaultFiles.IsOwnWrite(path)) return;
        lock (_lock) _pending.Add(path);
        _dispatcher.BeginInvoke(() =>
        {
            _debounce.Stop();
            _debounce.Start();
        });
    }

    private void OnTick(object? sender, EventArgs e)
    {
        _debounce.Stop();
        string[] batch;
        lock (_lock)
        {
            batch = _pending.ToArray();
            _pending.Clear();
        }
        if (batch.Length > 0) Changed?.Invoke(batch);
    }

    public void Dispose()
    {
        _watcher.Dispose();
        _debounce.Stop();
    }
}
