"""
Shared pieces for the 2D art generators in this folder: the palette (from
simWorld.Model/palette/palette.toml, settlement and land registers), output paths, a supersampled
drawing canvas, and the silhouette outline every icon gets.

Run any generator from the repository root with Pillow and numpy available, at low priority:

    uv run --with pillow --with numpy python tools/art2d/make_all.py
"""

from __future__ import annotations

from dataclasses import dataclass, field
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ROOT = Path(__file__).resolve().parents[2]
UI_OUT = ROOT / "Assets" / "Art" / "UI" / "Resources" / "UI"
ICON_OUT = ROOT / "Assets" / "Art" / "Icons" / "Resources" / "Icons"
TERRAIN_OUT = ROOT / "Assets" / "Art" / "Terrain" / "Resources" / "Terrain"
SHEET_OUT = ROOT / "docs" / "2d-assets"


def hex_rgb(h: str) -> tuple[int, int, int]:
    h = h.lstrip("#")
    return int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16)


# Palette swatches, verbatim from palette.toml.
P: dict[str, tuple[int, int, int]] = {
    name: hex_rgb(rgb)
    for name, rgb in {
        "limestone": "#C9B99A",
        "granite": "#8E8578",
        "sandstone": "#C8A070",
        "soil": "#8B6B47",
        "moss": "#7F8F4E",
        "leaf": "#779449",
        "leaf_dry": "#A58F3C",
        "bark": "#6B4F35",
        "wood_pale": "#C8A878",
        "berry": "#B5433F",
        "ore_rock": "#8A7F70",
        "ore_gold": "#D1A43A",
        "ore_silver": "#B9BEC4",
        "ore_steel": "#6E7378",
        "timber_dark": "#3E2A1A",
        "plank": "#7A5230",
        "plaster": "#E8DCC2",
        "daub": "#B49A72",
        "wattle": "#8C6E45",
        "thatch": "#B7903F",
        "stone_wall": "#9A8E80",
        "roof_tile": "#9C3F2B",
        "iron": "#2C2C2E",
        "cloth": "#8E3B4C",
        "hide": "#9A7556",
        "glass": "#3C4F5B",
        "copper": "#B87333",
        "blueprint": "#5A8FB5",
        "skin": "#C9A27E",
        "tunic": "#4F6E8C",
        "hair": "#4A3524",
        "headgear": "#8A5A3C",
        "terrain_soil": "#8C8655",
        "terrain_soil_rich": "#73804A",
        "terrain_sand": "#D5C08E",
        "terrain_gravel": "#A39B88",
        "terrain_mud": "#6E5A3F",
        "terrain_marsh": "#5F7A55",
        "terrain_ice": "#D9E2E6",
        "water_shallow": "#5F8FA0",
        "water_deep": "#3E6B80",
        "street_dirt": "#A08860",
        "street_stone": "#8F8A80",
        "street_asphalt": "#4A4A4C",
    }.items()
}

INK = P["timber_dark"]


def shade(c: tuple[int, int, int], k: float) -> tuple[int, int, int]:
    """Scale a colour's value: k < 1 darker, k > 1 lighter (clamped)."""
    return tuple(max(0, min(255, round(v * k))) for v in c)  # type: ignore[return-value]


def mix(
    a: tuple[int, int, int], b: tuple[int, int, int], t: float
) -> tuple[int, int, int]:
    return tuple(round(x + (y - x) * t) for x, y in zip(a, b))  # type: ignore[return-value]


def save(img: Image.Image, path: Path) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    img.save(path, optimize=True)


