"""
Ground art: the tiling splotch data texture FidelityTerrain samples, decal atlases for marks on the
ground, and zone / field overlay textures.

GroundSplotch.png (512 px, linear, tiles seamlessly; 0.5 is neutral in every channel):
    R  vegetated ground: dark lush clumps and dry, pale patches
    G  bare ground: pebbles and damp patches
    B  sand: wind ripples, warped
    A  a large, soft breakup mask that the shader samples at a second, unrelated scale

Decals/<Kind>.png (512 px, 2x2 variants of 256 px, sRGB): greyscale detail near white in RGB and the
shape in A, so the renderer's per-kind colour multiplies it (see the integration note for the swatches).
Overlays/*.png: white with alpha, tinted per zone kind.
"""

from __future__ import annotations

import math

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

from common import TERRAIN_OUT, save, smoothstep, tile_noise, to_u8

N = 512


def splotch() -> None:
    rng = np.random.default_rng(7)
    yy, xx = np.mgrid[0:N, 0:N].astype(np.float32)

    # R: clumps (mid-scale blobs, soft edges) darker; dry patches (larger blobs) lighter.
    clumps = smoothstep(0.55, 0.72, tile_noise(N, 18, 11))
    fine = tile_noise(N, 4, 12)
    dry = smoothstep(0.58, 0.75, tile_noise(N, 55, 13))
    r = (
        0.5
        - 0.17 * clumps * (0.7 + 0.6 * fine)
        + 0.14 * dry * (1 - clumps)
        + 0.05 * (fine - 0.5)
    )

    # G: damp patches darker, then pebbles: small shaded discs, placed with wrap so the tile stays seamless.
    damp = smoothstep(0.6, 0.78, tile_noise(N, 40, 21))
    g = 0.5 - 0.18 * damp + 0.06 * (tile_noise(N, 3, 22) - 0.5)
    for _ in range(260):
        cx, cy = rng.uniform(0, N, 2)
        rad = rng.uniform(1.6, 4.2)
        # Work in a small window around the pebble, wrapped, so the tile stays seamless.
        span = int(rad + 4)
        ys = (np.arange(int(cy) - span, int(cy) + span + 1)) % N
        xs = (np.arange(int(cx) - span, int(cx) + span + 1)) % N
        dy = (np.arange(int(cy) - span, int(cy) + span + 1) - cy)[:, None]
        dx = (np.arange(int(cx) - span, int(cx) + span + 1) - cx)[None, :]
        d = np.sqrt(dx * dx + dy * dy)
        body = smoothstep(rad + 1.0, rad - 0.5, d)
        lit = np.clip(
            -(dx + dy) / (rad * 1.6), -1, 1
        )  # lit from the upper left, as the sun sits
        shadow = smoothstep(
            rad + 2.5, rad, np.sqrt((dx - 1.2) ** 2 + (dy - 1.2) ** 2)
        ) * (1 - body)
        win = g[np.ix_(ys, xs)]
        g[np.ix_(ys, xs)] = win * (1 - 0.35 * shadow) * (1 - body) + body * (
            0.5 + 0.12 + 0.14 * lit
        )

    # B: ripples, period ~11 px, warped by noise so no straight line survives.
    warp = (tile_noise(N, 60, 31) - 0.5) * 40 + (tile_noise(N, 14, 32) - 0.5) * 8
    # An integer number of periods along the tile's diagonal keeps it seamless.
    # Wave vector (36, 27) cycles per tile: whole numbers, so the ripples wrap; |k| = 45, ~11 px apart.
    ripple = np.sin(2 * math.pi * (36 * xx + 27 * yy + 45 * warp) / N)
    rip_mask = 0.55 + 0.45 * tile_noise(N, 70, 33)
    b = 0.5 + 0.16 * ripple * rip_mask

    a = tile_noise(N, 90, 41, power=2.2)
    a = 0.5 + (a - a.mean()) * 1.6

    rgba = np.stack([to_u8(np.clip(c, 0, 1)) for c in (r, g, b, a)], axis=-1)
    save(Image.fromarray(rgba, "RGBA"), TERRAIN_OUT / "GroundSplotch.png")


