"""
The icon set: 64 px RGBA, flat palette fills under one dark silhouette outline (timber_dark, 2.5 px),
drawn on a 64-unit grid and supersampled 4x. Chunky shapes, few interior lines (each at least 2.5 px),
so every icon still reads at 32 px.

Files are named for the handle the seam carries, one folder per kind of handle (an era and an item are
both called "Bronze"):

    Things/<ThingDef defName>   StockLine.DefName, plus Nutrition for the food line
    Needs/<NeedDef defName>
    Mood/<state>                Mood_*, Break_*, MentalState, Health_*
    Alerts/<Alert class name>   AlertView.DefName (Alert_LowFood ...)
    Eras/<EraDef defName>
    Letters/<LetterDef defName>
    Speed/<Pause|Speed1|Speed2|Speed3>
"""

from __future__ import annotations

import math
from collections.abc import Callable

from common import ICON_OUT, INK, Canvas, P, mix, save, shade

OUTLINE = 2.5
ICONS: dict[str, Callable[[Canvas], None]] = {}
WHITE = (246, 240, 226)
RED = P["roof_tile"]
GREEN = P["leaf"]


def icon(key: str):
    def wrap(fn):
        ICONS[key] = fn
        return fn

    return wrap


# ------------------------------------------------------------------ shape families


def cube(cv: Canvas, cx: float, top: float, s: float, col) -> None:
    """An isometric cube whose top vertex is (cx, top) and edge half-width s: lit top, mid left, dark right."""
    h = s * 0.55
    cv.poly(
        [(cx, top), (cx + s, top + h), (cx, top + 2 * h), (cx - s, top + h)],
        shade(col, 1.15),
    )
    cv.poly(
        [
            (cx - s, top + h),
            (cx, top + 2 * h),
            (cx, top + 2 * h + s),
            (cx - s, top + h + s),
        ],
        col,
    )
    cv.poly(
        [
            (cx + s, top + h),
            (cx, top + 2 * h),
            (cx, top + 2 * h + s),
            (cx + s, top + h + s),
        ],
        shade(col, 0.78),
    )


def edges_of_cube(cv: Canvas, cx: float, top: float, s: float) -> None:
    h = s * 0.55
    cv.line([(cx - s, top + h), (cx, top + 2 * h), (cx + s, top + h)], INK, 2)
    cv.line([(cx, top + 2 * h), (cx, top + 2 * h + s)], INK, 2)


def ingot(cv: Canvas, col, y: float = 0) -> None:
    cv.poly([(17, 15 + y), (47, 15 + y), (54, 28 + y), (10, 28 + y)], shade(col, 1.2))
    cv.poly([(10, 28 + y), (54, 28 + y), (58, 48 + y), (6, 48 + y)], col)
    cv.poly([(54, 28 + y), (47, 15 + y), (58, 48 + y)], shade(col, 0.8))
    cv.line([(10, 28 + y), (54, 28 + y)], INK, 2)
    cv.poly([(15, 33 + y), (32, 33 + y), (30, 37 + y), (14, 37 + y)], shade(col, 1.35))


def rock(cv: Canvas, col, pts=None) -> None:
    pts = pts or [
        (8, 40),
        (14, 22),
        (28, 12),
        (44, 15),
        (56, 30),
        (54, 48),
        (36, 54),
        (16, 52),
    ]
    cv.poly(pts, col)
    cv.poly([(14, 22), (28, 12), (44, 15), (34, 28), (20, 30)], shade(col, 1.2))
    cv.poly([(44, 15), (56, 30), (54, 48), (40, 40), (34, 28)], shade(col, 0.82))


def ore(cv: Canvas, flecks) -> None:
    rock(cv, P["ore_rock"])
    for x, y, r in ((22, 38, 4.5), (38, 30, 4), (42, 44, 3.5), (28, 24, 3)):
        cv.poly([(x, y - r), (x + r, y), (x, y + r), (x - r, y)], flecks)


def face(cv: Canvas, col, mouth: str, brows: str = "") -> None:
    cv.circle(32, 33, 24, col)
    cv.pieslice((8, 9, 56, 57), 200, 300, shade(col, 1.12))
    cv.circle(32, 33, 18, col)
    cv.circle(23, 28, 3.6, INK)
    cv.circle(41, 28, 3.6, INK)
    if mouth == "smile":
        cv.arc((19, 24, 45, 48), 25, 155, INK, 3.5)
    elif mouth == "flat":
        cv.line([(22, 43), (42, 43)], INK, 3.5)
    elif mouth == "frown":
        cv.arc((20, 40, 44, 58), 205, 335, INK, 3.5)
    elif mouth == "zig":
        cv.line([(19, 45), (25, 40), (32, 46), (39, 40), (45, 45)], INK, 3.2)
    if brows == "angry":
        cv.line([(17, 19), (27, 23)], INK, 3.2)
        cv.line([(47, 19), (37, 23)], INK, 3.2)
    elif brows == "worried":
        cv.line([(17, 23), (27, 19)], INK, 3.2)
        cv.line([(47, 23), (37, 19)], INK, 3.2)


