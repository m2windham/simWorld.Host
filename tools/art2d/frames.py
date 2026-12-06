"""
UI frames: 9-slice panel, button states, tabs, tooltip, letter card, header bar, divider, scroll bar,
toggle; plus the two white "tint" sprites UiStyle.DecoratePanel uses so the existing panels keep their
code-set colours.

Every sprite is authored at 2x reference pixels and imported at 200 pixels per unit (see
Assets/Editor/UiArtPostprocessor.cs), so a 16 px border draws as 8 reference px. The slice borders are
written to Assets/Art/UI/slices.json, which the import hook reads; this file is their single source.
"""

from __future__ import annotations

import json

from common import INK, ROOT, UI_OUT, Canvas, P, mix, save, shade

FRAMES = UI_OUT / "Frames"
TINT = UI_OUT / "Tint"

# name -> (left, top, right, bottom) border in source px
BORDERS: dict[str, tuple[int, int, int, int]] = {}


def octagon(x0: float, y0: float, x1: float, y1: float, c: float):
    """A rectangle with its corners cut at 45 degrees by `c`: the settlement is angular, never rounded."""
    return [
        (x0 + c, y0),
        (x1 - c, y0),
        (x1, y0 + c),
        (x1, y1 - c),
        (x1 - c, y1),
        (x0 + c, y1),
        (x0, y1 - c),
        (x0, y0 + c),
    ]


def frame_rule(
    cv: Canvas, inset: float, w: float, colour, x1: float, y1: float
) -> None:
    """A hairline rectangle `inset` from the edges, `w` thick."""
    cv.rect((inset, inset, x1 - inset, inset + w), colour)
    cv.rect((inset, y1 - inset - w, x1 - inset, y1 - inset), colour)
    cv.rect((inset, inset, inset + w, y1 - inset), colour)
    cv.rect((x1 - inset - w, inset, x1 - inset, y1 - inset), colour)


def emit(
    name: str, cv: Canvas, border: tuple[int, int, int, int], folder=FRAMES
) -> None:
    save(cv.finish(), folder / f"{name}.png")
    BORDERS[f"{folder.name}/{name}"] = border


def panel() -> None:
    s = 64
    cv = Canvas(s, s)
    cv.poly(octagon(0, 0, s, s, 7), INK)
    cv.poly(octagon(4, 4, s - 4, s - 4, 5), P["plaster"])
    frame_rule(cv, 9, 2, P["daub"], s, s)
    # Copper ticks in the cut corners: the one warm accent on a bare panel.
    for x, y, dx, dy in ((0, 0, 1, 1), (s, 0, -1, 1), (0, s, 1, -1), (s, s, -1, -1)):
        cv.poly(
            [
                (x + dx * 3, y + dy * 9),
                (x + dx * 9, y + dy * 3),
                (x + dx * 11, y + dy * 5),
                (x + dx * 5, y + dy * 11),
            ],
            P["copper"],
        )
    emit("Panel", cv, (16, 16, 16, 16))

    # Inset panel: a well inside a panel (lists, the stock table). Darker, no accent.
    cv = Canvas(s, s)
    cv.poly(octagon(0, 0, s, s, 4), shade(P["daub"], 0.78))
    cv.poly(octagon(3, 5, s - 3, s - 3, 3), mix(P["plaster"], P["daub"], 0.35))
    emit("PanelInset", cv, (10, 10, 10, 10))


def button(name: str, fill, trim=INK, state: str = "normal") -> None:
    s = 64
    cv = Canvas(s, s)
    cv.poly(octagon(0, 0, s, s, 5), trim)
    body = fill
    if state == "hover":
        body = shade(fill, 1.10)
    elif state == "pressed":
        body = shade(fill, 0.84)
    cv.poly(octagon(4, 4, s - 4, s - 4, 3), body)
    if state == "pressed":
        cv.rect((4, 4, s - 4, 9), shade(body, 0.78))  # inset shadow along the top
    else:
        cv.rect((4, s - 9, s - 4, s - 4), shade(body, 0.80))  # a lip along the bottom
        cv.rect((7, 4, s - 7, 6), shade(body, 1.12))  # a lit edge along the top
    if state == "hover":
        frame_rule(cv, 6, 2, P["copper"], s, s)
    emit(name, cv, (14, 14, 14, 14))


def buttons() -> None:
    for prefix, fill in (("Button", P["thatch"]), ("ButtonSecondary", P["plank"])):
        button(f"{prefix}_Normal", fill)
        button(f"{prefix}_Hover", fill, state="hover")
        button(f"{prefix}_Pressed", fill, state="pressed")
        button(
            f"{prefix}_Disabled",
            mix(mix(fill, (128, 128, 128), 0.45), P["plaster"], 0.35),
            trim=P["plank"],
        )


def tabs() -> None:
    w, h = 64, 48
    cv = Canvas(w, h)
    cv.poly([(0, h), (0, 6), (6, 0), (w - 6, 0), (w, 6), (w, h)], INK)
    cv.poly([(4, h), (4, 8), (8, 4), (w - 8, 4), (w - 4, 8), (w - 4, h)], P["plaster"])
    cv.rect((8, 4, w - 8, 8), P["thatch"])
    emit("Tab_Active", cv, (14, 14, 14, 4))

    cv = Canvas(w, h)
    cv.poly([(0, h), (0, 12), (6, 6), (w - 6, 6), (w, 12), (w, h)], INK)
    cv.poly(
        [(4, h - 4), (4, 14), (8, 10), (w - 8, 10), (w - 4, 14), (w - 4, h - 4)],
        P["daub"],
    )
    emit("Tab_Inactive", cv, (14, 14, 14, 6))


