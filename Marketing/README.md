# Marketing kit

A 60-second, 1080p product spot for MultiAI Shell, generated entirely from source.

**Final video:** [`MultiAI-Shell-60s.webm`](MultiAI-Shell-60s.webm) — 1920×1080, 30 fps, 59.8 s, VP9 + Opus, 11.6 MB

**Poster:** [`poster.png`](poster.png)

## What's here

| Path | Purpose |
| --- | --- |
| `script.md` | Narration script, voice direction and full shot list |
| `narration.txt` | Plain text fed to Microsoft Edge TTS |
| `tts.py` | Generates `audio/narration.mp3` with `edge-tts` |
| `music.py` | Synthesises the original cinematic music bed (`audio/music.wav`) |
| `video/index.html` | 1920×1080 motion stage |
| `video/style.css` | UI, type and scene styling |
| `video/app.js` | Deterministic `window.__render(t)` animation engine |
| `video/render.js` | Captures every frame through headless Chromium |
| `video/preview.js` | Renders selected stills for review |
| `video/rerender.js` | Re-renders only the frames around scene cuts after a transition tweak |
| `audio/` | Narration MP3 + word timings; music bed and final mix (48 kHz WAV, generated) |

## Rebuild

Requires Python (`pip install edge-tts numpy Pillow`), `ffmpeg`, and Node.js — run `npm i playwright` in this folder, or point `PW_PATH` at an existing Playwright module (see note at the bottom).

From this folder:

```powershell
# 1. Narration — deep ad read, 56.2 s
python tts.py

# 2. Original music bed — 60 s
python music.py

# 3. Voice track: 1.2 s picture lead-in, EQ + gentle compression
ffmpeg -y -i audio/narration.mp3 `
  -af "adelay=1200|1200,apad=pad_dur=4,highpass=f=70,acompressor=threshold=0.12:ratio=2.2:attack=8:release=180" `
  -ar 48000 -ac 2 audio/voice.wav

# 4. Mix: music under the voice, sidechain duck, then -14 LUFS
ffmpeg -y -i audio/voice.wav -i audio/music.wav -filter_complex `
  "[1:a]volume=0.28,highpass=f=28[music];[music][0:a]sidechaincompress=threshold=0.02:ratio=6:attack=25:release=500[duck];[duck][0:a]amix=inputs=2:duration=longest:normalize=0,alimiter=limit=0.95[out]" `
  -map "[out]" -ar 48000 -ac 2 audio/mix_raw.wav

ffmpeg -y -i audio/mix_raw.wav `
  -af "loudnorm=I=-14:TP=-1.5:LRA=11:measured_I=-23.66:measured_TP=-8.13:measured_LRA=3.50:measured_thresh=-33.83:offset=0.00:linear=true" `
  -ar 48000 -ac 2 audio/mix.wav

# 5. Frames — about 6–8 minutes at 30 fps / 1080p
cd video
node render.js
cd ..

# 6. Encode WebM
ffmpeg -y -framerate 30 -i video/frames/f%05d.jpg -i audio/mix.wav `
  -filter_complex "[1:a]afade=t=out:st=59.3:d=0.5[a]" `
  -map 0:v -map "[a]" `
  -c:v libvpx-vp9 -crf 24 -b:v 0 -row-mt 1 -tile-columns 2 -cpu-used 3 -g 60 `
  -pix_fmt yuv420p -c:a libopus -b:a 192k -shortest `
  -metadata title="MultiAI Shell — One Window. Every Agent." `
  MultiAI-Shell-60s.webm
```

The capture scripts (`render.js`, `preview.js`, `rerender.js`) resolve Playwright through the `PW_PATH` environment variable and fall back to `require('playwright')`. On a clean checkout either install Playwright (`npm i playwright`) or point `PW_PATH` at an existing `playwright` module — e.g. the one bundled with the OpenCode Playwright MCP. `video/assets/make_grain.py` regenerates `grain.png` in place.

The motion stage has no CSS animations or timers: each frame is a pure function of `t`, so captures are frame-exact and reproducible.