def bolt(cv: Canvas, x: float, y: float, k: float, col) -> None:
    pts = [(6, 0), (14, 0), (10, 8), (16, 8), (4, 24), (7, 12), (1, 12)]
    cv.poly([(x + px * k, y + py * k) for px, py in pts], col)


def bowl(cv: Canvas, col=None, food=None, y: float = 0) -> None:
    col = col or P["plank"]
    if food:
        cv.ellipse((12, 18 + y, 52, 40 + y), food)
        cv.ellipse((18, 21 + y, 36, 30 + y), shade(food, 1.18))
    cv.pieslice((6, 4 + y, 58, 58 + y), 0, 180, col)
    cv.rect((6, 30 + y, 58, 33 + y), shade(col, 1.25))
    cv.rect((24, 54 + y, 40, 58 + y), shade(col, 0.8))


def plate(cv: Canvas) -> None:
    cv.ellipse((4, 32, 60, 56), shade(WHITE, 0.9))
    cv.ellipse((10, 35, 54, 52), WHITE)


def figure_lying(cv: Canvas, col=None) -> None:
    col = col or P["tunic"]
    cv.rect((2, 50, 62, 57), P["daub"], r=2)
    cv.rect((20, 28, 52, 49), col, r=6)
    cv.rect((46, 32, 61, 46), shade(col, 0.75), r=4)
    cv.rect((24, 31, 46, 35), shade(col, 1.25), r=2)
    cv.circle(12, 39, 10, P["skin"])
    cv.pieslice((2, 29, 22, 49), 150, 300, P["hair"])


def heart(cv: Canvas, col) -> None:
    cv.circle(22, 24, 13, col)
    cv.circle(42, 24, 13, col)
    cv.poly([(10, 30), (54, 30), (32, 56)], col)
    cv.circle(20, 21, 4.5, shade(col, 1.3))


def cross(cv: Canvas, cx: float, cy: float, arm: float, w: float, col) -> None:
    cv.rect((cx - w, cy - arm, cx + w, cy + arm), col)
    cv.rect((cx - arm, cy - w, cx + arm, cy + w), col)


def sword(cv: Canvas, angle: float, col=None) -> None:
    """A short sword through the centre at `angle` degrees (0 = point up)."""
    col = col or P["ore_silver"]
    a = math.radians(angle)
    ux, uy = math.sin(a), -math.cos(a)
    px, py = -uy, ux

    def at(t, s):
        return (32 + ux * t + px * s, 32 + uy * t + py * s)

    cv.poly([at(26, 0), at(18, 4.5), at(-8, 4.5), at(-8, -4.5), at(18, -4.5)], col)
    cv.poly([at(-8, 11), at(-13, 11), at(-13, -11), at(-8, -11)], P["copper"])
    cv.poly([at(-13, 3), at(-24, 3), at(-24, -3), at(-13, -3)], P["plank"])
    cv.circle(*at(-26, 0), 4.5, P["copper"])


def gravestone(cv: Canvas) -> None:
    cv.rect((4, 50, 60, 58), P["soil"], r=2)
    cv.pieslice((14, 6, 50, 42), 180, 360, P["stone_wall"])
    cv.rect((14, 24, 50, 52), P["stone_wall"])
    cv.rect((14, 24, 21, 52), shade(P["stone_wall"], 1.15))
    cross(cv, 32, 30, 9, 2.5, INK)


def flame(cv: Canvas, x0=0.0, y0=0.0, k=1.0) -> None:
    def T(pts):
        return [(x0 + x * k, y0 + y * k) for x, y in pts]

    cv.poly(
        T(
            [
                (32, 4),
                (44, 20),
                (50, 34),
                (48, 48),
                (38, 58),
                (26, 58),
                (16, 48),
                (14, 34),
                (20, 24),
                (24, 30),
                (28, 16),
            ]
        ),
        P["roof_tile"],
    )
    cv.poly(
        T(
            [
                (34, 22),
                (42, 36),
                (42, 48),
                (34, 56),
                (28, 56),
                (22, 48),
                (24, 38),
                (28, 42),
            ]
        ),
        P["copper"],
    )
    cv.poly(T([(33, 38), (37, 46), (35, 54), (29, 54), (28, 47)]), P["ore_gold"])


def sun(cv: Canvas, col=None) -> None:
    col = col or P["ore_gold"]
    for i in range(8):
        a = math.radians(i * 45 + 22.5)
        b = math.radians(i * 45 + 22.5 + 14)
        c = math.radians(i * 45 + 22.5 - 14)
        cv.poly(
            [
                (32 + 28 * math.cos(a), 32 + 28 * math.sin(a)),
                (32 + 17 * math.cos(b), 32 + 17 * math.sin(b)),
                (32 + 17 * math.cos(c), 32 + 17 * math.sin(c)),
            ],
            col,
        )
    cv.circle(32, 32, 16, col)
    cv.circle(28, 28, 6, shade(col, 1.15))