# ------------------------------------------------------------------ decals


def noisy_blob(
    size: int, seed: int, radius: float, rough: float, cx=None, cy=None
) -> np.ndarray:
    """A soft blob whose edge is pushed in and out by angular noise; 1 inside, 0 outside."""
    rng = np.random.default_rng(seed)
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    cx = size / 2 if cx is None else cx
    cy = size / 2 if cy is None else cy
    ang = np.arctan2(yy - cy, xx - cx)
    edge = np.ones_like(ang)
    for f in (2, 3, 5, 8, 13):
        edge += (
            rough
            / f**0.6
            * rng.uniform(0.4, 1.0)
            * np.sin(f * ang + rng.uniform(0, 6.28))
        )
    d = np.sqrt((xx - cx) ** 2 + (yy - cy) ** 2) / (radius * edge)
    return smoothstep(1.0, 0.86, d)


def _local_noise(size: int, scale: float, seed: int) -> np.ndarray:
    return tile_noise(size, scale, seed)


def dirt(seed: int, s: int = 256):
    base = noisy_blob(s, seed, s * 0.34, 0.35)
    n = _local_noise(s, 10, seed + 1)
    alpha = base * (0.55 + 0.45 * smoothstep(0.3, 0.7, n))
    rng = np.random.default_rng(seed + 2)
    for _ in range(7):
        ang, dist = rng.uniform(0, 6.28), rng.uniform(0.38, 0.46) * s
        alpha = np.maximum(
            alpha,
            0.8
            * noisy_blob(
                s,
                seed + 3 + _,
                rng.uniform(5, 11),
                0.3,
                s / 2 + math.cos(ang) * dist,
                s / 2 + math.sin(ang) * dist,
            ),
        )
    lum = 0.82 + 0.18 * _local_noise(s, 6, seed + 9)
    return lum, alpha * 0.85


def blood(seed: int, s: int = 256):
    rng = np.random.default_rng(seed)
    alpha = noisy_blob(s, seed, s * 0.26, 0.35)
    for i in range(14):
        ang = rng.uniform(0, 6.28)
        dist = rng.uniform(0.22, 0.44) * s
        r = rng.uniform(3, 10) * (1.2 - dist / s)
        alpha = np.maximum(
            alpha,
            noisy_blob(
                s,
                seed + 10 + i,
                r,
                0.2,
                s / 2 + math.cos(ang) * dist,
                s / 2 + math.sin(ang) * dist,
            ),
        )
    # A couple of streaks: elongated drops toward the centre.
    img = Image.fromarray(to_u8(alpha), "L")
    d = ImageDraw.Draw(img)
    for _ in range(3):
        ang = rng.uniform(0, 6.28)
        r0, r1 = 0.16 * s, rng.uniform(0.3, 0.42) * s
        d.line(
            [
                (s / 2 + math.cos(ang) * r0, s / 2 + math.sin(ang) * r0),
                (s / 2 + math.cos(ang) * r1, s / 2 + math.sin(ang) * r1),
            ],
            fill=255,
            width=int(rng.uniform(4, 7)),
        )
    alpha = (
        np.asarray(img.filter(ImageFilter.GaussianBlur(1.0)), dtype=np.float32) / 255
    )
    # Thicker pools darker at the centre, a glossy rim lighter.
    lum = 0.78 + 0.22 * smoothstep(0.2, 0.9, 1 - noisy_blob(s, seed, s * 0.16, 0.4))
    return lum, alpha * 0.95


