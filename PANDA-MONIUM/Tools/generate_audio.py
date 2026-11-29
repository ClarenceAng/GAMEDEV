"""Generates PANDA-MONIUM's original audio and the matching note chart.

Everything is synthesised from simple maths (sines, filtered noise, envelopes), so there are no
licensing questions and every run produces identical files. Re-run after changing anything here:

    python Tools/generate_audio.py

Outputs (Unity re-imports changed files automatically):
    Assets/Audio/Sfx/UiClick.wav          menu click
    Assets/Audio/Sfx/PandaShush.wav       the panda's "shhh" (warning before the muffle sabotage)
    Assets/Audio/Sfx/HitPerfect.wav       hit sounds (a bright and a softer wood-block tick)
    Assets/Audio/Sfx/HitGood.wav
    Assets/Audio/Sfx/Miss.wav             a dull "bonk"
    Assets/Audio/Sfx/PandaGiggle.wav      the panda's giggle (lane shift warning)
    Assets/Audio/Sfx/BoardWhoosh.wav      the board being flung
    Assets/Audio/Sfx/BoardSlap.wav        the board slapping down on a keycap
    Assets/Audio/Music/JungleGroove.wav   the level's song (120 BPM, about 74 s)
    Assets/Charts/JungleGroove.json       the note chart, derived from the same melody as the song

The chart is written from the same note lists as the music, so notes land exactly on what you hear.
To swap in a different song later, replace the WAV and write a chart for it in the same JSON format:
    { "title": ..., "bpm": ..., "offsetSeconds": <time of beat 0 in the audio>, "notes": [{"beat": b, "lane": l}, ...] }
"""

import json
import math
import struct
import wave
from pathlib import Path

import numpy as np

SAMPLE_RATE = 44100
ROOT = Path(__file__).resolve().parent.parent
SFX_DIR = ROOT / "Assets" / "Audio" / "Sfx"
MUSIC_DIR = ROOT / "Assets" / "Audio" / "Music"
CHART_DIR = ROOT / "Assets" / "Charts"

# ---------------------------------------------------------------------------------------------
# Song structure. 120 BPM, 4/4, beat 0 at the very start of the file (offsetSeconds = 0).
# ---------------------------------------------------------------------------------------------
BPM = 120
BEAT = 60.0 / BPM            # 0.5 s
BAR = 4 * BEAT               # 2.0 s
LANES = 4
MIN_SAME_LANE_GAP = 0.33     # s; keeps a lane's hit windows (+/-0.16 s) from overlapping

# (name, first bar, bar count). The two-bar "breather" sections are deliberately sparse: Phase 4-6
# sabotage telegraphs will be scheduled there so the panda never acts on top of a dense pattern.
SECTIONS = [
    ("intro", 0, 2),        # drums only, count-in
    ("verse", 2, 8),        # melody A, about one note per beat
    ("breather1", 10, 2),
    ("chorus", 12, 8),      # melody B, some eighth notes
    ("breather2", 20, 2),
    ("verse2", 22, 8),      # melody A with eighth-note fills
    ("breather3", 30, 2),
    ("finale", 32, 4),      # melody B with chords on the downbeats
]
SONG_BARS = 36
FINAL_HIT_BEAT = SONG_BARS * 4      # beat 144 = 72.0 s: last chord
TAIL_SECONDS = 2.0
LENGTH_SECONDS = FINAL_HIT_BEAT * BEAT + TAIL_SECONDS   # 74.0 s

# Chord per bar, cycling every 4 bars: Am - F - C - G. (bass root MIDI, pad chord MIDI)
CHORDS = [(45, (57, 60, 64)), (41, (53, 57, 60)), (48, (60, 64, 67)), (43, (55, 59, 62))]