def tooltip() -> None:
    s = 32
    cv = Canvas(s, s)
    cv.poly(octagon(0, 0, s, s, 4), P["thatch"])
    cv.poly(octagon(2, 2, s - 2, s - 2, 3), INK)
    emit("Tooltip", cv, (10, 10, 10, 10))


def letter_card() -> None:
    w, h = 160, 112
    slot = 56  # the kind icon's well, at 2x: a 64 px icon drawn at 28 ref px fits with a margin

    def base(cv: Canvas) -> None:
        cv.poly(octagon(0, 0, w, h, 7), INK)
        cv.poly(octagon(4, 4, w - 4, h - 4, 5), P["plaster"])

    cv = Canvas(w, h)
    base(cv)
    # Kind stripe: drawn in copper here; LetterCard_Stripe is the same band in white, to tint per kind.
    cv.rect((4, 10, 12, h - 10), P["copper"])
    # Icon well: recessed square, darker top-left edges read as depth.
    x0, y0 = 18, 10
    cv.rect((x0, y0, x0 + slot, y0 + slot), shade(P["daub"], 0.80))
    cv.rect((x0 + 3, y0 + 3, x0 + slot, y0 + slot), mix(P["plaster"], P["daub"], 0.55))
    cv.rect(
        (x0 + slot + 10, h - 14, w - 12, h - 12), P["daub"]
    )  # a rule above the action row
    emit("LetterCard", cv, (x0 + slot + 8, y0 + slot + 4, 14, 18))

    cv = Canvas(w, h)
    cv.rect((4, 10, 12, h - 10), (255, 255, 255))
    emit("LetterCard_Stripe", cv, (x0 + slot + 8, y0 + slot + 4, 14, 18))
    BORDERS["Frames/LetterCard_Slot"] = (
        x0,
        y0,
        slot,
        slot,
    )  # the well's rect, for the icon's placement


def header_bar() -> None:
    w, h = 64, 44
    cv = Canvas(w, h)
    cv.poly([(0, 6), (6, 0), (w - 6, 0), (w, 6), (w, h), (0, h)], INK)
    cv.rect((0, h - 6, w, h - 2), P["thatch"])
    cv.rect((8, 3, w - 8, 5), shade(INK, 1.45))
    emit("HeaderBar", cv, (12, 10, 12, 10))


def divider() -> None:
    w, h = 64, 12
    cv = Canvas(w, h)
    cv.rect((8, 5, w - 8, 7), P["daub"])
    for cx in (5, w - 5):
        cv.poly([(cx, 1), (cx + 4, 6), (cx, 11), (cx - 4, 6)], P["copper"])
    emit("Divider", cv, (12, 0, 12, 0))


def scroll() -> None:
    w, h = 20, 64
    cv = Canvas(w, h)
    cv.poly(octagon(0, 0, w, h, 4), shade(P["daub"], 0.72))
    cv.poly(octagon(3, 4, w - 3, h - 3, 3), shade(P["daub"], 0.92))
    emit("ScrollTrack", cv, (8, 10, 8, 10))

    cv = Canvas(w, h)
    cv.poly(octagon(0, 0, w, h, 4), INK)
    cv.poly(octagon(3, 3, w - 3, h - 3, 3), P["plank"])
    cv.rect((3, 3, w - 3, 5), shade(P["plank"], 1.25))
    emit("ScrollThumb", cv, (8, 10, 8, 10))


def toggles() -> None:
    s = 32
    for name, on in (("Toggle_Off", False), ("Toggle_On", True)):
        cv = Canvas(s, s)
        cv.poly(octagon(0, 0, s, s, 4), INK)
        cv.poly(octagon(3, 3, s - 3, s - 3, 3), P["plaster"])
        if on:
            cv.line([(8, 16), (14, 23), (25, 9)], P["plank"], 5)
        emit(name, cv, (0, 0, 0, 0))


def tint_sprites() -> None:
    """White, so Image.color keeps meaning what the panel code says. 2x scale like the rest."""
    s = 32
    cv = Canvas(s, s)
    cv.poly(octagon(0, 0, s, s, 6), (255, 255, 255))
    emit("Trim", cv, (8, 8, 8, 8), folder=TINT)

    # The fill sits 4 px (2 ref px) inside the trim, so its corner cut is the trim's less the inset.
    cv = Canvas(s, s)
    cv.poly(octagon(0, 0, s, s, 4), (255, 255, 255))
    # A lip along the bottom, inside the cut corners: depth without a gradient.
    cv.poly([(0, s - 4), (s, s - 4), (s - 4, s), (4, s)], (222, 222, 222))
    emit("Fill", cv, (8, 8, 8, 8), folder=TINT)


def make_all() -> None:
    panel()
    buttons()
    tabs()
    tooltip()
    letter_card()
    header_bar()
    divider()
    scroll()
    toggles()
    tint_sprites()
    slices = ROOT / "Assets" / "Art" / "UI" / "slices.json"
    items = [
        {"name": k, "left": v[0], "top": v[1], "right": v[2], "bottom": v[3]}
        for k, v in sorted(BORDERS.items())
    ]
    # The era-theme frames (Themes/<Theme>/<Name>) are drawn by the art lane in simWorld.Model, not here: keep
    # their entries as delivered (REQ 008, 2026-12-06) rather than dropping them on every rewrite.
    if slices.exists():
        kept = json.loads(slices.read_text(encoding="utf-8")).get("items", [])
        items += sorted((i for i in kept if i["name"].startswith("Themes/")), key=lambda i: i["name"])
    slices.write_text(
        json.dumps({"pixelsPerUnit": 200, "items": items}, indent=2) + "\n",
        encoding="utf-8",
    )


if __name__ == "__main__":
    make_all()