def wheat(cv: Canvas, col=None) -> None:
    col = col or P["leaf_dry"]
    for dx, lean in ((-10, -9), (0, 0), (10, 9)):
        base = (32 + dx * 0.3, 58)
        tip = (32 + dx + lean * 0.4, 10)
        cv.line([base, (tip[0], 30)], shade(col, 0.85), 3)
        for k in range(4):
            y = 12 + k * 6
            cv.ellipse((tip[0] - 6, y, tip[0] - 0.5, y + 8), col)
            cv.ellipse((tip[0] + 0.5, y + 2, tip[0] + 6, y + 10), shade(col, 0.9))
        cv.ellipse((tip[0] - 3, 6, tip[0] + 3, 14), col)
    cv.rect((22, 40, 42, 45), P["thatch"])


def scroll(cv: Canvas) -> None:
    cv.rect((14, 10, 50, 54), WHITE)
    cv.rect((10, 6, 54, 14), P["daub"], r=4)
    cv.rect((10, 50, 54, 58), P["daub"], r=4)
    for y in (22, 30, 38):
        cv.line([(20, y), (44, y)], P["plank"], 2.5)


def leaf(cv: Canvas, col, x=0.0, y=0.0, k=1.0) -> None:
    def T(pts):
        return [(x + px * k, y + py * k) for px, py in pts]

    cv.poly(T([(8, 56), (12, 30), (26, 12), (52, 6), (50, 30), (36, 48)]), col)
    cv.poly(T([(12, 30), (26, 12), (52, 6), (30, 28)]), shade(col, 1.15))
    cv.line(T([(10, 54), (44, 16)]), shade(col, 0.7), 2.5 * k)


# ------------------------------------------------------------------ things (StockLine.DefName)

METALS = {
    "Steel": P["ore_steel"],
    "Iron": shade(P["iron"], 1.7),
    "Copper": P["copper"],
    "Bronze": mix(P["copper"], P["ore_gold"], 0.45),
    "Tin": mix(P["ore_silver"], P["granite"], 0.35),
    "Gold": P["ore_gold"],
    "Plasteel": mix(P["ore_silver"], P["blueprint"], 0.35),
}
for _name, _col in METALS.items():
    icon(f"Things/{_name}")(lambda cv, c=_col: ingot(cv, c, y=2))

STONES = {
    "Sandstone": P["sandstone"],
    "Granite": P["granite"],
    "Limestone": P["limestone"],
}
for _name, _col in STONES.items():

    def _blocks(cv, c=_col):
        cube(cv, 20, 26, 14, c)
        cube(cv, 44, 26, 14, c)
        cube(cv, 32, 8, 14, c)

    def _chunk(cv, c=_col):
        rock(cv, c)

    icon(f"Things/Blocks{_name}")(_blocks)
    icon(f"Things/Chunk{_name}")(_chunk)

icon("Things/IronOre")(lambda cv: ore(cv, shade(P["roof_tile"], 0.85)))
icon("Things/CopperOre")(lambda cv: ore(cv, P["copper"]))


@icon("Things/Uranium")
def _uranium(cv):
    rock(cv, shade(P["terrain_marsh"], 0.8))
    cv.circle(30, 34, 8, (150, 200, 90))
    cv.circle(30, 34, 4, (205, 235, 150))


@icon("Things/Coal")
def _coal(cv):
    rock(
        cv,
        shade(P["iron"], 1.25),
        [(6, 44), (12, 26), (26, 16), (42, 18), (56, 32), (54, 50), (32, 56), (14, 54)],
    )


@icon("Things/Flint")
def _flint(cv):
    cv.poly([(10, 50), (22, 10), (40, 8), (54, 28), (46, 54)], P["granite"])
    cv.poly([(22, 10), (40, 8), (34, 28), (24, 30)], shade(P["granite"], 1.25))
    cv.poly([(40, 8), (54, 28), (46, 54), (34, 28)], shade(P["granite"], 0.75))


@icon("Things/Jade")
def _jade(cv):
    cv.poly([(32, 6), (54, 24), (32, 58), (10, 24)], (96, 160, 110))
    cv.poly([(32, 6), (54, 24), (32, 26), (10, 24)], (140, 196, 150))
    cv.poly([(32, 26), (54, 24), (32, 58)], (70, 126, 86))


@icon("Things/Salt")
def _salt(cv):
    cv.pieslice((4, 22, 60, 78), 180, 360, WHITE)
    cube(cv, 22, 14, 9, shade(WHITE, 0.95))
    cube(cv, 40, 20, 8, shade(WHITE, 0.92))


@icon("Things/Silver")
def _silver(cv):
    for i, (x, y) in enumerate(((22, 40), (40, 44), (30, 26))):
        cv.ellipse((x - 16, y - 8, x + 16, y + 10), shade(P["ore_silver"], 0.75))
        cv.ellipse((x - 16, y - 11, x + 16, y + 7), P["ore_silver"])
        cv.ellipse((x - 9, y - 7, x + 9, y + 3), shade(P["ore_silver"], 1.12))


