# 2D asset audit and first set (2026-11-23)

Branch `assets/2d` (from `host/2026-10-08-playable` `53e5258`). This covers 2D and surface art: UI chrome, icons,
ground marks, zone overlays. The 3D lane covers models. Last night's playtest found a flat parchment spreadsheet,
zones and fields invisible on the map, and events never shown. This doc says what 2D art exists, what is missing,
what this branch adds, and how the UI lane picks it up.

Contact sheets (regenerate with `tools/art2d/make_all.py`):

- `docs/2d-assets/frames_sheet.png`: frames 9-sliced at 1920x1080 sizes; the existing panels before and after the tint sprites.
- `docs/2d-assets/icons_sheet.png`: every icon at 64 px, and at 32 px on plaster, thatch and plank.
- `docs/2d-assets/terrain_sheet.png`: splotch channels tiled 3x3, a before/after ground mock, decals and zone overlays.

## 1. What exists today

| Area | How it is drawn now | 2D art |
| --- | --- | --- |
| UI shell | uGUI built in code (not IMGUI). Every panel and button goes through `UiStyle.CreatePanel` / `DecoratePanel` / `CreateButton`: two sprite-less `Image`s (2 ref px timber_dark trim, flat fill), legacy `Text` in `LegacyRuntime.ttf`. Colours are palette swatches in `UiStyle`. Panels recolour fills at run time (tabs, chips, toggles). | **None.** `UiStyle.AddFill` sets `sprite = null` on purpose. |
| Icons | Nothing. The Stock list is text ("label count"). Alert chips are text on a priority colour. Speed buttons say "Pause", "1", "2", "3". Letters are text. The roster prints mood and health as words. | **None.** No `Sprite` is referenced anywhere in `Assets/Scripts`. |
| Terrain | `MapRenderer` draws one quad with `Resources/Shaders/FidelityTerrain.shader`. A per-cell texture holds the palette colour (`StableColor`) and a class in alpha (water / bare / vegetated). The shader blends cell edges over a noise-warped seam, adds value noise (patch and fine), close-zoom blades and grit, a shoreline band and occlusion near trees and buildings. `Assets/Shaders/StylizedTerrain.shader` is **not** what draws the ground; only `StylizedVisualTests` loads it. | Procedural only (a baked value-noise texture). No per-terrain texture, no splotch or wear texture. |
| Paths and wear | `StreetDirtPath` and the roads are terrain defs with their own palette colour. There is no wear from traffic. | None. |
| Snow | `SnowOverlay`, procedural. | None needed. |
| Filth | `MapRenderer.BuildSmudgeMesh`: a flat seven-sided blot, turned and squashed per thing, in one of three colours (dirt, `Filth_Blood`, `Filth_AnimalFilth`). It has UVs but no texture. | None. |
| Rubble, ash, scorch, quake | The core has an earthquake incident (`IncidentWorker_Earthquake`) but no rubble, ash or scorch thing defs. Nothing on the map marks a quake, fire or fight afterwards. | None. |
| Zones and fields | **Not drawn on the map.** `BuildPanel` paints them through `MapCommands.MarkGrowingZone` etc. and lists them, but nothing renders the cells. The seam already carries them: `SettlementLevers.Zones` holds `ZoneView`s with `Kind`, `Label`, `Cells` and `PlantDefToGrow`. | None. |
| Designations | `DesignationOverlay`: a flat diamond floating over each mark (warm red for the player's, slate for the settlement's). | None. |

## 2. What was missing, and what this branch does about it

| Need | Status after this branch |
| --- | --- |
| Panel frame (9-slice) | **Made**: `Panel`, `PanelInset` |
| Button normal/hover/pressed/disabled | **Made**, primary (thatch) and secondary (plank): 8 sprites |
| Tabs | **Made**: `Tab_Active` (open at the bottom), `Tab_Inactive` |
| Scroll bars | **Made**: `ScrollTrack`, `ScrollThumb` |
| Tooltip frame | **Made**: `Tooltip` (dark, thatch rule) |
| Letter or notification card | **Made**: `LetterCard`, a 28 ref px icon well top left, and `LetterCard_Stripe` (white, tinted per kind) |
| Header bar, divider | **Made**: `HeaderBar`, `Divider` |
| Toggle | **Made**: `Toggle_On`, `Toggle_Off` |
| Resource and stock icons | **Made**: 44 in `Icons/Things`, named by `StockLine.DefName` (every item in `ThingDefs_Items` plus `Nutrition`) |
| Needs | **Made**: the 8 `NeedDef`s |
| Mood and break risk | **Made**: `Mood_Content/Neutral/Low`, `Break_Minor/Major/Extreme`, `MentalState` |
| Health and alerts | **Made**: `Health_Injured/Sick/Down/Dead`; all 10 `Alert_*` classes |
| Eras | **Made**: all 8 `EraDef`s |
| Speed controls | **Made**: `Pause`, `Speed1..3` |
| Letter kinds | **Made**: all 9 `LetterDef`s |
| Work types (20), research tabs, skills, designations, build categories | **Missing.** Next batch (see §6) |
| Per-terrain textures | **Not made, on purpose.** §3 keeps colour per terrain from the palette. The splotch term adds detail by class instead. |
| Splotches that break up the grid | **Made**: `Terrain/GroundSplotch.png`, sampled in `FidelityTerrain` (wired, off by default) |
| Paths and wear | **Missing.** A wear map needs traffic from the core, which the seam does not carry. |
| Decals: filth, blood, rubble, scorch, quake cracks | **Made**: `Terrain/Decals/{Filth_Dirt, Filth_Blood, Filth_AnimalFilth, Rubble, Scorch, Cracks}.png`, 2x2 variants each. Art only: drawing them needs `MapRenderer` (filth) and core defs (rubble, scorch, cracks). |
| Zone and field overlay | **Made**: `Terrain/Overlays/{Zone_Hatch, Zone_Edge, Field_Furrows}.png`. Art only; see §6 item 1. |

