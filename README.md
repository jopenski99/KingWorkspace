# King Workspace (personal desktop dashboard)

Builds `KingWorkspace.exe`. The code namespace, settings folder (`%APPDATA%\Workspace`) and vault folder (`Workspace/`) keep the old short name on purpose, so existing data is untouched. The icon in `src/Workspace/Assets` is a placeholder made from a stock octopus logo. GitHub, Jira and Confluence marks in the top bar come from Simple Icons v13.21.0 (CC0); the trademarks belong to their owners.

Light, keyboard-first Windows workspace with tiled panels. Native .NET 10 + WPF, no browser engine.
Design context: `personal-dashboard-context.md` (owner's planning doc).

## Status

| Region | State |
|---|---|
| Tiled shell (header, left/center/right, dock, resizable splitters, Mica backdrop) | Done |
| Priorities (vault-backed, tasks + focus items, manual order, archive) | Done |
| Discussions: projects, sessions, quick capture, full note editor, line → task | Done |
| Claude Code terminal tabs on main stage | Spike passed, see `docs/adr/0001-terminal-control.md` |
| Apps as panel tabs | Claude Code, cmd (terminal), Explorer (embedded ExplorerBrowser view) and CCTV Viewer (its window adopted) open as normal panel tabs, next to the main stage by default, and can be dragged to any panel. Set per dock button with `embed` in settings; right-click → Open on new panel / Open in separate window |
| Now Playing (header) | Whatever reports to Windows' media controls (Spotify first, then browsers etc.): art, title — artist, prev / play-pause / next, click-to-seek progress line. Click the title to bring the player forward; right-click to pick which player to follow. Hidden when nothing is loaded. See `docs/plans/now-playing-tile.md` |
| Assistant | A second Claude Code tab, started in the vault's `Workspace/` folder (which has a `CLAUDE.md` describing the note and priority formats). It opens as the first, active tab of the main stage's panel on every start (even if you dragged it elsewhere). The first time it starts on a briefing day (Theme popup → Assistant briefing days; default Monday to Saturday), it checks for yesterday's briefing in `Workspace/Briefings/yyyy-MM-dd.md`: if it exists the assistant reads it back, otherwise it writes it from yesterday's sessions (the last day with sessions if yesterday has none). In a note, **Assistant: summarize** writes the note's `## Summary`, and **Assistant: → priorities** updates `Priorities.md` from the note's action items. If you close it, it stays closed until you reopen it (Ctrl+3, the start page or a note button) |
| Settings | Header **⚙ Settings** button (or ◐ Theme → Colors & folders…), applied and saved at once. **Folders**: default working folder, quick-launch projects, and *Move saved paths* (rewrites every saved path under one folder to another, e.g. `D:\dev\…` → `F:\Dev\…`; it suggests the old drive itself; open tabs reopen there after a restart). **Background**: Mica / Acrylic / None, background color, panel opacity. **Terminal**: cursor, background/text/selection and the 16-color palette on top of the terminal theme. **Components**: background, text and accent per header bar, Priorities, Discussions, Main stage, Work feed and Dock |
| Themes | Header **◐ Theme** button: Tokyo Night, Catppuccin Mocha, Gruvbox Dark, Nord, Dracula, Rosé Pine, One Dark, Monokai Pro, Solarized Dark, Kanagawa, Everforest Dark, GitHub Dark, Ayu Mirage, Night Owl, Synthwave, Neon Noir, Material Ocean, plus your own (`customThemes`). It also sets the terminal font, size (8–24 pt) and colors (same as the theme, or any other theme's). Changes apply live, including running terminals. Bar and dock icon tint follows the theme after a restart |
| Work feed, top bar and dock integrations | Placeholders |
| Voice input | Deferred by the owner (always listening to music) |

## Run

```bash
dotnet run --project src/Workspace
```

```bash
dotnet test Workspace.slnx
```

The built exe is `src/Workspace/bin/Debug/net10.0-windows10.0.19041.0/KingWorkspace.exe` (the Windows 10 SDK target is needed for the media controls).

## Where data lives

Settings: `%APPDATA%\Workspace\settings.json` (vault path, backdrop `Mica|Acrylic|None`, panel opacity, layout, last project, `claudeCommand`, `assistantCommand` (empty = `claudeCommand`; e.g. `claude --permission-mode acceptEdits` to skip edit prompts), `assistantEnabled`, `assistantBriefedOn`, `briefingDays` (e.g. `["Monday", …, "Saturday"]`; empty = no automatic briefing), and `terminalProjects`: the quick-launch folders for Claude Code tabs).

Notes are plain Markdown in the Obsidian vault (default `Documents\Workspace Vault`, set `vaultPath` to use your own), under `Workspace/`:

```
Workspace/
  Priorities.md                                  ## Active / ## Archive
  Projects/<Project>/<Project>.md                project index, links each session
  Projects/<Project>/Sessions/yyyy-MM-dd HHmm Title.md
```

- `- [ ] text` is a task, `- text` is a focus item. Other lines under `## Active` are kept but not shown.
- Sessions get frontmatter (`type: session`, `project: "[[<Project>]]"`, `date`, `time`) so Obsidian, Graphify and Claude Code can query them.
- Edits made in Obsidian are picked up live (file watcher). Writes are atomic (temp file + replace).

## Themes

Settings keys: `theme`, `terminalFontFamily`, `terminalFontSize`, `terminalColors` (null = same as `theme`), `terminalPalette` (your terminal colors on top: `terminalBackground`, `terminalForeground`, `terminalSelection`, `ansi` with `""` for slots you keep), `terminalCursor` (`BlinkingBar`, `SteadyBlock`, …), `terminalCornerRadius` (0–30, default 15), `terminalPadding` (0–30, default 10), `windowBackground`, `highlightColor` (active tabs and selected rows; null = the theme's selection), `focusColor` (focus-item bars), `componentColors` (by id `header`, `priorities`, `discussions`, `stage`, `feed`, `dock`: `background`, `text`, `accent`, `highlight`, `focus`), `defaultWorkingDirectory`, `customThemes`. All of these are editable in ⚙ Settings.

Claude Code draws most of its output in its own fixed colors. For the terminal palette to show in Claude Code tabs, pick **Dark mode (ANSI colors only)** in Claude Code's `/config` → Theme. A custom theme needs a `name` and only the colors it changes; `baseOn` picks the built-in theme that fills in the rest (default Tokyo Night). Using a built-in name replaces that theme.

```json
"customThemes": [
  { "name": "Midnight Teal", "baseOn": "Tokyo Night", "accent": "#2AC3DE", "focusItem": "#73DACA",
    "terminalBackground": "#0F111A",
    "ansi": ["#15161E","#F7768E","#9ECE6A","#E0AF68","#2AC3DE","#BB9AF7","#73DACA","#A9B1D6",
             "#414868","#F7768E","#9ECE6A","#E0AF68","#2AC3DE","#BB9AF7","#73DACA","#C0CAF5"] }
]
```

Color keys: `window`, `panel`, `surface`, `surfaceHover`, `rowHover`, `selection`, `line`, `text`, `muted`, `accent`, `focusItem`, `done`, `onAccent`, `thumb`, `danger`, `terminalBackground`, `terminalForeground`, `terminalSelection`, `ansi` (16 colors: black, red, green, yellow, blue, magenta, cyan, white, then the bright ones). Values are `#RRGGBB`; a bad value falls back to the base theme. XAML must reference brushes with `DynamicResource` so theme switches repaint (`Themes/ThemeManager.cs` lists the keys).

## Keys

| Keys | Action |
|---|---|
| Ctrl+1 | Add priority (Enter = task, Ctrl+Enter = focus item) |
| Space / Del | Toggle done / archive selected priority |
| Alt+Up / Alt+Down | Reorder priority |
| Ctrl+3 | Open / focus the assistant (right-click its tab: Summarize yesterday's discussions, which reads or writes yesterday's briefing) |
| Ctrl+N | New discussion session (opens on main stage) |
| Ctrl+2 | Quick capture into selected session (`[ ] text` = action item, Shift+Enter = new line) |
| Ctrl+M | In capture: switch Notes (bullets appended at the end) / Summary (free text under `## Summary`, created after the title) |
| Ctrl+T | In a note: caret line becomes a priority task linked to the note |
| Ctrl+` | Bring the latest app tab forward |
| Alt+Shift+Arrows | Swap the panel you're in with its neighbour |
| Alt+1 / 2 / 3 | Switch layout: Default / Focus / Meeting |
| Drag a panel's tab (top bar) | Drop on another panel's top bar = add as tab; on its body = take the half nearest the pointer |
| Right-click a dock app → Open on new panel | cmd / Explorer / CCTV in their own panel on the right (reopened on start) |
| Right-click a panel tab | Move to a new panel on the right · Close (app panels) |
| Esc | Close note |

## Layout

```
src/Workspace/
  Vault/        Markdown formats, stores, atomic writes, file watcher (no WPF dependency except the watcher's dispatcher)
  ViewModels/   Main, Priorities, Notes, NoteEditor
  Views/        Panels as UserControls
  Interop/      DWM backdrop (Mica/Acrylic), never AllowsTransparency
  Themes/       Colors and control styles
tests/Workspace.Tests/   xUnit tests for formats and the session store
```
