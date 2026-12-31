# /// script
# requires-python = ">=3.12"
# dependencies = ["numpy"]
# ///
"""Compose and synthesise simWorld's situational music loops into Assets/Audio/Resources/SimWorldAudio as .ogg.

Run from the host repository root:  uv run tools/audio/generate_music.py
Needs ffmpeg with libvorbis on PATH for the .ogg encode (Windows: winget install Gyan.FFmpeg).
    --wav DIR   also write each loop as a 16-bit WAV into DIR, to listen to before encoding
    --only NAME build just one loop (music_day_a, music_day_b, music_night, music_winter, music_tension,
                music_celebration)

Deterministic: every loop has its own seed and every note is written out below, so a rerun with the same numpy and
the same ffmpeg writes the same PCM (the Vorbis bytes can differ between ffmpeg builds; the music does not).

Everything here is written for this game: melodies, chord changes and arrangements are composed in this file, and
the instruments are the same synthesised palette as the sound effects (generate_sounds.py): marimba, kalimba,
chimes, hand bells and brass from there, plus a plucked string, a wooden flute, a bowed string, a soft pad and hand
percussion defined here. Nothing is sampled, licensed or taken from another game.

Loops are seamless by construction, as the sound effects' are: every note is placed modulo the loop length (a note
ringing past the end continues from the start), and the reverb is circular. Each loop is mono, 44.1 kHz, and is
scaled to a loudness target (RMS) with its peaks held under -1 dBFS, so crossfading between them keeps the level;
their importers have Normalize off so Unity keeps that level.
"""

from __future__ import annotations

import argparse
import shutil
import subprocess
import sys
import tempfile
import wave
from collections.abc import Callable
from dataclasses import dataclass, field
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
import generate_sounds as gs  # noqa: E402  (the shared synth palette)

SR = gs.SR
OUT = gs.OUT
CEILING_DB = -1.0

# ---------------------------------------------------------------- pitch

_PC = {"C": 0, "D": 2, "E": 4, "F": 5, "G": 7, "A": 9, "B": 11}


def midi(name: str) -> int:
    """'C#5' -> 73. Sharps (#) and flats (b)."""
    letter, rest = name[0], name[1:]
    acc = 0
    while rest and rest[0] in "#b":
        acc += 1 if rest[0] == "#" else -1
        rest = rest[1:]
    return 12 * (int(rest) + 1) + _PC[letter] + acc


def hz(m: int | str) -> float:
    if isinstance(m, str):
        m = midi(m)
    return 440.0 * 2 ** ((m - 69) / 12)


_QUALITY = {
    "": [0, 4, 7],
    "m": [0, 3, 7],
    "maj7": [0, 4, 7, 11],
    "m7": [0, 3, 7, 10],
    "7": [0, 4, 7, 10],
    "sus4": [0, 5, 7],
    "sus2": [0, 2, 7],
}


def chord(sym: str, octave: int = 3) -> list[int]:
    """'F#m' -> MIDI notes of the triad rooted in the given octave."""
    root = sym[0]
    rest = sym[1:]
    if rest[:1] in ("#", "b"):
        root += rest[0]
        rest = rest[1:]
    return [midi(f"{root}{octave}") + i for i in _QUALITY[rest]]


def diatonic(m: int, steps: int, scale: list[int]) -> int:
    """Moves a note by scale steps (a third below is -2) inside a scale given as pitch classes."""
    pcs = sorted(scale)
    octave, pc = divmod(m, 12)
    # nearest scale degree at or below the note
    idx = max(i for i, p in enumerate(pcs) if p <= pc) if any(p <= pc for p in pcs) else 0
    deg = idx + steps
    o, d = divmod(deg, len(pcs))
    return 12 * (octave + o) + pcs[d]


def phrase(text: str) -> list[tuple[int | None, float]]:
    """'E5:.5 G5:1 -:1' -> [(note or None for a rest, beats), ...]."""
    out: list[tuple[int | None, float]] = []
    for tok in text.split():
        n, b = tok.split(":")
        out.append((None if n == "-" else midi(n), float(b)))
    return out


# ---------------------------------------------------------------- instruments (the music's own; see gs for the rest)


def pluck(f0: float, dur: float = 2.0, bright: float = 4500, pos: float = 0.18, seed: int = 0) -> np.ndarray:
    """A plucked gut string: harmonics weighted by the pluck position, the high ones dying first, a little
    stiffness, a soft finger noise."""
    rng = np.random.default_rng(seed)
    t = gs.timeline(dur)
    tau0 = 1.4 * (220 / f0) ** 0.35
    y = np.zeros_like(t)
    for k in range(1, 24):
        f = f0 * k * np.sqrt(1 + 0.00012 * k * k)
        if f > min(bright * 2.2, SR / 2 - 1000):
            break
        a = abs(np.sin(np.pi * k * pos)) / k**1.05
        y += a * np.sin(2 * np.pi * f * t + rng.uniform(0, 0.3)) * np.exp(-t * (1 + 0.55 * (k - 1)) / tau0)
    nz = gs.spectral(gs.white(len(t), rng) * np.exp(-t / 0.003), gs.bandpass(min(f0 * 6, 5000), 0.8)) * 0.08
    y = gs.spectral(y + nz, gs.lowpass(bright, 1))
    return gs.edge_fade(y, 0.002, 0.03)


