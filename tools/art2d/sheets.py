"""
Contact sheets for review, written to docs/2d-assets/: frames 9-sliced at in-game sizes the way uGUI
would draw them, icons at 64 and 32 px on the panel colours, terrain splotches tiled 3x3 next to the
flat ground, decals and overlays on ground.
"""

from __future__ import annotations

import json
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont

from common import ICON_OUT, INK, ROOT, SHEET_OUT, TERRAIN_OUT, UI_OUT, P, save, shade

SLICES = {
    i["name"]: (i["left"], i["top"], i["right"], i["bottom"])
    for i in json.loads((ROOT / "Assets/Art/UI/slices.json").read_text())["items"]
}


def font(size: int) -> ImageFont.FreeTypeFont:
    for name in ("arial.ttf", "DejaVuSans.ttf"):
        try:
            return ImageFont.truetype(name, size)
        except OSError:
            continue
    return ImageFont.load_default()


def slice9(src: Image.Image, border, w: int, h: int, scale: float = 1.0) -> Image.Image:
    """uGUI's Sliced image: corners fixed, edges and centre stretched. `scale` < 1 shrinks the borders
    the way a 200 ppu sprite does at reference size (0.5)."""
    l, t, r, b = border
    sw, sh = src.size
    L, T, R, B = (round(v * scale) for v in (l, t, r, b))
    out = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    xs_src = [0, l, sw - r, sw]
    ys_src = [0, t, sh - b, sh]
    xs_dst = [0, L, w - R, w]
    ys_dst = [0, T, h - B, h]
    for i in range(3):
        for j in range(3):
            box = (xs_src[i], ys_src[j], xs_src[i + 1], ys_src[j + 1])
            dw, dh = xs_dst[i + 1] - xs_dst[i], ys_dst[j + 1] - ys_dst[j]
            if box[2] <= box[0] or box[3] <= box[1] or dw <= 0 or dh <= 0:
                continue
            out.alpha_composite(
                src.crop(box).resize((dw, dh), Image.Resampling.BILINEAR),
                (xs_dst[i], ys_dst[j]),
            )
    return out


def tinted(img: Image.Image, colour) -> Image.Image:
    a = np.array(img).astype(np.float32)
    a[..., :3] *= np.array(colour, dtype=np.float32) / 255.0
    return Image.fromarray(a.astype(np.uint8))


def frame(name: str) -> Image.Image:
    return Image.open(UI_OUT / f"{name}.png").convert("RGBA")