## 3. Style

The UI frames are in the settlement register (§3 of the brief): palette swatches only (plaster, timber_dark, plank,
thatch, daub, copper, roof_tile), 45 degree cut corners instead of rounding, hard 2 ref px trim, no gradients. Depth
comes from a flat lip or inset band in a darker step of the same swatch. Icons are flat palette fills, one or two
value steps per shape, and every icon has one 2.5 px timber_dark silhouette outline (1.25 px at 32 px). They were
checked at 32 px on plaster, thatch and plank; detail lines are at least 2.5 px so they survive the downscale. Ground
art is in the land register: value only, no outlines, and no hue of its own. The shader multiplies the palette
colour, so the terrain still reads as its swatch.

## 4. Wired versus art-only

| Piece | Status |
| --- | --- |
| `Assets/Editor/UiArtPostprocessor.cs` | **Wired.** Import settings by folder. `Art/UI` imports as uncompressed single sprites at the ppu (200) and 9-slice borders in `Assets/Art/UI/slices.json`, which the generator writes. `Art/Icons` imports as mipmapped sprites. `Art/Terrain` imports as `GroundSplotch` linear/repeat, decals clamped, overlays repeating. No `.meta` was edited by hand. After changing `slices.json`, reimport `Assets/Art/UI`. |
| `Assets/Scripts/UI/UiArt.cs` | **Wired.** `UiArt.Frame(name)`, `UiArt.Icon(folder, handle)`, `UiArt.TintTrim/TintFill`. A missing file returns null (cached), never an error. |
| `UiStyle.DecoratePanel` | **Wired, on.** Both images now use the white tint sprites (`Sliced`), so every existing panel and button gets cut corners and a bottom lip. `Image.color` is untouched, so every colour, recolouring, layout offset and test assumption holds. Without the art it is the old flat rectangle. Before and after are at the bottom of `frames_sheet.png`. |
| `FidelityTerrain.shader` + `Assets/Scripts/GroundSplotch.cs` | **Wired, off by default.** Two shader globals (`_SimGroundSplotch`, `_SimGroundSplotchStrength`) sit outside `UnityPerMaterial`, so `MapRenderer.cs` and its material are untouched. With the strength unset (0) the ground is exactly as before. Turn it on for a run with `-ground-splotch` (strength 1, as in the mock) or `-ground-splotch 0.6`. In the Editor, set `GroundSplotch.EditorStrength`. Cost: two bilinear reads and a dozen ALU per ground pixel. |
| Frames other than the tint pair, all icons, decals, overlays | **Art only**, loadable through `UiArt` / `Resources.Load` today. |
| `Assets/Tests/EditMode/UiArtTests.cs` | Frames import as 200 ppu sliced sprites. Every core `Alert` class, era, letter kind, need, speed control and the main stock items has an icon. `DecoratePanel` slices both images and keeps its colours. The splotch switch parses. The splotch texture tiles with mips. |

**Not seen in a live Editor or player.** Doug was using the PC, so there was no play mode and no screenshot. One
batch run (`-batchmode -nographics -runTests`, below-normal priority, fresh Library) compiled everything, imported
the art (it wrote the `.meta`s committed here) and ran `UiArtTests|FidelityTerrainTests|UiShellTests`: **52 of 52
pass**, including `The_fidelity_terrain_shader_resolves_by_name_and_compiles` with the splotch term in it. The full
EditMode suite was not run. A worktree at `H:/dev/_wt/` cannot resolve the core's relative package path
(`../../simWorld`), so for that run `Packages/manifest.json` pointed at `H:/dev/simWorld` and was restored afterwards. Before the
splotch default changes, or before the tint sprites are called done, someone should take before and after
captures at ViewSize 6/12/30/60 and a frame cost (`FrameCostProbe`, with and without `-ground-splotch`).

## 5. Integration note for the UI lane

- **Load by name.** Use `UiArt.Frame("Panel")` etc. Set `Image.type = Sliced`; the borders come with the sprite.
  Frames are 2x art at 200 ppu, so they draw at reference size and stay crisp at 1.5x. Don't change the Canvas
  `referencePixelsPerUnit` (100).
