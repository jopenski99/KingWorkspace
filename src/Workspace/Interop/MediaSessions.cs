using System.Diagnostics;
using Windows.Media.Control;
using MediaManager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using MediaSession = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

namespace Workspace.Interop;

/// <summary>What one player on this PC reports to Windows' media controls at a moment in time.</summary>
public sealed record MediaSnapshot(
    string SourceApp,
    string Title,
    string Artist,
    string Album,
    bool IsPlaying,
    TimeSpan Position,
    TimeSpan Duration,
    DateTimeOffset PositionUpdatedAt,
    bool CanPlayPause,
    bool CanNext,
    bool CanPrevious,
    bool CanSeek);

/// <summary>Players reporting to Windows' media controls (SMTC). The only seam the Now Playing view model talks to.</summary>
public interface IMediaSessions : IDisposable
{
    /// <summary>Raised after <see cref="Sessions"/> or <see cref="CurrentSourceApp"/> change. May fire on any thread.</summary>
    event Action? Changed;

    IReadOnlyList<MediaSnapshot> Sessions { get; }

    /// <summary>The session Windows itself considers current (what the media keys control).</summary>
    string? CurrentSourceApp { get; }

    Task<byte[]?> GetArtAsync(string sourceApp);
    Task TogglePlayPauseAsync(string sourceApp);
    Task NextAsync(string sourceApp);
    Task PreviousAsync(string sourceApp);
    Task SeekAsync(string sourceApp, TimeSpan position);
}

/// <summary>
/// Windows implementation. Event-driven: Windows raises change events and this re-reads the sessions once per
/// burst (events come in clusters on track change), so nothing polls.
/// </summary>
internal sealed class MediaSessions : IMediaSessions
{
    private readonly MediaManager _manager;
    private readonly object _lock = new();
    private readonly SemaphoreSlim _refreshGate = new(1, 1);
    private List<MediaSession> _hooked = [];
    private IReadOnlyList<MediaSnapshot> _snapshots = [];
    private string? _current;
    private int _refreshPending;
    private bool _disposed;

    private MediaSessions(MediaManager manager) => _manager = manager;

    public event Action? Changed;

    public IReadOnlyList<MediaSnapshot> Sessions => _snapshots;
    public string? CurrentSourceApp => _current;

    /// <summary>Null when the media controls are unavailable (e.g. a stripped-down Windows edition).</summary>
    public static async Task<IMediaSessions?> TryCreateAsync()
    {
        try
        {
            var sessions = new MediaSessions(await MediaManager.RequestAsync());
            sessions._manager.SessionsChanged += sessions.OnSessionsChanged;
            sessions._manager.CurrentSessionChanged += sessions.OnAnyChange;
            sessions.Rehook();
            await sessions.RefreshAsync();
            return sessions;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Media controls unavailable: {ex.Message}");
            return null;
        }
    }

    private void OnSessionsChanged(MediaManager sender, SessionsChangedEventArgs args)
    {
        Rehook();
        RequestRefresh();
    }

    private void OnAnyChange<TSender, TArgs>(TSender sender, TArgs args) => RequestRefresh();

    /// <summary>Session objects are re-read on every change of the list, so drop the old handlers first.</summary>
    private void Rehook()
    {
        lock (_lock)
        {
            if (_disposed) return;
            foreach (var s in _hooked) Unhook(s);
            _hooked = Safe(() => _manager.GetSessions().ToList()) ?? [];
            foreach (var s in _hooked)
            {
                s.MediaPropertiesChanged += OnAnyChange;
                s.PlaybackInfoChanged += OnAnyChange;
                s.TimelinePropertiesChanged += OnAnyChange;
            }
        }
    }

    private void Unhook(MediaSession s)
    {
        try
        {
            s.MediaPropertiesChanged -= OnAnyChange;
            s.PlaybackInfoChanged -= OnAnyChange;
            s.TimelinePropertiesChanged -= OnAnyChange;
        }
        catch (Exception) { /* the player has gone */ }
    }

    private void RequestRefresh()
    {
        if (Interlocked.Exchange(ref _refreshPending, 1) == 1) return;
        _ = Task.Run(async () =>
        {
            await Task.Delay(80); // let the burst settle
            Interlocked.Exchange(ref _refreshPending, 0);
            await RefreshAsync();
        });
    }

