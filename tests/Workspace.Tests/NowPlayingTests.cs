using Workspace.Interop;
using Workspace.ViewModels;

namespace Workspace.Tests;

public class NowPlayingTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 17, 20, 0, 0, TimeSpan.Zero);

    private static MediaSnapshot Track(string app, bool playing, string title = "Dentures", TimeSpan? position = null,
        TimeSpan? duration = null, bool controls = true, bool seek = true) =>
        new(app, title, "Token", "Album", playing, position ?? TimeSpan.FromSeconds(30), duration ?? TimeSpan.FromMinutes(3),
            T0, controls, controls, controls, seek);

    private sealed class FakeSessions : IMediaSessions
    {
        public event Action? Changed;
        public IReadOnlyList<MediaSnapshot> Sessions { get; set; } = [];
        public string? CurrentSourceApp { get; set; }
        public List<string> Calls { get; } = [];

        public void Raise() => Changed?.Invoke();
        public Task<byte[]?> GetArtAsync(string sourceApp) => Task.FromResult<byte[]?>(null);
        public Task TogglePlayPauseAsync(string sourceApp) { Calls.Add($"toggle {sourceApp}"); return Task.CompletedTask; }
        public Task NextAsync(string sourceApp) { Calls.Add($"next {sourceApp}"); return Task.CompletedTask; }
        public Task PreviousAsync(string sourceApp) { Calls.Add($"prev {sourceApp}"); return Task.CompletedTask; }
        public Task SeekAsync(string sourceApp, TimeSpan position) { Calls.Add($"seek {sourceApp} {position.TotalSeconds}"); return Task.CompletedTask; }
        public void Dispose() { }
    }

    private static (NowPlayingViewModel vm, FakeSessions fake) Create(params MediaSnapshot[] sessions)
    {
        var fake = new FakeSessions { Sessions = sessions };
        var vm = new NowPlayingViewModel(a => a(), () => T0, _ => null, _ => { });
        vm.Attach(fake);
        return (vm, fake);
    }

    [Fact]
    public void Prefers_Spotify_when_several_are_playing()
    {
        var pick = NowPlayingViewModel.Pick([Track("brave.exe", true), Track("Spotify.exe", true)], current: "brave.exe", pinned: null);
        Assert.Equal("Spotify.exe", pick?.SourceApp);
    }

    [Fact]
    public void Something_playing_beats_a_paused_Spotify()
    {
        var pick = NowPlayingViewModel.Pick([Track("Spotify.exe", false), Track("brave.exe", true)], current: null, pinned: null);
        Assert.Equal("brave.exe", pick?.SourceApp);
    }

    [Fact]
    public void When_nothing_plays_Spotify_then_the_current_session_is_shown()
    {
        Assert.Equal("Spotify.exe",
            NowPlayingViewModel.Pick([Track("brave.exe", false), Track("Spotify.exe", false)], "brave.exe", null)?.SourceApp);
        Assert.Equal("chrome.exe",
            NowPlayingViewModel.Pick([Track("brave.exe", false), Track("chrome.exe", false)], "chrome.exe", null)?.SourceApp);
    }

    [Fact]
    public void A_hand_picked_source_wins_while_it_exists()
    {
        var (vm, fake) = Create(Track("Spotify.exe", true), Track("brave.exe", true));
        vm.SelectSource("brave.exe");
        Assert.Equal("Brave", vm.SourceName);

        fake.Sessions = [Track("Spotify.exe", true)]; // Brave tab closed
        fake.Raise();
        Assert.Equal("Spotify", vm.SourceName);

        fake.Sessions = [Track("Spotify.exe", true), Track("brave.exe", true)]; // back: the pick was dropped, Spotify again
        fake.Raise();
        Assert.Equal("Spotify", vm.SourceName);
    }

    [Fact]
    public void Hides_when_the_last_player_closes()
    {
        var (vm, fake) = Create(Track("Spotify.exe", true));
        Assert.True(vm.HasSession);
        Assert.Equal("Dentures", vm.Title);
        Assert.Equal("  —  Token", vm.ArtistSuffix);

        fake.Sessions = [];
        fake.Raise();
        Assert.False(vm.HasSession);
        Assert.Equal("", vm.Title);
    }

    [Fact]
    public void Idle_when_no_player_reports_and_not_after_one_starts()
    {
        var (vm, fake) = Create();
        Assert.True(vm.IsIdle);
        Assert.False(vm.HasSession);

        fake.Sessions = [Track("brave.exe", true)];
        fake.Raise();
        Assert.False(vm.IsIdle);
    }

    [Fact]
    public void Open_on_new_panel_asks_the_window()
    {
        var (vm, _) = Create();
        var asked = 0;
        vm.PanelRequested += () => asked++;
        vm.OpenPanelCommand.Execute(null);
        Assert.Equal(1, asked);
    }

    [Fact]
    public void Shows_position_and_length_as_text()
    {
        var (vm, _) = Create(Track("Spotify.exe", false, position: TimeSpan.FromSeconds(75)));
        Assert.Equal("1:15", vm.PositionText);
        Assert.Equal("3:00", vm.DurationText);
    }

    [Fact]
    public void A_session_with_nothing_loaded_is_hidden()
    {
        var (vm, _) = Create(Track("Spotify.exe", false, title: ""));
        Assert.False(vm.HasSession);
    }

    [Fact]
    public void Buttons_follow_the_controls_the_player_reports()
    {
        var (vm, fake) = Create(Track("Spotify.exe", true, controls: false, seek: false));
        Assert.False(vm.CanPlayPause);
        Assert.False(vm.CanNext);
        Assert.False(vm.CanSeek);

        vm.PlayPauseCommand.Execute(null);
        vm.NextCommand.Execute(null);
        vm.Seek(0.5);
        Assert.Empty(fake.Calls);
    }

    [Fact]
    public void Commands_go_to_the_followed_player()
    {
        var (vm, fake) = Create(Track("brave.exe", false), Track("Spotify.exe", true));
        vm.PlayPauseCommand.Execute(null);
        vm.NextCommand.Execute(null);
        vm.PreviousCommand.Execute(null);
        vm.Seek(0.5);
        Assert.Equal(["toggle Spotify.exe", "next Spotify.exe", "prev Spotify.exe", "seek Spotify.exe 90"], fake.Calls);
    }

    [Fact]
    public void Progress_moves_between_reports_only_while_playing()
    {
        var now = T0;
        var fake = new FakeSessions { Sessions = [Track("Spotify.exe", true, position: TimeSpan.FromSeconds(30))] };
        var vm = new NowPlayingViewModel(a => a(), () => now, _ => null, _ => { });
        vm.Attach(fake);

        now = T0.AddSeconds(15);
        Assert.Equal(45, vm.Position.TotalSeconds);
        Assert.Equal(0.25, vm.Progress, 3);

        now = T0.AddHours(1); // never past the end
        Assert.Equal(180, vm.Position.TotalSeconds);

        fake.Sessions = [Track("Spotify.exe", false, position: TimeSpan.FromSeconds(30))];
        fake.Raise();
        Assert.Equal(30, vm.Position.TotalSeconds); // paused: frozen at the reported position
    }

    [Fact]
    public void No_timeline_means_no_progress_line()
    {
        var (vm, _) = Create(Track("Spotify.exe", true, duration: TimeSpan.Zero));
        Assert.False(vm.HasTimeline);
        Assert.False(vm.CanSeek);
        Assert.Equal(0, vm.Progress);
    }

    [Fact]
    public void Updates_wait_while_minimised()
    {
        var (vm, fake) = Create(Track("Spotify.exe", true));
        vm.SetActive(false);
        fake.Sessions = [Track("Spotify.exe", true, title: "Next song")];
        fake.Raise();
        Assert.Equal("Dentures", vm.Title);

        vm.SetActive(true);
        Assert.Equal("Next song", vm.Title);
    }

    [Fact]
    public void Clicking_the_title_opens_the_followed_player()
    {
        var opened = new List<string>();
        var vm = new NowPlayingViewModel(a => a(), () => T0, _ => null, opened.Add);
        vm.Attach(new FakeSessions { Sessions = [Track("Spotify.exe", true)] });
        vm.OpenSourceCommand.Execute(null);
        Assert.Equal(["Spotify.exe"], opened);
    }

    [Fact]
    public void Lists_sources_and_marks_the_followed_one()
    {
        var (vm, _) = Create(Track("Spotify.exe", true), Track("msedge.exe", false));
        Assert.Equal(
            [new MediaSourceOption("Spotify.exe", "Spotify", true), new MediaSourceOption("msedge.exe", "Edge", false)],
            vm.Sources);
    }

    [Theory]
    [InlineData("Spotify.exe", "Spotify")]
    [InlineData("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", "Spotify")]
    [InlineData("brave.exe", "Brave")]
    [InlineData("msedge.exe", "Edge")]
    [InlineData("Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic", "Media Player")]
    [InlineData("chrome", "Chrome")]
    public void Names_the_source_app(string id, string expected) =>
        Assert.Equal(expected, NowPlayingViewModel.SourceNameOf(id));
}