@icon("Things/WoodLog")
def _wood(cv):
    for x0, y0 in ((4, 30), (20, 12)):
        cv.rect((x0 + 6, y0, x0 + 40, y0 + 20), P["bark"])
        cv.rect((x0 + 6, y0 + 3, x0 + 40, y0 + 6), shade(P["bark"], 1.25))
        cv.ellipse((x0 + 30, y0, x0 + 50, y0 + 20), P["wood_pale"])
        cv.ellipse((x0 + 36, y0 + 6, x0 + 44, y0 + 14), shade(P["wood_pale"], 0.8))


@icon("Things/Cloth")
def _cloth(cv):
    col = P["cloth"]
    cv.poly([(8, 44), (40, 44), (56, 58), (20, 58)], shade(col, 0.85))
    cv.rect((8, 16, 44, 48), col)
    cv.ellipse((34, 16, 54, 48), shade(col, 0.8))
    cv.ellipse((39, 25, 49, 39), shade(col, 0.6))
    cv.rect((8, 16, 44, 21), shade(col, 1.25))


@icon("Things/Leather_Plain")
def _leather(cv):
    col = P["hide"]
    cv.poly(
        [
            (12, 8),
            (24, 14),
            (40, 14),
            (52, 8),
            (50, 24),
            (58, 40),
            (46, 44),
            (44, 58),
            (32, 52),
            (20, 58),
            (18, 44),
            (6, 40),
            (14, 24),
        ],
        col,
    )
    cv.poly([(24, 20), (40, 20), (44, 34), (32, 44), (20, 34)], shade(col, 1.15))


@icon("Things/WoolAnimal")
def _wool(cv):
    col = mix(WHITE, P["daub"], 0.2)
    cv.circle(32, 32, 25, col)
    cv.pieslice((7, 7, 57, 57), 190, 290, shade(col, 1.06))
    for a, b in (
        ((12, 22), (40, 56)),
        ((20, 12), (54, 44)),
        ((32, 8), (57, 30)),
        ((8, 36), (24, 54)),
    ):
        cv.line([a, b], shade(col, 0.72), 3)
    cv.line([(50, 50), (56, 58), (62, 56)], shade(col, 0.72), 3)


@icon("Things/Milk")
def _milk(cv):
    cv.poly([(18, 18), (46, 18), (52, 56), (12, 56)], WHITE)
    cv.rect((20, 8, 44, 20), WHITE)
    cv.rect((16, 6, 48, 11), P["daub"])
    cv.rect((12, 34, 52, 44), P["tunic"])


@icon("Things/EggAnimalUnfertilized")
def _egg(cv):
    cv.ellipse((14, 6, 50, 58), mix(WHITE, P["daub"], 0.3))
    cv.ellipse((20, 12, 34, 30), WHITE)


@icon("Things/Beer")
def _beer(cv):
    cv.rect((10, 16, 44, 58), P["plank"], r=3)
    for x in (18, 26, 34):
        cv.rect((x, 20, x + 3, 56), shade(P["plank"], 0.78))
    cv.arc((36, 24, 58, 48), 270, 90, P["plank"], 6)
    cv.ellipse((6, 8, 48, 24), WHITE)
    cv.circle(14, 14, 6, WHITE)
    cv.circle(40, 13, 6, WHITE)


@icon("Things/Flake")
def _flake(cv):
    for x, y, s, c in (
        (20, 26, 12, P["glass"]),
        (42, 34, 11, shade(P["blueprint"], 0.9)),
        (28, 44, 9, P["blueprint"]),
    ):
        cv.poly([(x, y - s), (x + s * 0.7, y), (x, y + s), (x - s * 0.7, y)], c)
        cv.poly([(x, y - s), (x + s * 0.7, y), (x, y)], shade(c, 1.3))


@icon("Things/RawPotatoes")
def _potato(cv):
    col = mix(P["sandstone"], P["soil"], 0.35)
    for box in ((6, 28, 36, 54), (28, 30, 58, 56), (16, 10, 46, 36)):
        cv.ellipse(box, col)
        cv.circle(box[0] + 9, box[1] + 9, 3.5, shade(col, 1.18))
        cv.circle(box[0] + 19, box[1] + 15, 2, shade(col, 0.7))


@icon("Things/RawRice")
def _rice(cv):
    sack = P["daub"]
    cv.poly([(14, 20), (50, 20), (56, 52), (48, 58), (16, 58), (8, 52)], sack)
    cv.poly([(20, 8), (44, 8), (50, 20), (14, 20)], shade(sack, 1.12))
    cv.ellipse((16, 12, 48, 26), WHITE)
    cv.rect((14, 20, 50, 24), shade(sack, 0.72))


@icon("Things/Meat_Generic")
def _meat(cv):
    cv.ellipse((6, 12, 48, 50), shade(WHITE, 0.9))
    cv.ellipse((9, 15, 45, 46), P["berry"])
    cv.ellipse((14, 20, 28, 30), shade(P["berry"], 1.25))
    cv.rect((40, 34, 52, 42), WHITE)
    cv.circle(53, 33, 5, WHITE)
    cv.circle(53, 43, 5, WHITE)