def frames_sheet() -> Path:
    """At 1.5x reference scale (a 1920x1080 screen): the sprite's 2x pixels shown at 0.75."""
    k = 0.75
    W, H = 1180, 760
    sheet = Image.new("RGBA", (W, H), (*shade(P["terrain_soil"], 0.9), 255))
    d = ImageDraw.Draw(sheet)
    f, fb, fs = font(18), font(21), font(14)

    def put(name, x, y, w, h):
        img = slice9(frame(name), SLICES[name], w, h, k)
        sheet.alpha_composite(img, (x, y))

    # Window: header bar over a panel, a list well, a divider, buttons.
    put("Frames/Panel", 20, 20, 420, 360)
    put("Frames/HeaderBar", 26, 26, 408, 38)
    d.text((40, 34), "Stock", font=fb, fill=P["plaster"])
    put("Frames/PanelInset", 40, 80, 380, 150)
    for i, (lbl, n) in enumerate(
        (
            ("Wood", 212),
            ("Sandstone blocks", 64),
            ("Simple meal", 18),
            ("Herbal medicine", 6),
        )
    ):
        d.text((56, 92 + i * 32), lbl, font=f, fill=INK)
        d.text((360, 92 + i * 32), str(n), font=f, fill=INK)
    put("Frames/Divider", 40, 244, 380, 9)
    for i, st in enumerate(("Normal", "Hover", "Pressed", "Disabled")):
        put(f"Frames/Button_{st}", 40 + i * 96, 266, 88, 40)
        d.text(
            (52 + i * 96, 276),
            st[:7],
            font=fs,
            fill=INK if st != "Disabled" else shade(P["plank"], 1.1),
        )
    for i, st in enumerate(("Normal", "Hover", "Pressed", "Disabled")):
        put(f"Frames/ButtonSecondary_{st}", 40 + i * 96, 316, 88, 40)
        d.text((52 + i * 96, 326), st[:7], font=fs, fill=P["plaster"])
    put("Frames/ScrollTrack", 410, 84, 15, 142)
    put("Frames/ScrollThumb", 410, 90, 15, 50)

    # Tabs over a panel.
    put("Frames/Panel", 470, 64, 520, 200)
    for i, (name, lbl) in enumerate(
        (
            ("Frames/Tab_Inactive", "Roster"),
            ("Frames/Tab_Active", "Work"),
            ("Frames/Tab_Inactive", "Research"),
        )
    ):
        put(name, 484 + i * 124, 30, 118, 38)
        d.text((502 + i * 124, 40), lbl, font=f, fill=INK)
    sheet.alpha_composite(
        slice9(frame("Frames/Toggle_On"), (0, 0, 0, 0), 24, 24), (490, 90)
    )
    sheet.alpha_composite(
        slice9(frame("Frames/Toggle_Off"), (0, 0, 0, 0), 24, 24), (490, 124)
    )
    d.text((524, 92), "Haul", font=f, fill=INK)
    d.text((524, 126), "Clean", font=f, fill=INK)

    # Tooltip.
    put("Frames/Tooltip", 720, 110, 250, 70)
    d.text((734, 120), "Low food", font=fb, fill=P["plaster"])
    d.text((734, 148), "4 days of meals left.", font=fs, fill=P["daub"])

    # Letter cards: base, then stripe tinted per kind, an icon in the slot.
    sx, sy, sw, _ = SLICES["Frames/LetterCard_Slot"]
    for i, (kind, colour, title) in enumerate(
        (
            ("ThreatBig", P["roof_tile"], "Raid!"),
            ("PositiveEvent", P["leaf"], "A wanderer joins"),
            ("EraReached", P["copper"], "The Bronze age"),
        )
    ):
        x, y = 470 + (i % 2) * 340, 290 + (i // 2) * 130
        card = slice9(
            frame("Frames/LetterCard"), SLICES["Frames/LetterCard"], 320, 112, k
        )
        stripe = tinted(
            slice9(
                frame("Frames/LetterCard_Stripe"),
                SLICES["Frames/LetterCard_Stripe"],
                320,
                112,
                k,
            ),
            colour,
        )
        card.alpha_composite(stripe)
        icon_path = ICON_OUT / "Letters" / f"{kind}.png"
        if icon_path.exists():
            ic = (
                Image.open(icon_path)
                .convert("RGBA")
                .resize(
                    (round(sw * k) - 6, round(sw * k) - 6), Image.Resampling.LANCZOS
                )
            )
            card.alpha_composite(ic, (round(sx * k) + 3, round(sy * k) + 3))
        sheet.alpha_composite(card, (x, y))
        d.text((x + 70, y + 12), title, font=fb, fill=INK)
        d.text(
            (x + 70, y + 42), "Letter body text, small size.", font=fs, fill=P["plank"]
        )

    # The tint pair as DecoratePanel draws it: trim in the trim colour, fill inset 2 ref px, code colours.
    trim = Image.open(UI_OUT / "Tint/Trim.png").convert("RGBA")
    fill = Image.open(UI_OUT / "Tint/Fill.png").convert("RGBA")
    d.text(
        (20, 560),
        "Existing panels with the tint sprites (UiStyle.DecoratePanel), code colours unchanged:",
        font=fs,
        fill=P["plaster"],
    )
    s = 1.5  # screen px per reference px
    for i, (fc, lbl, ink) in enumerate(
        (
            (P["plaster"], "Panel", INK),
            (P["thatch"], "Issue", INK),
            (P["plank"], "Pause", P["plaster"]),
            (P["daub"], "Tab", INK),
            (P["roof_tile"], "Alert", P["plaster"]),
        )
    ):
        x, y, w, h = 20 + i * 150, 590, 136, 54
        sheet.alpha_composite(
            tinted(slice9(trim, SLICES["Tint/Trim"], w, h, k), INK), (x, y)
        )
        inset = round(2 * s)
        sheet.alpha_composite(
            tinted(
                slice9(fill, SLICES["Tint/Fill"], w - 2 * inset, h - 2 * inset, k), fc
            ),
            (x + inset, y + inset),
        )
        d.text((x + 16, y + 14), lbl, font=fb, fill=ink)
    d.text((20, 660), "Before (flat Images):", font=fs, fill=P["plaster"])
    for i, (fc, lbl, ink) in enumerate(
        (
            (P["plaster"], "Panel", INK),
            (P["thatch"], "Issue", INK),
            (P["plank"], "Pause", P["plaster"]),
            (P["daub"], "Tab", INK),
            (P["roof_tile"], "Alert", P["plaster"]),
        )
    ):
        x, y, w, h = 20 + i * 150, 684, 136, 54
        d.rectangle((x, y, x + w - 1, y + h - 1), fill=INK)
        d.rectangle((x + 3, y + 3, x + w - 4, y + h - 4), fill=fc)
        d.text((x + 16, y + 14), lbl, font=fb, fill=ink)

    out = SHEET_OUT / "frames_sheet.png"
    save(sheet.convert("RGB"), out)
    return out


def icons_sheet() -> Path:
    """Every icon at 64 px on plaster, then at 32 px on plaster and on thatch, grouped by folder."""
    files = sorted(ICON_OUT.rglob("*.png"))
    groups: dict[str, list] = {}
    for f in files:
        groups.setdefault(f.parent.name, []).append(f)
    cols, cw, ch = 10, 116, 132
    rows = sum((len(v) + cols - 1) // cols for v in groups.values())
    W, H = cols * cw + 20, rows * ch + len(groups) * 28 + 20
    sheet = Image.new("RGB", (W, H), P["plaster"])
    d = ImageDraw.Draw(sheet)
    fs, fh = font(11), font(16)
    y = 10
    for g, items in groups.items():
        d.text((10, y), g, font=fh, fill=INK)
        y += 26
        for i, f in enumerate(items):
            x, yy = 10 + (i % cols) * cw, y + (i // cols) * ch
            ic = Image.open(f).convert("RGBA")
            sheet.paste(ic, (x + 4, yy), ic)
            small = ic.resize((32, 32), Image.Resampling.LANCZOS)
            sheet.paste(small, (x + 72, yy), small)
            d.rectangle((x + 70, yy + 34, x + 105, yy + 69), fill=P["thatch"])
            sheet.paste(small, (x + 72, yy + 36), small)
            d.rectangle((x + 70, yy + 72, x + 105, yy + 107), fill=P["plank"])
            sheet.paste(small, (x + 72, yy + 74), small)
            d.text((x + 2, yy + 112), f.stem[:19], font=fs, fill=INK)
        y += ((len(items) + cols - 1) // cols) * ch
    out = SHEET_OUT / "icons_sheet.png"
    save(sheet, out)
    return out


def _srgb_to_lin(c: np.ndarray) -> np.ndarray:
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


def _lin_to_srgb(c: np.ndarray) -> np.ndarray:
    c = np.clip(c, 0, 1)
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - 0.055)


def ground_mock(
    px_per_cell: int, splotch_on: bool, cells_x: int = 40, cells_z: int = 24
) -> np.ndarray:
    """The ground as FidelityTerrain draws it, roughly: cell colours blended across edges, value noise,
    and (with splotch_on) the splotch term exactly as the shader computes it. Linear light, no lighting."""
    from common import tile_noise

    kinds = {
        "soil": (P["terrain_soil"], 1.0),
        "rich": (P["terrain_soil_rich"], 1.0),
        "sand": (P["terrain_sand"], 0.5),
        "gravel": (P["terrain_gravel"], 0.5),
        "water": (P["water_shallow"], 0.0),
        "dirt": (P["street_dirt"], 0.5),
    }
    # A map: soil with rich patches, a sand bank by water, a gravel strip, a dirt path.
    n = tile_noise(64, 9, 5)[:cells_z, :cells_x]
    grid = np.full((cells_z, cells_x), "soil", dtype=object)
    grid[n > 0.6] = "rich"
    zz, xx = np.mgrid[0:cells_z, 0:cells_x]
    grid[(xx > 26) & (zz < 12)] = "sand"
    grid[(xx > 31) & (zz < 9)] = "water"
    grid[(zz > 17) & (xx < 14)] = "gravel"
    grid[(np.abs(zz - (xx * 0.35 + 6)) < 0.8) & (xx < 26)] = "dirt"
    col = np.array(
        [[_srgb_to_lin(np.array(kinds[k][0]) / 255) for k in row] for row in grid],
        np.float32,
    )
    cls = np.array([[kinds[k][1] for k in row] for row in grid], np.float32)
    W, H = cells_x * px_per_cell, cells_z * px_per_cell
    up = lambda a: np.asarray(
        Image.fromarray(a.astype(np.float32)).resize((W, H), Image.Resampling.BILINEAR)
    )
    albedo = np.stack([up(col[..., c]) for c in range(3)], -1)
    veg = np.clip(up(cls) * 2 - 1, 0, 1)
    water = np.clip(1 - up(cls) * 2, 0, 1)
    land = 1 - water
    # World coordinates of each pixel, in cells.
    wz, wx = np.mgrid[0:H, 0:W].astype(np.float32) / px_per_cell
    patch = (
        _sample(
            tile_noise(256, 30, 9),
            wx * 0.075 / 32 * 256 / 256 * 8,
            wz * 0.075 / 32 * 256 / 256 * 8,
        )
        - 0.5
    )
    albedo *= (1 + land * patch * 2 * 0.08)[..., None]
    if splotch_on:
        tex = (
            np.asarray(Image.open(TERRAIN_OUT / "GroundSplotch.png"), np.float32) / 255
        )
        u1, v1 = wx / 8.0, wz / 8.0
        u2, v2 = (wx * 0.6 - wz * 0.8) / 13.7, (wx * 0.8 + wz * 0.6) / 13.7
        s = _sample_rgba(tex, u1, v1)
        m = _sample_rgba(tex, u2, v2)[..., 3]
        luma = albedo @ np.array([0.2126, 0.7152, 0.0722], np.float32)
        sandy = np.clip((luma - 0.45) * 8, 0, 1)
        bare = s[..., 1] + (s[..., 2] - s[..., 1]) * sandy
        v = bare + (s[..., 0] - bare) * veg - 0.5
        amount = 1.0 * np.clip(0.35 + m * 1.3, 0, 1)
        albedo *= (1 + v * amount * land)[..., None]
    return _lin_to_srgb(albedo)


def _sample(tex: np.ndarray, u: np.ndarray, v: np.ndarray) -> np.ndarray:
    h, w = tex.shape[:2]
    x = (u * w).astype(np.int64) % w
    y = (v * h).astype(np.int64) % h
    return tex[y, x]


def _sample_rgba(tex: np.ndarray, u, v):
    return _sample(tex, u, v)


def terrain_sheet() -> Path:
    tex = Image.open(TERRAIN_OUT / "GroundSplotch.png")
    chans = tex.split()
    tile = 170
    W = max(4 * (tile * 3 + 10) + 10, 6 * 310 + 20)
    rows_h = tile * 3 + 40
    before = ground_mock(14, False)
    after = ground_mock(14, True)
    gh, gw = before.shape[:2]
    H = rows_h + 30 + gh + 20 + 380 + 370
    sheet = Image.new("RGB", (W, H), P["plaster"])
    d = ImageDraw.Draw(sheet)
    f = font(16)
    for i, (c, name) in enumerate(
        zip(chans, ("R vegetated", "G bare", "B sand", "A breakup"))
    ):
        small = c.resize((tile, tile), Image.Resampling.LANCZOS)
        x0 = 10 + i * (tile * 3 + 10)
        for tx in range(3):
            for ty in range(3):
                sheet.paste(small, (x0 + tx * tile, 30 + ty * tile))
        d.text((x0, 8), f"{name} (tiled 3x3)", font=f, fill=INK)
    y = rows_h + 10
    d.text(
        (10, y),
        "Ground mock at ~14 px/cell (ViewSize ~30): before | after the splotch term",
        font=f,
        fill=INK,
    )
    y += 24
    sheet.paste(Image.fromarray((before * 255).astype(np.uint8)), (10, y))
    sheet.paste(Image.fromarray((after * 255).astype(np.uint8)), (20 + gw, y))
    y += gh + 14
    # Close zoom: 48 px per cell, with decals and overlays.
    close = ground_mock(48, True, 14, 7)
    base = Image.fromarray((close * 255).astype(np.uint8)).convert("RGBA")
    tints = {
        "Filth_Dirt": P["soil"],
        "Filth_Blood": shade(P["berry"], 0.75),
        "Filth_AnimalFilth": P["bark"],
        "Rubble": P["stone_wall"],
        "Scorch": shade(P["iron"], 1.0),
        "Cracks": shade(P["soil"], 0.6),
    }
    for i, (name, tint) in enumerate(tints.items()):
        atlas = Image.open(TERRAIN_OUT / "Decals" / f"{name}.png").convert("RGBA")
        for v in range(2):
            cell = atlas.crop(((v % 2) * 256, 0, (v % 2) * 256 + 256, 256)).resize(
                (40, 40), Image.Resampling.LANCZOS
            )
            a = np.asarray(cell, np.float32)
            a[..., :3] *= np.array(tint, np.float32) / 255
            base.alpha_composite(
                Image.fromarray(a.astype(np.uint8)),
                (int(48 * (1 + i * 2) + 4), int(48 * (1 + v * 1.2) + 4)),
            )
    # A growing zone: furrows + hatch tint + edge, over cells x 1..5, z 4..6.
    over = Image.new("RGBA", base.size, (0, 0, 0, 0))
    furrow = (
        Image.open(TERRAIN_OUT / "Overlays" / "Field_Furrows.png")
        .convert("RGBA")
        .resize((48, 48))
    )
    hatch = (
        Image.open(TERRAIN_OUT / "Overlays" / "Zone_Hatch.png")
        .convert("RGBA")
        .resize((48, 48))
    )
    edge = (
        Image.open(TERRAIN_OUT / "Overlays" / "Zone_Edge.png")
        .convert("RGBA")
        .resize((48, 12))
    )

    def tint(img, c):
        a = np.asarray(img, np.float32).copy()
        a[..., :3] *= np.array(c, np.float32) / 255
        return Image.fromarray(a.astype(np.uint8))

    fz = tint(furrow, shade(P["soil"], 0.7))
    hz = tint(hatch, P["blueprint"])
    ez_f, ez_s = tint(edge, P["leaf_dry"]), tint(edge, P["blueprint"])
    for cx in range(1, 6):
        for cz in range(4, 7):
            over.alpha_composite(fz, (cx * 48, cz * 48))
    for cx in range(8, 13):
        for cz in range(4, 7):
            over.alpha_composite(hz, (cx * 48, cz * 48))
    for x0, x1, e in ((1, 6, ez_f), (8, 13, ez_s)):
        for cx in range(x0, x1):
            over.alpha_composite(e, (cx * 48, 4 * 48))
            over.alpha_composite(e.rotate(180), (cx * 48, 7 * 48 - 12))
        for cz in range(4, 7):
            over.alpha_composite(e.rotate(90, expand=True), (x0 * 48, cz * 48))
            over.alpha_composite(e.rotate(-90, expand=True), (x1 * 48 - 12, cz * 48))
    base.alpha_composite(over)
    d.text(
        (10, y),
        "Close zoom (48 px/cell): dirt, blood, animal filth, rubble, scorch, cracks; a field and a stockpile zone",
        font=f,
        fill=INK,
    )
    sheet.paste(base.convert("RGB"), (10, y + 22))
    # Each decal atlas at 2x its in-game close-zoom size, tinted, on bare ground, to judge the shapes.
    y2 = y + 22 + base.size[1] + 14
    d.text((10, y2), "Decal atlases (2x2 variants), tinted, on soil:", font=f, fill=INK)
    for i, (name, tnt) in enumerate(tints.items()):
        atlas = (
            Image.open(TERRAIN_OUT / "Decals" / f"{name}.png")
            .convert("RGBA")
            .resize((300, 300), Image.Resampling.LANCZOS)
        )
        a = np.asarray(atlas, np.float32).copy()
        a[..., :3] *= np.array(tnt, np.float32) / 255
        bg = Image.new("RGBA", (300, 300), (*P["terrain_soil"], 255))
        bg.alpha_composite(Image.fromarray(a.astype(np.uint8)))
        sheet.paste(bg.convert("RGB"), (10 + i * 310, y2 + 22))
        d.text((10 + i * 310, y2 + 326), name, font=f, fill=INK)
    out = SHEET_OUT / "terrain_sheet.png"
    save(sheet, out)
    return out


if __name__ == "__main__":
    print(terrain_sheet())
    print(icons_sheet())
    print(frames_sheet())
