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

Release shell (2026-12-27): Actions/Settings, Title, Quit (the game menu's second row), Warning (the error notice),
Previous (a Settings row's back arrow; Expand is its next), Window, Display, VSync, FrameCap, Quality, UiScale,
TextSize (the Settings rows' marks).

Story recap (2026-12-28): Recap/<stat key> for the totals row (peak, born, died, raids, built, research, ages, days)
and Recap/<highlight kind> for the chapter moments (Founding, First, CloseCall, Comeback, GreatLoss, Death, Renown,
End, GreatWork), chosen by StoryRecapCard.cs; Recap/Outlaws for the outlaw row.

Public buildings (2026-12-31): Buildings/<Family> for the building card's family mark (Forge, Workshop, Care, Market,
Money, Learning, Hall, Faith) and Buildings/Renewal for a building being replaced, chosen by BuildingCard.cs. No
creed's emblem on Faith (a lamp's flame) and no medical emblem on Care (a leaf, the herbalist's mark).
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


# ---- Release shell (2026-12-27): the game menu's second row, the error notice and the Settings rows. ----


def _arrowhead(g: Glyph, tip: tuple[float, float], direction: tuple[float, float], size: float = 3.0) -> None:
    """Two short strokes back from tip, either side of direction."""
    dx, dy = direction
    length = math.hypot(dx, dy)
    dx, dy = dx / length, dy / length
    for turn in (math.radians(150), math.radians(-150)):
        c, s_ = math.cos(turn), math.sin(turn)
        bx, by = dx * c - dy * s_, dx * s_ + dy * c
        g.line([tip, (tip[0] + bx * size, tip[1] + by * size)])


@glyph("Actions/Settings")
def _settings(g: Glyph) -> None:
    # A gear: hub, rim and eight teeth.
    g.ring(12, 12, 2.8)
    g.ring(12, 12, 6.6)
    for i in range(8):
        a = math.radians(45 * i + 22.5)
        g.line([(12 + 6.6 * math.cos(a), 12 + 6.6 * math.sin(a)), (12 + 9.4 * math.cos(a), 12 + 9.4 * math.sin(a))])


@glyph("Actions/Title")
def _title(g: Glyph) -> None:
    # A house: back to the title, as "home" is in most menus.
    g.line([(3.5, 11.5), (12, 4), (20.5, 11.5)])
    g.line([(6.5, 10), (6.5, 20), (17.5, 20), (17.5, 10)])
    g.line([(10.5, 20), (10.5, 15), (13.5, 15), (13.5, 20)])


@glyph("Actions/Quit")
def _quit(g: Glyph) -> None:
    # The power mark.
    g.line(_arc(12, 13, 7.5, -50, 230, 48))
    g.line([(12, 3.5), (12, 11.5)])


@glyph("Actions/Warning")
def _warning(g: Glyph) -> None:
    g.line([(12, 3.5), (21, 19.5), (3, 19.5)], closed=True)
    g.line([(12, 9), (12, 13.8)])
    g.dot(12, 16.8, 1.3)


@glyph("Actions/Previous")
def _previous(g: Glyph) -> None:
    # Expand's chevron turned back.
    g.line([(14.5, 6), (8.5, 12), (14.5, 18)])


@glyph("Actions/Window")
def _window(g: Glyph) -> None:
    g.line([(3.5, 5), (20.5, 5), (20.5, 19), (3.5, 19)], closed=True)
    g.line([(3.5, 9), (20.5, 9)])


@glyph("Actions/Display")
def _display(g: Glyph) -> None:
    g.line([(3, 4), (21, 4), (21, 16), (3, 16)], closed=True)
    g.line([(12, 16), (12, 19.5)])
    g.line([(8, 20), (16, 20)])


@glyph("Actions/VSync")
def _vsync(g: Glyph) -> None:
    # Two arrows chasing round: in step with the screen.
    top = _arc(12, 12, 7, 200, 335, 30)
    bottom = _arc(12, 12, 7, 20, 155, 30)
    g.line(top)
    g.line(bottom)
    for a, tip in ((335, top[-1]), (155, bottom[-1])):
        r = math.radians(a)
        _arrowhead(g, tip, (-math.sin(r), math.cos(r)))


@glyph("Actions/FrameCap")
def _frame_cap(g: Glyph) -> None:
    # A gauge with its needle.
    g.line(_arc(12, 13.5, 8, 135, 405, 54))
    g.line([(12, 13.5), (16.5, 9)])
    g.dot(12, 13.5, 1.6)


@glyph("Actions/Quality")
def _quality(g: Glyph) -> None:
    # A four-point sparkle.
    g.line([(12, 3), (14, 10), (21, 12), (14, 14), (12, 21), (10, 14), (3, 12), (10, 10)], closed=True)


@glyph("Actions/UiScale")
def _ui_scale(g: Glyph) -> None:
    # Two corner arrows pulling apart.
    g.line([(4, 9.5), (4, 4), (9.5, 4)])
    g.line([(4, 4), (10, 10)])
    g.line([(20, 14.5), (20, 20), (14.5, 20)])
    g.line([(20, 20), (14, 14)])


@glyph("Actions/TextSize")
def _text_size(g: Glyph) -> None:
    # A large A and a small one.
    g.line([(3, 20), (9, 4.5), (15, 20)])
    g.line([(5.4, 14.5), (12.6, 14.5)])
    g.line([(15, 20), (18, 12), (21, 20)])
    g.line([(16.2, 17), (19.8, 17)])


# ---- Story recap (2026-12-28). ----


def _head(g: Glyph, x: float, y: float, r: float) -> None:
    g.ring(x, y, r)


@glyph("Recap/peak")
def _r_peak(g: Glyph) -> None:
    # Three people, the middle one taller: the most the town held.
    _head(g, 12, 6.5, 2.6)
    g.line(_arc(12, 17.5, 5, 180, 360, 24))
    _head(g, 5.5, 10, 2.1)
    g.line(_arc(5.5, 19, 3.6, 180, 360, 20))
    _head(g, 18.5, 10, 2.1)
    g.line(_arc(18.5, 19, 3.6, 180, 360, 20))


@glyph("Recap/born")
def _r_born(g: Glyph) -> None:
    # A sprout: two leaves on a stem.
    g.line([(12, 21), (12, 10)])
    g.line(_leaf((12, 13), (5, 7), 2.2), closed=True)
    g.line(_leaf((12, 11), (19, 5), 2.2), closed=True)


@glyph("Recap/died")
def _r_died(g: Glyph) -> None:
    # A headstone.
    g.line([(6.5, 20), (6.5, 10)] + _arc(12, 10, 5.5, 180, 360, 30) + [(17.5, 20)])
    g.line([(4, 20.5), (20, 20.5)])
    g.line([(12, 9), (12, 16)])
    g.line([(9.5, 11.5), (14.5, 11.5)])


@glyph("Recap/raids")
def _r_raids(g: Glyph) -> None:
    # A shield.
    g.line([(12, 3.5), (19.5, 6), (19, 13), (12, 20.5), (5, 13), (4.5, 6)], closed=True)
    g.line([(12, 7), (12, 16.5)])


@glyph("Recap/built")
def _r_built(g: Glyph) -> None:
    # A hut with a door.
    g.line([(3.5, 12), (12, 4.5), (20.5, 12)])
    g.line([(6, 10.5), (6, 20), (18, 20), (18, 10.5)])
    g.line([(10.5, 20), (10.5, 14.5), (13.5, 14.5), (13.5, 20)])


@glyph("Recap/research")
def _r_research(g: Glyph) -> None:
    # An open book.
    g.line([(12, 6.5), (12, 19.5)])
    g.line([(12, 6.5), (7, 5), (3, 6), (3, 18.5), (7, 17.5), (12, 19.5)])
    g.line([(12, 6.5), (17, 5), (21, 6), (21, 18.5), (17, 17.5), (12, 19.5)])


@glyph("Recap/ages")
def _r_ages(g: Glyph) -> None:
    # Steps rising: one per age.
    g.line([(3, 20), (3, 16), (8, 16), (8, 11.5), (13, 11.5), (13, 7), (18, 7), (18, 3.5), (21, 3.5)])
    g.line([(3, 20), (21, 20), (21, 3.5)])


@glyph("Recap/days")
def _r_days(g: Glyph) -> None:
    # A calendar page.
    g.line([(4, 6), (20, 6), (20, 20), (4, 20)], closed=True)
    g.line([(4, 10), (20, 10)])
    g.line([(8, 3.5), (8, 7.5)])
    g.line([(16, 3.5), (16, 7.5)])
    g.dot(9, 14, 1.2)
    g.dot(15, 14, 1.2)
    g.dot(9, 17.2, 1.2)


@glyph("Recap/Founding")
def _r_founding(g: Glyph) -> None:
    # A flag planted.
    g.line([(6, 21), (6, 3.5)])
    g.line([(6, 4.5), (18.5, 7.5), (6, 11.5)])
    g.line([(3, 21), (10, 21)])


@glyph("Recap/First")
def _r_first(g: Glyph) -> None:
    # A star.
    pts = []
    for i in range(10):
        a = math.radians(-90 + 36 * i)
        r = 9 if i % 2 == 0 else 4
        pts.append((12 + r * math.cos(a), 12.5 + r * math.sin(a)))
    g.line(pts, closed=True)


@glyph("Recap/CloseCall")
def _r_close_call(g: Glyph) -> None:
    # A shield with a crack.
    g.line([(12, 3.5), (19.5, 6), (19, 13), (12, 20.5), (5, 13), (4.5, 6)], closed=True)
    g.line([(11, 4), (13, 9), (10.5, 12), (13, 16)])


@glyph("Recap/Comeback")
def _r_comeback(g: Glyph) -> None:
    # A line that dips and climbs back higher.
    g.line([(3, 7), (8, 16), (12, 13), (16, 9), (20.5, 4.5)])
    _arrowhead(g, (20.5, 4.5), (0.7, -0.7))
    g.line([(3, 20.5), (21, 20.5)])


@glyph("Recap/GreatLoss")
def _r_great_loss(g: Glyph) -> None:
    # A falling line.
    g.line([(3.5, 5), (8, 9), (12, 8), (20, 18.5)])
    _arrowhead(g, (20, 18.5), (0.6, 0.8))
    g.line([(3, 20.5), (21, 20.5)])


@glyph("Recap/Death")
def _r_death(g: Glyph) -> None:
    _r_died(g)


@glyph("Recap/Renown")
def _r_renown(g: Glyph) -> None:
    # A laurel: two curved sprays.
    left = _arc(12, 11, 8, 100, 250, 24)
    right = _arc(12, 11, 8, -70, 80, 24)
    g.line(left)
    g.line(right)
    for a in (130, 165, 200, 235):
        r = math.radians(a)
        x, y = 12 + 8 * math.cos(r), 11 + 8 * math.sin(r)
        g.line([(x, y), (x - 2.2 * math.sin(r) + 1.2 * math.cos(r), y + 2.2 * math.cos(r) * 0 - 1.6)])
    for a in (50, 15, -20, -55):
        r = math.radians(a)
        x, y = 12 + 8 * math.cos(r), 11 + 8 * math.sin(r)
        g.line([(x, y), (x - 1.2 * math.cos(r) + 0.6, y - 1.6)])


@glyph("Recap/End")
def _r_end(g: Glyph) -> None:
    # A closed book with a ribbon.
    g.line([(5, 4), (18, 4), (18, 20), (5, 20)], closed=True)
    g.line([(8, 4), (8, 20)])
    g.line([(13, 4), (13, 11), (14.75, 9.5), (16.5, 11), (16.5, 4)])


@glyph("Recap/GreatWork")
def _r_great_work(g: Glyph) -> None:
    # A stepped monument.
    g.line([(3, 20.5), (21, 20.5)])
    g.line([(5, 20.5), (5, 16), (19, 16), (19, 20.5)])
    g.line([(7.5, 16), (7.5, 11), (16.5, 11), (16.5, 16)])
    g.line([(10, 11), (12, 3.5), (14, 11)])


@glyph("Recap/Outlaws")
def _r_outlaws(g: Glyph) -> None:
    # A masked face.
    g.ring(12, 12, 8.5)
    g.line([(4.5, 10), (19.5, 10), (19.5, 13), (4.5, 13)], closed=True)


@glyph("Buildings/Forge")
def _b_forge(g: Glyph) -> None:
    # An anvil on its block.
    g.line([(3.5, 7.5), (17, 7.5), (20.5, 9), (17, 10.5), (15, 10.5), (15, 13), (9, 13), (9, 10.5), (6, 10.5)], closed=True)
    g.line([(10, 13), (10, 17), (14, 17), (14, 13)])
    g.line([(7, 20), (17, 20)])
    g.line([(9, 17), (8, 20)])
    g.line([(15, 17), (16, 20)])


@glyph("Buildings/Workshop")
def _b_workshop(g: Glyph) -> None:
    # A mallet over a plank.
    g.line([(5, 5), (11, 11)])
    g.line([(9.5, 13.5), (14.5, 8.5), (17.5, 11.5), (12.5, 16.5)], closed=True)
    g.line([(3, 20), (21, 20)])
    g.line([(3, 20), (3, 18), (21, 18), (21, 20)])


@glyph("Buildings/Care")
def _b_care(g: Glyph) -> None:
    # A leaf with its vein: the herbalist's mark.
    g.line(_leaf((5, 19), (19, 5), 5.5), closed=True)
    g.line([(4, 20), (15, 9)])


@glyph("Buildings/Market")
def _b_market(g: Glyph) -> None:
    # A stall: a scalloped awning on two posts over a counter.
    g.line([(3, 9), (5, 4.5), (19, 4.5), (21, 9)])
    g.line(_arc(6, 9, 3, 0, 180, 12) + _arc(12, 9, 3, 0, 180, 12) + _arc(18, 9, 3, 0, 180, 12))
    g.line([(4.5, 11), (4.5, 20)])
    g.line([(19.5, 11), (19.5, 20)])
    g.line([(4.5, 15), (19.5, 15)])


@glyph("Buildings/Money")
def _b_money(g: Glyph) -> None:
    # A stack of coins, side on: the top coin's face, then each coin's rim below it.
    def ell(cy: float, a0: float, a1: float) -> list[tuple[float, float]]:
        return [(12 + 7 * math.cos(math.radians(a0 + (a1 - a0) * i / 24)), cy + 2.6 * math.sin(math.radians(a0 + (a1 - a0) * i / 24)))
                for i in range(25)]

    g.line(ell(6.5, 0, 360), closed=True)
    g.line([(5, 6.5), (5, 17.5)])
    g.line([(19, 6.5), (19, 17.5)])
    for cy in (10.2, 13.9, 17.5):
        g.line(ell(cy, 0, 180))


@glyph("Buildings/Learning")
def _b_learning(g: Glyph) -> None:
    # A scroll, rolled at both ends.
    g.line([(7, 4), (19, 4), (19, 17)])
    g.line([(5, 20), (17, 20), (17, 7)])
    g.ring(7, 5.5, 1.6)
    g.ring(18, 18.5, 1.6)
    g.line([(9.5, 9), (14.5, 9)])
    g.line([(9.5, 12.5), (14.5, 12.5)])


@glyph("Buildings/Hall")
def _b_hall(g: Glyph) -> None:
    # A pediment on four columns over a step.
    g.line([(3, 8), (12, 3.5), (21, 8)], closed=True)
    for x in (5.5, 9.8, 14.2, 18.5):
        g.line([(x, 10), (x, 17.5)])
    g.line([(3, 20), (21, 20)])


@glyph("Buildings/Faith")
def _b_faith(g: Glyph) -> None:
    # A lamp's flame over its bowl.
    g.line(_leaf((12, 14), (12, 3), 3.5), closed=True)
    g.line([(6, 15), (18, 15)] + _arc(12, 15, 6, 0, 180, 24))


@glyph("Buildings/Renewal")
def _b_renewal(g: Glyph) -> None:
    # Two arrows round a circle: one thing giving way to another.
    g.line(_arc(12, 12, 7.5, 200, 340, 30))
    g.line(_arc(12, 12, 7.5, 20, 160, 30))
    _arrowhead(g, (12 + 7.5 * math.cos(math.radians(340)), 12 + 7.5 * math.sin(math.radians(340))), (0.5, 1.0))
    _arrowhead(g, (12 + 7.5 * math.cos(math.radians(160)), 12 + 7.5 * math.sin(math.radians(160))), (-0.5, -1.0))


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
