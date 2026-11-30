"""Original cinematic bed for the MultiAI Shell 60s spot.
Pure numpy; no external samples. 48 kHz stereo WAV.
"""
import numpy as np, wave, os, math

SR = 48000
DUR = 60.0
N = int(SR * DUR)
t = np.arange(N) / SR
rng = np.random.default_rng(20261130)

def smooth(x):
    x = np.clip(x, 0, 1)
    return x * x * (3 - 2 * x)

def seg_fade(n, a, r):
    w = np.ones(n)
    na, nr = min(n, int(a * SR)), min(n, int(r * SR))
    if na:
        w[:na] = smooth(np.linspace(0, 1, na))
    if nr:
        w[-nr:] = smooth(np.linspace(1, 0, nr))
    return w

def add_at(dst, sig, start):
    i = int(start * SR)
    if i >= len(dst):
        return
    j = min(len(dst), i + len(sig))
    dst[i:j] += sig[: j - i]

# ---------------------------------------------------------------- harmony
D3, F3, A3, D4 = 146.83, 174.61, 220.00, 293.66
Bb2, Bb3 = 116.54, 233.08
F2, C3, E3, G3, C4 = 87.31, 130.81, 164.81, 196.00, 261.63
A2 = 110.00

PROG = [
    (0.0, 11.0, [D3, F3, A3, D4]),
    (10.0, 22.0, [Bb2, D3, F3, Bb3]),
    (21.0, 32.0, [F2, A2, C3, F3]),
    (31.0, 42.0, [C3, E3, G3, C4]),
    (41.0, 53.5, [D3, F3, A3, D4]),
    (52.0, 60.1, [Bb2, D3, F3, D4]),
]

padL = np.zeros(N); padR = np.zeros(N)
sub = np.zeros(N)

for start, end, chord in PROG:
    a = max(0, start - 0.9)
    b = min(DUR, end + 0.9)
    i, j = int(a * SR), int(b * SR)
    lt = np.arange(j - i) / SR
    fade = seg_fade(j - i, 1.15, 1.35)
    l = np.zeros(j - i); r = np.zeros(j - i)
    for k, f in enumerate(chord):
        trem = 0.90 + 0.10 * np.sin(2 * np.pi * 0.11 * lt + k * 1.7)
        pan = np.clip(0.5 + (k - 1.5) * 0.18, 0.1, 0.9)
        for det in (-0.0035, 0.0, 0.0035):
            ph = 2 * np.pi * f * (1 + det) * lt + k * 0.9
            v = (0.62 * np.sin(ph) + 0.20 * np.sin(2 * ph + 0.5) +
                 0.07 * np.sin(3 * ph + 1.2))
            l += v * (1 - pan) * 0.5
            r += v * pan * 0.5
    padL[i:j] += (l * trem * fade).astype(np.float64)
    padR[i:j] += (r * trem * fade).astype(np.float64)
    root = chord[0] / 2
    lv = 0.9 + 0.1 * np.sin(2 * np.pi * 0.16 * lt - 0.8)
    s = (0.72 * np.sin(2 * np.pi * root * lt) +
         0.16 * np.sin(2 * np.pi * root * 2 * lt + 0.4) +
         0.05 * np.sin(2 * np.pi * root * 3 * lt + 1.1))
    sub[i:j] += (s * lv * fade).astype(np.float64)

# ---------------------------------------------------------------- arpeggio
arpL = np.zeros(N); arpR = np.zeros(N)
eighth = 60.0 / 96.0 / 2  # 96 bpm, eighth notes
step = 0
tt = 8.0
arp_notes = [D4 * 2, F3 * 4, A3 * 2, D4 * 4, F3 * 2, A3 * 4, D4 * 2, F3 * 2]
while tt < 53.0:
    if 0 < tt < 53.0:
        f = arp_notes[step % len(arp_notes)]
        ln = int(0.9 * SR)
        ltx = np.arange(ln) / SR
        env = np.exp(-ltx * 4.4) * smooth(np.minimum(1, ltx / 0.012))
        v = (0.72 * np.sin(2 * np.pi * f * ltx) +
             0.20 * np.sin(2 * np.pi * f * 2 * ltx + 0.4))
        pan = 0.25 if step % 2 == 0 else 0.75
        add_at(arpL, v * env * (1 - pan) * 0.055, tt)
        add_at(arpR, v * env * pan * 0.055, tt)
    tt += eighth
    step += 1

# ---------------------------------------------------------------- heartbeat kick
kick = np.zeros(N)
beat = 1.25
bt = 9.0
while bt < 53.0:
    ln = int(0.55 * SR)
    ltx = np.arange(ln) / SR
    f = 68 * np.exp(-ltx * 7) + 38
    ph = 2 * np.pi * np.cumsum(f) / SR
    env = np.exp(-ltx * 8.5)
    v = 0.9 * np.sin(ph) * env + 0.12 * rng.normal(0, 1, ln) * np.exp(-ltx * 60)
    add_at(kick, v * 0.20, bt)
    bt += beat

