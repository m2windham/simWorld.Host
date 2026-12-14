"""
The Dusk glyphs: white line icons on transparent, 64 px, tinted in code (UiArt.Icon(folder, handle, dark) and
Image.color). They match the delivered Dusk set (Dock/, Dusk/Needs, Dusk/Speed ...): drawn on a 24-unit grid
scaled to 64 px, a 2-unit stroke with round caps and joins, about 2 units of margin, supersampled 8x.

Run from the repository root:  python tools/art2d/glyphs.py [--check]
Writes Assets/Art/Icons/Resources/Icons/<folder>/<name>.png, and a .meta beside a new file (a copy of an existing
glyph's import settings under a fresh guid), so a new glyph imports as a sprite before anyone opens the Editor.
--check redraws into memory and fails if any file on disk differs.

UI round 2 (2026-12-14), from docs/requests/ui-text-cleanup-icons.md:
    Actions/JumpTo   a letter card's "Jump to" (locate: a ring with four ticks and a dot)
    Actions/Dismiss  a letter card's "Dismiss" (a cross)
    Actions/Close    a panel's close button (the same cross)
    Dusk/Needs/Health  the status bar's Health figure (a heart with a pulse line through it)

Batch 3: ChronicleMarks/<Family>, the chronicle's family marks (Conflict, Diplomacy, Life, Death, Food, Progress,
Edict, Nature), chosen by ChronicleMarks.cs.
"""

from __future__ import annotations

import hashlib
import math
import sys
import uuid
from pathlib import Path

from PIL import Image, ImageChops, ImageDraw

ROOT = Path(__file__).resolve().parents[2]
ICONS = ROOT / "Assets/Art/Icons/Resources/Icons"
META_TEMPLATE = ICONS / "Dusk/Needs/Food.png.meta"

SIZE = 64
SS = 8  # supersampling
GRID = 24.0
STROKE = 2.0


class Glyph:
    def __init__(self) -> None:
        self.px = SIZE * SS
        self.im = Image.new("L", (self.px, self.px), 0)
        self.d = ImageDraw.Draw(self.im)

    def _p(self, x: float, y: float) -> tuple[float, float]:
        k = self.px / GRID
        return (x * k, y * k)

    def _w(self, units: float) -> float:
        return units * self.px / GRID

    def dot(self, x: float, y: float, r: float) -> None:
        cx, cy = self._p(x, y)
        rr = self._w(r)
        self.d.ellipse([cx - rr, cy - rr, cx + rr, cy + rr], fill=255)

    def line(self, pts: list[tuple[float, float]], closed: bool = False) -> None:
        """A polyline with round caps and joins."""
        if closed:
            pts = pts + [pts[0]]
        w = self._w(STROKE)
        q = [self._p(x, y) for x, y in pts]
        self.d.line(q, fill=255, width=int(round(w)))
        for x, y in pts:
            self.dot(x, y, STROKE / 2)

    def ring(self, x: float, y: float, r: float) -> None:
        n = 96
        self.line([(x + r * math.cos(2 * math.pi * i / n), y + r * math.sin(2 * math.pi * i / n)) for i in range(n)], True)

    def image(self) -> Image.Image:
        alpha = self.im.resize((SIZE, SIZE), Image.BOX)
        out = Image.new("RGBA", (SIZE, SIZE), (255, 255, 255, 0))
        out.putalpha(alpha)
        return out


GLYPHS = {}


def glyph(path: str):
    def wrap(fn):
        GLYPHS[path] = fn
        return fn

    return wrap


@glyph("Actions/JumpTo")
def _jump(g: Glyph) -> None:
    g.ring(12, 12, 6.5)
    for a, b in (((3, 12), (5.5, 12)), ((18.5, 12), (21, 12)), ((12, 3), (12, 5.5)), ((12, 18.5), (12, 21))):
        g.line([a, b])
    g.dot(12, 12, 2.6)


def _cross(g: Glyph) -> None:
    g.line([(6, 6), (18, 18)])
    g.line([(18, 6), (6, 18)])


@glyph("Actions/Dismiss")
def _dismiss(g: Glyph) -> None:
    _cross(g)


@glyph("Actions/Close")
def _close(g: Glyph) -> None:
    _cross(g)


# ---- UI round 2, batch 4: help, fold and checklist marks. ----


@glyph("Actions/Info")
def _info(g: Glyph) -> None:
    # The usual "i in a circle": hover me for the longer story.
    g.ring(12, 12, 9)
    g.dot(12, 7.6, 1.5)
    g.line([(12, 11), (12, 16.8)])