@icon("Things/MealSimple")
def _meal_simple(cv):
    bowl(cv, food=mix(P["wood_pale"], WHITE, 0.3), y=2)


@icon("Things/MealFine")
def _meal_fine(cv):
    plate(cv)
    cv.ellipse((14, 26, 42, 46), P["headgear"])
    cv.ellipse((18, 28, 30, 36), shade(P["headgear"], 1.25))
    leaf(cv, P["leaf"], 34, 18, 0.45)


@icon("Things/MealLavish")
def _meal_lavish(cv):
    plate(cv)
    cv.ellipse((10, 22, 40, 46), P["headgear"])
    cv.circle(44, 34, 8, P["berry"])
    cv.circle(36, 22, 7, P["ore_gold"])
    leaf(cv, P["leaf"], 40, 12, 0.4)
    cv.rect((2, 50, 62, 54), P["copper"], r=2)


@icon("Things/Pemmican")
def _pemmican(cv):
    col = shade(P["hide"], 0.85)
    cube(cv, 32, 14, 22, col)
    for x, y in ((24, 34), (34, 40), (40, 30), (20, 42)):
        cv.circle(x, y, 2.5, P["berry"])


@icon("Things/RawBerries")
def _berries(cv):
    leaf(cv, P["leaf"], 24, 2, 0.5)
    for x, y in ((20, 36), (36, 32), (30, 48), (46, 46), (16, 50)):
        cv.circle(x, y, 9, P["berry"])
        cv.circle(x - 3, y - 3, 3, shade(P["berry"], 1.35))


@icon("Things/MedicineHerbal")
def _med_herbal(cv):
    leaf(cv, P["leaf"])
    cv.circle(44, 44, 13, WHITE)
    cross(cv, 44, 44, 8, 2.8, RED)


@icon("Things/MedicineIndustrial")
def _med_ind(cv):
    cv.rect((8, 14, 56, 56), WHITE, r=3)
    cv.rect((24, 8, 40, 16), shade(WHITE, 0.82))
    cross(cv, 32, 35, 13, 5, RED)


@icon("Things/SimpleProstheticLeg")
def _peg(cv):
    cv.rect((22, 6, 42, 30), P["wood_pale"], r=4)
    cv.rect((22, 12, 42, 17), P["plank"])
    cv.poly([(26, 30), (38, 30), (35, 56), (29, 56)], P["plank"])
    cv.rect((26, 54, 38, 59), INK)


icon("Things/Nutrition")(lambda cv: wheat(cv))


# ------------------------------------------------------------------ needs


@icon("Needs/Food")
def _need_food(cv):
    cv.circle(32, 38, 20, P["berry"])
    cv.circle(26, 32, 6, shade(P["berry"], 1.3))
    cv.rect((30, 8, 34, 20), P["bark"])
    leaf(cv, P["leaf"], 32, 4, 0.36)


@icon("Needs/Rest")
def _need_rest(cv):
    cv.circle(30, 34, 24, P["ore_gold"])
    # A transparent fill replaces pixels in PIL, so this cuts the crescent.
    cv.circle(42, 26, 20, (0, 0, 0, 0))
    z = [
        (40, 40),
        (60, 40),
        (60, 45),
        (48, 55),
        (60, 55),
        (60, 60),
        (40, 60),
        (40, 55),
        (52, 45),
        (40, 45),
    ]
    cv.poly(z, P["tunic"])


@icon("Needs/Joy")
def _need_joy(cv):
    pts = []
    for i in range(10):
        r = 28 if i % 2 == 0 else 12
        a = math.radians(-90 + i * 36)
        pts.append((32 + r * math.cos(a), 34 + r * math.sin(a)))
    cv.poly(pts, P["ore_gold"])
    cv.poly([pts[9], pts[0], pts[1], (32, 34)], shade(P["ore_gold"], 1.15))


icon("Needs/Mood")(lambda cv: face(cv, P["thatch"], "smile"))


@icon("Needs/Beauty")
def _need_beauty(cv):
    cv.line([(32, 36), (32, 60)], P["leaf"], 4)
    for i in range(5):
        a = math.radians(-90 + i * 72)
        cv.circle(32 + 13 * math.cos(a), 26 + 13 * math.sin(a), 10, P["cloth"])
    cv.circle(32, 26, 8, P["ore_gold"])


@icon("Needs/Comfort")
def _need_comfort(cv):
    col = P["tunic"]
    cv.rect((8, 14, 56, 42), shade(col, 0.85), r=6)
    cv.rect((4, 30, 20, 56), col, r=5)
    cv.rect((44, 30, 60, 56), col, r=5)
    cv.rect((16, 36, 48, 52), shade(col, 1.2), r=4)


@icon("Needs/Outdoors")
def _need_out(cv):
    cv.rect((28, 36, 36, 58), P["bark"])
    cv.circle(32, 26, 20, P["leaf"])
    cv.circle(24, 20, 7, shade(P["leaf"], 1.18))