# ---------------------------------------------------------------- fx
fxL = np.zeros(N); fxR = np.zeros(N)

# whooshes into scene changes, boom on the cut
CUTS = [3.75, 12.75, 16.95, 23.55, 29.9, 40.95, 52.9]
for c in CUTS:
    ln = int(1.5 * SR)
    start = c - 1.1
    if start < 0:
        start = 0
        ln = int((c + 0.4) * SR)
    ltx = np.arange(ln) / SR
    n = rng.normal(0, 1, ln)
    # cheap band-pass: smooth and subtract a slower smooth
    k = 240
    ker = np.hanning(k); ker /= ker.sum()
    band = np.convolve(n, ker, mode="same")
    n2 = rng.normal(0, 1, ln)
    band2 = np.convolve(n2, ker, mode="same")
    env = smooth(np.clip(ltx / 0.85, 0, 1)) * np.exp(-np.maximum(0, ltx - 0.95) * 5.0)
    pan = 0.5 + 0.42 * math.sin(c * 1.7)
    add_at(fxL, band * env * (1 - pan) * 0.5, start)
    add_at(fxR, band2 * env * pan * 0.5, start)

    # impact
    ln2 = int(1.4 * SR)
    l2 = np.arange(ln2) / SR
    f2 = 92 * np.exp(-l2 * 6) + 34
    ph2 = 2 * np.pi * np.cumsum(f2) / SR
    boom = np.sin(ph2) * np.exp(-l2 * 5.2) * 0.55
    add_at(fxL, boom * 0.8, c)
    add_at(fxR, boom * 0.8, c)
    hit = rng.normal(0, 1, ln2) * np.exp(-l2 * 22) * 0.10
    add_at(fxL, hit, c)
    add_at(fxR, rng.normal(0, 1, ln2) * np.exp(-l2 * 22) * 0.10, c)

# logo bell at 0.7 and final resolve shimmer at 52.95
for f, at, amp in [(1174.66, 0.7, 0.028), (1468.32, 0.72, 0.020), (880.0, 0.74, 0.018)]:
    ln = int(4.0 * SR)
    lt = np.arange(ln) / SR
    env = np.exp(-lt * 1.15) * smooth(np.minimum(1, lt / 0.02))
    v = (np.sin(2 * np.pi * f * lt) + 0.3 * np.sin(2 * np.pi * f * 2.01 * lt)) * env * amp
    add_at(fxL, v, at)
    add_at(fxR, v * 0.95, at)

for f, at, amp in [(587.33, 52.95, 0.10), (880.0, 52.95, 0.08), (1174.66, 52.97, 0.05), (146.83, 52.95, 0.10)]:
    ln = int(5.0 * SR)
    lt = np.arange(ln) / SR
    env = np.exp(-lt * 0.85) * smooth(np.minimum(1, lt / 0.015))
    v = (np.sin(2 * np.pi * f * lt) + 0.2 * np.sin(2 * np.pi * f * 2 * lt + 0.3)) * env * amp
    add_at(fxL, v, at)
    add_at(fxR, v, at)

# ---------------------------------------------------------------- mix
mixL = padL * 0.50 + sub * 0.48 + arpL + kick + fxL
mixR = padR * 0.50 + sub * 0.48 + arpR + kick + fxR

# gentle high shelf air: add delayed copy for width
d = int(0.017 * SR)
mixR[d:] += mixL[:-d] * 0.10
mixL[d:] += mixR[:-d] * 0.10

# global envelope
master = np.ones(N)
fade_in = int(2.0 * SR)
master[:fade_in] = smooth(np.linspace(0, 1, fade_in))
fade_out_start = int(58.0 * SR)
master[fade_out_start:] = smooth(np.linspace(1, 0, N - fade_out_start)) ** 1.0
mixL *= master
mixR *= master

# soft limiting
peak = max(np.max(np.abs(mixL)), np.max(np.abs(mixR)))
if peak > 0:
    mixL = mixL / peak * 0.72
    mixR = mixR / peak * 0.72
mixL = np.tanh(mixL * 1.15) * 0.92
mixR = np.tanh(mixR * 1.15) * 0.92

stereo = np.stack([mixL, mixR], axis=1)
pcm = np.clip(stereo * 32767, -32768, 32767).astype("<i2")
out = os.path.join(os.path.dirname(os.path.abspath(__file__)), "audio", "music.wav")
with wave.open(out, "wb") as w:
    w.setnchannels(2)
    w.setsampwidth(2)
    w.setframerate(SR)
    w.writeframes(pcm.tobytes())
print("wrote", out, pcm.shape, "peak", float(np.max(np.abs(stereo))))
