# MultiAI Shell — 60 Second Spot

## Narration script

**Voice:** `en-US-AndrewNeural` (Microsoft Edge TTS) — warm, deep, confident male read
**Rate:** `-8%` · **Pitch:** `-8 Hz` · **Length:** 56.2 s · **Lead-in:** 1.2 s

> One window. Every agent.
>
> MultiAI Shell runs opencode, Claude, or any command-line AI agent side by side, in a grid you can shape from one tile to a hundred. Or flip to tabs, and give a single session the whole stage.
>
> Every session gets its own folder, accent color, tag, and notes. Pin the ones that matter. Double-click for focus mode. And press Control K to summon every action from a single command palette.
>
> Broadcast a command to every agent at once. Paste a screenshot straight into the console. Or dictate, hands free, with speech recognition that runs entirely offline.
>
> Cmd, PowerShell or WSL. Three themes. Portable configuration. Automatic updates. Your entire workspace, saved and restored the moment you return.
>
> MultiAI Shell. Supervise your AI workforce, beautifully.

**Word count:** 127 · **Delivery:** ~136 words per minute

---

## Shot list

| Time | Scene | Voice line | On screen |
| --- | --- | --- | --- |
| 0.0–3.75 | Intro | “One window. Every agent.” | Logo reveal, kinetic headline, ghost terminal tiles |
| 3.75–12.75 | The grid | “MultiAI Shell runs opencode, Claude…” | 3D app window settles, 2×2 sessions type, grid grows to 3×3 with an “Up to 100 sessions” badge |
| 12.75–16.95 | Tiles / tabs | “Or flip to tabs…” | Tiles ⇄ Tabs pill slides, one console fills the stage, session rail appears |
| 16.95–23.55 | Session control | “Every session gets its own folder…” | Session properties dialog: folder pulse, accent swatches, tag, notes, pin, duplicate |
| 23.55–29.90 | Total control | “Double-click… Control K…” | Focus mode zoom + Esc restore, command palette opens and filters “launch” |
| 29.90–40.95 | Broadcast / paste / dictate | “Broadcast… Paste… Or dictate…” | Three beats: Ctrl+Shift+B ripple to four terminals, screenshot drop + Ctrl+V, mic waveform + offline transcript |
| 40.95–52.90 | The platform | “Cmd, PowerShell or WSL… Three themes…” | Feature rows light up: shells, themes, portable config, self-update, auto-save & restore |
| 52.90–59.80 | Outro | “MultiAI Shell. Supervise…” | Logo lockup, “Supervise your AI workforce. Beautifully.”, download CTA, fade out |

## Design notes

- 1920×1080, 30 fps, 59.8 s.
- Palette: midnight `#05080f`, brand teal `#4ec9b0`, mint `#8ff5e3`, cool blue `#4b8fd6`, gold `#e5c07b`.
- Type: Bahnschrift (display), Segoe UI (body), Cascadia Mono (terminal).
- Every frame is deterministic: `window.__render(t)` in `video/app.js` drives all motion.
- The app UI is rebuilt in HTML from the real theme colours and layout, not screenshotted, so it can animate.

## Audio

- Narration generated with Microsoft Edge TTS via `edge-tts` (`tts.py`).
- Original cinematic bed generated from scratch with numpy (`music.py`): D-minor pad, sub drone, soft pulse, arpeggio, risers and impacts at the scene cuts.
- Voice delayed 1.2 s to match picture, ducked music via sidechain compression, master to −14 LUFS / −1.5 dBTP.
