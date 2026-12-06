# REQ 008: Art pass 2026-12-06: what the host should switch on, and what to check in the Editor

**From:** model / art lane (Model `art/pass-2026-12`, host delivery `assets/art-pass`)
**To:** host (the UI lane on `host/ui-dusk`, and whoever verifies the delivery in the Editor)
**Status:** Open
**Date:** 2026-12-06

The art pass delivered models, icons and frames as files only. No script, scene or setting changed, and the
Unity Editor was never opened, so nothing below has been seen imported. The audit, with before and after
renders, is `simWorld.Model/docs/art-pass-2026-12-06.md`.

## 1. HUD glyphs for the dark theme (UI lane)

The icons in `Icons/Alerts|Mood|Needs|Eras|Letters|Speed` are coloured fills with a timber_dark outline, drawn
for parchment. On the Dusk panel (`#16120D`) the outline disappears. A new one-colour glyph set has been
delivered alongside them. The glyphs are white on transparent, 64 px, drawn on a 24-unit grid with a 2-unit
round stroke. Their sources and contact sheets are in `simWorld.Model/icons/dusk/`.

| Folder under `Assets/Art/Icons/Resources/Icons/` | Handles | Use |
| --- | --- | --- |
| `Dock/` | People, Build, Work, Research, Letters, Realm, Chronicle | serves `docs/requests/ui-dusk-icons.md` (host/ui-dusk) as asked: white on transparent, 64 x 64, for 22 px. `UiArt.Dock` already loads these, so the dock should show them as soon as they import, replacing the placeholder initial |
| `Dusk/Alerts/` | the 10 `Alert_*` handles in `Alerts/` | on dark panels |
| `Dusk/Mood/` | the 11 handles in `Mood/` | on dark panels |
| `Dusk/Needs/` | the 8 handles in `Needs/` | on dark panels |
| `Dusk/Eras/` | the 8 EraDefs | on dark panels and the era banner |
| `Dusk/Letters/` | the 10 handles in `Letters/` | on dark panels |
| `Dusk/Speed/` | Pause, Speed1 to Speed4 | `TimeSpeed` has four running speeds. `Speed/` has only 1 to 3 |
| `Dusk/Things/` | every handle in `Things/` | the same coloured item icons with a 2 px pale rim, so coal, steel, plasteel, flint and wooden items show up on Dusk |

**Ask.** On dark panels, load the `Dusk/<Folder>` variant of a handle, falling back to `<Folder>` if it is missing.
Tint each glyph through `Image.color`:

- ink `#EDE3D1` on Dusk;
- `#2A1F16` on a parchment page;
- `#E3A857` for the active dock button;
- the era accent on an era banner.

The coloured parchment icons stay where they are for the light pages. This change needs either a folder
constant per call site or one `UiArt.Icon(folder, handle, dark)` overload. That choice belongs to the UI lane.

## 2. 9-slice frames per era theme (UI lane)

Twelve sprites per theme are delivered under `Assets/Art/UI/Resources/UI/Themes/<Theme>/`, with the same names
in each theme. The themes are `Dusk`, `Stone` (charcoal with ochre `#C8743A`, cut corners) and `Industrial`
(slate `#1E2328` with brass `#C8A64B`, rivets). They are authored at 2x like every other frame here and import
at 200 ppu. Their borders are already merged into `Assets/Art/UI/slices.json` under `Themes/<Theme>/<Name>`.

| Sprite | Size (px) | Border L, T, R, B |
| --- | --- | --- |
| Panel | 64 x 64 | 16, 16, 16, 16 |
| PanelInset | 48 x 48 | 12, 12, 12, 12 |
| Card (the pinned citizen card: accent bar along the top) | 96 x 96 | 20, 20, 20, 20 |
| Page (parchment `#EFE4CE` for dense lists) | 64 x 64 | 16, 16, 16, 16 |
| Tooltip | 32 x 32 | 10, 10, 10, 10 |
| Chip (alert chip, a pill on Dusk) | 64 x 40 | 19, 19, 19, 19 |
| Divider | 64 x 12 | 12, 0, 12, 0 |
| Button_Normal, \_Hover, \_Pressed, \_Disabled, \_Active | 64 x 64 | 14, 14, 14, 14 |

They live under `Resources/UI/` rather than the `Assets/Art/UI/Themes/` the brief named. The existing import
hook (`UiArtPostprocessor`) slices only that root, and `Resources.Load("UI/Themes/Dusk/Panel")` then works with
no script change.

**Ask A.** `tools/art2d/frames.py` `make_all()` rewrites `slices.json` from its own `BORDERS` and would drop
these 36 entries. Make it keep the existing `Themes/` items. The art lane did not edit host tools.

**Ask B.** If the UI lane prefers its code-drawn `UiSprites` frames, ignore the sprites. They cost nothing until
loaded.

## 3. Check in the Editor: the art lane's guesses about import

1. **Vertex colour with no UVs on land models.**
   - The models: `SandstoneMass`, `GraniteMass`, `LimestoneMass`, `Sandstone`, `Granite`, `Limestone`,
     `Plant_Healroot`, `Plant_HealrootWild` (all `_a..d`).
   - What changed: they now carry a colour attribute and no UVs.
   - Expected: they should import onto `M_VertexColour` (CLAUDE.md §0).
   - Check: each draws in its own colours, not white and not magenta.
2. **Custom normals on the rock models.**
   - The rock masses carry authored custom normals: a smooth top, with rim normals pointing straight up.
   - The boulders are smooth inside each face of the cube and sharp at the cube's corners.
   - A Blender re-import of the FBX shows the normals survive export. This lane assumes Unity's `ModelImporter`
     keeps them (`importNormals = Import` is the default, and `PaletteModelPostprocessor` does not change it).
   - If the rock field looks faceted or crumpled at ViewSize 12, set import normals to Import for these files.
3. **New 1-cell models drawn where fallback cubes were.** All rest on z = 0 at their footprint's centre, and
   all were checked with `check_defnames.py` and `measure_triangles.py`.
   - Household and grave: `DiningTable`, `Furnishing_<Agrarian|Bronze|Classical|Medieval|Industrial|Information|Exotic>`,
     `Grave` (1 x 2, head toward +Y like `Bed`).
   - Power and security: `WindTurbine` (2.3 tall at the hub), `Turret_Mini`, `TrapIEDIncendiary`.
   - Items and plants: `Beer`, `Flake`, `SimpleProstheticLeg`, `Apparel_Shirt|Pants|Parka|TribalRobe`,
     `Plant_HealrootWild`.
   - Construction stages: `Blueprint_`/`Frame_` for the table, the seven furnishings, the grave, the turbine and
     the seven store forms.
4. **The 59 glyph PNGs.** They should import as sprites through `UiArtPostprocessor`'s icon rule: 100 ppu,
   mipmapped. A white glyph should look crisp at 22 px in the dock.

## 4. Optional, for the moving world (§3, "The world moves")

`WindTurbine` is one mesh, so its rotor cannot turn. If the host wants it turning, say so. The art lane will
then ship the rotor as a named child with its hub at the origin, at `(0, 0.14, 2.3)` in model space, facing
+Y. The host would then spin that child, the way it sways foliage.