# Two-bar melody phrases: (beat offset within the phrase, MIDI pitch). A minor pentatonic.
A1 = [(0, 69), (1, 72), (2, 74), (3, 72), (4, 69), (5, 67), (6, 64), (7, 67)]
A2 = [(0, 64), (1, 67), (2, 69), (3, 72), (4, 74), (6, 72), (7, 69)]
B1 = [(0, 72), (1, 74), (1.5, 76), (2, 74), (3, 72), (4, 69), (5, 72), (5.5, 74), (6, 72), (7, 69)]
B2 = [(0, 67), (0.5, 69), (1, 72), (2, 69), (3, 67), (4, 64), (5, 67), (6, 69), (6.5, 72), (7, 69)]
A1F = [(0, 69), (1, 72), (1.5, 74), (2, 76), (3, 74), (4, 72), (4.5, 69), (5, 67), (6, 64), (6.5, 67), (7, 69)]
A2F = [(0, 64), (0.5, 67), (1, 69), (2, 72), (2.5, 74), (3, 76), (4, 74), (5, 72), (5.5, 69), (6, 67), (7, 69)]

# Melody pitch -> preferred lane (low notes left, high notes right).
PITCH_LANE = {64: 0, 67: 0, 69: 1, 72: 2, 74: 3, 76: 3}


def midi_hz(m: float) -> float:
    return 440.0 * 2 ** ((m - 69) / 12)


# ---------------------------------------------------------------------------------------------
# Score: lists of musical events in beats, shared by the audio renderer and the chart writer.
# ---------------------------------------------------------------------------------------------
def build_score():
    melody, bongos, chords_on = [], [], []   # (beat, pitch) / (beat, high?) / beats with a chart chord

    def phrase(start_bar, notes):
        for b, p in notes:
            melody.append((start_bar * 4 + b, p))

    for name, first, count in SECTIONS:
        if name == "verse":
            for i, ph in enumerate([A1, A2, A1, A2]):
                phrase(first + 2 * i, ph)
        elif name == "chorus":
            for i, ph in enumerate([B1, B2, B1, B2]):
                phrase(first + 2 * i, ph)
        elif name == "verse2":
            for i, ph in enumerate([A1F, A2F, A1F, A2F]):
                phrase(first + 2 * i, ph)
        elif name == "finale":
            for i, ph in enumerate([B1, B2]):
                phrase(first + 2 * i, ph)
            for bar in range(first, first + count):
                chords_on.append(bar * 4)
        elif name.startswith("breather"):
            for bar in range(first, first + count):
                bongos.append((bar * 4, False))
                bongos.append((bar * 4 + 2, True))
    return melody, bongos, chords_on


# ---------------------------------------------------------------------------------------------
# Chart
# ---------------------------------------------------------------------------------------------
def build_chart(melody, bongos, chords_on):
    events = []  # (beat, preferred lane)
    for beat, pitch in melody:
        events.append((beat, PITCH_LANE[pitch]))
    for beat, high in bongos:
        events.append((beat, 2 if high else 1))
    events.sort()

    last_time = [-1e9] * LANES
    notes = []

    def place(beat, preferred, taken):
        t = beat * BEAT
        # Nearest lane to the preferred one whose previous note is far enough away.
        for lane in sorted(range(LANES), key=lambda l: (abs(l - preferred), l)):
            if lane not in taken and t - last_time[lane] >= MIN_SAME_LANE_GAP:
                last_time[lane] = t
                notes.append({"beat": beat, "lane": lane})
                return lane
        raise ValueError(f"no free lane at beat {beat}")

    for beat, preferred in events:
        lane = place(beat, preferred, taken=set())
        if beat in chords_on:
            place(beat, (lane + 2) % LANES, taken={lane})   # chord partner on the opposite side

    # Final chord: both outer lanes.
    place(FINAL_HIT_BEAT, 0, taken=set())
    place(FINAL_HIT_BEAT, 3, taken={0})

    notes.sort(key=lambda n: (n["beat"], n["lane"]))
    return {"title": "Jungle Groove", "bpm": BPM, "offsetSeconds": 0.0, "notes": notes}