    private async Task RefreshAsync()
    {
        await _refreshGate.WaitAsync();
        try
        {
            if (_disposed) return;
            List<MediaSession> sessions;
            lock (_lock) sessions = [.. _hooked];

            var snapshots = new List<MediaSnapshot>(sessions.Count);
            foreach (var s in sessions)
            {
                if (await ReadAsync(s) is { } snapshot) snapshots.Add(snapshot);
            }
            _snapshots = snapshots;
            _current = Safe(() => _manager.GetCurrentSession()?.SourceAppUserModelId);
        }
        finally
        {
            _refreshGate.Release();
        }
        Changed?.Invoke();
    }

    private static async Task<MediaSnapshot?> ReadAsync(MediaSession s)
    {
        try
        {
            var props = await s.TryGetMediaPropertiesAsync();
            var playback = s.GetPlaybackInfo();
            var timeline = s.GetTimelineProperties();
            var controls = playback.Controls;
            return new MediaSnapshot(
                s.SourceAppUserModelId,
                props?.Title ?? "",
                string.IsNullOrEmpty(props?.Artist) ? props?.AlbumArtist ?? "" : props.Artist,
                props?.AlbumTitle ?? "",
                playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
                timeline.Position - timeline.StartTime,
                timeline.EndTime - timeline.StartTime,
                timeline.LastUpdatedTime,
                controls.IsPlayPauseToggleEnabled || controls.IsPlayEnabled || controls.IsPauseEnabled,
                controls.IsNextEnabled,
                controls.IsPreviousEnabled,
                controls.IsPlaybackPositionEnabled);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Media session read failed: {ex.Message}");
            return null; // closed while being read
        }
    }

    public async Task<byte[]?> GetArtAsync(string sourceApp)
    {
        try
        {
            if (Find(sourceApp) is not { } s) return null;
            var props = await s.TryGetMediaPropertiesAsync();
            if (props?.Thumbnail is not { } thumbnail) return null;
            using var winrtStream = await thumbnail.OpenReadAsync();
            using var stream = winrtStream.AsStreamForRead();
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer);
            return buffer.ToArray();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Album art unavailable: {ex.Message}");
            return null;
        }
    }

    public Task TogglePlayPauseAsync(string sourceApp) => Run(sourceApp, async s =>
    {
        var controls = s.GetPlaybackInfo().Controls;
        if (controls.IsPlayPauseToggleEnabled) await s.TryTogglePlayPauseAsync();
        else if (controls.IsPauseEnabled) await s.TryPauseAsync();
        else await s.TryPlayAsync();
    });

    public Task NextAsync(string sourceApp) => Run(sourceApp, async s => await s.TrySkipNextAsync());

    public Task PreviousAsync(string sourceApp) => Run(sourceApp, async s => await s.TrySkipPreviousAsync());

    public Task SeekAsync(string sourceApp, TimeSpan position) => Run(sourceApp, async s =>
    {
        var start = s.GetTimelineProperties().StartTime;
        await s.TryChangePlaybackPositionAsync((start + position).Ticks);
    });

    private async Task Run(string sourceApp, Func<MediaSession, Task> action)
    {
        try
        {
            if (Find(sourceApp) is { } s) await action(s);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Media command failed: {ex.Message}"); // player closed or refused
        }
    }

    private MediaSession? Find(string sourceApp)
    {
        lock (_lock) return _hooked.FirstOrDefault(s => Safe(() => s.SourceAppUserModelId) == sourceApp);
    }

    private static T? Safe<T>(Func<T> read)
    {
        try { return read(); }
        catch (Exception) { return default; }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            foreach (var s in _hooked) Unhook(s);
            _hooked = [];
        }
        try
        {
            _manager.SessionsChanged -= OnSessionsChanged;
            _manager.CurrentSessionChanged -= OnAnyChange;
        }
        catch (Exception) { /* shutting down */ }
        Changed = null;
    }
}

/// <summary>Brings a media source's window to the front (or launches it if it has none).</summary>
internal static class MediaSourceWindow
{
    public static void BringForward(string sourceApp)
    {
        // Win32 apps report their exe name ("Spotify.exe"); packaged apps report an AUMID ("…!Spotify").
        if (sourceApp.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            var name = Path.GetFileNameWithoutExtension(sourceApp);
            var window = Process.GetProcessesByName(name)
                .Select(p => { try { return p.MainWindowHandle; } catch (InvalidOperationException) { return IntPtr.Zero; } })
                .FirstOrDefault(h => h != IntPtr.Zero);
            if (window != IntPtr.Zero)
            {
                if (NativeWindows.IsIconic(window)) NativeWindows.ShowWindow(window, NativeWindows.SW_RESTORE);
                NativeWindows.SetForegroundWindow(window);
                return;
            }
        }
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"shell:AppsFolder\\{sourceApp}") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Debug.WriteLine($"Could not open {sourceApp}: {ex.Message}");
        }
    }
}