def flute(f0: float, dur: float, seed: int = 0, breath: float = 0.07) -> np.ndarray:
    """A wooden flute: a near-sine with weak upper harmonics, breath noise around the note, a chiff on the
    attack, vibrato that arrives after a moment."""
    rng = np.random.default_rng(seed)
    t = gs.timeline(dur)
    n = len(t)
    vib = 1 + 0.0045 * np.sin(2 * np.pi * 5.1 * t + rng.uniform(0, 6)) * np.clip((t - 0.3) / 0.5, 0, 1)
    phase = 2 * np.pi * np.cumsum(f0 * vib) / SR
    tone = np.sin(phase) + 0.28 * np.sin(2 * phase + 0.4) + 0.09 * np.sin(3 * phase + 1.1) + 0.03 * np.sin(4 * phase)
    att, rel = 0.09, min(0.25, dur * 0.3)
    env = np.clip(t / att, 0, 1) ** 1.3 * np.clip((dur - t) / rel, 0, 1)
    env *= 1 - 0.12 * np.clip((t - att) / max(dur - att, 1e-3), 0, 1)  # a little sag through a long note
    air = gs.spectral(gs.white(n, rng), gs.bandpass(f0 * 2.2, 1.6)) * breath
    chiff = gs.spectral(gs.white(n, rng) * np.exp(-t / 0.025), gs.bandpass(f0 * 3, 1.2)) * 0.25
    return (tone + air) * env + chiff * np.clip(t / 0.004, 0, 1)


def bowed(f0: float, dur: float, seed: int = 0, bright: float = 1600, attack: float = 0.45,
          tremolo: float = 0.0) -> np.ndarray:
    """A bowed string (cello or viola register): two slightly detuned additive saws, darkened, slow attack,
    vibrato; with tremolo for the tension cue's shivering strings."""
    rng = np.random.default_rng(seed)
    t = gs.timeline(dur)
    y = np.zeros_like(t)
    for detune in (-0.0018, 0.0018):
        vib = 1 + 0.004 * np.sin(2 * np.pi * rng.uniform(4.8, 5.6) * t + rng.uniform(0, 6)) * np.clip(t / 0.6, 0, 1)
        phase = 2 * np.pi * np.cumsum(f0 * (1 + detune) * vib) / SR
        for k in range(1, 20):
            if f0 * k > SR / 2 - 1000:
                break
            y += np.sin(k * phase + rng.uniform(0, 6)) / k
    y = gs.spectral(y, gs.combine(gs.lowpass(bright, 2), gs.highpass(f0 * 0.7, 1)))
    rel = min(0.6, dur * 0.4)
    env = np.clip(t / attack, 0, 1) ** 1.5 * np.clip((dur - t) / rel, 0, 1)
    if tremolo > 0:
        env *= 0.55 + 0.45 * np.abs(np.sin(np.pi * tremolo * t))
    return y * env


def pad(notes: list[int], dur: float, seed: int = 0, cut: float = 1100, attack: float = 1.2,
        release: float = 1.6) -> np.ndarray:
    """A soft pad, in the voice of music_pad: three detuned sines a note and a faint octave, breathing."""
    rng = np.random.default_rng(seed)
    t = gs.timeline(dur)
    y = np.zeros_like(t)
    for vi, m in enumerate(notes):
        f = hz(m)
        for detune in (-0.0015, 0.0, 0.0015):
            breathe = 0.75 + 0.25 * np.sin(2 * np.pi * (0.11 + 0.03 * vi) * t + rng.uniform(0, 6))
            y += np.sin(2 * np.pi * f * (1 + detune) * t + rng.uniform(0, 6)) * breathe * (1.0 if vi == 0 else 0.7)
            y += 0.1 * np.sin(4 * np.pi * f * (1 + detune) * t + rng.uniform(0, 6)) * breathe
    env = np.clip(t / attack, 0, 1) ** 1.2 * np.clip((dur - t) / release, 0, 1)
    return gs.spectral(y * env, gs.lowpass(cut, 2))