def write_chart(path: Path, chart: dict) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    # One note per line keeps the file easy to read and diff.
    lines = [f'        {{"beat": {n["beat"]:g}, "lane": {n["lane"]}}}' for n in chart["notes"]]
    text = (
        "{\n"
        f'    "title": "{chart["title"]}",\n'
        f'    "bpm": {chart["bpm"]},\n'
        f'    "offsetSeconds": {chart["offsetSeconds"]},\n'
        '    "notes": [\n' + ",\n".join(lines) + "\n    ]\n}\n"
    )
    path.write_text(text, encoding="utf-8", newline="\n")
    json.loads(text)  # sanity check
    print(f"wrote {path.relative_to(ROOT)} ({len(chart['notes'])} notes)")


# ---------------------------------------------------------------------------------------------
# Instruments
# ---------------------------------------------------------------------------------------------
RNG = np.random.default_rng(1234)  # fixed seed: identical noise every run


def t_axis(seconds):
    return np.arange(int(seconds * SAMPLE_RATE)) / SAMPLE_RATE


def attack(sig, ms=2.0):
    n = min(len(sig), int(SAMPLE_RATE * ms / 1000))
    sig[:n] *= np.linspace(0.0, 1.0, n)
    return sig


def highpass(x, cutoff):
    # One-pole low-pass subtracted from the input: a cheap high-pass.
    a = math.exp(-2 * math.pi * cutoff / SAMPLE_RATE)
    low = np.empty_like(x)
    acc = 0.0
    for i, v in enumerate(x):
        acc = (1 - a) * v + a * acc
        low[i] = acc
    return x - low


def marimba(freq):
    t = t_axis(0.9)
    s = np.sin(2 * np.pi * freq * t) * np.exp(-t * 6.5)
    s += 0.35 * np.sin(2 * np.pi * freq * 4.0 * t) * np.exp(-t * 28)   # marimba's bright 4th partial
    s += 0.12 * np.sin(2 * np.pi * freq * 9.9 * t) * np.exp(-t * 70)   # mallet "tock"
    return attack(s, 1.5)


def kick():
    t = t_axis(0.4)
    f = 46 + 90 * np.exp(-t * 32)
    s = np.sin(2 * np.pi * np.cumsum(f) / SAMPLE_RATE) * np.exp(-t * 8)
    return attack(s, 1.0)


CLACK_NOISE = highpass(RNG.standard_normal(int(0.12 * SAMPLE_RATE)), 1500)


def clack():
    t = t_axis(0.12)
    s = 0.6 * CLACK_NOISE * np.exp(-t * 45)
    s += 0.5 * np.sin(2 * np.pi * 1750 * t) * np.exp(-t * 70)
    s += 0.5 * np.sin(2 * np.pi * 210 * t) * np.exp(-t * 35)
    return attack(s, 0.5)


SHAKER_NOISE = highpass(RNG.standard_normal(int(0.06 * SAMPLE_RATE)), 5000)


def shaker():
    t = t_axis(0.06)
    return SHAKER_NOISE * np.exp(-t * 80) * np.minimum(1.0, t / 0.004)


def bongo(freq):
    t = t_axis(0.35)
    f = freq * (1 + 0.25 * np.exp(-t * 40))
    return attack(np.sin(2 * np.pi * np.cumsum(f) / SAMPLE_RATE) * np.exp(-t * 14), 0.8)


def bass(freq, seconds):
    t = t_axis(seconds)
    s = np.sin(2 * np.pi * freq * t) + 0.3 * np.sin(2 * np.pi * 2 * freq * t)
    env = np.exp(-t * 2.5) * np.minimum(1.0, (seconds - t) / 0.05)
    return attack(np.tanh(1.5 * s) * env, 3.0)


def pad(midis, seconds):
    t = t_axis(seconds)
    s = sum(np.sin(2 * np.pi * midi_hz(m) * t) + 0.5 * np.sin(2 * np.pi * midi_hz(m) * 1.003 * t) for m in midis)
    env = np.minimum(1.0, t / 0.35) * np.minimum(1.0, (seconds - t) / 0.4)
    return s * env