@icon("Needs/RoomSize")
def _need_room(cv):
    cv.rect((14, 14, 50, 50), P["daub"])
    cv.rect((18, 18, 46, 46), P["plaster"])
    for sx, sy in ((-1, -1), (1, -1), (-1, 1), (1, 1)):
        x, y = 32 + sx * 28, 32 + sy * 28
        cv.poly([(x, y), (x - sx * 14, y), (x, y - sy * 14)], P["copper"])


# ------------------------------------------------------------------ mood, break risk, health

icon("Mood/Mood_Content")(lambda cv: face(cv, GREEN, "smile"))
icon("Mood/Mood_Neutral")(lambda cv: face(cv, P["thatch"], "flat"))
icon("Mood/Mood_Low")(lambda cv: face(cv, P["copper"], "frown", "worried"))


@icon("Mood/Break_Minor")
def _break_minor(cv):
    face(cv, P["ore_gold"], "frown", "worried")
    bolt(cv, 46, 2, 1.0, P["roof_tile"])


@icon("Mood/Break_Major")
def _break_major(cv):
    face(cv, P["copper"], "zig", "angry")
    bolt(cv, 44, 0, 1.25, P["roof_tile"])


@icon("Mood/Break_Extreme")
def _break_extreme(cv):
    face(cv, P["roof_tile"], "zig", "angry")
    bolt(cv, 42, 0, 1.3, P["ore_gold"])
    bolt(cv, 2, 4, 0.9, P["ore_gold"])


@icon("Mood/MentalState")
def _mental(cv):
    cv.circle(32, 33, 25, P["cloth"])
    pts = [
        (32 + (2 + t * 2.4) * math.cos(t), 33 + (2 + t * 2.4) * math.sin(t))
        for t in [i * 0.25 for i in range(36)]
    ]
    cv.line(pts, WHITE, 3.5)


@icon("Mood/Health_Injured")
def _injured(cv):
    cv.circle(32, 32, 26, WHITE)
    cross(cv, 32, 32, 17, 6, RED)


@icon("Mood/Health_Sick")
def _sick(cv):
    cv.rect((26, 6, 38, 44), WHITE, r=6)
    cv.circle(32, 48, 11, WHITE)
    cv.rect((29, 20, 35, 46), RED)
    cv.circle(32, 48, 7, RED)
    for y in (14, 22, 30):
        cv.line([(38, y), (44, y)], INK, 2.5)


icon("Mood/Health_Down")(figure_lying)
icon("Mood/Health_Dead")(gravestone)


# ------------------------------------------------------------------ alerts (AlertView.DefName)


@icon("Alerts/Alert_ColonistNeedsRescuing")
def _a_rescue(cv):
    figure_lying(cv)
    cv.poly(
        [(32, 2), (46, 16), (38, 16), (38, 30), (26, 30), (26, 16), (18, 16)],
        P["ore_gold"],
    )


@icon("Alerts/Alert_ColonistNeedsTend")
def _a_tend(cv):
    cv.poly([(2, 40), (42, 6), (62, 26), (22, 60)], mix(WHITE, P["daub"], 0.25))
    cv.poly([(2, 40), (42, 6), (46, 10), (6, 44)], WHITE)
    cv.poly([(20, 30), (32, 20), (44, 34), (32, 44)], shade(WHITE, 0.86))
    for x, y in ((12, 42), (16, 47), (48, 18), (52, 23)):
        cv.circle(x, y, 1.8, shade(P["daub"], 0.8))
    cross(cv, 32, 32, 7, 2.5, RED)


@icon("Alerts/Alert_ColonistsIdle")
def _a_idle(cv):
    cv.rect((12, 4, 52, 11), P["plank"])
    cv.rect((12, 53, 52, 60), P["plank"])
    cv.poly(
        [(16, 11), (48, 11), (34, 32), (48, 53), (16, 53), (30, 32)],
        shade(WHITE, 0.92),
    )
    cv.poly([(22, 15), (42, 15), (32, 28)], P["sandstone"])
    cv.poly([(20, 51), (44, 51), (32, 42)], P["sandstone"])


icon("Alerts/Alert_FireInHomeArea")(flame)


@icon("Alerts/Alert_LifeThreateningHediff")
def _a_life(cv):
    heart(cv, RED)
    cv.line([(32, 14), (27, 28), (36, 36), (30, 50)], INK, 3)


@icon("Alerts/Alert_LowFood")
def _a_lowfood(cv):
    bowl(cv, y=4)
    cv.poly(
        [(32, 30), (46, 14), (38, 14), (38, 2), (26, 2), (26, 14), (18, 14)],
        P["ore_gold"],
    )


@icon("Alerts/Alert_StarvationColonists")
def _a_starve(cv):
    bowl(cv, y=4)
    cv.line([(16, 4), (48, 32)], RED, 7)
    cv.line([(48, 4), (16, 32)], RED, 7)


