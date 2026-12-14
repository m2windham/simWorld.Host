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