def crash():
    t = t_axis(2.0)
    return highpass(RNG.standard_normal(len(t)), 3000) * np.exp(-t * 2.2)


# ---------------------------------------------------------------------------------------------
# Render
# ---------------------------------------------------------------------------------------------
def render_song(melody, bongos):
    mix = np.zeros(int(LENGTH_SECONDS * SAMPLE_RATE))

    def add(sig, beat, gain):
        start = int(round(beat * BEAT * SAMPLE_RATE))
        end = min(len(mix), start + len(sig))
        if start < end:
            mix[start:end] += gain * sig[: end - start]

    k, c, sh = kick(), clack(), shaker()
    for bar in range(SONG_BARS):
        b0 = bar * 4
        root, chord = CHORDS[bar % 4]
        # Drums: kick on 1 and 3 (plus a pickup before 3 outside the intro), bamboo clack on 2 and 4.
        add(k, b0, 0.9)
        add(k, b0 + 2, 0.9)
        if bar >= 2:
            add(k, b0 + 1.5, 0.45)
        add(c, b0 + 1, 0.55)
        add(c, b0 + 3, 0.55)
        for e in range(8):
            add(sh, b0 + e * 0.5, 0.18 if e % 2 == 0 else 0.1)
        if bar >= 2:
            add(bass(midi_hz(root), 0.9), b0, 0.5)
            add(bass(midi_hz(root), 0.4), b0 + 1.5, 0.35)
            add(bass(midi_hz(root + 12), 0.4), b0 + 2.5, 0.3)
            add(pad(chord, BAR), b0, 0.05)

    marimba_cache = {}
    for beat, pitch in melody:
        if pitch not in marimba_cache:
            marimba_cache[pitch] = marimba(midi_hz(pitch))
        add(marimba_cache[pitch], beat, 0.42)
    for beat, high in bongos:
        add(bongo(330 if high else 220), beat, 0.6)

    # Final chord + crash on the last beat.
    add(k, FINAL_HIT_BEAT, 1.0)
    add(crash(), FINAL_HIT_BEAT, 0.25)
    add(bass(midi_hz(45), 1.8), FINAL_HIT_BEAT, 0.55)
    for m in (69, 72, 76):
        add(marimba(midi_hz(m)), FINAL_HIT_BEAT, 0.35)

    mix = np.tanh(mix * 1.1)          # gentle soft clip
    return mix * (0.89 / np.max(np.abs(mix)))


def ui_click():
    """A short wooden 'tok' for menu buttons and the volume slider."""
    t = t_axis(0.07)
    tone = 0.6 * np.sin(2 * np.pi * 880 * t) + 0.4 * np.sin(2 * np.pi * 1320 * t)
    return 0.55 * np.exp(-t * 70.0) * tone


def panda_shush():
    """A breathy 'shhh': band-limited noise with a swell, a little wobble and a soft tail."""
    rng = np.random.default_rng(77)   # its own seed, so the song's noise is unchanged
    seconds = 0.95
    t = t_axis(seconds)
    noise = highpass(rng.standard_normal(len(t)), 1800)
    smooth = np.convolve(noise, np.ones(6) / 6, mode="same")       # take the harsh top off
    swell = np.minimum(1.0, t / 0.12) * np.exp(-np.maximum(0.0, t - 0.55) * 9.0)
    wobble = 1.0 + 0.25 * np.sin(2 * np.pi * 5.0 * t)
    sig = smooth * swell * wobble
    return 0.8 * sig / np.max(np.abs(sig))


def wood_tick(freq, decay, gain):
    """A short wood-block tick: two inharmonic partials and a click."""
    t = t_axis(0.12)
    s = np.sin(2 * np.pi * freq * t) + 0.5 * np.sin(2 * np.pi * freq * 2.76 * t)
    s *= np.exp(-t * decay)
    s[:40] += np.linspace(0.6, 0.0, 40)
    return gain * attack(s, 0.4) / np.max(np.abs(s))