def animal_filth(seed: int, s: int = 256):
    rng = np.random.default_rng(seed)
    alpha = np.zeros((s, s), np.float32)
    lum = np.full((s, s), 0.75, np.float32)
    yy, xx = np.mgrid[0:s, 0:s].astype(np.float32)
    for i in range(rng.integers(5, 9)):
        cx, cy = rng.normal(s / 2, s * 0.12, 2)
        r = rng.uniform(10, 20)
        blob = noisy_blob(s, seed + i, r, 0.25, cx, cy)
        alpha = np.maximum(alpha, blob)
        hl = smoothstep(
            r * 0.7, 0, np.sqrt((xx - cx + r * 0.3) ** 2 + (yy - cy + r * 0.3) ** 2)
        )
        lum = np.where(blob > 0.1, np.maximum(lum, 0.75 + 0.25 * hl), lum)
    smear = noisy_blob(s, seed + 50, s * 0.3, 0.4) * 0.35
    return lum, np.maximum(alpha * 0.95, smear)


def rubble(seed: int, s: int = 256):
    rng = np.random.default_rng(seed)
    dust = noisy_blob(s, seed + 99, s * 0.4, 0.35) * 0.45
    img = Image.new("LA", (s * 2, s * 2), (0, 0))
    d = ImageDraw.Draw(img)
    for _ in range(rng.integers(16, 24)):
        cx, cy = rng.normal(s, s * 0.32, 2)
        r = rng.uniform(10, 30) * 2
        n = rng.integers(5, 8)
        angs = np.sort(rng.uniform(0, 6.28, n))
        pts = [
            (
                cx + math.cos(a) * r * rng.uniform(0.6, 1.0),
                cy + math.sin(a) * r * rng.uniform(0.6, 1.0),
            )
            for a in angs
        ]
        d.polygon([(x + 5, y + 6) for x, y in pts], fill=(40, 200))  # contact shadow
        d.polygon(pts, fill=(int(rng.uniform(170, 215)), 255))
        top = [p for p in pts if (p[0] - cx) + (p[1] - cy) < r * 0.3] + [(cx, cy)]
        if len(top) >= 3:
            d.polygon(top, fill=(250, 255))
    img = img.resize((s, s), Image.Resampling.LANCZOS)
    a = np.asarray(img, dtype=np.float32) / 255
    lum = np.where(a[..., 1] > 0.02, a[..., 0], 0.7)
    alpha = np.maximum(a[..., 1], dust)
    lum = np.where(a[..., 1] > 0.5, lum, 0.7 * (1 - a[..., 1]) + lum * a[..., 1])
    return lum, alpha


def scorch(seed: int, s: int = 256):
    body = noisy_blob(s, seed, s * 0.42, 0.22)
    core = noisy_blob(s, seed + 1, s * 0.24, 0.25)
    n = _local_noise(s, 5, seed + 2)
    alpha = body * (0.55 + 0.45 * core)
    # Near black in the burn, ash grey flecks in the middle (lum is multiplied by the tint).
    lum = 0.30 + 0.25 * (1 - body) + 0.55 * core * smoothstep(0.6, 0.8, n)
    return np.clip(lum, 0, 1), alpha * 0.92


def cracks(seed: int, s: int = 256):
    rng = np.random.default_rng(seed)
    img = Image.new("L", (s * 2, s * 2), 0)
    d = ImageDraw.Draw(img)

    def branch(x, y, ang, length, w, depth):
        while length > 6 and w >= 1:
            nx, ny = x + math.cos(ang) * 14, y + math.sin(ang) * 14
            d.line([(x, y), (nx, ny)], fill=255, width=int(w))
            x, y = nx, ny
            ang += rng.normal(0, 0.35)
            length -= 14
            w *= 0.94
            if depth < 3 and rng.random() < 0.16:
                branch(
                    x,
                    y,
                    ang + rng.choice([-1, 1]) * rng.uniform(0.5, 1.1),
                    length * 0.6,
                    w * 0.7,
                    depth + 1,
                )

    for i in range(3):
        a0 = rng.uniform(0, 6.28) + i * 2.1
        branch(s, s, a0, s * 0.95, 16, 0)
    img = img.resize((s, s), Image.Resampling.LANCZOS)
    core = np.asarray(img, dtype=np.float32) / 255
    lip = (
        np.asarray(
            img.filter(ImageFilter.MaxFilter(5)).filter(ImageFilter.GaussianBlur(1.5)),
            dtype=np.float32,
        )
        / 255
    )
    alpha = np.maximum(core, lip * 0.5)
    lum = np.where(core > 0.3, 0.25, 1.0)  # dark fissure, pale broken lip
    return lum, alpha


