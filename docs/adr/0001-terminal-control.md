# ADR 0001: Claude Code terminal panel via EasyWindowsTerminalControl

- Status: Accepted (spike passed, 2026-11-16)
- Context doc risk #1: "Prove Claude Code runs well in a WPF terminal control with Mica on, before building anything else. If it fails, revisit the stack."

## Decision

Use `EasyWindowsTerminalControl` 1.0.38 (MIT, MitchCapper) for the main-stage terminal. It wraps:

- `CI.Microsoft.Terminal.Wpf` 1.25.260303002: a community repackage of the official Windows Terminal WPF control (native renderer in an `HwndHost`).
- `Microsoft.Windows.Console.ConPTY` 1.24: Microsoft's ConPTY package.

The stack stays native WPF; no change needed.

## Spike results (measured on this machine)

| Check | Result |
|---|---|
| Claude Code v2.1.323 starts in the chosen folder | Pass (`WorkingDirectory` property) |
| Renders correctly with the Mica backdrop on | Pass. Terminal draws in its own HWND; no `AllowsTransparency`, so no airspace break |
| Theme (Tokyo Night colors, Cascadia Mono) | Pass |
| Closing the app ends `claude.exe` and the console host | Pass (`Process.Kill(entireProcessTree)`) |
| Workspace process working set | ~111 MB idle, ~139 MB with one terminal (Debug build, measured with UI Automation attached, so likely high) |
| Per tab | conhost ~10 MB; `claude.exe` ~240 MB (Claude Code itself, same cost as in Windows Terminal) |

Not verified in the spike, to check by hand:

- Typing, paste, mouse selection, Shift+Tab mode cycling inside the panel.
- A hidden tab surviving while a note is open (designed for it: controls are only collapsed, never unloaded).
- Global shortcuts (Ctrl+1/2/N, Ctrl+\`) while the terminal has focus. The native HWND likely swallows them; Esc must reach Claude Code anyway.
- Behavior when `claude` exits (the tab stays with a dead terminal; no auto-close or restart yet).

## Consequences and risks

- Both terminal packages are unofficial repackages; the upstream WPF control is not publicly published by Microsoft (microsoft/terminal#6999). Pin versions; review before upgrading. Exit path: the `TerminalHostView` is the only file that touches these types.
- Airspace: no WPF content can draw over the terminal area (fine for tiles; matters for overlays/popups later).
- The app clears `CLAUDECODE`, `CLAUDE_CODE_ENTRYPOINT` and `CLAUDE_CODE_CHILD_SESSION` at startup so tabs are top-level sessions even when the dashboard was launched from Claude Code.

## Alternatives considered

- Raw `CI.Microsoft.Terminal.Wpf` plus our own ConPTY wiring: same renderer, more code. Revisit only if the wrapper is abandoned.
- WebView2 + xterm.js: brings back a browser engine, against the RAM goal.
- Hosting a real Windows Terminal window (SetParent): fragile, poor focus and resize behavior.