def miss_bonk():
    """A dull, slightly downward 'bonk'."""
    t = t_axis(0.25)
    f = 180 * (1 - 0.35 * t / 0.25)
    s = np.sin(2 * np.pi * np.cumsum(f) / SAMPLE_RATE) * np.exp(-t * 18)
    s += 0.3 * np.sin(2 * np.pi * np.cumsum(f * 1.5) / SAMPLE_RATE) * np.exp(-t * 30)
    return 0.6 * attack(s, 1.0) / np.max(np.abs(s))


def panda_giggle():
    """Five quick, rising 'hee' syllables: a vowel-ish buzz with vibrato."""
    out = np.zeros(int(0.9 * SAMPLE_RATE))
    for i in range(5):
        t = t_axis(0.12)
        f0 = 520 + 60 * i + 25 * np.sin(2 * np.pi * 14 * t)
        phase = 2 * np.pi * np.cumsum(f0) / SAMPLE_RATE
        voice = np.sin(phase) + 0.5 * np.sin(2 * phase) + 0.25 * np.sin(3 * phase)
        env = np.sin(np.pi * t / 0.12) ** 2
        start = int(i * 0.16 * SAMPLE_RATE)
        out[start:start + len(t)] += voice * env
    return 0.6 * out / np.max(np.abs(out))


def board_whoosh():
    """Air rushing past: noise swept through a rising then falling band."""
    rng = np.random.default_rng(31)
    t = t_axis(0.5)
    noise = rng.standard_normal(len(t))
    bright = highpass(noise, 600)
    swell = np.sin(np.pi * t / 0.5) ** 2
    s = np.convolve(bright, np.ones(12) / 12, mode="same") * swell
    return 0.6 * s / np.max(np.abs(s))


def board_slap():
    """A wooden slap: noise burst plus a low knock."""
    rng = np.random.default_rng(32)
    t = t_axis(0.3)
    noise = highpass(rng.standard_normal(len(t)), 900) * np.exp(-t * 60)
    knock = np.sin(2 * np.pi * 140 * t) * np.exp(-t * 22) + 0.5 * np.sin(2 * np.pi * 310 * t) * np.exp(-t * 35)
    s = 0.7 * noise + knock
    return 0.8 * attack(s, 0.3) / np.max(np.abs(s))


def write_wav(path: Path, samples) -> None:
    """Writes samples in [-1, 1] as a 16-bit mono WAV."""
    path.parent.mkdir(parents=True, exist_ok=True)
    pcm = (np.clip(samples, -1.0, 1.0) * 32767).astype("<i2")
    with wave.open(str(path), "wb") as wav:
        wav.setnchannels(1)
        wav.setsampwidth(2)
        wav.setframerate(SAMPLE_RATE)
        wav.writeframes(pcm.tobytes())
    print(f"wrote {path.relative_to(ROOT)} ({len(samples) / SAMPLE_RATE:.2f}s)")


if __name__ == "__main__":
    write_wav(SFX_DIR / "UiClick.wav", ui_click())
    write_wav(SFX_DIR / "PandaShush.wav", panda_shush())
    write_wav(SFX_DIR / "HitPerfect.wav", wood_tick(1400, 55, 0.55))
    write_wav(SFX_DIR / "HitGood.wav", wood_tick(1000, 70, 0.4))
    write_wav(SFX_DIR / "Miss.wav", miss_bonk())
    write_wav(SFX_DIR / "PandaGiggle.wav", panda_giggle())
    write_wav(SFX_DIR / "BoardWhoosh.wav", board_whoosh())
    write_wav(SFX_DIR / "BoardSlap.wav", board_slap())
    melody, bongos, chords_on = build_score()
    write_chart(CHART_DIR / "JungleGroove.json", build_chart(melody, bongos, chords_on))
    write_wav(MUSIC_DIR / "JungleGroove.wav", render_song(melody, bongos))