DECALS = {
    "Filth_Dirt": dirt,
    "Filth_Blood": blood,
    "Filth_AnimalFilth": animal_filth,
    "Rubble": rubble,
    "Scorch": scorch,
    "Cracks": cracks,
}


def decals() -> None:
    for name, fn in DECALS.items():
        atlas = np.zeros((N, N, 4), np.float32)
        for v in range(4):
            lum, alpha = fn(100 * (v + 1) + len(name))
            x0, y0 = (v % 2) * 256, (v // 2) * 256
            atlas[y0 : y0 + 256, x0 : x0 + 256, :3] = np.asarray(lum)[..., None]
            atlas[y0 : y0 + 256, x0 : x0 + 256, 3] = alpha
        # A transparent 2 px gutter on each cell keeps mips and bilinear from bleeding across variants.
        for c in (0, 254, 255, 256, 257, 510, 511):
            atlas[c, :, 3] = 0
            atlas[:, c, 3] = 0
        save(
            Image.fromarray(to_u8(np.clip(atlas, 0, 1)), "RGBA"),
            TERRAIN_OUT / "Decals" / f"{name}.png",
        )


# ------------------------------------------------------------------ zone overlays


def overlays() -> None:
    s = 64
    yy, xx = np.mgrid[0:s, 0:s].astype(np.float32)

    # Hatch: 45 degree stripes, period 16 px (s is a multiple, so it tiles), antialiased.
    phase = ((xx + yy) % 16) / 16
    stripe = smoothstep(0.0, 0.08, phase) * smoothstep(0.42, 0.34, phase)
    rgba = np.stack([np.ones_like(stripe)] * 3 + [0.12 + 0.38 * stripe], axis=-1)
    save(
        Image.fromarray(to_u8(rgba), "RGBA"),
        TERRAIN_OUT / "Overlays" / "Zone_Hatch.png",
    )

    # Edge: drawn along a zone's border cells, the outer side at v = 0; tiles along u.
    w, h = 64, 16
    v = np.mgrid[0:h, 0:w][0].astype(np.float32)
    line = smoothstep(4.5, 3.5, v)
    glow = (1 - v / h) ** 2 * 0.35
    alpha = np.maximum(line, glow)  # solid: a dashed edge would read as a selection
    lum = np.where(line > 0.5, 1.0, 0.95)
    rgba = np.stack([lum, lum, lum, alpha], axis=-1)
    save(
        Image.fromarray(to_u8(rgba), "RGBA"), TERRAIN_OUT / "Overlays" / "Zone_Edge.png"
    )

    # Field furrows: rows across the cell, 4 per cell, with a soft ridge highlight; tiles in both axes.
    n = tile_noise(s, 6, 77)
    row = (yy % 16) / 16
    furrow = smoothstep(0.15, 0.35, row) * smoothstep(0.85, 0.65, row)
    lum = 0.55 + 0.45 * furrow + (n - 0.5) * 0.12
    alpha = 0.35 + 0.25 * (1 - furrow)
    rgba = np.stack([lum, lum, lum, alpha], axis=-1)
    save(
        Image.fromarray(to_u8(np.clip(rgba, 0, 1)), "RGBA"),
        TERRAIN_OUT / "Overlays" / "Field_Furrows.png",
    )


def make_all() -> None:
    splotch()
    decals()
    overlays()


if __name__ == "__main__":
    make_all()