def frame_drum(f0: float = 78, dur: float = 0.7, seed: int = 0, slap: float = 0.5) -> np.ndarray:
    """A hand-struck frame drum: a pitched membrane that drops a little in pitch, and a skin slap."""
    rng = np.random.default_rng(seed)
    t = gs.timeline(dur)
    f = f0 * (1 + 0.35 * np.exp(-t / 0.04))
    body = np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-t / 0.22)
    body += 0.35 * np.sin(2 * np.pi * np.cumsum(f * 1.59) / SR) * np.exp(-t / 0.09)
    skin = gs.spectral(gs.white(len(t), rng) * np.exp(-t / 0.012), gs.bandpass(650, 0.9)) * slap
    return gs.edge_fade(body + skin, 0.0008, 0.05)


def shaker(dur: float = 0.09, seed: int = 0, centre: float = 6500) -> np.ndarray:
    """Seeds in a gourd: a short swell of high noise."""
    rng = np.random.default_rng(seed)
    t = gs.timeline(dur)
    env = np.clip(t / 0.012, 0, 1) * np.exp(-np.maximum(t - 0.012, 0) / 0.025)
    return gs.spectral(gs.white(len(t), rng), gs.bandpass(centre, 1.4)) * env


def jingle(dur: float = 0.25, seed: int = 0) -> np.ndarray:
    """A tambourine's zils: a cluster of high inharmonic modes and a burst of noise."""
    rng = np.random.default_rng(seed)
    y = gs.modes(dur, [(1, 1, 0.09), (1.37, 0.8, 0.07), (1.81, 0.6, 0.05), (2.33, 0.4, 0.04)],
                 rng.uniform(4800, 5600), seed)
    return gs.edge_fade(y + shaker(dur, seed + 1, 8000) * 0.7, 0.0005, 0.02)


# ---------------------------------------------------------------- the score: notes placed into a circular buffer


@dataclass
class Score:
    """One loop: a tempo, a length in bars, and one buffer per part so each part has its own level."""

    bpm: float
    beats_per_bar: int
    bars: int
    seed: int
    parts: dict[str, np.ndarray] = field(default_factory=dict)

    def __post_init__(self) -> None:
        self.spb = 60.0 / self.bpm
        self.length = self.spb * self.beats_per_bar * self.bars
        self.n = gs.secs(self.length)
        self.rng = np.random.default_rng(self.seed)
        self._note_seed = self.seed * 1000

    def beat_time(self, bar: int, beat: float) -> float:
        """Seconds at a 1-based bar and a 0-based beat inside it."""
        return ((bar - 1) * self.beats_per_bar + beat) * self.spb

    def add(self, part: str, x: np.ndarray, at: float, gain: float = 1.0, jitter: float = 0.006) -> None:
        """Adds x into a part at a time, wrapping round the loop's end. A little timing and level drift, seeded,
        so the hands do not sound machined."""
        buf = self.parts.setdefault(part, np.zeros(self.n))
        at += self.rng.uniform(-jitter, jitter)
        gain *= self.rng.uniform(0.88, 1.0)
        i = gs.secs(at) % self.n
        x = x[: self.n] * gain
        first = min(len(x), self.n - i)
        buf[i : i + first] += x[:first]
        if first < len(x):
            buf[: len(x) - first] += x[first:]

    def seed_next(self) -> int:
        self._note_seed += 1
        return self._note_seed

    def melody(self, part: str, start_bar: int, text: str, make: Callable[[float, float, int], np.ndarray],
               gain: float = 1.0, transpose: int = 0, legato: float = 1.0, harmony: tuple[int, list[int]] | None = None
               ) -> None:
        """Plays a phrase from a bar: make(freq, seconds, seed) per note. harmony=(steps, scale) adds the line
        moved by that many scale steps instead of the line itself."""
        beat = 0.0
        for m, beats in phrase(text):
            if m is not None:
                m += transpose
                if harmony is not None:
                    m = diatonic(m, harmony[0], harmony[1])
                self.add(part, make(hz(m), beats * self.spb * legato, self.seed_next()),
                         self.beat_time(start_bar, beat), gain)
            beat += beats

    def mix(self, levels: dict[str, float]) -> np.ndarray:
        y = np.zeros(self.n)
        for name, buf in self.parts.items():
            y += gs.normalise(buf, 0) * levels.get(name, 1.0) if np.any(buf) else 0
        return y


def finish(y: np.ndarray, rms_db: float, room: float, wet: float, seed: int, tone: float = 5000,
           cut: float = 9000) -> np.ndarray:
    """A circular room, a gentle top roll-off, then the loudness target with the peaks held under the ceiling."""
    y = gs.reverb(y, room, wet, seed, circular=True, tone=tone)
    y = gs.spectral(y, gs.combine(gs.lowpass(cut, 1), gs.highpass(35, 2)), circular=True)
    ceiling = gs.db(CEILING_DB)
    for _ in range(4):
        y *= gs.db(rms_db) / np.sqrt(np.mean(y**2))
        peak = np.max(np.abs(y))
        if peak <= ceiling:
            break
        # soft knee: leave everything below 70% of the ceiling alone, round off what is above it
        knee = 0.7 * ceiling
        over = np.abs(y) > knee
        y[over] = np.sign(y[over]) * (knee + (ceiling - knee) * np.tanh((np.abs(y[over]) - knee) / (ceiling - knee)))
    return y