ICONS["Alerts/Alert_MinorBreakRisk"] = ICONS["Mood/Break_Minor"]
ICONS["Alerts/Alert_MajorOrExtremeBreakRisk"] = ICONS["Mood/Break_Major"]


@icon("Alerts/Alert_WarPartyComing")
def _a_war_party(cv):
    """A lit beacon on a watchtower: the watch has sighted a band and the town keeps the fire burning until it comes."""
    flame(cv, 32 - 32 * 0.6, 0, 0.6)
    cv.rect((18, 34, 46, 40), shade(P["stone_wall"], 1.1))
    for x in (18, 28, 38):
        cv.rect((x, 28, x + 8, 34), P["stone_wall"])
    cv.poly([(20, 40), (44, 40), (48, 62), (16, 62)], P["stone_wall"])
    cv.rect((20, 40, 26, 62), shade(P["stone_wall"], 1.15))
    cv.rect((29, 48, 35, 58), INK, r=2)


@icon("Alerts/Alert_NeedDoctor")
def _a_doctor(cv):
    cv.rect((6, 18, 58, 56), P["plank"], r=5)
    cv.arc((20, 6, 44, 30), 180, 360, P["plank"], 5)
    cv.rect((6, 18, 58, 24), shade(P["plank"], 1.25), r=3)
    cv.circle(32, 38, 12, WHITE)
    cross(cv, 32, 38, 8, 3, RED)


# ------------------------------------------------------------------ eras


@icon("Eras/SticksAndStones")
def _e_stone(cv):
    cv.line([(14, 58), (40, 10)], P["bark"], 6)
    cv.poly([(30, 8), (52, 4), (58, 18), (44, 30), (30, 24)], P["granite"])
    cv.poly([(30, 8), (52, 4), (46, 14), (32, 16)], shade(P["granite"], 1.25))
    cv.line([(33, 14), (41, 22)], P["hide"], 4)


icon("Eras/Agrarian")(lambda cv: wheat(cv))


@icon("Eras/Bronze")
def _e_bronze(cv):
    col = mix(P["copper"], P["ore_gold"], 0.45)
    cv.pieslice((8, 6, 56, 54), 180, 360, col)
    cv.rect((8, 30, 56, 40), col)
    cv.rect((8, 36, 22, 58), col)
    cv.rect((42, 36, 56, 58), col)
    cv.rect((28, 30, 36, 50), col)
    cv.poly([(22, 10), (42, 10), (36, 20), (28, 20)], shade(col, 1.25))
    cv.rect((24, 4, 40, 10), P["roof_tile"])


@icon("Eras/Classical")
def _e_classical(cv):
    col = P["limestone"]
    cv.poly([(4, 14), (32, 2), (60, 14)], col)
    cv.rect((6, 14, 58, 20), shade(col, 0.85))
    for x in (12, 28, 44):
        cv.rect((x, 22, x + 8, 50), col)
        cv.rect((x, 22, x + 3, 50), shade(col, 1.12))
    cv.rect((4, 50, 60, 58), shade(col, 0.85))


@icon("Eras/Medieval")
def _e_medieval(cv):
    col = P["stone_wall"]
    cv.rect((14, 18, 50, 58), col)
    for x in (14, 26, 38):
        cv.rect((x, 8, x + 9, 18), col)
    cv.rect((14, 18, 20, 58), shade(col, 1.15))
    cv.pieslice((24, 36, 40, 52), 180, 360, INK)
    cv.rect((24, 44, 40, 58), INK)
    cv.poly([(44, 0), (58, 5), (44, 10)], P["roof_tile"])
    cv.rect((42, 0, 45, 10), INK)


@icon("Eras/Industrial")
def _e_industrial(cv):
    col = P["ore_steel"]
    for i in range(8):
        a = math.radians(i * 45)
        cx, cy = 32 + 22 * math.cos(a), 32 + 22 * math.sin(a)
        cv.poly(
            [
                (cx + 6 * math.cos(a + 1.6), cy + 6 * math.sin(a + 1.6)),
                (cx + 6 * math.cos(a - 1.6), cy + 6 * math.sin(a - 1.6)),
                (32 + 14 * math.cos(a - 0.4), 32 + 14 * math.sin(a - 0.4)),
                (32 + 14 * math.cos(a + 0.4), 32 + 14 * math.sin(a + 0.4)),
            ],
            col,
        )
    cv.circle(32, 32, 19, col)
    cv.circle(27, 27, 6, shade(col, 1.25))
    cv.circle(32, 32, 7, INK)


@icon("Eras/Information")
def _e_info(cv):
    cv.rect((4, 8, 60, 46), P["iron"], r=3)
    cv.rect((9, 13, 55, 41), P["blueprint"])
    cv.rect((9, 13, 55, 20), shade(P["blueprint"], 1.2))
    for y, w in ((25, 30), (32, 20)):
        cv.rect((14, y, 14 + w, y + 3), WHITE)
    cv.rect((26, 46, 38, 54), P["iron"])
    cv.rect((16, 54, 48, 59), P["iron"])