- **Full-colour frames vs tint pair.** `Frames/*` carry their own colours: set `Image.color = white`. The tint pair
  (`UiArt.TintTrim/TintFill`) is for code-coloured fills. A rebuilt panel should use `Frames/Panel` + `HeaderBar` +
  `Divider` and buttons via `Button.transition = SpriteSwap` with `Button_Normal/Hover/Pressed/Disabled` (not a
  `ColorBlock`).
- **Letter card.** Base `LetterCard`, plus a second `Image` of `LetterCard_Stripe` stretched over it, coloured per
  kind: ThreatBig/ThreatSmall `roof_tile`, NegativeEvent `copper`, NeutralEvent `daub`, PositiveEvent `leaf`, Death
  `timber_dark`, EraReached `thatch`, AcceptQuest `blueprint`, EndlessAgeOpened `tunic`. The kind icon is
  `UiArt.Icon(UiArt.Letters, letterDefName)`. The icon well's rect is the `Frames/LetterCard_Slot` entry in
  `slices.json`, packed as x, y, w, h in source pixels from the top left (so 9, 5, 28, 28 ref px). Text starts 41
  ref px from the left.
- **Icons by seam handle.** `Things/<StockLine.DefName>`, `Alerts/<AlertView.DefName>`, `Letters/<LetterDef>`,
  `Eras/<EraDef>`, `Needs/<NeedDef>`. `Mood/` is keyed by host-side states: map `MoodBand` (MentalBreakIntensity)
  None/Minor/Major/Extreme to `Mood_Content` or `Mood_Low` by level, then `Break_Minor/Major/Extreme`. A pawn in a
  mental state is `MentalState`; down/dead/injured/sick are `Health_*`. `Speed/` matches `TimeControls`. Ask with
  the handle and fall back to text on null, so new content degrades to today's look.
- **Sizes.** Icons are authored at 64. Show them at 32 (list rows, chips) or 24 at the smallest; below 24 they mush.
  On a dark fill (tooltip, header) they still read, because the outline is the darkest value and every fill is
  lighter.
- **Ink on frames.** Plaster panels take `UiStyle.Ink`. `Button_*` (thatch) take Ink; `ButtonSecondary_*` (plank)
  and `Tooltip`/`HeaderBar` take `UiStyle.Plaster`. These are the same pairings `UiStyle` already proves at WCAG AA.
- **Decal tints** (for whoever textures the filth smudge in `MapRenderer`): multiply `Decals/<Kind>.png` RGB by the
  batch colour. Suggested swatches: dirt `soil`, blood `berry` x0.75, animal `bark`, rubble `stone_wall`, scorch
  `iron`, cracks `soil` x0.6. Pick the 2x2 variant by thing id, like the models, never randomly. The smudge mesh's
  UVs are already 0..1, so the atlas UV is `uv * 0.5 + variant offset`.
- **Regenerating.** `uv run --with pillow --with numpy python tools/art2d/make_all.py` from the repo root (wrap it
  in `cmd /c start "" /belownormal /b /wait` while someone is on the PC). The scripts are the source of truth:
  change a shape in `icons.py`, not the PNG.

## 6. What is left, ranked

1. **Zone and field overlay on the map** (the playtest's "zones invisible"). Add a new `ZoneOverlay` component
   modelled on `DesignationOverlay`, installed after scene load, so it doesn't touch `MapRenderer.cs`. Read
   `SettlementLevers.Zones` every N frames and build one mesh per zone: a quad per cell with `Zone_Hatch` (stockpile)
   or `Field_Furrows` (growing), plus an edge strip of `Zone_Edge` on each side whose neighbour is outside the zone.
   Tint by kind: field `leaf_dry`, stockpile `blueprint`. Draw it just above the filth height.
2. **Letters shown as cards** (the playtest's "events never shown"). The UI lane rebuilds `LettersPanel` on
   `LetterCard` + stripe + kind icon, and the alert chips get their icon on the left.
3. **Look at it in the game.** Before/after captures and frame cost for the tint sprites and for `-ground-splotch`.
   Then choose the splotch default.
4. **Textured filth.** One `MapRenderer` change (its single writer): give the filth material `Decals/<Kind>.png` and
   pick an atlas variant per thing id.
5. **Icon batch 2.** The 20 work types (`WorkPrioritiesPanel` headers), research tabs and projects, skills, build
   categories, designations (replace the diamond with an icon per kind), and an order/edict set.
6. **Rubble, scorch and quake marks.** This needs the core to leave something behind (filth defs such as
   `Filth_RubbleRock` and `Filth_Ash`, or an earthquake damage record in the seam): file a request. The art is ready.
7. **Wear and paths.** A traffic or wear layer in the seam (request), then a wear term in `FidelityTerrain` (the `G`
   channel's damp patches are a usable mask in the meantime).
8. **Fonts.** `LegacyRuntime.ttf` is the weakest part of the look now. A display face for titles and headers is its
   own decision (TextMeshPro or not), like URP.