# ---------------------------------------------------------------- shared arrangement helpers


def pad_bars(s: Score, part: str, chords: list[str], first_bar: int = 1, octave: int = 3, cut: float = 1100,
             gain: float = 1.0) -> None:
    """One pad chord a bar, overlapping into the next so the changes breathe rather than step."""
    bar_s = s.spb * s.beats_per_bar
    for i, c in enumerate(chords):
        notes = chord(c, octave)
        notes = [notes[0] - 12] + notes  # a root an octave down under the triad
        s.add(part, pad(notes, bar_s + 1.6, s.seed_next(), cut=cut), s.beat_time(first_bar + i, 0) - 0.3, gain, 0)


def arpeggio(s: Score, part: str, chords: list[str], first_bar: int, pattern: list[int], step: float,
             make: Callable[[float, float, int], np.ndarray], octave: int = 3, gain: float = 1.0,
             ring: float = 1.6) -> None:
    """Broken chords: pattern indexes into the chord's voicing (root, fifth, octave, tenth, twelfth)."""
    for i, c in enumerate(chords):
        r, third, fifth = chord(c, octave)[:3]
        voicing = [r, fifth, r + 12, third + 12, fifth + 12, r + 24]
        for k, idx in enumerate(pattern):
            if idx < 0:
                continue
            s.add(part, make(hz(voicing[idx]), ring, s.seed_next()), s.beat_time(first_bar + i, k * step),
                  gain * (1.0 if k == 0 else 0.8))


def bass(s: Score, part: str, chords: list[str], first_bar: int, beats: list[float], gain: float = 1.0,
         octave: int = 2, fifth_on: tuple[float, ...] = ()) -> None:
    for i, c in enumerate(chords):
        r, _, fifth = chord(c, octave)[:3]
        for b in beats:
            m = fifth if b in fifth_on else r
            s.add(part, pluck(hz(m), 1.8, bright=900, pos=0.3, seed=s.seed_next()), s.beat_time(first_bar + i, b),
                  gain)


# ---------------------------------------------------------------- the loops

D_MAJOR = [2, 4, 6, 7, 9, 11, 1]
G_MAJOR = [7, 9, 11, 0, 2, 4, 6]
C_MAJOR = [0, 2, 4, 5, 7, 9, 11]


def music_day_a() -> np.ndarray:
    """Morning fields. D major, 84 bpm, 24 bars (68.6 s). A plucked string turning over broken chords under a
    kalimba tune; the flute takes the tune up an octave lower; a quieter middle where the marimba sings over
    chimes, and a bar of rest before it all begins again."""
    s = Score(84, 4, 24, seed=300)
    a = ["D", "G", "Bm", "A", "D", "G", "Em", "A"]
    b = ["G", "A", "F#m", "Bm", "G", "A", "D", "D"]
    prog = a + a + b
    pad_bars(s, "pad", prog)
    arp = [0, 1, 2, 3, 2, 1, 2, 3]
    arpeggio(s, "arp", a + a, 1, arp, 0.5, lambda f, d, sd: pluck(f, d, 3800, seed=sd))
    arpeggio(s, "arp", b, 17, [0, -1, 2, -1, 3, -1, 2, -1], 0.5, lambda f, d, sd: pluck(f, d, 3200, seed=sd), gain=0.8)
    bass(s, "bass", a + b, 9, [0, 2])

    kal = lambda f, d, sd: gs.kalimba(f, max(d, 0.6) + 0.5, sd)  # noqa: E731
    s.melody("lead", 1, "F#5:1 A5:1 F#5:.5 E5:.5 D5:1  B4:1.5 D5:.5 G5:2  F#5:1 D5:1 B4:1 D5:1  E5:2 C#5:1 A4:1 "
             "F#5:1 A5:1 B5:.5 A5:.5 F#5:1  G5:1.5 F#5:.5 E5:1 D5:1  E5:1 G5:1 C#5:1 E5:1  D5:3 -:1", kal)
    fl = lambda f, d, sd: flute(f, d, sd)  # noqa: E731
    s.melody("flute", 9, "A4:2 D5:1 E5:1  D5:2 B4:2  F#4:1 B4:1 D5:1 C#5:1  C#5:2 B4:1 A4:1 "
             "A4:2 D5:1 F#5:1  G5:2 F#5:1 E5:1  E5:1.5 D5:.5 C#5:1 E5:1  D5:4", fl, legato=0.97)
    mar = lambda f, d, sd: gs.marimba(f, max(d, 0.5) + 0.6, sd)  # noqa: E731
    s.melody("mallet", 17, "B5:1 A5:1 G5:2  A5:1 G5:1 E5:2  F#5:1 E5:1 C#5:1 A4:1  B4:2 D5:1 F#5:1 "
             "G5:1 B5:1 A5:1 G5:1  E5:2 -:1 C#5:1  D5:2 F#5:2  -:4", mar)
    for bar in (17, 21):
        s.add("chime", gs.chime(hz("A6"), 2.5, s.seed_next()), s.beat_time(bar, 0))
    for bar in range(9, 17):
        for k in range(8):
            if k % 2:
                s.add("shaker", shaker(seed=s.seed_next()), s.beat_time(bar, k * 0.5), 1.0, 0.004)
    y = s.mix({"pad": 0.5, "arp": 0.55, "bass": 0.45, "lead": 0.75, "flute": 0.6, "mallet": 0.7, "chime": 0.3,
               "shaker": 0.08})
    return finish(y, -18, 2.2, 0.28, 301)


