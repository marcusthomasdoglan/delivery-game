"""Cuts single footsteps for each kind of ground out of field recordings.

Run: blender -b --factory-startup -P make_footsteps.py -- <folder with the recordings> <output folder> [preview folder]
Blender is only used because it brings numpy and an audio reader. The recordings are not in the repository.
All of them are Creative Commons 0 (checked on their pages on 2026-12-30); the high quality previews were used:
  880335  Footsteps on Wet Grass                     https://freesound.org/s/880335/  (Guy_Personface)
  833012  Footsteps through Leaves Steady Pace       https://freesound.org/s/833012/  (JoelMcDaniel)
  816760  Footsteps rainboots in mud                 https://freesound.org/s/816760/  (YannSauvin)
  459970  Footsteps on hollow wood                   https://freesound.org/s/459970/  (florianreichelt)
  677069  Footsteps stone + sneaker                  https://freesound.org/s/677069/  (xkeril)
  810481  Shallow River Footsteps                    https://freesound.org/s/810481/  (Webb-n-Flow)
"""
import os, sys
import aud
import numpy as np

ARGS = sys.argv[sys.argv.index('--') + 1:]
SOURCE, OUT = ARGS[:2]
PREVIEW = ARGS[2] if len(ARGS) > 2 else None
RATE, N, HOP, COUNT = 44100, 1024, 256, 8
WINDOW = np.hanning(N + 1)[:N]
FREQ = np.fft.rfftfreq(N, 1 / RATE)
# name: recording, low cut Hz, high cut Hz, length in seconds, loudness of the loudest 50 ms in dB
GROUNDS = {
    'Grass': ('880335', 110, 9000, .34, -23),
    'Leaves': ('833012', 120, 11000, .40, -22),
    'Mud': ('816760', 70, 8000, .42, -21),
    'Stone': ('677069', 70, 9000, .30, -22),
    'Wood': ('459970', 60, 8000, .34, -20),
    'Water': ('810481', 90, 9000, .46, -20),
}
# A bird sings over these, seconds into the recording.
SKIP = {'Water': [4.3]}


def load(name):
    sound = aud.Sound(os.path.join(SOURCE, name + '.ogg')); rate = sound.specs[0]
    a = sound.data().astype(np.float64).mean(1)
    if rate != RATE:
        if rate > RATE:  # Nothing above the new limit may fold back.
            f = np.fft.rfft(a); f[np.fft.rfftfreq(len(a), 1 / rate) > RATE * .47] = 0; a = np.fft.irfft(f, len(a))
        a = np.interp(np.arange(int(len(a) * RATE / rate)) * rate / RATE, np.arange(len(a)), a)
    return a


def spectra(a):
    return np.array([np.fft.rfft(a[i:i + N] * WINDOW) for i in range(0, len(a) - N, HOP)])


def clean(a, low, high):
    """Cuts rumble and hiss, and turns down whatever is there all the time between the steps."""
    s = spectra(a); power = np.abs(s); noise = np.percentile(power, 20, axis=0) * 2.2
    gain = np.clip(1 - (noise / np.maximum(power, 1e-9)) ** 2, .06, 1)
    for _ in range(2): gain[1:-1] = (gain[:-2] + 2 * gain[1:-1] + gain[2:]) / 4
    gain = gain / (1 + (low / np.maximum(FREQ, 1)) ** 4) / (1 + (FREQ / high) ** 6)
    out = np.zeros(len(a)); weight = np.zeros(len(a))
    for k, i in enumerate(range(0, len(a) - N, HOP)):
        out[i:i + N] += np.fft.irfft(s[k] * gain[k]) * WINDOW; weight[i:i + N] += WINDOW ** 2
    return out / np.maximum(weight, .2)


def loud(a, seconds=.05):
    n = int(seconds * RATE); power = np.convolve(a ** 2, np.ones(n) / n, 'same')
    return 10 * np.log10(max(power.max(), 1e-12))


def onsets(a):
    hop = int(RATE * .005); level = np.array([(a[i:i + hop] ** 2).mean() for i in range(0, len(a) - hop, hop)])
    db = np.convolve(10 * np.log10(np.maximum(level, 1e-12)), np.ones(4) / 4, 'same')
    floor, top = np.percentile(db, 25), np.percentile(db, 97); bar = floor + (top - floor) * .6; found = []; i = 12
    while i < len(db) - 40:
        if db[i] > bar and db[max(0, i - 10):i - 2].min() < bar - 3:
            begin = i
            while begin > 0 and i - begin < 8 and db[begin - 1] < db[begin]: begin -= 1
            found.append(begin * hop); i += 50
        else: i += 1
    return found


