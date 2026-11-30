# MultiAI Shell

A Windows desktop tool for running multiple AI coding-agent console sessions side by side in a configurable grid — or in tabs — all inside a single window.

MultiAI Shell launches CLI coding agents (`opencode`, `claude`, `pi`, or any custom command) inside embedded console windows, one project directory per session, so you can supervise several agent sessions at once without juggling terminal windows.

![MultiAI Shell — One Window. Every Agent.](Marketing/poster.png)

### One Window. Every Agent. — the 60-second spot

![MultiAI Shell — One Window. Every Agent. (60-second spot, 1080p)](https://github.com/davidcanar/multiaishell/releases/download/v0.0.8/MultiAI-Shell-60s.webm)

*The poster, the video and everything needed to rebuild them live in [`Marketing/`](Marketing/).*

## Screenshots

### Tile view

A 2×2 grid; each cell is a fully interactive embedded console with its own working directory and agent. Launch any subset — cells without a session stay ready.

![Tile view](docs/screenshot-tiles.png)

### Tab view

Flip the Tiles/Tabs toggle and the same sessions become tabs: one shell fills the window, and the session list on the right switches between them. Running sessions keep running in both views.

![Tab view](docs/screenshot-tabs.png)

## Features

- **Session grid** — any layout from 1×1 up to 10×10 via the grid fields in the **Presets** dropdown, or pick a preset (1×1 … 4×4) from the same dropdown.
- **Focus mode** — double-click a tile header (or press **Ctrl+1…9**) to maximize one session over the whole grid; **Esc** restores the grid. In Tabs view the same shortcuts select a tab, and **Alt+←/→** cycles tabs (or the focused tile). Works while typing in a console, too.
- **Command palette** — **Ctrl+K** opens a filterable list of launch, stop, layout, view and session actions (including per-session focus entries).
- **Broadcast** — **Ctrl+Enter** (or the 📣 toolbar button) sends one line to every running session with an embedded console, submitted with Enter — handy for “run the tests” across all agents.
- **+ New Window** — add one session per click (**Ctrl+Shift+N**): windows flow left-to-right, up to 4 per row, so the 5th window sits alone on the second row and the 9th on the third. Windows always share the full window width — closing a session makes the remaining ones expand to fill the row, and vertical scrolling kicks in when the grid outgrows the window. In Tabs mode it appends a new tab.
- **Tiles / Tabs toggle** — a sliding pill switch in the toolbar flips between the tile grid and a tabbed view. In Tabs mode a session list sits on the right showing each session's name and status dot; the selected shell fills the main area like a 1×1 tile, already sized to fit when you switch. Running sessions keep running in both views.
- **Embedded consoles** — each session's console is hosted directly inside the app, with click-to-type focus across every console, per-console clipboard paste (Ctrl+V or right-click), image paste support (a clipboard screenshot is staged as a PNG file and handed to agents that accept image pastes, like opencode), and detach-to-window support. Sessions are launched through the classic Windows console host explicitly, so embedding works no matter what your "default terminal application" setting is — including Windows 11 24H2+, where the setting no longer honors the classic host. The shell the agent runs in is configurable (cmd, PowerShell or WSL).
- **Per-session configuration** — session name, working directory, and the agent to run. Pick the working directory from saved **label + folder** pairs or the last few **recent folders** (add new ones through the dropdown's *Add new entry* dialog, with a folder browser), and pick the agent from its dropdown the same way. You can also **drag a folder from Explorer onto a tile header** to set its directory — even onto a stopped, not-yet-configured tile.
- **Session organization** — give each session an accent **color**, a short **tag** and free-form **notes/current task** (shown in tile and tab tooltips; the tag chip itself appears when the tile is wide enough); **pin** important sessions (★) so *Remove All Closed* keeps them; **duplicate** a session (same folder, agent, tag, notes, color); and **drag tiles or tabs** to reorder them. A **display name** can be kept independent of the saved folder's label. **F2** (or the header/tab right-click menu) opens the properties dialog. The header right-click menu also always offers **Set folder**, **Set agent**, **Launch** and **Stop**, so every action stays reachable even in very small tiles.
- **Close sessions safely** — every session has a red ✕; closing asks for confirmation (can be turned off in Settings), stops the session if it is running, and re-flows the grid so the remaining windows share the full width.
- **Custom agents** — add a CLI tool as an "agent" (e.g. `python` or `node`) via the *Add new entry* dialog. Names are validated against a strict whitelist (a single command token, no arguments or shell metacharacters) since they are passed to a command line.
- **Launch All / Stop All** — start every stopped session with one agent selection from the toolbar, or stop everything at once.
- **Settings dialog** — ⚙ (or **Ctrl+,**) covers: theme (**Dark / Light / Midnight**), global interface font family/size, console font family/size, default shell (cmd / PowerShell / WSL), startup behavior (**restore last layout / blank workspace / ask every time**), confirm-on-close, update channel (stable / prerelease), *check for updates now*, dictation model management (select / delete installed models), and configuration export/import.
- **Shortcut reference** — the **?** toolbar button (or **F1**) opens a themed, scrollable cheat sheet of every shortcut and mouse gesture, grouped by task.
- **Portable mode** — run `MultiAI.exe --portable`, or place a file named `portable` (or `portable.txt`) next to the executable, to keep `settings.json`, `layout.json`, saved folders, agents and dictation settings in a `config` folder next to the app instead of `%LOCALAPPDATA%\MultiAI`. The whole config can be bundled into one zip and imported on another machine (dictation model weights are excluded; they re-download on demand).
- **Layout persistence** — the grid size, session names, directories, agent assignments, tags, notes, colors, pin state, and the Tiles/Tabs selection are auto-saved on exit and restored on startup (subject to the startup setting). Saved paths and the agent list persist globally between layouts.
- **Graceful fallback** — if a console ever can't be embedded (for example after a Windows update changes console hosting), the session keeps running and is tracked as *Running (external)*: Stop still works, and the tooltip explains what happened.
- **Helper buttons per session** — open the working directory in Explorer, open it in a standalone terminal (using the configured default shell), or pop the embedded console out to (or back from) its own window. In narrow tiles the three collapse into one **⋯** menu so the headers still fit.
- **Dictation** — a 🎤 button in the toolbar dictates straight into the focused console: click a console, click 🎤, talk, click again and the transcribed text is inserted (as a bracketed paste, so agent TUIs treat it as one chunk). Speech recognition runs fully offline through [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) with NVIDIA's Parakeet TDT 0.6B model (int8): pick **v3** (English + 24 European languages, auto-detected) or **v2** (English-only, best English accuracy) on first use — right-click 🎤 to switch later, or manage installed models in Settings. The ~460 MB model downloads once to the config folder's `asr` subfolder and recordings longer than ~15 s are split at silences before transcription. A **Cancel** link appears in the status bar during transcription or download; Esc cancels a recording, a running download, or an in-flight transcription.
- **Self-update** — on startup MultiAI checks GitHub for a newer release (configurable, including prereleases); when one exists an *Update Available* link appears in the header. One click shows the release notes and updates the app in place: it downloads the release, closes, swaps the executable and restarts.

## Requirements

- Windows 10/11
- [.NET 10 SDK](https://dotnet.microsoft.com/download) (WPF workload)
- At least one CLI coding agent installed and on `PATH` (e.g. `opencode`, `claude`) — or any other console program you add as a custom agent

## Building

```sh
dotnet build -c Release
```

Then run `bin/Release/net10.0-windows/MultiAI.exe`, or publish the self-contained single-file build used by the installer:

```sh
dotnet publish -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o bin/publish
```

## Usage

1. Start from a preset in the **Presets** dropdown, enter a custom grid size in the same dropdown and press **Apply**, or grow the grid with **+ New Window** (Ctrl+Shift+N).
2. In each cell (or via Launch All), pick a working directory and the agent to run. You can also drag a folder from Explorer onto a tile.
3. Press **▶** in a cell to start that session, fill the toolbar agent box and hit **Launch All** to start them all, or **Stop All** to stop everything.
4. Flip **Tiles/Tabs** to work in a single full-size shell with a session list on the right.
5. Click any console to type in it; Ctrl+V pastes into the focused console; the red **✕** closes a session (with confirmation).
6. 🎤 dictates into the focused console: click to start, talk, click again to insert the text. First use downloads the speech model you pick (right-click 🎤 to switch); Esc cancels.
7. Names, paths, and the layout are saved automatically when you close the app.
8. **Ctrl+K** opens the command palette; **Ctrl+,** opens Settings; **F2** edits the current session; **Ctrl+Enter** broadcasts.

## Keyboard shortcuts

| Shortcut | Action |
| --- | --- |
| `Ctrl+K` | Command palette (launch, stop, layouts, view, session actions) |
| `Ctrl+Shift+N` | New session |
| `Ctrl+Enter` | Broadcast one line to every running session |
| `Ctrl+1` … `Ctrl+9` | Focus session N (maximize the tile in Tiles view, select the tab in Tabs view) |
| `Alt+←` / `Alt+→` | Previous / next tab (or focused tile) |
| `F2` | Session properties (name, tag, notes, color, pin) |
| `Esc` | Restore the grid from focus mode; cancel dictation |
| `Ctrl+,` | Settings |
| `F1` | Keyboard shortcut reference (also the **?** toolbar button) |
| Double-click a tile header | Maximize / restore that session |
| Double-click a tile's name | Session properties (same as F2) |

Shortcuts also work while an embedded console has keyboard focus (they are intercepted only when MultiAI is the foreground window and one of its consoles is focused). While a tile is maximized, Esc is reserved for restoring the grid, so the agent TUI does not receive that key.

## Portable mode

`MultiAI.exe --portable` — or a file named `portable` / `portable.txt` next to the executable — stores all JSON config in a `config` folder next to the app instead of `%LOCALAPPDATA%\MultiAI`. Settings → Configuration can export the whole config to a zip and import it elsewhere.

## Security notes

Agent names are validated against a strict whitelist (single command tokens only — no shell metacharacters) before they are ever passed to a command line, both when you add them and again at launch time, since they are interpolated into a shell invocation. Folder paths are quoted when used in launch commands; config import only extracts known JSON file names from an archive.

## License

Released under the [MIT License](LICENSE).