def music_day_b() -> np.ndarray:
    """Afternoon in the long grass. G major, a slow waltz at 72 bpm, 28 bars (70 s). A kalimba ostinato in
    three, the flute's tune, a marimba answer over a turn to C, a short coda."""
    s = Score(72, 3, 28, seed=310)
    a = ["G", "Em", "C", "D", "G", "Em", "Am", "D"]
    b = ["C", "G", "Am", "Em", "C", "G", "D", "D"]
    coda = ["C", "D", "G", "G"]
    prog = a + a + b + coda
    pad_bars(s, "pad", prog, cut=1000)
    kal = lambda f, d, sd: gs.kalimba(f, 1.1, sd)  # noqa: E731
    arpeggio(s, "ostinato", prog, 1, [2, 1, 3, 1, 5, 1], 0.5, kal, octave=3)
    bass(s, "bass", prog[4:], 5, [0])
    mar = lambda f, d, sd: gs.marimba(f, max(d, 0.5) + 0.6, sd)  # noqa: E731
    for i, c in enumerate(a[4:]):
        s.add("mallet", gs.marimba(hz(chord(c, 5)[0]), 1.2, s.seed_next()), s.beat_time(5 + i, 0), 0.7)
    fl = lambda f, d, sd: flute(f, d, sd)  # noqa: E731
    s.melody("flute", 9, "D5:2 B4:1  G5:2 E5:1  E5:1.5 D5:.5 C5:1  D5:2 A4:1  B4:1 D5:1 G5:1  B5:2 G5:1  "
             "A5:1 G5:1 E5:1  F#5:3", fl, legato=0.97)
    s.melody("mallet", 17, "G5:1 E5:1 C5:1  D5:1.5 B4:.5 G4:1  A4:1 C5:1 E5:1  B4:1 E5:1 G5:1  E5:1 G5:1 C6:1  "
             "B5:2 G5:1  A5:1 F#5:1 D5:1  A4:3", mar)
    s.melody("flute", 25, "E5:2 D5:1  F#5:2 A5:1  G5:3  -:3", fl, legato=0.97)
    s.add("chime", gs.chime(hz("D6"), 2.5, s.seed_next()), s.beat_time(17, 0))
    s.add("chime", gs.chime(hz("G6"), 2.5, s.seed_next()), s.beat_time(27, 0))
    y = s.mix({"pad": 0.5, "ostinato": 0.5, "bass": 0.4, "mallet": 0.7, "flute": 0.65, "chime": 0.3})
    return finish(y, -18, 2.4, 0.3, 311)


def music_night() -> np.ndarray:
    """Lanterns. A minor, 60 bpm, 16 bars (64 s). A dark pad, a slow low kalimba, glassy chimes scattered on
    the pentatonic, and in the second half a low flute; ends on E so it leans back into the start."""
    s = Score(60, 4, 16, seed=320)
    p1 = ["Am", "Fmaj7", "C", "G", "Am", "Fmaj7", "Dm", "Esus4"]
    p2 = ["F", "C", "G", "Am", "Dm", "Am", "Esus4", "E"]
    prog = p1 + p2
    pad_bars(s, "pad", prog, cut=850)
    kal = lambda f, d, sd: gs.kalimba(f, 1.6, sd)  # noqa: E731
    arpeggio(s, "low", prog, 1, [0, 2, 1, 3], 1.0, kal, octave=3, gain=0.9)
    penta = [midi(n) for n in ("A5", "C6", "D6", "E6", "G6", "A6")]
    rng = np.random.default_rng(321)
    for bar in range(1, 17):
        for beat in (0.0, 1.5, 2.5, 3.0):
            if rng.random() < (0.45 if bar <= 8 else 0.25):
                m = penta[rng.integers(len(penta))]
                s.add("glass", gs.chime(hz(m), 2.8, s.seed_next()), s.beat_time(bar, beat), rng.uniform(0.4, 1.0))
    fl = lambda f, d, sd: flute(f, d, sd, breath=0.1)  # noqa: E731
    s.melody("flute", 9, "A4:4  G4:2 E4:2  B4:2 D5:2  C5:4  D5:2 F5:2  E5:4  D5:2 B4:2  G#4:4", fl, legato=0.96)
    y = s.mix({"pad": 0.6, "low": 0.45, "glass": 0.22, "flute": 0.5})
    return finish(y, -20, 3.2, 0.4, 322, tone=3500, cut=7000)


