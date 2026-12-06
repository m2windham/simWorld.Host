# /// script
# requires-python = ">=3.12"
# dependencies = ["numpy"]
# ///
"""Synthesise every simWorld sound into Assets/Audio/Resources/SimWorldAudio as 16-bit mono WAVs.

Run from the host repository root:  uv run tools/audio/generate_sounds.py
Deterministic: each sound has its own seed, so a rerun writes identical files.

The palette is warm and wooden: struck-wood modes, marimba and kalimba bars, hand bells, a dark horn, brass
for the era fanfare, and noise shaped in the frequency domain for wind, rain and crickets. Loops are built
circularly (FFT filtering, events placed modulo the loop length, LFOs with whole cycles per loop), so they
repeat with no seam and need no crossfade.
"""

from __future__ import annotations

import wave
from collections.abc import Callable
from dataclasses import dataclass
from pathlib import Path

import numpy as np

SR = 44100
OUT = (
    Path(__file__).resolve().parents[2]
    / "Assets"
    / "Audio"
    / "Resources"
    / "SimWorldAudio"
)


# ---------------------------------------------------------------- basics


def secs(n: float) -> int:
    return round(n * SR)


def timeline(dur: float) -> np.ndarray:
    return np.arange(secs(dur)) / SR


def db(x: float) -> float:
    return 10 ** (x / 20)


def normalise(x: np.ndarray, peak_db: float) -> np.ndarray:
    peak = np.max(np.abs(x))
    return x if peak == 0 else x * (db(peak_db) / peak)


def edge_fade(
    x: np.ndarray, fade_in: float = 0.002, fade_out: float = 0.01
) -> np.ndarray:
    y = x.copy()
    a, b = secs(fade_in), secs(fade_out)
    if a:
        y[:a] *= np.linspace(0, 1, a)
    if b:
        y[-b:] *= np.linspace(1, 0, b)
    return y


def place(
    buf: np.ndarray, x: np.ndarray, at: float, gain: float = 1.0, wrap: bool = False
) -> None:
    """Adds x into buf at a time; with wrap the tail continues from the start (for loops)."""
    i = secs(at)
    if wrap:
        idx = (np.arange(len(x)) + i) % len(buf)
        np.add.at(buf, idx, x * gain)
    else:
        end = min(len(buf), i + len(x))
        buf[i:end] += x[: end - i] * gain


# ---------------------------------------------------------------- frequency-domain shaping


def spectral(
    x: np.ndarray, shape: Callable[[np.ndarray], np.ndarray], circular: bool = False
) -> np.ndarray:
    """Filters by a magnitude response over frequency. Circular for loops; zero-padded otherwise."""
    n = len(x)
    m = n if circular else n + secs(0.5)
    spec = np.fft.rfft(x, m)
    f = np.fft.rfftfreq(m, 1 / SR)
    return np.fft.irfft(spec * shape(f), m)[:n]


def lowpass(cut: float, order: int = 2) -> Callable[[np.ndarray], np.ndarray]:
    return lambda f: 1 / np.sqrt(1 + (f / cut) ** (2 * order))


def highpass(cut: float, order: int = 2) -> Callable[[np.ndarray], np.ndarray]:
    return lambda f: 1 / np.sqrt(1 + (cut / np.maximum(f, 1e-3)) ** (2 * order))


def bandpass(centre: float, q: float) -> Callable[[np.ndarray], np.ndarray]:
    def shape(f: np.ndarray) -> np.ndarray:
        r = np.maximum(f, 1e-3) / centre
        return 1 / np.sqrt(1 + (q * (r - 1 / r)) ** 2)

    return shape


def combine(
    *shapes: Callable[[np.ndarray], np.ndarray],
) -> Callable[[np.ndarray], np.ndarray]:
    def shape(f: np.ndarray) -> np.ndarray:
        out = np.ones_like(f)
        for s in shapes:
            out = out * s(f)
        return out

    return shape


def white(n: int, rng: np.random.Generator) -> np.ndarray:
    return rng.standard_normal(n)