def cut(name):
    recording, low, high, seconds, target = GROUNDS[name]
    a = clean(load(recording), low, high); n = int(seconds * RATE); lead = int(.006 * RATE); steps = []
    starts = onsets(a)
    for k, i in enumerate(starts):
        if i < lead or i + n > len(a) or any(abs(i / RATE - t) < .1 for t in SKIP.get(name, [])): continue
        # The next step must not be heard in this one.
        room = min(n, (starts[k + 1] - i if k + 1 < len(starts) else n) - int(.02 * RATE))
        if room < n * .75: continue
        # Begin right at the first real hit, so the sound comes with the foot.
        hop = RATE // 400; rise = np.sqrt(np.convolve(a[i:i + room] ** 2, np.ones(hop * 3) / hop / 3, 'same')); i += max(0, int(np.argmax(rise > rise.max() * .4)) - int(.008 * RATE))
        room = min(room, len(a) - i, (starts[k + 1] - i if k + 1 < len(starts) else n) - int(.02 * RATE)); fade = int(room * .45)
        if room < n * .7: continue
        b = a[i - lead:i - lead + room].copy()
        b[:lead] *= np.linspace(0, 1, lead); b[-fade:] *= np.cos(np.linspace(0, np.pi / 2, fade)) ** 2
        peak = np.argmax(np.abs(b)) / RATE
        if peak > .16: continue  # Starts too softly: the sound would come after the foot.
        tone = np.abs(spectra(np.pad(b, (0, N)))).mean(0); bands = [tone[(FREQ >= f) & (FREQ < f * 2)].mean() for f in (90, 180, 360, 720, 1440, 2880, 5760)]
        bands = 20 * np.log10(np.array(bands) + 1e-9)
        steps.append((b, loud(b), bands - bands.mean(), i / RATE))
    # The most typical ones: no scrapes, coughs or stumbles.
    level = np.median([s[1] for s in steps]); shape = np.median([s[2] for s in steps], axis=0)
    odd = [abs(s[1] - level) + np.abs(s[2] - shape).mean() * 1.5 for s in steps]
    best = sorted(np.argsort(odd)[:COUNT]); assert len(best) == COUNT, f'{name}: only {len(best)} good steps'
    result = []
    for k in best:
        b = steps[k][0] * 10 ** ((target - steps[k][1]) / 20); peak = np.abs(b).max()
        if peak > .8: b = np.tanh(b / .8) * .8
        result.append(b)
    print(f'STEP {name}: {len(starts)} heard, {len(steps)} usable, kept at {[round(steps[k][3], 1) for k in best]}, peaks {[round(float(np.abs(b).max()), 2) for b in result]}, loudest after {[int(np.argmax(np.abs(b)) / RATE * 1000) for b in result]} ms')
    return result


def save(a, path, codec=aud.CODEC_VORBIS, container=aud.CONTAINER_OGG, rate=160000):
    if os.path.exists(path): os.remove(path)
    aud.Sound.buffer(a.astype(np.float32)[:, None], RATE).write(path, RATE, 1, aud.FORMAT_FLOAT32, container, codec, rate)


os.makedirs(OUT, exist_ok=True); rng = np.random.default_rng(5); walk = []; sheet = {}
for name in GROUNDS:
    if not os.path.exists(os.path.join(SOURCE, GROUNDS[name][0] + '.ogg')): print('STEP missing', name); continue
    steps = cut(name); sheet[name] = steps
    for k, b in enumerate(steps): save(b, os.path.join(OUT, f'Step{name}{k + 1}.ogg'))
    part = np.zeros(int(7.2 * RATE)); at = 0.0; last = -1
    while at < 6.4:  # Four seconds of walking, then running.
        k = int(rng.integers(COUNT)); k = (k + 1) % COUNT if k == last else k; last = k; b = steps[k] * rng.uniform(.85, 1) * (.6 if at < 4 else 1)
        i = int(at * RATE); part[i:i + len(b)] += b; at += .467 if at < 4 else .333
    walk.append(part)
if PREVIEW:
    os.makedirs(PREVIEW, exist_ok=True)
    save(np.concatenate(walk), os.path.join(PREVIEW, 'footsteps-preview.mp3'), aud.CODEC_MP3, aud.CONTAINER_MP3, 192000)
    import bpy
    rows = []
    for name, steps in sheet.items():
        cells = []
        for b in steps:
            b = np.pad(b, (0, max(0, int(.56 * RATE) - len(b))))[:int(.56 * RATE)]
            s = 20 * np.log10(np.abs(spectra(np.pad(b, (N // 2, N)))) + 1e-6)[:, :256]; s = np.clip((s + 45) / 65, 0, 1).T
            wave = np.zeros((60, s.shape[1])); e = [np.abs(b[int(i * len(b) / s.shape[1]):int((i + 1) * len(b) / s.shape[1])]).max() for i in range(s.shape[1])]
            for x, v in enumerate(e): wave[:max(1, int(v * 60)), x] = 1
            cells.append(np.pad(np.vstack([wave, s]), 2, constant_values=.4))
        rows.append(np.hstack(cells))
    # The first ground is on top.
    image = np.vstack(rows[::-1]); image = np.repeat(image, 2, axis=1); h, w = image.shape
    pic = bpy.data.images.new('steps', w, h); pixels = np.ones((h, w, 4), np.float32); pixels[..., :3] = image[..., None]
    pic.pixels.foreach_set(pixels.ravel()); pic.filepath_raw = os.path.join(PREVIEW, 'steps.png'); pic.file_format = 'PNG'; pic.save()