def music_winter() -> np.ndarray:
    """The long frost (winter and hard times). D minor, 56 bpm, 16 bars (68.6 s). A low bowed drone, a
    cello-voiced line, then a flute over it; a far bell every four bars. Grave but not hopeless: the second half
    turns to B flat and C before the A that leads home."""
    s = Score(56, 4, 16, seed=330)
    p1 = ["Dm", "Dm", "Bb", "F", "Gm", "Dm", "A", "A"]
    p2 = ["Bb", "F", "Gm", "Dm", "Bb", "C", "A", "A"]
    prog = p1 + p2
    bar_s = s.spb * 4
    pad_bars(s, "pad", prog, cut=900)
    for bar in range(1, 17, 2):
        s.add("drone", bowed(hz("D2"), bar_s * 2 + 1.0, s.seed_next(), bright=700, attack=1.5), s.beat_time(bar, 0) - 0.5,
              1.0, 0)
        s.add("drone", bowed(hz("A2"), bar_s * 2 + 1.0, s.seed_next(), bright=700, attack=1.8), s.beat_time(bar, 0) - 0.3,
              0.6, 0)
    cello = lambda f, d, sd: bowed(f, d, sd, bright=1800, attack=0.35)  # noqa: E731
    s.melody("cello", 1, "A3:2 D4:1 E4:1  F4:3 E4:1  D4:2 C4:1 Bb3:1  C4:4  Bb3:2 D4:1 G4:1  F4:2 E4:1 D4:1  "
             "E4:2 C#4:1 E4:1  A3:4", cello, legato=1.02)
    fl = lambda f, d, sd: flute(f, d, sd, breath=0.09)  # noqa: E731
    s.melody("flute", 9, "D5:2 F5:1 A5:1  A5:3 G5:1  G5:2 F5:1 D5:1  F5:2 E5:1 D5:1  D5:2 F5:1 Bb5:1  "
             "A5:2 G5:1 E5:1  A5:2 G5:1 E5:1  C#5:4", fl, legato=0.97)
    s.melody("cello", 9, "Bb3:4  A3:4  G3:4  A3:4  Bb3:4  C4:4  C#4:4  E4:4", cello, legato=1.02)
    for bar in (1, 5, 9, 13):
        s.add("bell", gs.hand_bell(hz("D5"), 2.5, s.seed_next()), s.beat_time(bar, 0))
    y = s.mix({"pad": 0.45, "drone": 0.4, "cello": 0.6, "flute": 0.5, "bell": 0.15})
    return finish(y, -20, 3.0, 0.38, 331, tone=3200, cut=6500)


