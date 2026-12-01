using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Workspace.Infrastructure;
using Workspace.Interop;

namespace Workspace.ViewModels;

public sealed record MediaSourceOption(string Id, string Name, bool IsSelected);

/// <summary>
/// The header's Now Playing group: what's playing on this PC and play/pause/next/previous/seek.
/// Event-driven from Windows' media controls; the only timer is the 1-second progress tick, which runs only
/// while something is playing and the window isn't minimised.
/// </summary>
public sealed class NowPlayingViewModel : ObservableObject, IDisposable
{
    private readonly Action<Action> _post;
    private readonly Func<DateTimeOffset> _now;
    private readonly Func<byte[], ImageSource?> _decodeArt;
    private readonly Action<string> _bringForward;
    private readonly DispatcherTimer? _timer;
    private IMediaSessions? _sessions;
    private MediaSnapshot? _snapshot;
    private string? _pinned;
    private string? _artKey;
    private ImageSource? _art;
    private IReadOnlyList<MediaSourceOption> _sources = [];
    private bool _active = true;
    private bool _stale;

    public NowPlayingViewModel(Dispatcher dispatcher)
        : this(a => dispatcher.BeginInvoke(a), () => DateTimeOffset.Now, DecodeArt, MediaSourceWindow.BringForward, dispatcher)
    {
    }

    internal NowPlayingViewModel(Action<Action> post, Func<DateTimeOffset> now, Func<byte[], ImageSource?> decodeArt,
        Action<string> bringForward, Dispatcher? timerDispatcher = null)
    {
        _post = post;
        _now = now;
        _decodeArt = decodeArt;
        _bringForward = bringForward;
        if (timerDispatcher is not null)
        {
            _timer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => Tick(), timerDispatcher)
            {
                IsEnabled = false,
            };
        }