@glyph("Actions/Expand")
def _expand(g: Glyph) -> None:
    # A folded list points across, as a file tree's closed folder does.
    g.line([(9.5, 6), (15.5, 12), (9.5, 18)])


@glyph("Actions/Collapse")
def _collapse(g: Glyph) -> None:
    # An open one points down at what it shows.
    g.line([(6, 9.5), (12, 15.5), (18, 9.5)])


@glyph("Actions/Check")
def _check(g: Glyph) -> None:
    g.line([(5, 12.5), (10, 17.5), (19, 7)])


@glyph("Actions/Pending")
def _pending(g: Glyph) -> None:
    # The empty box of a checklist line still to do, drawn as a ring to sit beside the round check.
    g.ring(12, 12, 6.5)


# ---- UI round 2, batch 5: the clock card's weather, one per WeatherDef (white, tinted in code). ----


def _cloud(g: Glyph, dy: float = 0.0) -> None:
    pts = [(6.5, 16 + dy)]
    pts += _arc(7.5, 13 + dy, 3, 110, 250, 16)
    pts += _arc(12, 10.5 + dy, 4.3, 200, 340, 24)
    pts += _arc(16.5, 13 + dy, 3, 280, 450, 16)
    g.line(pts, closed=True)


@glyph("Weather/Clear")
def _clear(g: Glyph) -> None:
    g.ring(12, 12, 4)
    for i in range(8):
        a = math.radians(45 * i)
        g.line([(12 + 6.6 * math.cos(a), 12 + 6.6 * math.sin(a)), (12 + 9 * math.cos(a), 12 + 9 * math.sin(a))])


@glyph("Weather/Fog")
def _fog(g: Glyph) -> None:
    g.line([(4, 8), (17, 8)])
    g.line([(7, 12), (20, 12)])
    g.line([(4, 16), (17, 16)])


def _drops(g: Glyph, xs: list[float]) -> None:
    for x in xs:
        g.line([(x + 1, 15.5), (x - 0.5, 19.5)])


@glyph("Weather/Rain")
def _rain(g: Glyph) -> None:
    _cloud(g, -4)
    _drops(g, [8, 12, 16])


@glyph("Weather/FoggyRain")
def _foggy_rain(g: Glyph) -> None:
    _cloud(g, -4)
    _drops(g, [9.5, 14.5])
    g.line([(5, 21), (19, 21)])


@glyph("Weather/RainyThunderstorm")
def _storm(g: Glyph) -> None:
    _cloud(g, -4)
    g.line([(13, 13.5), (10, 17.5), (13.5, 17.5), (10.5, 21.5)])


@glyph("Weather/SnowGentle")
def _snow(g: Glyph) -> None:
    for i in range(3):
        a = math.radians(90 + 60 * i)
        g.line([(12 + 8 * math.cos(a), 12 + 8 * math.sin(a)), (12 - 8 * math.cos(a), 12 - 8 * math.sin(a))])


@glyph("Weather/SnowHard")
def _snowstorm(g: Glyph) -> None:
    _cloud(g, -4)
    for x, y in ((7.5, 16), (12, 18), (16.5, 16), (9.5, 21), (14.5, 21)):
        g.dot(x, y, 1.3)


@glyph("Dusk/Needs/Health")
def _health(g: Glyph) -> None:
    # The heart curve x = 16 sin^3 t, y = 13 cos t - 5 cos 2t - 2 cos 3t - cos 4t, fitted to 20 x 18 units.
    pts = []
    n = 120
    for i in range(n):
        t = 2 * math.pi * i / n
        x = 16 * math.sin(t) ** 3
        y = 13 * math.cos(t) - 5 * math.cos(2 * t) - 2 * math.cos(3 * t) - math.cos(4 * t)
        pts.append((12 + x * 0.56, 11.6 - y * 0.56))
    g.line(pts, closed=True)
    # A pulse through it, as the alert set's life-threatening glyph has, so it reads as health, not love.
    g.line([(4.2, 12.4), (8.2, 12.4), (9.9, 9.4), (12.6, 15.4), (14.5, 12.4), (19.8, 12.4)])


# ---- Chronicle family marks (UI round 2, batch 3): one per kind of history, tinted by ChronicleMarks in code. ----


def _arc(cx: float, cy: float, r: float, a0: float, a1: float, n: int = 40) -> list[tuple[float, float]]:
    return [(cx + r * math.cos(math.radians(a0 + (a1 - a0) * i / n)), cy + r * math.sin(math.radians(a0 + (a1 - a0) * i / n))) for i in range(n + 1)]