def music_tension() -> np.ndarray:
    """Drums on the ridge (a raid, a war party, a fire). E minor with a flat second, 96 bpm, 24 bars (60 s).
    Frame drums and a low plucked ostinato from the first bar; horns swell in the second eight; shivering
    strings and a marimba figure in the third; the last bar thins to the drums, which is where it starts."""
    s = Score(96, 4, 24, seed=340)
    c1 = ["Em", "Em", "F", "Em", "Em", "Em", "C", "B"]
    c2 = ["Em", "F", "Em", "D", "C", "C", "B", "B"]
    c3 = ["Em", "F", "G", "F", "Em", "C", "B", "B"]
    prog = c1 + c2 + c3
    pad_bars(s, "pad", prog, octave=2, cut=700)
    ost = "E2:.5 E2:.5 G2:.5 E2:.5 F2:.5 E2:.5 D2:.5 B1:.5"
    for bar, c in enumerate(prog, start=1):
        shift = {"B": -5, "C": -4, "D": -2}.get(c[0], 0)
        s.melody("ostinato", bar, ost, lambda f, d, sd: pluck(f, 1.0, 1400, pos=0.12, seed=sd), transpose=shift)
    for bar in range(1, 25):
        last = bar == 24
        for beat, f0, g in ((0, 72, 1.0), (1.5, 72, 0.6), (2, 72, 0.9), (3.5, 96, 0.55), (3.75, 96, 0.45)):
            s.add("drums", frame_drum(f0, seed=s.seed_next(), slap=0.6), s.beat_time(bar, beat), g, 0.004)
        if bar >= 9 and not last:
            for k in range(8):
                s.add("shaker", shaker(seed=s.seed_next(), centre=5500), s.beat_time(bar, k * 0.5),
                      1.0 if k % 2 else 0.6, 0.003)
            if bar % 2 == 1:
                s.add("drums", frame_drum(130, 0.4, s.seed_next(), slap=0.9), s.beat_time(bar, 2.75), 0.5, 0.003)
    for bar in range(9, 24, 2):
        root = chord(prog[bar - 1], 2)[0] + 12
        horn = gs.brass(np.full(gs.secs(s.spb * 8), hz(root)), s.spb * 8, attack=1.6, release=1.2, bright=3.5,
                        seed=s.seed_next())
        s.add("horns", gs.spectral(horn, gs.lowpass(1800)), s.beat_time(bar, 0), 1.0, 0)
    for bar in range(17, 24):
        top = chord(prog[bar - 1], 4)
        s.add("strings", bowed(hz(top[0]), s.spb * 4 + 0.3, s.seed_next(), bright=2600, attack=0.3, tremolo=8),
              s.beat_time(bar, 0), 1.0, 0)
        s.add("strings", bowed(hz(top[2]), s.spb * 4 + 0.3, s.seed_next(), bright=2600, attack=0.3, tremolo=8),
              s.beat_time(bar, 0), 0.7, 0)
    mar = lambda f, d, sd: gs.marimba(f, 0.6, sd)  # noqa: E731
    for bar in range(17, 24):
        s.melody("mallet", bar, "B4:.5 C5:.5 B4:.5 G4:.5 -:2" if bar % 2 else "-:2 E5:.5 F5:.5 E5:.5 B4:.5", mar)
    y = s.mix({"pad": 0.5, "ostinato": 0.6, "drums": 0.8, "shaker": 0.1, "horns": 0.45, "strings": 0.3,
               "mallet": 0.45})
    return finish(y, -17, 1.8, 0.22, 341, tone=4000, cut=8000)


def music_celebration() -> np.ndarray:
    """Festival (an age reached, the great work raised). C major, the era fanfare's key, 120 bpm, 32 bars (64 s).
    Strummed strings, frame drum and tambourine under a kalimba tune; the flute takes it; a turn to F and Am with
    flute and marimba trading; the tune once more with the flute a third below."""
    s = Score(120, 4, 32, seed=350)
    a = ["C", "F", "G", "C", "Am", "F", "G", "C"]
    b = ["F", "G", "Em", "Am", "F", "G", "C", "C"]
    prog = a + a + b + a
    pad_bars(s, "pad", prog, cut=1400)
    for bar, c in enumerate(prog, start=1):
        notes = chord(c, 3)
        voicing = [notes[0], notes[2], notes[0] + 12, notes[1] + 12, notes[2] + 12]
        for beat, g in ((0, 1.0), (1, 0.6), (1.5, 0.7), (2.5, 0.65), (3, 0.8)):
            for k, m in enumerate(voicing):
                s.add("strum", pluck(hz(m), 1.2, 4200, seed=s.seed_next()), s.beat_time(bar, beat) + k * 0.012,
                      g * 0.5, 0.003)
    bass(s, "bass", prog, 1, [0, 2], fifth_on=(2,))
    for bar in range(1, 33):
        for beat, g in ((0, 1.0), (2, 0.8), (2.5, 0.4)):
            s.add("drums", frame_drum(88, 0.5, s.seed_next(), slap=0.4), s.beat_time(bar, beat), g, 0.004)
        for beat in (1, 3):
            s.add("jingle", jingle(seed=s.seed_next()), s.beat_time(bar, beat), 1.0, 0.004)
        if bar > 8:
            for k in range(8):
                if k % 2:
                    s.add("jingle", shaker(seed=s.seed_next(), centre=7500), s.beat_time(bar, k * 0.5), 0.5, 0.003)
    tune = ("E5:.5 G5:.5 C6:1 G5:.5 E5:.5 G5:1  A5:.5 G5:.5 F5:1 A5:1 C6:1  B5:.5 A5:.5 G5:1 D5:1 G5:1  "
            "E5:1.5 D5:.5 C5:2  C5:.5 E5:.5 A5:1 G5:.5 E5:.5 A5:1  F5:1 A5:1 C6:1 A5:1  "
            "G5:.5 A5:.5 B5:1 D6:1 B5:1  C6:3 -:1")
    kal = lambda f, d, sd: gs.kalimba(f, max(d, 0.4) + 0.5, sd)  # noqa: E731
    mar = lambda f, d, sd: gs.marimba(f, max(d, 0.4) + 0.5, sd)  # noqa: E731
    fl = lambda f, d, sd: flute(f, d, sd)  # noqa: E731
    s.melody("lead", 1, tune, kal)
    s.melody("flute", 9, tune, fl, transpose=-12, legato=0.95)
    arpeggio(s, "mallet", a, 9, [2, 3, 4, 3, 2, 3, 4, 3], 0.5, lambda f, d, sd: gs.marimba(f, 0.6, sd), octave=4,
             gain=0.6)
    s.melody("flute", 17, "A5:2 C6:1 A5:1  B5:2 G5:1 D5:1  E5:1 G5:1 B5:1 G5:1  A5:3 E5:1  "
             "F5:1 A5:1 C6:1 A5:1  D6:2 B5:1 G5:1  E6:2 D6:1 C6:1  C6:2 G5:1 E5:1", fl, legato=0.95)
    s.melody("mallet", 17, "-:2 F5:.5 G5:.5 A5:1  -:2 G5:.5 A5:.5 B5:1  -:2 E5:.5 F#5:.5 G5:1  -:2 C5:.5 D5:.5 E5:1  "
             "-:2 F5:.5 G5:.5 A5:1  -:2 B5:.5 C6:.5 D6:1  -:2 G5:.5 A5:.5 B5:1  -:4", mar)
    s.melody("lead", 25, tune, mar)
    s.melody("flute", 25, tune, fl, legato=0.95, harmony=(-2, C_MAJOR))
    for bar in (1, 25):
        s.add("bells", gs.hand_bell(hz("C6"), 1.5, s.seed_next()), s.beat_time(bar, 0))
        s.add("bells", gs.hand_bell(hz("G6"), 1.5, s.seed_next()), s.beat_time(bar, 0.5))
    y = s.mix({"pad": 0.35, "strum": 0.5, "bass": 0.45, "drums": 0.6, "jingle": 0.18, "lead": 0.75, "flute": 0.55,
               "mallet": 0.55, "bells": 0.3})
    return finish(y, -17, 1.6, 0.22, 351, tone=5000, cut=10000)


