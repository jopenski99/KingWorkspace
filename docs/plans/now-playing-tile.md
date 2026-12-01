# Plan: Now Playing tile (Windows media controls)

- Status: **Built (2026-11-17), header placement.** `Interop/MediaSessions.cs`, `ViewModels/NowPlayingViewModel.cs`, `Views/NowPlayingBar.xaml`, tests in `NowPlayingTests.cs`. Not built: the panel tile and volume.
- Decision: use Windows' built-in media controls (System Media Transport Controls, "SMTC"), not the Spotify Web API and not an embedded Spotify window.

## Problem

Checking or controlling music means opening Spotify, a Chromium app of a few hundred MB, just to pause or skip. The dashboard should show what's playing and give play/pause/next/previous in a small tile, in keeping with the "tiles do the work" and low-RAM goals.

## Why media controls

| | Media controls (chosen) | Spotify Web API | Embed Spotify window |
|---|---|---|---|
| Shows / controls | What's playing on this PC: title, artist, album art, play/pause/next/prev, seek | Plus library, playlists, search, other devices | Full Spotify UI |
| Setup | None | Developer app, OAuth sign-in, Premium for control | None |
| RAM saved | Yes (tile is a few MB; Spotify can stay minimised) | Yes | No |
| Risk | Low, a supported Windows API | Medium (auth, Spotify policy changes) | High (Chromium + window adoption is unreliable) |

It also works for any player that reports to Windows, e.g. YouTube in Brave. The Web API can be added on top later for playlists and search.

## Design

**Platform API:** `Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager` (WinRT).
- `RequestAsync()` gets the manager. Read `GetSessions()` / `GetCurrentSession()`.
- **Event-driven, no polling:** `CurrentSessionChanged`, `SessionsChanged`, and per session `MediaPropertiesChanged`, `PlaybackInfoChanged`, `TimelinePropertiesChanged`.
- Controls: `TryTogglePlayPauseAsync`, `TrySkipNextAsync`, `TrySkipPreviousAsync`, `TryChangePlaybackPositionAsync`.
- Album art: `MediaProperties.Thumbnail` → stream → frozen `BitmapImage`. It may be missing.

**Project change needed:** WinRT types require a Windows-specific target framework, e.g. `net10.0-windows10.0.19041.0` instead of `net10.0-windows`. This adds the Windows SDK projection (a build-time reference only, no new runtime install).
- Check that EasyWindowsTerminalControl, the terminal package, still restores and builds.
- This is the only build change.

**Code shape** (mirrors the existing modules):

```
Interop/MediaSessions.cs      IMediaSessions: the only file touching WinRT (thin wrapper, swappable in tests)
ViewModels/NowPlayingViewModel.cs
    Title, Artist, Album, Art, IsPlaying, Position/Duration, SourceApp, HasSession
    PlayPause / Next / Previous / Seek commands, enabled from the session's PlaybackControls
Views/NowPlayingPanel.xaml    full layout (art + text + controls + progress), compact layout when the panel is short
```

**Which session:** Spotify first (its app ID contains `Spotify`), otherwise Windows' current session. When several players are active, a small source picker appears ("Spotify ▾" / "Brave ▾").

**Placement: header bar (owner's mockup, 2026-11-17).** The player sits in the empty middle of the title bar, between the clock and the Layout button, so it is always visible and takes no panel space. No `nowplaying` panel module and no compact panel layout are needed for v1.

```
20:28  Tuesday 17 November        [art] Token — Dentures   ⏮  ⏸  ⏭          Default  [apps]
                                  ▔▔▔▔▔▔▔▔▔▔▔▔▔▔▔▔▔▔▔▔▔▔▔▔▔▔▔▔▔▔ (2 px progress, same width as the group)
```

Refinements to the mockup:
- **One group:** art (20 px), title — artist, then controls, centred together. In the mockup the title floats far right of the controls and the progress line is wider than both, so it reads as a divider.
- **Font:** the app's UI font, with the title in the logo colour and the artist dimmed. The script font is hard to read at a glance on Mica.
- **Play/pause:** one glyph that reflects state (⏸ while playing, ▶ while paused), not a combined ⏯.
- **Long titles:** a max width with ellipsis; the tooltip shows title, artist, album and source app.
- **Nothing playing:** hide the whole group rather than show dead controls.
- **Interactions:** click the title to bring Spotify (or the source app) forward. The progress line is clickable to seek. Volume on mouse wheel is a later add-on (see the volume question).

The full tile (art + controls + progress in a panel) stays a possible later addition and reuses the same view model.

**Low-RAM rules** (from the planning doc's RAM watch-points):
- Ignore timeline updates while the tab is hidden or the window is minimised. The progress bar ticks on a 1-second timer only while visible and playing; Windows only reports position now and then, so it's interpolated between reports.
- Keep one decoded album-art image (about 300 px) and replace it on track change.

**States to handle:**
- *Nothing playing / no session:* "Nothing playing", plus an "Open Spotify" button.
- *Spotify closed mid-track:* the session disappears, so fall back to another session or the empty state.
- *Ads or podcasts:* fields may be blank; show what exists.
- *A player that reports no controls:* disable those buttons instead of failing.

## Blast radius

- New files only, plus: settings (one dock slot), `ContentIds` (optional module), the panel code (open/activate the module), and the target framework in `Workspace.csproj`.
- No change to notes, priorities, layouts or the terminal.

## Test plan

- **Unit:** `NowPlayingViewModel` against a fake `IMediaSessions`:
  - prefers Spotify
  - falls back to the current session
  - updates when a session ends
  - enables/disables commands from the reported controls
  - interpolates progress only while playing
- **Unit:** layout normalisation keeps `nowplaying` when present and doesn't force it into a layout when it isn't.
- **Manual:**
  - Spotify playing, paused and closed
  - YouTube in Brave
  - two players at once
  - no players
  - CPU at idle while the tab is hidden, which should be about zero

## Open questions (for when this starts)

1. **Only Spotify, or any player?** Default: Spotify first, others selectable.
2. ~~Default placement~~ — answered: header bar.
3. **Volume:** the media controls have no volume. Per-app volume would come from Windows' audio API as a separate small piece of work. Wanted?
4. ~~Mini controls in the dock strip~~ — superseded by the header placement.

Rough size: about half a day including tests, most of it the view and the empty/edge states.