@icon("Eras/Exotic")
def _e_exotic(cv):
    cv.ellipse((2, 24, 62, 42), P["copper"])
    cv.ellipse((10, 28, 54, 38), (0, 0, 0, 0))
    cv.circle(32, 32, 17, P["cloth"])
    cv.circle(26, 26, 6, shade(P["cloth"], 1.3))
    cv.pieslice((2, 24, 62, 42), 0, 180, P["copper"])
    cv.pieslice((8, 28, 56, 37), 0, 180, P["cloth"])


# ------------------------------------------------------------------ speed controls (drawn light, for dark or warm buttons)


@icon("Speed/Pause")
def _pause(cv):
    cv.rect((14, 10, 27, 54), WHITE, r=2)
    cv.rect((37, 10, 50, 54), WHITE, r=2)


def _tris(cv, n):
    w = 40 / n + (6 if n > 1 else 0)
    x0 = 32 - (w * n - (n - 1) * 8) / 2
    for i in range(n):
        x = x0 + i * (w - 8)
        cv.poly([(x, 12), (x + w, 32), (x, 52)], WHITE)


icon("Speed/Speed1")(lambda cv: _tris(cv, 1))
icon("Speed/Speed2")(lambda cv: _tris(cv, 2))
icon("Speed/Speed3")(lambda cv: _tris(cv, 3))


# ------------------------------------------------------------------ letter kinds (LetterDef defName)


@icon("Letters/ThreatBig")
def _l_big(cv):
    sword(cv, -40)
    sword(cv, 40)


icon("Letters/ThreatSmall")(lambda cv: sword(cv, 35))


@icon("Letters/NegativeEvent")
def _l_neg(cv):
    col = P["stone_wall"]
    for x, y, r in ((20, 26, 12), (34, 20, 15), (46, 28, 11)):
        cv.circle(x, y, r, col)
    cv.rect((10, 26, 56, 40), col, r=7)
    cv.circle(30, 16, 6, shade(col, 1.15))
    bolt(cv, 24, 32, 1.2, P["ore_gold"])


icon("Letters/NeutralEvent")(scroll)
icon("Letters/PositiveEvent")(lambda cv: sun(cv))
icon("Letters/Death")(gravestone)


@icon("Letters/EraReached")
def _l_era(cv):
    cv.rect((14, 4, 18, 60), INK)
    cv.poly([(18, 6), (56, 6), (48, 20), (56, 34), (18, 34)], P["copper"])
    cv.poly([(18, 6), (56, 6), (52, 12), (18, 12)], shade(P["copper"], 1.2))
    pts = []
    for i in range(10):
        r = 9 if i % 2 == 0 else 4
        a = math.radians(-90 + i * 36)
        pts.append((34 + r * math.cos(a), 20 + r * math.sin(a)))
    cv.poly(pts, P["ore_gold"])


@icon("Letters/AcceptQuest")
def _l_quest(cv):
    col = mix(WHITE, P["sandstone"], 0.35)
    cv.poly(
        [(4, 12), (22, 6), (42, 12), (60, 6), (60, 52), (42, 58), (22, 52), (4, 58)],
        col,
    )
    cv.poly([(22, 6), (42, 12), (42, 58), (22, 52)], shade(col, 0.88))
    cv.line([(10, 46), (20, 36), (30, 40), (40, 28)], P["plank"], 2.5)
    cv.line([(42, 16), (54, 28)], RED, 5)
    cv.line([(54, 16), (42, 28)], RED, 5)


@icon("Letters/ResearchFinished")
def _l_research(cv):
    # An open book with a spark over it: something learned.
    page = WHITE
    cv.poly([(4, 22), (30, 28), (30, 58), (4, 52)], page)
    cv.poly([(60, 22), (34, 28), (34, 58), (60, 52)], shade(page, 0.9))
    cv.poly([(30, 28), (34, 28), (34, 58), (30, 58)], P["daub"])
    for k in (0, 1, 2):
        y = 34 + 7 * k
        cv.line([(9, y - 4), (25, y)], P["plank"], 2.5)
        cv.line([(39, y), (55, y - 4)], P["plank"], 2.5)
    pts = []
    for i in range(8):
        r = 11 if i % 2 == 0 else 4
        a = math.radians(-90 + i * 45)
        pts.append((32 + r * math.cos(a), 12 + r * math.sin(a)))
    cv.poly(pts, P["ore_gold"])


@icon("Letters/EndlessAgeOpened")
def _l_endless(cv):
    col = P["blueprint"]
    cv.arc((4, 16, 34, 48), 0, 360, col, 8)
    cv.arc((30, 16, 60, 48), 0, 360, col, 8)
    cv.circle(17, 24, 3, shade(col, 1.4))


def make_all() -> list[str]:
    for key, draw in ICONS.items():
        cv = Canvas(64, 64)
        draw(cv)
        save(cv.finish(OUTLINE), ICON_OUT / f"{key}.png")
    return list(ICONS)


if __name__ == "__main__":
    print(len(make_all()), "icons")