@dataclass(frozen=True)
class Loop:
    name: str
    make: Callable[[], np.ndarray]


LOOPS = [
    Loop("music_day_a", music_day_a),
    Loop("music_day_b", music_day_b),
    Loop("music_night", music_night),
    Loop("music_winter", music_winter),
    Loop("music_tension", music_tension),
    Loop("music_celebration", music_celebration),
]


# ---------------------------------------------------------------- output


def write_wav(path: Path, x: np.ndarray) -> None:
    pcm = np.clip(np.round(x * 32767), -32768, 32767).astype("<i2")
    with wave.open(str(path), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(pcm.tobytes())


def encode_ogg(wav: Path, ogg: Path, quality: int = 6) -> None:
    """Vorbis at -q 6 (about 100 to 130 kbps mono for this material). Ogg carries the exact sample count in its
    granule positions, so the decoded loop is as long as the WAV and the seam survives."""
    subprocess.run(
        ["ffmpeg", "-y", "-loglevel", "error", "-i", str(wav), "-map_metadata", "-1", "-c:a", "libvorbis",
         "-q:a", str(quality), "-fflags", "+bitexact", "-flags:a", "+bitexact", str(ogg)],
        check=True,
    )


def main() -> None:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--wav", type=Path, help="also write WAVs here, to listen to")
    ap.add_argument("--only", help="build just this loop")
    args = ap.parse_args()
    if shutil.which("ffmpeg") is None:
        sys.exit("ffmpeg is not on PATH; it encodes the .ogg loops (Windows: winget install Gyan.FFmpeg).")
    OUT.mkdir(parents=True, exist_ok=True)
    if args.wav:
        args.wav.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory() as tmp:
        for loop in LOOPS:
            if args.only and loop.name != args.only:
                continue
            x = loop.make()
            wav = Path(tmp) / f"{loop.name}.wav"
            write_wav(wav, x)
            if args.wav:
                shutil.copyfile(wav, args.wav / wav.name)
            encode_ogg(wav, OUT / f"{loop.name}.ogg")
            rms = 20 * np.log10(np.sqrt(np.mean(x**2)))
            peak = 20 * np.log10(np.max(np.abs(x)))
            seam = abs(x[0] - x[-1])
            step = np.max(np.abs(np.diff(x)))
            size = (OUT / f"{loop.name}.ogg").stat().st_size
            print(f"{loop.name:18s} {len(x) / SR:6.2f}s  rms {rms:6.1f} dBFS  peak {peak:5.1f} dBFS  "
                  f"seam step {seam:.4f} (largest step inside {step:.4f})  {size / 1024:6.0f} KiB")


if __name__ == "__main__":
    main()
