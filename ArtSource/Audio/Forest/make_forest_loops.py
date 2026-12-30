"""Mixes the forest ambience loops (day birds, night crickets, wind) from field recordings.

Run: blender -b --factory-startup -P make_forest_loops.py -- <folder with the recordings> <output folder>
Blender is only used because it brings numpy and an audio reader. The recordings are not in the repository.
All of them are Creative Commons 0 (checked on their pages on 2026-12-29); the high quality previews were used:
  619264  Day Time Sounds in Malaysian Jungle, paulprit         https://freesound.org/s/619264/
  676675  Forest atmosphere in the morning, Amazon, felix.blume https://freesound.org/s/676675/
  175020  AMBIENCE NIGHT FIELD CRICKET 01, sengjinn             https://freesound.org/s/175020/
  670328  Forest clearing at night, Amazon, felix.blume         https://freesound.org/s/670328/
  546526, 546527  WIND AND LEAVES 3 and 2, SamuelGremaud        https://freesound.org/s/546526/ and /546527/
"""
import os, sys
import aud
import numpy as np

SOURCE, OUT = sys.argv[-2:]
RATE, N, HOP = 48000, 4096, 1024
WINDOW = np.hanning(N + 1)[:N]
FREQ = np.fft.rfftfreq(N, 1 / RATE)


def load(name, start=0, seconds=None):
    a = aud.Sound(os.path.join(SOURCE, name + '.ogg')).data().astype(np.float64)
    i = int(start * RATE)
    return a[i:i + int(seconds * RATE)] if seconds else a[i:]


def smooth(x, size):
    pad = np.pad(x, size, mode='edge')
    return np.convolve(pad, np.ones(size) / size, 'same')[size:-size]


def shape(a, low, high, calm=0.0):
    """Keeps low..high Hz softly. calm (0..1) turns down tones that never stop, so an endless loop does not whistle."""
    gain = 1 / (1 + (low / np.maximum(FREQ, 1)) ** 4) / (1 + (FREQ / high) ** 4)
    out = np.zeros_like(a); weight = np.zeros(len(a)); starts = range(0, len(a) - N, HOP)
    if calm:
        level = np.median([np.abs(np.fft.rfft(a[i:i + N].mean(1) * WINDOW)) for i in starts[::8]], axis=0) + 1e-9
        octave = [np.median(level[(FREQ >= f / 2) & (FREQ <= f * 2 + 50)]) for f in FREQ]
        gain = gain * smooth(np.clip(np.array(octave) / level, .03, 1) ** calm, 5)
    for i in starts:
        for c in range(2):
            out[i:i + N, c] += np.fft.irfft(np.fft.rfft(a[i:i + N, c] * WINDOW) * gain) * WINDOW
        weight[i:i + N] += WINDOW ** 2
    return (out / np.maximum(weight, .2)[:, None])[N:-N]


def level(a, target):
    return a * 10 ** (target / 20) / (np.sqrt((a ** 2).mean()) + 1e-9)


def even(a, amount, seconds):
    """Pulls loud and quiet moments together."""
    size = int(seconds * RATE); power = smooth((a ** 2).mean(1)[::480], max(1, size // 480))
    slow = np.interp(np.arange(len(a)), np.arange(len(power)) * 480, np.sqrt(np.maximum(power, 1e-12)))
    return a * ((np.median(slow) / np.maximum(slow, np.median(slow) * .1)) ** amount)[:, None]


def loop(a, seconds, fade):
    """The end flows into the start with an equal power crossfade."""
    n, f = int(seconds * RATE), int(fade * RATE); a = a[:n + f]
    assert len(a) == n + f, 'recording too short'
    k = np.linspace(0, np.pi / 2, f)[:, None]; b = a[:n].copy()
    b[:f] = a[:f] * np.sin(k) + a[n:] * np.cos(k)
    return b


def save(a, name, target):
    a = level(a, target); peak = np.abs(a).max()
    if peak > .7: a = np.tanh(a / .7) * .7
    path = os.path.join(OUT, name + '.ogg')
    if os.path.exists(path): os.remove(path)
    aud.Sound.buffer(a.astype(np.float32), RATE).write(path, RATE, 2, aud.FORMAT_FLOAT32, aud.CONTAINER_OGG, aud.CODEC_VORBIS, 160000)
    print(f'{name}: {len(a) / RATE:.0f} s, peak {peak:.2f}, {os.path.getsize(path) / 1e6:.1f} MB')


# The first minute and a half has loud insects close to the microphone; after that it is calm birdsong.
day = loop(even(shape(load('619264', 96, 92), 700, 9000, .5), .6, 1.5), 84, 6)
morning = loop(shape(load('676675', 60, 92), 500, 9000, 1), 84, 6)
save(level(day, -30) + level(morning, -40), 'ForestDay', -24)

near = loop(shape(load('175020', 0, 60), 900, 7000, .6), 52, 6)
far = loop(shape(load('670328', 5, 60), 700, 7000, .9), 52, 6)
save(level(near, -30) + level(far, -38), 'ForestNight', -24)

# 546527 has a hard cut at 36.5 s, so only the part before it is used.
one = loop(even(shape(load('546527', 1.8, 34.6), 90, 4500), .75, 2), 28, 6)
two = loop(even(shape(load('546526', 16, 34.6), 90, 4500), .75, 2), 28, 6)
save(level(one, -30) + level(np.roll(two, RATE * 11, 0), -32), 'ForestWind', -24)