@dataclass
class Canvas:
    """A drawing surface in logical pixels, rendered at `ss` times and downsampled on finish."""

    w: int
    h: int
    ss: int = 4
    img: Image.Image = field(init=False)
    draw: ImageDraw.ImageDraw = field(init=False)

    def __post_init__(self) -> None:
        self.img = Image.new("RGBA", (self.w * self.ss, self.h * self.ss), (0, 0, 0, 0))
        self.draw = ImageDraw.Draw(self.img)

    def _pts(self, pts):
        return [(x * self.ss, y * self.ss) for x, y in pts]

    def _box(self, box):
        x0, y0, x1, y1 = box
        return (x0 * self.ss, y0 * self.ss, x1 * self.ss - 1, y1 * self.ss - 1)

    def poly(self, pts, fill) -> None:
        self.draw.polygon(self._pts(pts), fill=_rgba(fill))

    def rect(self, box, fill, r: float = 0) -> None:
        if r > 0:
            self.draw.rounded_rectangle(
                self._box(box), radius=r * self.ss, fill=_rgba(fill)
            )
        else:
            self.draw.rectangle(self._box(box), fill=_rgba(fill))

    def ellipse(self, box, fill) -> None:
        self.draw.ellipse(self._box(box), fill=_rgba(fill))

    def circle(self, cx: float, cy: float, r: float, fill) -> None:
        self.ellipse((cx - r, cy - r, cx + r, cy + r), fill)

    def line(self, pts, fill, w: float) -> None:
        self.draw.line(
            self._pts(pts),
            fill=_rgba(fill),
            width=max(1, round(w * self.ss)),
            joint="curve",
        )
        # Round caps, so strokes end soft rather than square.
        for x, y in (pts[0], pts[-1]):
            self.circle(x, y, w / 2, fill)

    def arc(self, box, start: float, end: float, fill, w: float) -> None:
        self.draw.arc(
            self._box(box),
            start,
            end,
            fill=_rgba(fill),
            width=max(1, round(w * self.ss)),
        )

    def pieslice(self, box, start: float, end: float, fill) -> None:
        self.draw.pieslice(self._box(box), start, end, fill=_rgba(fill))

    def erase_poly(self, pts) -> None:
        """Cut a hole (alpha 0) through everything drawn so far."""
        mask = Image.new("L", self.img.size, 0)
        ImageDraw.Draw(mask).polygon(self._pts(pts), fill=255)
        a = np.array(self.img)
        a[np.array(mask) > 0] = 0
        self.img = Image.fromarray(a)
        self.draw = ImageDraw.Draw(self.img)

    def outlined(self, width: float, colour=INK) -> Image.Image:
        """The drawing with a solid silhouette outline `width` logical px wide, at full supersample."""
        r = max(1, round(width * self.ss))
        alpha = self.img.getchannel("A").point(lambda v: 255 if v > 24 else 0)
        grown = alpha.filter(ImageFilter.MaxFilter(2 * r + 1))
        base = Image.new("RGBA", self.img.size, _rgba(colour))
        base.putalpha(grown)
        base.alpha_composite(self.img)
        return base

    def finish(self, outline: float | None = None, colour=INK) -> Image.Image:
        big = self.outlined(outline, colour) if outline else self.img
        return big.resize((self.w, self.h), Image.Resampling.LANCZOS)


def _rgba(c):
    return c if len(c) == 4 else (*c, 255)


# ---------------------------------------------------------------- tileable noise (numpy)


def tile_noise(size: int, scale: float, seed: int, power: float = 2.0) -> np.ndarray:
    """
    Seamlessly tiling noise in [0, 1]: white noise filtered in the frequency domain, so it wraps
    exactly at the edges. `scale` is the feature size in pixels; `power` shapes the spectrum's falloff.
    """
    rng = np.random.default_rng(seed)
    white = rng.standard_normal((size, size))
    fx = np.fft.fftfreq(size)[None, :]
    fy = np.fft.fftfreq(size)[:, None]
    f = np.sqrt(fx * fx + fy * fy)
    f0 = 1.0 / max(scale, 1.0)
    filt = np.exp(-((f / f0) ** power))
    filt[0, 0] = 0.0
    out = np.real(np.fft.ifft2(np.fft.fft2(white) * filt))
    out -= out.min()
    out /= max(out.max(), 1e-9)
    return out


def smoothstep(e0: float, e1: float, x: np.ndarray) -> np.ndarray:
    t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3 - 2 * t)


def to_u8(a: np.ndarray) -> np.ndarray:
    return np.clip(np.round(a * 255), 0, 255).astype(np.uint8)