def _leaf(a: tuple[float, float], b: tuple[float, float], bulge: float) -> list[tuple[float, float]]:
    """A lens from a to b, each side bowed out by bulge (units)."""
    (ax, ay), (bx, by) = a, b
    dx, dy = bx - ax, by - ay
    length = math.hypot(dx, dy)
    nx, ny = -dy / length, dx / length
    pts = []
    for side in (1, -1):
        rng = range(0, 21) if side == 1 else range(20, -1, -1)
        for i in rng:
            t = i / 20
            k = math.sin(math.pi * t) * bulge * side
            pts.append((ax + dx * t + nx * k, ay + dy * t + ny * k))
    return pts


@glyph("ChronicleMarks/Conflict")
def _conflict(g: Glyph) -> None:
    g.line([(19, 5), (6, 18)])
    g.line([(5, 5), (18, 18)])
    g.line([(5.5, 14.5), (9.5, 18.5)])
    g.line([(14.5, 18.5), (18.5, 14.5)])
    g.line([(6, 18), (4, 20)])
    g.line([(18, 18), (20, 20)])


@glyph("ChronicleMarks/Diplomacy")
def _diplomacy(g: Glyph) -> None:
    g.line([(6, 3), (6, 21)])
    g.line([(6, 4), (18.5, 4), (15.5, 8.5), (18.5, 13), (6, 13)])


@glyph("ChronicleMarks/Life")
def _life(g: Glyph) -> None:
    g.line([(12, 21), (12, 11)])
    g.line(_leaf((12, 14), (5, 8), 2.6), closed=True)
    g.line(_leaf((12, 11), (19, 4.5), 2.8), closed=True)


@glyph("ChronicleMarks/Death")
def _death(g: Glyph) -> None:
    g.line([(6.5, 19)] + _arc(12, 10, 5.5, 180, 360) + [(17.5, 19)])
    g.line([(4, 20), (20, 20)])
    g.line([(10, 12), (14, 12)])


@glyph("ChronicleMarks/Food")
def _food(g: Glyph) -> None:
    g.line([(12, 21), (12, 4)])
    for y in (6.5, 11, 15.5):
        g.line([(7.5, y), (12, y + 3)])
        g.line([(16.5, y), (12, y + 3)])


@glyph("ChronicleMarks/Progress")
def _progress(g: Glyph) -> None:
    pts = []
    for i in range(10):
        r = 9.5 if i % 2 == 0 else 4.2
        a = math.radians(-90 + 36 * i)
        pts.append((12 + r * math.cos(a), 12.8 + r * math.sin(a)))
    g.line(pts, closed=True)


@glyph("ChronicleMarks/Edict")
def _edict(g: Glyph) -> None:
    g.line([(6, 3.5), (15, 3.5), (18.5, 7), (18.5, 20.5), (6, 20.5)], closed=True)
    for y in (10, 13.5, 17):
        g.line([(9.5, y), (15, y)])


@glyph("ChronicleMarks/Nature")
def _nature(g: Glyph) -> None:
    g.ring(12, 12, 4)
    for i in range(8):
        a = math.radians(45 * i)
        g.line([(12 + 7 * math.cos(a), 12 + 7 * math.sin(a)), (12 + 9.5 * math.cos(a), 12 + 9.5 * math.sin(a))])


def render(path: str) -> Image.Image:
    g = Glyph()
    GLYPHS[path](g)
    return g.image()


def meta_for(png: Path) -> str:
    template = META_TEMPLATE.read_text(encoding="utf-8")
    old = next(line for line in template.splitlines() if line.startswith("guid: "))
    # A guid derived from the path, so re-running never churns a meta it already wrote.
    new = uuid.UUID(hashlib.md5(str(png.relative_to(ROOT)).encode()).hexdigest()).hex
    return template.replace(old, "guid: " + new)


def main(argv: list[str]) -> int:
    check = "--check" in argv
    bad = 0
    for path in GLYPHS:
        png = ICONS / (path + ".png")
        img = render(path)
        if check:
            if not png.exists() or ImageChops.difference(Image.open(png).convert("RGBA"), img).getbbox():
                print("differs:", png.relative_to(ROOT))
                bad += 1
            continue
        png.parent.mkdir(parents=True, exist_ok=True)
        img.save(png)
        meta = png.with_name(png.name + ".meta")
        if not meta.exists():
            meta.write_text(meta_for(png), encoding="utf-8")
        print("wrote", png.relative_to(ROOT))
    return 1 if bad else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