        PlayPauseCommand = new RelayCommand(() => Send(s => _sessions!.TogglePlayPauseAsync(s.SourceApp), CanPlayPause));
        NextCommand = new RelayCommand(() => Send(s => _sessions!.NextAsync(s.SourceApp), CanNext));
        PreviousCommand = new RelayCommand(() => Send(s => _sessions!.PreviousAsync(s.SourceApp), CanPrevious));
        OpenSourceCommand = new RelayCommand(() => { if (_snapshot is { } s) _bringForward(s.SourceApp); });
        OpenPanelCommand = new RelayCommand(() => PanelRequested?.Invoke());
    }

    public ICommand PlayPauseCommand { get; }
    public ICommand NextCommand { get; }
    public ICommand PreviousCommand { get; }
    public ICommand OpenSourceCommand { get; }

    /// <summary>Header right-click → Open on new panel. The window places the panel.</summary>
    public ICommand OpenPanelCommand { get; }

    public event Action? PanelRequested;

    /// <summary>False when nothing reports to the media controls; the whole header group is hidden then.</summary>
    public bool HasSession => _snapshot is { } s && (s.IsPlaying || s.Title.Length > 0);

    /// <summary>Nothing loaded in any player: the header and panel show "Nothing playing".</summary>
    public bool IsIdle => !HasSession;

    public string Title => _snapshot?.Title ?? "";
    public string Artist => _snapshot?.Artist ?? "";
    public string ArtistSuffix => Artist.Length > 0 ? $"  —  {Artist}" : "";
    public string Album => _snapshot?.Album ?? "";
    public string SourceName => _snapshot is { } s ? SourceNameOf(s.SourceApp) : "";
    public bool IsPlaying => _snapshot?.IsPlaying ?? false;
    public bool CanPlayPause => _snapshot?.CanPlayPause ?? false;
    public bool CanNext => _snapshot?.CanNext ?? false;
    public bool CanPrevious => _snapshot?.CanPrevious ?? false;
    public bool HasTimeline => _snapshot is { } s && s.Duration > TimeSpan.Zero;
    public bool CanSeek => HasTimeline && (_snapshot?.CanSeek ?? false);

    public ImageSource? Art
    {
        get => _art;
        private set
        {
            if (Set(ref _art, value)) OnPropertyChanged(nameof(HasArt));
        }
    }

    public bool HasArt => _art is not null;

    /// <summary>0..1, interpolated between Windows' occasional position reports.</summary>
    public double Progress => HasTimeline ? Position.TotalSeconds / _snapshot!.Duration.TotalSeconds : 0;

    public TimeSpan Position
    {
        get
        {
            if (_snapshot is not { } s) return TimeSpan.Zero;
            var position = s.Position;
            var now = _now();
            if (s.IsPlaying && s.PositionUpdatedAt != default && s.PositionUpdatedAt <= now)
                position += now - s.PositionUpdatedAt;
            if (position < TimeSpan.Zero) position = TimeSpan.Zero;
            return s.Duration > TimeSpan.Zero && position > s.Duration ? s.Duration : position;
        }
    }

    public string PositionText => HasTimeline ? Format(Position) : "";
    public string DurationText => _snapshot is { } s && HasTimeline ? Format(s.Duration) : "";

    public string ToolTipText
    {
        get
        {
            if (_snapshot is null) return "";
            var lines = new[] { Title, Artist, Album }.Where(l => l.Length > 0).ToList();
            if (HasTimeline) lines.Add($"{Format(Position)} / {Format(_snapshot.Duration)}");
            lines.Add($"{SourceName} · click to open · right-click for sources");
            return string.Join("\n", lines);
        }
    }

    /// <summary>Every player currently reporting; shown on right-click to pick which one the header follows.</summary>
    public IReadOnlyList<MediaSourceOption> Sources
    {
        get => _sources;
        private set => Set(ref _sources, value);
    }

    public void Attach(IMediaSessions sessions)
    {
        _sessions = sessions;
        sessions.Changed += OnSessionsChanged;
        Update();
    }

    /// <summary>The window passes false while minimised: updates are deferred and the progress tick stops.</summary>
    public void SetActive(bool active)
    {
        if (_active == active) return;
        _active = active;
        if (active && _stale) Update();
        UpdateTimer();
    }

    public void SelectSource(string sourceApp)
    {
        _pinned = sourceApp;
        Update();
    }

    /// <summary>Click on the progress line: jump to that fraction of the track.</summary>
    public void Seek(double fraction)
    {
        if (!CanSeek || _sessions is null || _snapshot is not { } s) return;
        var target = TimeSpan.FromSeconds(Math.Clamp(fraction, 0, 1) * s.Duration.TotalSeconds);
        _ = _sessions.SeekAsync(s.SourceApp, target);
    }

    /// <summary>One-second progress tick (also called directly by tests).</summary>
    public void Tick()
    {
        OnPropertyChanged(nameof(Progress));
        OnPropertyChanged(nameof(Position));
        OnPropertyChanged(nameof(PositionText));
    }

    private void OnSessionsChanged() => _post(() =>
    {
        if (_active) Update();
        else _stale = true;
    });

    private void Update()
    {
        _stale = false;
        var sessions = _sessions?.Sessions ?? [];
        if (_pinned is not null && sessions.All(s => s.SourceApp != _pinned)) _pinned = null;
        _snapshot = Pick(sessions, _sessions?.CurrentSourceApp, _pinned);

        Sources = sessions
            .Select(s => new MediaSourceOption(s.SourceApp, SourceNameOf(s.SourceApp), s.SourceApp == _snapshot?.SourceApp))
            .ToList();
        OnPropertyChanged(string.Empty); // every display property derives from the snapshot
        LoadArt();
        UpdateTimer();
    }

    private void LoadArt()
    {
        var key = _snapshot is { } s ? $"{s.SourceApp}|{s.Title}|{s.Artist}|{s.Album}" : null;
        if (key == _artKey) return;
        _artKey = key;
        Art = null; // keep at most one decoded image
        if (key is null || _sessions is null) return;

        var sessions = _sessions;
        var source = _snapshot!.SourceApp;
        _ = Task.Run(async () =>
        {
            var bytes = await sessions.GetArtAsync(source);
            if (bytes is null) return;
            _post(() =>
            {
                if (_artKey == key) Art = _decodeArt(bytes);
            });
        });
    }

    private void UpdateTimer()
    {
        if (_timer is null) return;
        _timer.IsEnabled = _active && IsPlaying && HasTimeline;
    }

    private void Send(Func<MediaSnapshot, Task> command, bool allowed)
    {
        if (allowed && _sessions is not null && _snapshot is { } s) _ = command(s);
    }

    /// <summary>
    /// Which player the header follows: the one picked by hand while it exists; otherwise something playing
    /// (Spotify first, then Windows' current session); otherwise a paused one in the same order.
    /// </summary>
    internal static MediaSnapshot? Pick(IReadOnlyList<MediaSnapshot> sessions, string? current, string? pinned)
    {
        if (pinned is not null && sessions.FirstOrDefault(s => s.SourceApp == pinned) is { } chosen) return chosen;
        int Rank(MediaSnapshot s) => IsSpotify(s.SourceApp) ? 0 : s.SourceApp == current ? 1 : 2;
        return sessions.Where(s => s.IsPlaying).OrderBy(Rank).FirstOrDefault()
               ?? sessions.OrderBy(Rank).FirstOrDefault();
    }

    internal static bool IsSpotify(string sourceApp) => sourceApp.Contains("Spotify", StringComparison.OrdinalIgnoreCase);

    /// <summary>"Spotify.exe" → Spotify, "SpotifyAB.SpotifyMusic_…!Spotify" → Spotify, "msedge.exe" → Edge.</summary>
    internal static string SourceNameOf(string sourceApp)
    {
        if (IsSpotify(sourceApp)) return "Spotify";
        var name = sourceApp;
        var bang = name.LastIndexOf('!');
        if (bang >= 0)
        {
            name = name[(bang + 1)..]; // packaged app: "Publisher.Package_hash!App" → the app part, last segment
            name = name[(name.LastIndexOf('.') + 1)..];
        }
        else
        {
            if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
            var dot = name.IndexOf('.');
            if (dot > 0) name = name[..dot]; // Chromium-style "Brave.ABC123"
        }
        if (name.Equals("msedge", StringComparison.OrdinalIgnoreCase)) return "Edge";
        if (name.Equals("ZuneMusic", StringComparison.OrdinalIgnoreCase)) return "Media Player";
        return name.Length == 0 ? sourceApp : char.ToUpperInvariant(name[0]) + name[1..];
    }

    private static string Format(TimeSpan t) => t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");

    private static ImageSource? DecodeArt(byte[] bytes)
    {
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.StreamSource = new MemoryStream(bytes);
            image.DecodePixelWidth = 320; // one image shared by the 22 px header thumb and the panel's large art
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is NotSupportedException or IOException or ArgumentException or InvalidOperationException)
        {
            return null; // not an image the decoder knows
        }
    }

    public void Dispose()
    {
        _timer?.Stop();
        if (_sessions is not null) _sessions.Changed -= OnSessionsChanged;
        _sessions?.Dispose();
        _sessions = null;
    }
}