def pink(n: int, rng: np.random.Generator) -> np.ndarray:
    """1/f noise made circularly, so a loop of it has no seam."""
    spec = np.fft.rfft(rng.standard_normal(n))
    f = np.fft.rfftfreq(n, 1 / SR)
    spec[1:] /= np.sqrt(f[1:])
    spec[0] = 0
    y = np.fft.irfft(spec, n)
    return y / np.std(y)


def slow_noise(n: int, max_hz: float, rng: np.random.Generator) -> np.ndarray:
    """A smooth random curve, periodic over n samples, in [0, 1]."""
    spec = np.zeros(n // 2 + 1, complex)
    f = np.fft.rfftfreq(n, 1 / SR)
    band = (f > 0) & (f <= max_hz)
    spec[band] = rng.standard_normal(band.sum()) + 1j * rng.standard_normal(band.sum())
    y = np.fft.irfft(spec, n)
    y -= y.min()
    return y / max(y.max(), 1e-9)


def reverb(
    x: np.ndarray,
    seconds: float,
    wet: float,
    seed: int,
    circular: bool = False,
    tone: float = 4000,
) -> np.ndarray:
    """Convolution with a decaying, darkened noise tail: a small timber room or an open valley."""
    rng = np.random.default_rng(seed)
    t = timeline(seconds)
    ir = rng.standard_normal(len(t)) * np.exp(-t / (seconds / 6.9))
    ir = spectral(ir, lowpass(tone, 1))
    ir /= np.sqrt(np.sum(ir**2))
    if circular:
        tail = np.fft.irfft(np.fft.rfft(x) * np.fft.rfft(ir, len(x)), len(x))
        return x * (1 - wet) + tail * wet * 3
    padded = np.concatenate([x, np.zeros(len(ir))])
    m = len(padded)
    tail = np.fft.irfft(np.fft.rfft(padded, m) * np.fft.rfft(ir, m), m)
    return padded * (1 - wet) + tail * wet * 3


def trim(x: np.ndarray, floor_db: float = -70) -> np.ndarray:
    """Drops the silent tail after a reverb."""
    above = np.nonzero(np.abs(x) > db(floor_db) * np.max(np.abs(x)))[0]
    return x[: above[-1] + 1] if len(above) else x


# ---------------------------------------------------------------- instruments


def modes(
    dur: float, partials: list[tuple[float, float, float]], f0: float, seed: int = 0
) -> np.ndarray:
    """A struck object: damped sines (ratio, amplitude, decay seconds) on f0, random phases."""
    rng = np.random.default_rng(seed)
    t = timeline(dur)
    y = np.zeros_like(t)
    for ratio, amp, tau in partials:
        f = f0 * ratio
        if f < SR / 2 - 500:
            y += (
                amp
                * np.sin(2 * np.pi * f * t + rng.uniform(0, 2 * np.pi))
                * np.exp(-t / tau)
            )
    return y


def wood(
    f0: float, dur: float = 0.12, damp: float = 1.0, seed: int = 0, bright: float = 2500
) -> np.ndarray:
    """A knock on dry timber: three inharmonic modes and a short filtered noise transient."""
    rng = np.random.default_rng(seed)
    body = modes(
        dur,
        [
            (1, 1.0, 0.030 * damp),
            (2.32, 0.45, 0.014 * damp),
            (3.87, 0.22, 0.007 * damp),
        ],
        f0,
        seed,
    )
    hit = white(secs(dur), rng) * np.exp(-timeline(dur) / 0.0018)
    hit = spectral(hit, bandpass(bright, 0.9)) * 0.6
    return edge_fade(body + hit, 0.0005, 0.005)


def marimba(f0: float, dur: float = 0.9, seed: int = 0) -> np.ndarray:
    """A rosewood bar: the fundamental, the tuned fourth partial near 3.9x, a short high mode, a soft mallet."""
    rng = np.random.default_rng(seed)
    y = modes(dur, [(1, 1.0, 0.32), (3.93, 0.28, 0.07), (9.2, 0.06, 0.018)], f0, seed)
    mallet = (
        spectral(white(secs(dur), rng) * np.exp(-timeline(dur) / 0.0025), lowpass(2200))
        * 0.25
    )
    return edge_fade(y + mallet, 0.001, 0.02)


def kalimba(f0: float, dur: float = 0.8, seed: int = 0) -> np.ndarray:
    """A plucked tine: a warm fundamental and a quick metallic overtone near 5.9x."""
    return edge_fade(
        modes(dur, [(1, 1.0, 0.45), (2.0, 0.08, 0.2), (5.93, 0.18, 0.04)], f0, seed),
        0.0015,
        0.02,
    )


def chime(f0: float, dur: float = 2.0, seed: int = 0) -> np.ndarray:
    """A small tubular chime: free-bar partials 1, 2.76, 5.40, 8.93, the high ones dying first."""
    y = modes(
        dur,
        [(1, 1.0, 1.1), (2.76, 0.42, 0.45), (5.40, 0.2, 0.18), (8.93, 0.07, 0.07)],
        f0,
        seed,
    )
    return edge_fade(spectral(y, lowpass(7000)), 0.003, 0.05)


def church_bell(f0: float, dur: float = 3.0, seed: int = 0) -> np.ndarray:
    """A cast bell: hum, prime, minor tierce, quint, nominal and upper partials. The minor third makes it grave."""
    p = [
        (0.5, 0.55, dur * 0.55),
        (1.0, 0.9, dur * 0.33),
        (1.19, 0.6, dur * 0.25),
        (1.5, 0.3, dur * 0.18),
        (2.0, 0.55, dur * 0.14),
        (2.52, 0.22, dur * 0.08),
        (2.66, 0.18, dur * 0.07),
        (3.01, 0.12, dur * 0.05),
        (4.1, 0.06, dur * 0.03),
    ]
    rng = np.random.default_rng(seed)
    y = modes(dur, p, f0, seed)
    clang = (
        spectral(
            white(secs(dur), rng) * np.exp(-timeline(dur) / 0.004),
            bandpass(f0 * 4, 1.5),
        )
        * 0.15
    )
    return edge_fade(spectral(y + clang, lowpass(4500)), 0.002, 0.08)


def hand_bell(f0: float, dur: float = 0.8, seed: int = 0) -> np.ndarray:
    p = [(1.0, 1.0, 0.5), (2.0, 0.3, 0.35), (2.98, 0.35, 0.2), (4.3, 0.12, 0.08)]
    return edge_fade(modes(dur, p, f0, seed), 0.001, 0.03)


def brass(
    freqs: np.ndarray,
    dur: float,
    attack: float = 0.05,
    release: float = 0.12,
    bright: float = 6.0,
    vibrato: float = 0.004,
    seed: int = 0,
) -> np.ndarray:
    """Additive brass: harmonics whose spectrum opens on the attack (the 'blat') and settles, with vibrato
    that fades in. freqs is the pitch curve per sample, so a scoop or a slur is just a curve."""
    rng = np.random.default_rng(seed)
    t = timeline(dur)
    n = len(t)
    freqs = np.broadcast_to(freqs, (n,)).astype(float)
    vib = 1 + vibrato * np.sin(2 * np.pi * 5.0 * t) * np.clip((t - 0.25) / 0.4, 0, 1)
    phase = 2 * np.pi * np.cumsum(freqs * vib) / SR
    # Brightness: dark at the very start, overshoots just after the attack, settles a little lower.
    b = np.interp(
        t,
        [0, attack * 0.6, attack * 1.6, dur],
        [1.2, bright * 1.25, bright, bright * 0.85],
    )
    amp = np.clip(t / attack, 0, 1) ** 1.5 * np.clip((dur - t) / release, 0, 1)
    y = np.zeros(n)
    for k in range(1, 28):
        if np.max(freqs) * k > SR / 2 - 1000:
            break
        y += (1 / k) * np.exp(-(k - 1) / b) * np.sin(k * phase + rng.uniform(0, 0.4))
    breath = spectral(white(n, rng), bandpass(np.mean(freqs) * 6, 1.2)) * 0.015
    return (y + breath) * amp


# ---------------------------------------------------------------- the cues


@dataclass(frozen=True)
class Sound:
    name: str
    make: Callable[[], np.ndarray]
    peak_db: float
    loop: bool = False


def ui_click() -> np.ndarray:
    return reverb(wood(1150, 0.09, seed=1), 0.25, 0.06, 101)


def ui_hover() -> np.ndarray:
    return wood(2400, 0.04, damp=0.35, seed=2, bright=4500)


def paper(
    dur: float, centres: tuple[float, float], swell_at: float, seed: int
) -> np.ndarray:
    """Paper moving: two noise bands, one handing over to the other, with a grainy crackle."""
    rng = np.random.default_rng(seed)
    t = timeline(dur)
    n = len(t)
    lo = spectral(white(n, rng), bandpass(centres[0], 1.4))
    hi = spectral(white(n, rng), bandpass(centres[1], 1.6))
    x = np.clip(t / dur, 0, 1)
    body = lo * (1 - x) + hi * x
    grain = 0.55 + 0.45 * (rng.random(n) < 0.03)
    grain = spectral(grain, lowpass(900, 1), circular=True)
    env = np.exp(-(((t - swell_at) / (dur * 0.28)) ** 2))
    return body * grain * env


def ui_open() -> np.ndarray:
    y = paper(0.22, (1300, 3600), 0.11, 3)
    y = normalise(y, -6)
    place(y, wood(720, 0.05, damp=0.8, seed=4), 0.17, 0.5)
    return reverb(edge_fade(y), 0.3, 0.08, 103)


def ui_close() -> np.ndarray:
    y = paper(0.18, (3400, 1100), 0.08, 5)
    y = normalise(y, -6)
    place(y, wood(520, 0.06, damp=0.9, seed=6), 0.13, 0.6)
    return reverb(edge_fade(y), 0.3, 0.08, 105)


def ui_confirm() -> np.ndarray:
    y = np.zeros(secs(0.9))
    place(y, marimba(523.25, 0.8, seed=7), 0.0, 0.8)
    place(y, marimba(783.99, 0.8, seed=8), 0.07, 1.0)
    return reverb(y, 0.4, 0.1, 107)


def ui_refuse() -> np.ndarray:
    y = np.zeros(secs(0.3))
    place(y, wood(185, 0.12, damp=1.6, seed=9, bright=900), 0.0, 1.0)
    place(y, wood(150, 0.12, damp=1.6, seed=10, bright=800), 0.095, 0.85)
    return reverb(spectral(y, lowpass(1400)), 0.3, 0.08, 109)


def ui_tab() -> np.ndarray:
    rng = np.random.default_rng(11)
    t = timeline(0.06)
    flick = spectral(
        white(len(t), rng), combine(highpass(2000), bandpass(4200, 1.2))
    ) * np.exp(-t / 0.012)
    y = normalise(flick, -6)
    place(y, wood(1800, 0.04, damp=0.4, seed=12, bright=5000), 0.004, 0.5)
    return edge_fade(y, 0.0005, 0.008)


def letter_info() -> np.ndarray:
    return trim(reverb(chime(1046.5, 2.0, seed=13), 1.2, 0.22, 113))


def letter_choice() -> np.ndarray:
    y = np.zeros(secs(2.3))
    place(y, chime(783.99, 2.0, seed=14), 0.0, 0.8)
    place(y, chime(1046.5, 2.0, seed=15), 0.18, 1.0)
    return trim(reverb(y, 1.2, 0.22, 114))


def letter_threat() -> np.ndarray:
    y = np.zeros(secs(3.4))
    place(y, church_bell(392.0, 2.8, seed=16), 0.0, 1.0)
    place(y, church_bell(392.0, 2.8, seed=17), 0.55, 0.8)
    return trim(reverb(y, 1.6, 0.25, 116))


def raid() -> np.ndarray:
    """A war horn: two blasts on G2, the second slurring up a fourth, in an open valley."""
    y = np.zeros(secs(3.0))
    d1 = 1.1
    t1 = timeline(d1)
    f1 = 98.0 * (1 - 0.03 * np.exp(-t1 / 0.08))  # the lip scoops up into the note
    place(
        y,
        brass(f1, d1, attack=0.18, release=0.25, bright=3.2, vibrato=0.003, seed=18),
        0.0,
    )
    d2 = 1.5
    t2 = timeline(d2)
    slur = np.clip((t2 - 0.9) / 0.15, 0, 1)
    f2 = 98.0 * (1 - 0.03 * np.exp(-t2 / 0.08)) * (1 + (4 / 3 - 1) * slur)
    place(
        y,
        brass(f2, d2, attack=0.16, release=0.35, bright=3.6, vibrato=0.004, seed=19),
        1.25,
        0.95,
    )
    y = spectral(y, lowpass(2400, 1))
    return trim(reverb(y, 2.2, 0.32, 118, tone=2500))


def death() -> np.ndarray:
    return trim(
        reverb(
            spectral(church_bell(146.83, 4.5, seed=20), lowpass(2600)), 2.0, 0.3, 120
        )
    )


def birth() -> np.ndarray:
    y = np.zeros(secs(1.4))
    for i, f in enumerate((1046.5, 1318.5, 1568.0)):
        place(y, kalimba(f, 0.9, seed=21 + i), 0.12 * i, 0.8 + 0.1 * i)
    return trim(reverb(y, 1.0, 0.2, 121))


def era_fanfare() -> np.ndarray:
    """A brass call in C: a G-C-E pickup, a held G, then the full chord over a timpani stroke."""
    y = np.zeros(secs(3.6))
    trumpet = {"attack": 0.035, "release": 0.06, "bright": 7.5, "vibrato": 0.0}
    for i, f in enumerate((196.0, 261.63, 329.63)):
        place(
            y,
            brass(np.full(secs(0.14), f * 2), 0.14, seed=30 + i, **trumpet),
            0.13 * i,
            0.55,
        )
    place(
        y,
        brass(
            np.full(secs(0.42), 392.0 * 2),
            0.42,
            attack=0.04,
            release=0.08,
            bright=7.5,
            vibrato=0.003,
            seed=33,
        ),
        0.39,
        0.6,
    )
    chord_at = 0.84
    for i, (f, g) in enumerate(
        ((130.81, 0.7), (261.63, 0.55), (329.63, 0.45), (392.0, 0.45), (523.25, 0.5))
    ):
        place(
            y,
            brass(
                np.full(secs(2.2), f),
                2.2,
                attack=0.07,
                release=0.5,
                bright=5.5,
                vibrato=0.004,
                seed=40 + i,
            ),
            chord_at,
            g,
        )
    t = timeline(1.2)
    timp = np.sin(2 * np.pi * np.cumsum(55 + 12 * np.exp(-t / 0.05)) / SR) * np.exp(
        -t / 0.35
    )
    timp += (
        spectral(white(len(t), np.random.default_rng(45)), lowpass(500))
        * np.exp(-t / 0.03)
        * 0.3
    )
    place(y, timp, chord_at - 0.01, 1.1)
    return trim(reverb(y, 2.0, 0.28, 130, tone=3500))


def research_done() -> np.ndarray:
    y = np.zeros(secs(1.6))
    for i, f in enumerate((587.33, 659.25, 880.0, 1174.66)):
        place(
            y,
            marimba(f, 1.0 if i == 3 else 0.5, seed=50 + i),
            0.08 * i + (0.04 if i == 3 else 0),
            0.75 + 0.08 * i,
        )
    return trim(reverb(y, 1.0, 0.18, 150))


def trader() -> np.ndarray:
    """A pedlar's hand bell shaken three times, and the cart's wooden clack."""
    y = np.zeros(secs(1.3))
    for i in range(3):
        place(
            y,
            hand_bell(1567.98 * (1 + 0.004 * (i - 1)), 0.8, seed=60 + i),
            0.11 * i,
            0.9 - 0.15 * i,
        )
    place(y, wood(380, 0.1, damp=1.2, seed=63, bright=1500), 0.42, 0.5)
    place(y, wood(340, 0.1, damp=1.2, seed=64, bright=1400), 0.58, 0.4)
    return trim(reverb(y, 0.9, 0.2, 160))


def fire() -> np.ndarray:
    """A fire bell rung fast over the crackle and low roar of something catching."""
    rng = np.random.default_rng(70)
    dur = 2.0
    t = timeline(dur)
    n = len(t)
    roar = (
        spectral(white(n, rng), lowpass(350))
        * np.clip(t / 0.5, 0, 1)
        * np.clip((dur - t) / 0.6, 0, 1)
    )
    crackle = np.zeros(n)
    for at in rng.uniform(0, dur - 0.05, 90):
        pop = spectral(white(secs(0.006), rng), bandpass(rng.uniform(1500, 5000), 1.5))
        place(
            crackle, pop * np.exp(-timeline(0.006) / 0.0015), at, rng.uniform(0.3, 1.0)
        )
    y = normalise(roar, -14) + normalise(crackle, -12)
    for i in range(6):
        place(
            y,
            normalise(hand_bell(1174.66, 0.5, seed=71 + i), -7),
            0.09 * i,
            1.0 - 0.08 * i,
        )
    return trim(reverb(y, 0.8, 0.15, 170))


def building_done() -> np.ndarray:
    """Three mallet blows on a timber frame, then a warm two-note marimba 'done'."""
    y = np.zeros(secs(1.9))
    for i in range(3):
        place(
            y,
            wood(330 - 10 * i, 0.18, damp=2.0, seed=80 + i, bright=1800),
            0.22 * i,
            1.0,
        )
    place(y, marimba(523.25, 1.0, seed=83), 0.72, 0.55)
    place(y, marimba(659.25, 1.0, seed=84), 0.72, 0.5)
    return trim(reverb(y, 0.7, 0.15, 180))


def two_ticks(
    f1: float, f2: float, gap: float, seed: int, damp: float = 0.7
) -> np.ndarray:
    y = np.zeros(secs(gap + 0.12))
    place(y, wood(f1, 0.08, damp=damp, seed=seed), 0.0, 0.85)
    place(y, wood(f2, 0.08, damp=damp, seed=seed + 1), gap, 1.0)
    return reverb(y, 0.25, 0.06, 190 + seed)


def speed_up() -> np.ndarray:
    return two_ticks(900, 1350, 0.06, 90)


def speed_down() -> np.ndarray:
    return two_ticks(1350, 900, 0.06, 92)


def pause() -> np.ndarray:
    return spectral(two_ticks(420, 280, 0.09, 94, damp=1.3), lowpass(2000))


def resume() -> np.ndarray:
    return spectral(two_ticks(280, 420, 0.09, 96, damp=1.3), lowpass(2000))


# ---------------------------------------------------------------- loops (seamless by construction)


def whole_cycles(hz: float, length: float) -> float:
    """The nearest frequency that fits a whole number of cycles into the loop."""
    return max(1, round(hz * length)) / length


def amb_day() -> np.ndarray:
    """A meadow at midday: a soft pink breeze that breathes, and a few distant birds."""
    length = 24.0
    n = secs(length)
    rng = np.random.default_rng(200)
    t = timeline(length)
    breeze = spectral(pink(n, rng), combine(lowpass(900), highpass(80)), circular=True)
    breeze *= 0.55 + 0.45 * slow_noise(n, 0.2, rng)
    birds = np.zeros(n)
    for at in rng.uniform(0, length, 9):
        d = rng.uniform(0.06, 0.14)
        tt = timeline(d)
        f0, f1 = rng.uniform(2600, 3400), rng.uniform(3600, 5200)
        sweep = f0 + (f1 - f0) * (tt / d) ** rng.uniform(0.5, 2)
        chirp = np.sin(2 * np.pi * np.cumsum(sweep) / SR) * np.sin(np.pi * tt / d) ** 2
        for k in range(rng.integers(1, 4)):
            place(
                birds,
                chirp,
                at + k * rng.uniform(0.12, 0.2),
                rng.uniform(0.4, 1.0),
                wrap=True,
            )
    birds = spectral(birds, lowpass(6000), circular=True)
    y = normalise(breeze, -16) + normalise(birds, -24)
    del t
    return reverb(y, 1.5, 0.25, 201, circular=True)


def amb_night() -> np.ndarray:
    """A warm night: four crickets at different distances and rates over a very low breeze."""
    length = 16.0
    n = secs(length)
    rng = np.random.default_rng(210)
    crickets = np.zeros(n)
    for c in range(4):
        carrier = rng.uniform(3900, 4900)
        pulse_d = 0.014
        tt = timeline(pulse_d)
        pulse = np.sin(2 * np.pi * carrier * tt) * np.sin(np.pi * tt / pulse_d) ** 2
        period = rng.uniform(0.7, 1.15)
        gain = [1.0, 0.6, 0.4, 0.25][c]
        at = rng.uniform(0, period)
        while at < length:
            for k in range(rng.integers(3, 5)):
                place(crickets, pulse, at + k * 0.034, gain, wrap=True)
            at += period * rng.uniform(0.9, 1.1)
    crickets = spectral(crickets, lowpass(6500), circular=True)
    air = spectral(pink(n, rng), lowpass(500), circular=True) * (
        0.6 + 0.4 * slow_noise(n, 0.15, rng)
    )
    y = normalise(crickets, -18) + normalise(air, -24)
    return reverb(y, 1.2, 0.3, 211, circular=True)


def amb_wind() -> np.ndarray:
    """Wind over open ground: two bands of noise handing over slowly, with gusts. Rises with the camera."""
    length = 20.0
    n = secs(length)
    rng = np.random.default_rng(220)
    low = spectral(pink(n, rng), bandpass(320, 1.1), circular=True)
    high = spectral(pink(n, rng), bandpass(850, 2.2), circular=True)
    sway = slow_noise(n, 0.12, rng)
    gust = slow_noise(n, 0.35, rng) ** 2
    y = low * (0.5 + 0.5 * sway) + high * (0.25 + 0.75 * gust) * 0.7
    return normalise(y, -12)


def amb_cold() -> np.ndarray:
    """Winter wind: hollow and whistling, narrow resonances that wander, over a low rumble."""
    length = 20.0
    n = secs(length)
    rng = np.random.default_rng(230)
    rumble = spectral(pink(n, rng), lowpass(220), circular=True)
    whistle_a = spectral(pink(n, rng), bandpass(780, 9), circular=True)
    whistle_b = spectral(pink(n, rng), bandpass(1240, 11), circular=True)
    wa, wb = slow_noise(n, 0.1, rng), slow_noise(n, 0.14, rng)
    gust = slow_noise(n, 0.3, rng) ** 1.5
    y = normalise(rumble, -16) * (0.6 + 0.4 * gust) + normalise(
        whistle_a * wa**2 + whistle_b * wb**2, -16
    )
    return normalise(y, -12)


def amb_rain() -> np.ndarray:
    """Steady rain: a dense hiss shaped like falling water, and many single drops on leaves and thatch."""
    length = 12.0
    n = secs(length)
    rng = np.random.default_rng(240)
    hiss = spectral(
        white(n, rng), combine(highpass(600), lowpass(7000, 1)), circular=True
    )
    hiss *= 0.8 + 0.2 * slow_noise(n, 0.4, rng)
    drops = np.zeros(n)
    for at in rng.uniform(0, length, 1400):
        f = rng.uniform(1800, 6000)
        d = 0.01
        drop = np.sin(2 * np.pi * f * timeline(d)) * np.exp(-timeline(d) / 0.0018)
        place(drops, drop, at, rng.uniform(0.1, 1.0) ** 2, wrap=True)
    y = normalise(hiss, -18) + normalise(drops, -16)
    return reverb(y, 0.8, 0.2, 241, circular=True)


def music_pad() -> np.ndarray:
    """A slow pad that breathes between D (D A D F#) and G (G D B D) across one 48 s loop. Each chord is a
    trio of detuned sines per voice; every frequency fits whole cycles into the loop."""
    length = 48.0
    n = secs(length)
    rng = np.random.default_rng(250)
    t = timeline(length)
    w = 0.5 - 0.5 * np.cos(2 * np.pi * t / length)  # 0 at the seam, 1 mid-loop
    chords = [(146.83, 220.0, 293.66, 369.99), (98.0, 146.83, 246.94, 293.66)]
    y = np.zeros(n)
    for ci, chord in enumerate(chords):
        weight = (1 - w) if ci == 0 else w
        for vi, f in enumerate(chord):
            for detune in (-0.0015, 0.0, 0.0015):
                hz = whole_cycles(f * (1 + detune), length)
                breathe = 0.7 + 0.3 * np.sin(
                    2 * np.pi * whole_cycles(0.05 + 0.02 * vi, length) * t
                    + rng.uniform(0, 6)
                )
                y += (
                    np.sin(2 * np.pi * hz * t + rng.uniform(0, 6))
                    * breathe
                    * weight
                    * (1.0 if vi == 0 else 0.6)
                )
                y += (
                    0.12
                    * np.sin(2 * np.pi * 2 * hz * t + rng.uniform(0, 6))
                    * breathe
                    * weight
                )
    y = spectral(y, lowpass(1200), circular=True)
    return normalise(reverb(y, 3.0, 0.35, 251, circular=True), -14)


SOUNDS = [
    Sound("ui_click", ui_click, -9),
    Sound("ui_hover", ui_hover, -20),
    Sound("ui_open", ui_open, -12),
    Sound("ui_close", ui_close, -13),
    Sound("ui_confirm", ui_confirm, -9),
    Sound("ui_refuse", ui_refuse, -10),
    Sound("ui_tab", ui_tab, -14),
    Sound("letter_info", letter_info, -9),
    Sound("letter_choice", letter_choice, -8),
    Sound("letter_threat", letter_threat, -6),
    Sound("event_raid", raid, -4),
    Sound("event_death", death, -8),
    Sound("event_birth", birth, -9),
    Sound("event_era", era_fanfare, -3),
    Sound("event_research", research_done, -9),
    Sound("event_trader", trader, -9),
    Sound("event_fire", fire, -6),
    Sound("event_built", building_done, -8),
    Sound("time_faster", speed_up, -12),
    Sound("time_slower", speed_down, -12),
    Sound("time_pause", pause, -11),
    Sound("time_resume", resume, -11),
    Sound("amb_day", amb_day, -10, loop=True),
    Sound("amb_night", amb_night, -10, loop=True),
    Sound("amb_wind", amb_wind, -10, loop=True),
    Sound("amb_cold", amb_cold, -10, loop=True),
    Sound("amb_rain", amb_rain, -10, loop=True),
    Sound("music_pad", music_pad, -12, loop=True),
]


def write_wav(path: Path, x: np.ndarray) -> None:
    pcm = np.clip(np.round(x * 32767), -32768, 32767).astype("<i2")
    with wave.open(str(path), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(pcm.tobytes())


def main() -> None:
    OUT.mkdir(parents=True, exist_ok=True)
    for s in SOUNDS:
        x = s.make()
        x = normalise(x, s.peak_db)
        if not s.loop:
            x = edge_fade(x, 0.0005, 0.01)
        write_wav(OUT / f"{s.name}.wav", x)
        seam = abs(x[0] - x[-1]) if s.loop else 0.0
        rms = 20 * np.log10(np.sqrt(np.mean(x**2)) + 1e-12)
        print(
            f"{s.name:16s} {len(x) / SR:6.2f}s  peak {s.peak_db:4.0f} dBFS  rms {rms:6.1f} dBFS"
            + (f"  seam step {seam:.4f}" if s.loop else "")
        )


if __name__ == "__main__":
    main()
