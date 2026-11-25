# Graphics and model plan, 2026-11-24

A ranked plan for how simWorld should look, era by era, and what stands in the way. This is an
investigation only: nothing was built, run or rendered. Every claim below comes from reading code, defs,
the asset folders and screenshots that already existed. No Unity, Blender or player was launched.

Sources:
- Host: `H:/dev/_wt/host-ui` at `e9b2a56` (`host/playtest-ui`). The gap-fill models are already merged
  (`5de4171`, metas `509153a`), and `fidelity/main` has no commits that are not on this branch.
- Core: `H:/dev/_wt/core-integration` at `71143bd` (`integration/2026-11`, with era strength merged). The defs
  are under `src/SimWorld.Core/Data/Core/Defs`.
- Model repo: `H:/dev/_wt/model-gapfill` (`assets/gap-fill`, `37206d4`), including its
  `docs/asset-gap-audit-2026-11-23.md`.
- Screenshots: the playtest pages (`playtest-page/img`, `playtest2-page/img`), `scratchpad/playtest2/*.png`,
  `H:/dev/_builds/host-ui/{pt2c,pt3b,r4}_out` and `docs/baseline/*.png`.

Sizes: **S** is under a day, **M** is one to three days, **L** is a lane of its own. "Host", "Model" and "Core"
name the repository the work lives in. Per `CLAUDE.md` §1, a core change is always a request to the core team,
never a host edit.

---

## 0. The diagnosis in one paragraph

The playtest's complaint ("year 3 looks like day 6 plus three tents") is accurate, and it is mostly not a
missing-model problem. The renderer throws away almost everything the seam already tells it about era and
identity:

- `ThingView.StuffDefName` is ignored, so a steel wall draws as the log `Wall`.
- `DwellingView.DefName` and `DwellingView.Rung` (`House_Paleo` to `House_Exotic`) only decide where the berm
  goes. Every constructed roof in every era is the same thatch gable (`MapRenderer.cs:845-847`).
- `PawnView.ApparelDefNames`, `PrimaryEquipmentDefName`, `KindDefName` and `FactionDefName` are never drawn
  on a model. Every pawn is one of four blue-tunic `Human` meshes, and a raider looks like a colonist
  (`MapRenderer.cs:1501` keys pawn batches by model only; the faction key at `:1449` reaches only the
  capsule fallback).
- `GodViewSnapshot.HourOfDay` and `Conditions` (heat wave, cold snap, flashstorm) reach the UI but nothing
  in the world view. `TimeOfDay` is never driven: `_enableCycle` is off (`TimeOfDay.cs:22`) and no script
  references the class.
- Fire is `Ethereal`, and the renderer skips it outright (`MapRenderer.cs:1200`). A burning town shows
  nothing.

Meanwhile the content itself gives the later eras little to draw. After Bronze, the only new buildable
buildings are `Bloomery` (Classical), `TrapIED` (Medieval), six power and temperature machines (Industrial)
and an unbuildable `Turret_Mini`. Exotic adds nothing. So era identity has to come from three things:

1. Re-skinning what is already built, by stuff, by dwelling rung and by era.
2. Pawns' gear.
3. Light and props.

New building defs (a core request) come after those.

---

## 1. Era visual identity

### 1.1 What exists per era (defs against models)

These are ThingDefs whose own research or recipe prerequisite falls in each era. "Have" means a model in
`Assets/Resources/Models`. 437 FBX files are within budget (`tools/measure_triangles.py --all`, run today:
"Every model is within its budget").

| Era | Things the era adds (all modelled unless marked) | Model gaps (defs) |
| --- | --- | -: |
| No era (always) | Wall, Door, Bed, StorageHut, ResearchBench, TableTailor, WallEarth, Sculpture x3; Shirt, Pants, TribalRobe, Parka **(apparel, no model, not drawn on pawns)**, Beer **(no model)** | 5 |
| SticksAndStones | Campfire, FueledStove, TableButcher, Smithy, MeleeWeapon_Knife, MealSimple/Fine; House_Paleo, House_Meso | 0 |
| Agrarian | TrapSpike (no core blueprint, so it cannot be built), Bow_Short, Pemmican; **Apparel_HideArmor**, **Arrow_Short**; House_Neo | 2 |
| Bronze | TableStonecutter, PassiveCooler, SmeltingFurnace, stone walls x3, cut blocks, Copper, Bronze, MeleeWeapon_Spear; **Bow_Recurve**, **Arrow_Recurve**, **Apparel_SimpleHelmet**; House_Chalco | 3 |
| Classical | Bloomery, Iron; **Bow_Great**, **Arrow_Great**, **Apparel_ChainShirt**; House_Classical | 3 |
| Medieval | TrapIED (no blueprint), MeleeWeapon_LongSword, Steel; **Crossbow**, **Bolt_Crossbow**, **Gun_Musket**, **Bullet_Musket**, **Apparel_PlateArmor**; TrapIEDIncendiary (no model, no blueprint); House_Medieval | 5 (+1 unbuildable) |
| Industrial | PowerConduit, WoodFiredGenerator, Battery, Heater, Cooler, ElectricSmelter, Gun_Revolver, MedicineIndustrial; **Gun_BoltActionRifle**, **Bullet_BoltActionRifle**, **Bullet_Revolver**, **Apparel_FlakVest**, **Flake**, **SimpleProstheticLeg**; Turret_Mini (no model, no blueprint); House_Industrial | 6 (+1 unbuildable) |
| Information | Gun_AssaultRifle, MealLavish; **Bullet_AssaultRifle**; House_Information (steel walls) | 1 |
| Exotic | Nothing. Plasteel exists as an item and an ore. House_Exotic (steel walls) | 0, but no identity at all |

That is 25 defs without a model, plus 2 the core cannot build. More than half are projectiles (7) or apparel
(9), which only pay off once the host draws gear on pawns (§2). The building list is complete: the late eras
do not lack building models, they lack buildings.

### 1.2 Era identity plan

| # | Problem | Evidence | Change | Size | Repo |
| - | --- | --- | --- | :-: | --- |
| E1 | Every constructed roof is thatch in every era. This is the biggest surface on screen at ViewSize 30 to 60. | `MapRenderer.cs:845-863` (`RoofSwatches` holds only `RoofConstructed` mapped to `thatch`); `s2_year2_town_unchanged_besides_3_tents.jpg` (one yellow sheet and green mounds) | Pick the roof style by the plot's `DwellingView.DefName` and `Rung`: Paleo is hide or branch on a low pitch; Chalco and Classical are flat or low-hip `plaster` with a `roof_tile` edge; Medieval is a steep `roof_tile` or slate gable with a ridge cap; Industrial is a slate-grey (`iron`) gable with chimneys; Information is a low hip in `street_asphalt` with a light parapet; Exotic is a flat `plaster` deck with `glass` panels. Roofs not on a plot (a dormitory, a workshop) take the settlement's current era (`EraOutlook.ReachedEraDefName`). `RoofBlocks.BuildMesh` already makes gable, hip and slab shapes, so add per-style pitch, overhang and a ridge or chimney strip. Each style is one URP Lit material, so SetPass rises by at most one per style on screen. | M | Host |
| E2 | Wall stuff is ignored: a `Wall` made of Steel (House_Information and House_Exotic, ruins) draws as logs. Doors and beds likewise. | `ThingView.StuffDefName` is read only by `CellInspector.cs:602`; `Dwelling.cs:466-479` (core) chooses `wallStuff`; gap-fill audit, "Host-side notes" | Resolve models by (def, stuff) first: `Resources/Models/<Def>@<Stuff>_a..d.fbx`. Then fall back to a **palette-swap material** per stuff (a copy of `M_Palette` whose palette texture remaps `plank`/`timber_dark`/`wood_pale` to `ore_steel`/`iron`, `stone_wall`, and so on). Either path costs one extra material per stuff on screen. `check_defnames.py` needs to accept the `@<Stuff>` suffix. | M | Host (+ tool) |
| E3 | The town has no props: no fences, racks, pots, carts, lamps, banners or chimneys. Era changes leave the open ground between houses identical. | Every playtest town shot; there is no dressing path in `MapRenderer` | A host **dressing layer**: `Resources/Dressing/<Era>/<Prop>_a..d.fbx`, placed deterministically (by plot id, never a roll) on the free cells around each `DwellingView` plot's front and sides, and at hearths and workbenches. It is cosmetic and never blocks a click (`CellPicker` ignores it). It is a separate component like `ZoneOverlay`, so it does not touch `MapRenderer.cs`. Props per era are in the shopping list in §9. | M (host) + L (art) | Host + Model |
| E4 | There are no roads. Street terrains exist as defs (`StreetDirtPath`, `StreetDirtRoad`, `StreetStoneRoad`, `StreetAncientAsphalt`) but nothing in the core lays them: the only reference is `MapGenDefOf.cs:23-26`. | grep of core `src` | **Core request**: the settlement lays street terrain on its dwelling-front cells and the main paths, by era (dirt path, then dirt road from Agrarian, stone road from Classical, asphalt from Industrial). This is a sim change with path cost, so it is a real lever, not decoration. Until then, the host can draw a wear decal from a traffic heatmap of `PawnView` positions, cosmetic and rebuilt after a load. The `G` channel of `GroundSplotch` is a usable mask. | M (core) / S (host interim) | Core / Host |
| E5 | The light never changes, so the eras all share the same 14:00 golden afternoon. | `TimeOfDay.cs:127-160`; `GlobalVolumeProfile.asset` (one static WhiteBalance, ColorAdjustments, Tonemapping and Vignette) | Add an **era grade**: one small volume override per era, blended over two game days when the era turns. Warm and smoky for SticksAndStones to Bronze; neutral and clear for Classical and Medieval; slightly cool with low haze for Industrial; crisp and cool for Information; a faint teal for Exotic. There is no frame cost (the same volume components, new values). Keep it subtle: the two-register contrast in §3 must survive. | S | Host |
| E6 | The era banner card is the only sign an era turned. | `EraBanner.cs` | When the era turns, play a one-shot **era moment** in the world as well as the card: a slow camera ease to the settlement, the grade cross-fade from E5, and banners or pennants (E7) rising on the hearth or great building. | S (after E5, E7) | Host |
| E7 | There are no faction or settlement colours anywhere in the world. | `MapRenderer.cs:1449` (faction key, capsules only) | Give each settlement a **banner colour** taken from its faction (a stable hash into a short list of palette swatches), and use it for pennants on dwellings (dressing, E3), the tunic swap (P2) and raid entry markers. One palette-swap material per faction on screen. | S | Host |

---

## 2. New defNames from the era-strength lane

### 2.1 Which exist

| Group | Modelled | Missing |
| --- | --- | --- |
| Weapons | none | Bow_Recurve, Bow_Great, Crossbow, Gun_Musket, Gun_BoltActionRifle (5) |
| Armour | none | Apparel_HideArmor, Apparel_ChainShirt, Apparel_PlateArmor (3) |
| Projectiles | none | Arrow_Recurve, Arrow_Great, Bolt_Crossbow, Bullet_Musket, Bullet_BoltActionRifle (5); also the older Arrow_Short, Bullet_Revolver, Bullet_AssaultRifle |
| Raider kinds | n/a: these are `PawnKindDef`s and draw as the `Human` race | Raider_Spearman, Raider_Bowman, Raider_Legionary, Raider_Longbowman, Raider_ManAtArms, Raider_Crossbowman, Raider_Rifleman: no model needed, but **no way to tell them apart** today |
| Newly craftable | Bow_Short, Gun_Revolver, Gun_AssaultRifle, MeleeWeapon_Spear, MeleeWeapon_LongSword | Apparel_SimpleHelmet, Apparel_FlakVest (2) |

The defs come from `ThingDefs_Weapons/Weapons_{Bronze,Classical,Medieval,Industrial}.xml`,
`ThingDefs_Apparel/Apparel_Armour.xml` and `PawnKindDefs/PawnKinds_EraRaiders.xml`. The raider kinds pick gear
by tag (`BronzeMeleeWeapon`, `ClassicalArmor`, and so on).

### 2.2 How pawns show gear today: they don't

- A pawn is a **single static mesh** (`Human_a..d`, `recipes/human.py`; no armature, bones or sockets),
  drawn instanced at `TRS(pos, yaw 90 x Rot4, BodySize) x model` (`MapRenderer.cs:1498-1520`). Animals with
  art draw the same way, and anything without art draws as a capsule.
- The seam already carries `ApparelDefNames`, `PrimaryEquipmentDefName`, `KindDefName`, `Gender` and
  `LifeStageDefName` (`MapViewParts.cs:333-393`). The host reads them only for the inspector
  (`CellInspector.cs:575-595`). `r4_pt2_raidjump.png` shows a raider who is "Holding: Knife, Wearing: Pants,
  Tribal robe, Parka, Shirt" and looks exactly like the colonists beside him.
- The weapon models that exist are authored **lying on the ground** (along X,
  `recipes/meshlib/weapon.py`), for dropped loot.

### 2.3 Proposal: kitbashed attachments on the static body, no rig

The renderer is instanced static meshes, and it should stay that way: a skinned mesh per pawn would cost a
SkinnedMeshRenderer and a draw each, and break batching. So gear is drawn as **more instanced meshes that
share the body's matrix**:

| # | Change | Size | Repo |
| - | --- | :-: | --- |
| G1 | **Sockets in the body export.** `recipes/human.py` writes a small JSON per variant (`Human_a.sockets.json`) with `hand_r`, `hand_l`, `back`, `head` and `torso`, as local matrices. swm delivers it beside the FBX, and the host reads it once (as a TextAsset under `Resources/Models`). | S | Model + Host |
| G2 | **Weapon in hand.** For each pawn with `PrimaryEquipmentDefName`, add `bodyMatrix x socket(hand_r) x gripMatrix(def)` to a batch keyed by the weapon's model. It reuses the existing ground models (`_a` only, scaled 1.3 to 1.6 like the revolver and knife already are). A bow or crossbow is held across the body, a spear or rifle on the shoulder, and a melee weapon down at the side. The grip per weapon class is a small host table keyed by the def's weapon tags, or a `grip` field in the order; this needs no core change. | M | Host (+ Model for grip metadata) |
| G3 | **Outfit by palette swap.** The four human variants share one palette layout. Map the top apparel to a swatch remap of `tunic` (and `headgear`): TribalRobe uses `hide`; Parka uses `wattle`; HideArmor uses `hide`, darker; ChainShirt uses `ore_silver`; PlateArmor uses `ore_steel` with `timber_dark` trim; FlakVest uses `leaf_dry` drab. That makes one material per outfit class, perhaps six on screen, and covers every era's look at once. | S | Host (+ swatches in Model `palette.toml`) |
| G4 | **Shell meshes** for the silhouette changes that matter at ViewSize 12: helmet (`Apparel_SimpleHelmet`; a Medieval kettle or great-helm read for PlateArmor), pauldrons and a skirt for Plate/Chain, a vest block for Flak, and a hood or fur collar for Parka. These are separate instanced meshes on the `head` and `torso` sockets, each 80 to 200 triangles. | M | Model + Host |
| G5 | **Hostile read.** A hostile faction swaps `tunic` to the faction colour (E7), and raiders also get a thin dark-red ground ring (one instanced quad). The ring answers the question "which ones are attacking me?" at ViewSize 30, where the gear is three pixels. | S | Host |
| G6 | **Projectiles.** The chunk seam lists every non-pawn thing (`MapViewSnapshot.cs:441`), so a projectile in flight is a `ThingView` of category Projectile, drawn as the 0.35 fallback cube on its cell (`MapRenderer.cs:1333-1350`; not seen in a capture). It should be drawn as a short stretched streak (arrow, bolt or bullet tracer coloured by def), oriented from its last two positions, and never as a model. Arrow and bolt models (about 30 triangles) are worth it only if close-zoom combat is a focus. | S (streak) | Host |

The order G3, then G2, then G5 gives most of the readability for about two days of host work. Every raider
kind from Spearman to Rifleman then differs by outfit colour and the weapon on the shoulder.

---

## 3. Pawns and animals

| # | Problem | Evidence | Change | Size | Repo |
| - | --- | --- | --- | :-: | --- |
| P1 | Pawns vanish at play zooms. A 1.0-tall body is about 15 px at ViewSize 30 and about 8 px at 60, and they sit inside trees of similar colour. | `r4_vs12.png` (one pawn, small even at VS12); `s1_walls_no_people_visible.png`; `s2_year2...jpg` (people are specks) | **Zoom-scaled pawns** (×1.0 at VS ≤ 12 up to ×1.8 at VS 60; one multiply in `AddPawnModel`), plus a **far marker** above VS 20: an instanced billboard disc in the faction or state colour (colonist cream, hostile red, wild grey, downed orange, dead dark), drawn on top. The far marker is the same trick as the far LOD and works for animals too. | S | Host |
| P2 | Every colonist wears the same blue tunic. The four variants differ only in hair and accent (`recipes/human.py:8-14`). | `pt3b_pt2_corpse.png` | G3's outfit swap gives variety for free. Add a per-pawn hue shift of the tunic (by ThingId hash, within two or three palette swatches) for colonists with no apparel defs. | S | Host |
| P3 | No animation at all: pawns slide between cells (`From`/`To` lerp), face only 4 directions, and nothing idles. | `MapRenderer.cs:1390-1433`, `:1430` (yaw = 90 x Rot4) | **Step 1, procedural (S):** turn the yaw toward the motion vector (8 or 16 directions, eased); a walk bob and a ±4° roll while `Moving`, phase-shifted by ThingId; a small idle breathe and sway; and lean toward the target while working. All of it is matrix maths in `RebuildPawnBatches`, with no new assets. **Step 2 (L):** vertex-animation textures (VAT) baked in Blender, for walk, work (a swing), carry, attack and lie. FidelityLit samples them by an instance frame index, which keeps instancing (one texture per body family). Do this only after step 1 has been judged in play. | S / L | Host / Model + Host |
| P4 | Jobs do not read: a builder, a hauler and a hunter all look alike. | `PawnView` has no job field (`MapViewParts.cs:325-400`) | **Core request:** `PawnView.JobDefName` (or a coarse `ActivityKind`: build, haul, sow, cut, mine, cook, research, fight, rest, idle). The host then shows a tool in hand (hammer, basket, sickle, pick), a carried crate (`haul`) and the step-2 work cycle. An interim from what is already there: a pawn carrying a stack would need `CarriedThingDefName`, so add that to the same request. | S (core) + M (host) | Core + Host |
| P5 | Corpses and sleepers were hard to see. Corpses now lie at bed height (round 2), and the wall cutaway exists (round 3), but at VS ≥ 20 a lying body is a sliver. | `s3_verify_m_corpse_cell_nothing_visible.jpg`; `pt3b_pt2_corpse.png` | A far marker (P1) in "dead" and "downed" colours, plus a `Filth_Blood` decal under a fresh corpse (art exists in `Art/Terrain/Decals`; drawing it is §5 X5). Sleepers: a small "z" billboard only above VS 20, so as not to clutter the close view. | S | Host |
| P6 | Children are scaled adults. | `BodySize` includes the life stage | Leave as is (the head-heavy body already reads as a child when scaled). Revisit only with VAT. | – | – |
| P7 | There are only 3 animals (Husky, Muffalo, Chicken), all static. Every manhunter pack is these three. | `Races_Animal.xml` | P3 step 1 applies (bob, plus a head dip when grazing). New species are a core content question, not a graphics one. | S | Host |

---

## 4. World presentation

| # | Problem | Evidence | Change | Size | Repo |
| - | --- | --- | --- | :-: | --- |
| W1 | **The map edge is a void.** The camera allows `EdgeMargin = 8` past the edge (`IsoCamera.cs:70`) and zooms to ViewSize 260 (`:49`). A 200-cell map's diamond fits the 16:9 screen at about ViewSize 80, so beyond that, or near a corner, most of the frame is empty. The empty area shows the default procedural skybox from above (`GodView.unity:29`, `m_ClearFlags: 1`), a flat grey-brown. | `s3_camera_south_corner_mostly_void.jpg`; `r4_pt2_raidjump.png` (raid entry at (0,45), half the frame void); playtest-page `s3_bug_camera_pans_off_map.jpg` | **(a) S:** cap max ViewSize at "map fits" (computed from map size and aspect, about 85 for 200 cells), and clamp the pivot by the **view footprint**, not the pivot point, so at most a corner wedge of void shows. **(b) S:** a solid camera background in a dark earth tone that matches the vignette, instead of the skybox horizon. **(c) M:** a **diorama base**: a skirt mesh around the map edge (an earth and rock cross-section in the land register, its top following the edge cells' terrain class), the way a tabletop model reads. **(d) M, optional:** a 24 to 32-cell "beyond" ring of non-interactive ground continuing the edge colours, with far-LOD poplars scattered on it, fading into a haze colour. Pick (c) or (d), not both. (c) is cheaper and more on-style (diorama framing, §3). | S+S+M | Host (IsoCamera is lane 7's file) |
| W2 | There is no day and night, although the core sends `HourOfDay`. | `TimeOfDay.cs:22` (`_enableCycle` off); no script calls `SetTime` | Drive `TimeOfDay.Hour` from `GodViewSnapshot.HourOfDay`, **compressed**: a long readable day (hours 6 to 20 within 85% of noon light), short warm dusk and dawn, and a night that is blue-dark but never below about 45% exposure, so the brief's "soft daylight" mood holds for most of the time. At night, emissive windows (a palette `glow` swatch on house models) and a campfire glow decal from Campfire, FueledStove and lamps. This needs **Doug's call**, because §3 fixes the hour-14 mood; offer it behind a setting, default on. Cost: no extra lights, emissive only. | M | Host |
| W3 | No weather is drawn. The core has Rain, FoggyRain, RainyThunderstorm, SnowGentle, SnowHard and Fog (`Weathers_Core.xml`), but the map seam deliberately carries no weather (`ConditionLine.cs` header). Only the ground snow overlay exists. | `SnowOverlay.cs`; no `ParticleSystem` anywhere in `Assets/Scripts` | **Core request:** `MapViewSnapshot`/`MapViewDelta` carry `WeatherDefName` (settlement-scale, so it belongs on the map door, as the weather lane argued). Host: one camera-attached instanced streak field for rain and flakes for snow (about 2k quads, procedural in a shader, without particle systems), a cool and desaturating volume weight for rain and fog, lightning flashes for a thunderstorm (ambient pulse plus one directional pulse), and wet darkening of the ground through a `FidelityTerrain` global. | S (core) + M (host) | Core + Host |
| W4 | No seasons beyond snow: the poplars are always spring green, and the crops do not yellow. | `Plants_Trees.xml` has one tree def; foliage colour is fixed in the model | **Core request** (small): `Season` or day-of-year on the map seam (only `OutdoorTemperature` and the date label exist now). Host: a season tint on foliage. `FidelitySway` already owns plant materials, so add a `_SeasonTint` global that lerps leaf swatches toward `leaf_dry`, `copper` and `berry` in autumn and thins toward bare in winter. Grass `terrain_soil` drifts with the same global in `FidelityTerrain`. | S + S | Core + Host |
| W5 | There is one tree species on all 11 land biomes, and one wild plant. Desert and tundra settlements will look like temperate forest. | `Plants_Trees.xml`, `Plants_Wild.xml`; `BiomeDefs` | This is content first (a core request for trees per biome: pine and birch for boreal, palm for tropical, scrub and cactus for arid), then Model work: the SDF poplar recipe (`recipes/sdf/poplar.py`) generalises to a crown-shape parameter. Out of scope for era identity, but it dominates the whole frame. | L | Core + Model |
| W6 | Water is a flat glint layer (`WaterGlint.shader`), with no flow on rivers or foam at the banks. | `MapRenderer.cs:760-790` | A flow direction from the moving-water terrain defs (`WaterMovingShallow` and `WaterMovingChestDeep` are distinct) scrolls the glint noise along the river. The direction comes from the river's cell neighbours, computed once per terrain version. | S | Host |
| W7 | The black-patch class: roof overlays darkening open ground. Fixed in round 3 (`MapRenderer.cs:804-806`, thick rock roof at 0.22 and 0.6 alpha). Still open: the overlay is point-filtered with a hard edge at cliff bases (NOW.md "Known: the dark roof overlay at cliff bases is still a hard, point-filtered edge"), and it covers pawns and things under a mountain roof uniformly. | `round3_mountain_shade.png`; `s3_whole_map_black_square_middle.jpg` | Fold the natural-roof shade into `FidelityTerrain` as an occlusion term (the shader already blurs the occlusion map), and stop drawing it as an alpha quad. That gives a soft edge, no overdraw, and things on the cell are not darkened twice. Remove the `RoofOverlayHeight` quad for natural roofs. | S | Host |
| W8 | Rock reads as pale cream crumple: large `*Mass` fields dominate the frame and look like snow or cauliflower at VS 30 to 60. | `s2_year2...jpg`; `2026-11-22_dwellings_meso_vs30.png` | Darken and warm the rock-mass top (the `sandstone` and `limestone` swatches at mass interiors drop about 15% value), and add a top-face grass tuft or moss mottle in vertex colour. This is a palette and recipe change, measured as before and after at VS 30 and 60. | S | Model |

---

## 5. Event visuals

| # | Event | Drawn now | Should be | Size | Repo |
| - | --- | --- | --- | :-: | --- |
| X1 | **Fire** | **Nothing.** `Fire` is `ThingCategory.Ethereal`, skipped at `MapRenderer.cs:1200`. | An instanced flame billboard per Fire thing (an animated flipbook in one atlas, unlit additive), a smoke column (soft alpha quads rising, two per fire, culled above VS 60), a warm point-glow decal on the ground, and a char tint on the burning building's instance (darken via a per-instance colour, which needs the instance-colour path in X6). This is the most important event to see. | M | Host |
| X2 | **Raid** | Raiders look like colonists. There is a pulsing diamond (`EventMarkers`) for 45 s. | Hostile outfit and colour plus weapons (G2, G3, G5); a war banner at the entry cell for the raid's duration; tracers (G6); blood decals (X5). | (in G) | Host |
| X3 | **Heat wave / cold snap / drought** | Text only (`Conditions` reaches the alert strip). | Grade weights from `GodViewSnapshot.Conditions`: heat wave is a warm, high-exposure, slightly desaturated grade with a faint heat-shimmer distortion near the ground at VS ≤ 20 (an optional URP pass); drought pushes the vegetated terrain toward `leaf_dry` (the same global as W4); cold snap is a cool grade with frost on the ground (the snow overlay at low opacity). | S | Host |
| X4 | **Flashstorm** | Text only. | Lightning flashes (W3's flash), with fire (X1) where it strikes. | S | Host |
| X5 | **Aftermath decals: blood, rubble, scorch, cracks** | Filth is an untextured seven-sided blot in three colours (`MapRenderer.cs:1094-1115`). There is nothing for rubble, scorch or quake. The art exists: `Art/Terrain/Decals/{Filth_Dirt, Filth_Blood, Filth_AnimalFilth, Rubble, Scorch, Cracks}.png`, 2x2 variants. | Texture the filth smudge (2D audit §6 item 4; the UV maths is in that doc's §5). **Core request:** leave something behind: `Filth_Ash` where a fire burned out, `Filth_RubbleRock` where a structure collapsed, and a cracks filth in a quake's cells (or an earthquake damage record). The host then draws them through the same filth path with no other change. | S (host) + S (core) | Host + Core |
| X6 | **Damage on buildings** | `ThingView.HealthFraction` is unused for things. | A per-instance tint (darker, and a little desaturated) below 50% health, and a crack or soot overlay below 25%. This needs a per-instance colour on the thing batches (a `MaterialPropertyBlock` array or an instanced `_BaseColor` in FidelityLit). The same path serves X1's char and E2's palette tint, if it is preferred to material copies. | M | Host |
| X7 | **Earthquake** | `EventMarkers` tiles where structures fell; `CollapsedRocks` is modelled. | A camera shake on the open settlement while the quake fires (0.6 s, damped, skipped if the player has reduced motion), a dust puff per fallen cell (the smoke quads from X1), and cracks decals (X5). | S | Host |
| X8 | **Plague / flu** | Nothing on the map. `PawnView` has `HealthFraction`, but no disease. | A sick icon billboard over the pawn above VS 12, from the Citizens view (the host already knows who is sick for the roster); a pale tint on the body. | S | Host |

---

## 6. Rendering performance and technique

Current state:
- **Pipeline** (`Assets/Settings/UniversalRP.asset`, `UniversalRenderer.asset`): Forward; SRP Batcher on;
  dynamic batching off; GPU Resident Drawer off; HDR on; **MSAA off**; render scale 1; main-light shadow map
  4096, **one cascade, distance 700**, soft shadows at high quality. Renderer features are SSAO (intensity
  3, radius 0.4) and TiltShift. The volume has Vignette, WhiteBalance, ColorAdjustments and Tonemapping. Fog
  is off.
- **Drawing:** `Graphics.RenderMesh` instanced batches of 1023 per key. Chunks are 32 cells, frustum-culled
  and merged per key. Far LODs above ViewSize 20 exist only for `Plant_TreePoplar` and `WallEarth`.
- **Cost:** GPU-bound. The Release player at ViewSize 60 runs about 3.8 to 4.8 ms GPU (NOW.md tables) against
  16.7 ms. `r4` at VS 12: 202 draw calls, 36 SetPass, 3.27M triangles, 0.66 ms CPU main
  (`r4_out/r4_frame_cost.md`). **There is roughly 10 ms of GPU headroom.** Everything in this plan fits if
  each item is measured.
- **Budgets:** the chunk disaster is gone (`ChunkGranite` was 708k triangles and is now about 345). The
  heaviest models are now `StorageHut` (about 2,470), `Human` (about 1,200), `Plant_TreePoplar` (about
  1,160) and `Door` (1,118). Poplars at thousands of instances are the bulk of the triangles.

| # | Problem | Evidence | Change | Size | Repo |
| - | --- | --- | --- | :-: | --- |
| R1 | The known failing EditMode test `FidelityLit_compiles_and_carries_URP_Lits_passes` is "accepted" in every batchmode run, which trains everyone to ignore red. | `FidelityImportTests.cs:156-170`; NOW.md:182, :223, :294 | Likely cause (a **guess**, not verified): under `-nographics` the null device makes `shader.isSupported` false or yields compile messages. Split the test. (1) A text-level test that always runs: parse the `.shader` for `LightMode` tags and the absence of `UsePass`. (2) A device test guarded by `Assume.That(SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)`, which is inconclusive headless and real in the live Editor. Confirm the cause by reading the batchmode log before changing it. | S | Host |
| R2 | Shadows are blurry up close: one cascade spread over 700 units (NOW.md shadow table: "still blurred"). | `UniversalRP.asset` | Set `shadowDistance` from the camera each frame: about camera distance plus 2.5 x ViewSize, clamped to [60, 700]. Under an orthographic camera that keeps texel density roughly constant across zooms. It is one line in `IsoCamera` or a tiny new component, with no cascade change. Measure before and after at VS 6 and 60. | S | Host |
| R3 | Far LODs cover 2 of about 160 families. At VS 30 to 60, `Human`, `StorageHut`, `Door`, `Bed`, `Wall*` and the rock masses draw at full detail. | `Resources/ModelsFar` (8 files) | Add far LODs to swm as a **default output**: a pymeshlab decimation to about 25% for every `building`, `wall`, `furniture` and `pawn` family, exported with the same child transform (the CLAUDE.md §0 rule). Order: rock masses, Wall*, Human, StorageHut, Bed, Door. Expect the triangle count at VS 60 to roughly halve. Measure GPU. | M | Model |
| R4 | No anti-aliasing: hard roof and wall silhouettes shimmer as the camera pans, and the settlement register's dark trim is exactly the edge that aliases. | `m_MSAA: 1` | Try MSAA 4x against SMAA (camera AA) in a Release player. MSAA with SSAO and depth priming has a cost that must be measured; SMAA is about 0.3 ms at 1080p. Pick on GPU ms and stills. | S | Host |
| R5 | Every new material is a forward pass plus a shadow pass, so palette swaps (E2, G3, E7) multiply SetPass. | NOW.md: SetPass 16 to 33 with FidelityLit materials | Prefer one material per family with a **palette-row index per instance** (an instanced float into `M_Palette`/FidelityLit that offsets the palette V coordinate to a remapped row of the palette texture). One material then serves every stuff, faction and outfit swap. Build it once, before E2 and G3 fan out. | M | Host (+ Model palette rows) |
| R6 | Instance lists are rebuilt from dictionaries every frame for pawns (`RebuildPawnBatches`). That is fine at 30 pawns, but G2 and G4 add three to five attachment instances per pawn. | `MapRenderer.cs:1452-1490` | Keep it allocation-free (reuse the lists, which it already does), and add attachments in the same pass. Re-measure CPU main with 100 pawns in a raid. | S | Host |
| R7 | The GPU Resident Drawer is off. | `m_GPUResidentDrawerMode: 0` | Leave it off: it serves MeshRenderers, and the renderer issues `RenderMesh` directly. Noted so nobody spends a day on it. | – | – |

---

## 7. Pipeline improvements in swm

| # | Problem | Evidence | Change | Size | Repo |
| - | --- | --- | --- | :-: | --- |
| M1 | Builds are serial: one Blender process per defName, run in a list comprehension (`swm/run.py`: `results = [fn(n) for n in names]`). A 166-order `--all` pays Blender start-up 166 times. | `swm/run.py:129-134` | (a) `--jobs N`: a process pool across orders, with N defaulting to cores/2 and, when someone is at the PC, a `/belownormal` wrapper as the 2D tools already use. (b) One Blender session per batch: `blender_build.py` takes a list of orders and resets the scene between them. Together these should give an order-of-magnitude faster `--all`. | S + M | Model |
| M2 | Families with stages (`X`, `Blueprint_X`, `Frame_X`) are three hand-written TOMLs each, and 166 orders are mostly boilerplate. | `orders/` (166 files) | **Order templates:** one `orders/families/<archetype>.toml` table generates `X` + `Blueprint_X` + `Frame_X` (+ far) per row; the weapon list is one table of `{defName, weapon, scale}`. The 25 gaps in §1.1 then take about 25 table rows, not 75 files. | M | Model |
| M3 | There is no metadata channel to the host other than the FBX. Sockets (G1), grips (G2) and the per-variant model top for rest heights all need one. | `recipes/human.py`; `MapRenderer.ModelTopFor` measures meshes at runtime | `out/<Def>/<Def>_x.meta.json` (sockets, grip, pivot notes, measured bounds), delivered beside the FBX and read by the host as a TextAsset. `check_defnames.py` and `measure_triangles.py` ignore `.json`. | S | Model + Host |
| M4 | Palette consistency: swaps (E2, G3, E7) need remapped palette rows that stay in step with `palette.toml`. | `palette/palette.toml`, `palette.json`, `host.json` | `tools/build_palette.py` emits named **remap rows** (stuff rows, outfit rows, season rows) into `Palette.png` below the base row, plus their names in `palette.json`. Then the host's palette-row index (R5) is a lookup by name. | S | Model |
| M5 | Scale and pivot are checked by eye. The contract (1 unit per cell, base at z=0, centred, front at +Y) is in prose only. | Model `CLAUDE.md` "Host contract" | Add a `swm check` gate in `blender_build.py`: bounds within the footprint ±5%, min z = 0 ±0.002, front check (the order's `front` face normal), and a variant-height spread under 15% for buildings. It fails a build like a sourced budget does. | S | Model |
| M6 | Visual review needs Blender renders (`swm snapshot --game`), which is the thing that cannot run while Doug is at the PC. | swm CLI | Make `snapshot` headless and low priority by default (Workbench, below-normal priority, no window). Batch every changed family into one contact sheet per delivery. | S | Model |
| M7 | Budgets drift between `swm/budgets.py` and the Host's `measure_triangles.py` (building and pawn are counted at the Host's 1,200 default; `budgets.py` header). | `swm/budgets.py` | Read the Host tool's `BUDGETS` as the single source (import it, or generate `budgets.py` from it), and add `building`, `wall`, `furniture` and `pawn` prefixes there. | S | Model + Host tool |

---

## 8. Top 10, in recommended order

The order is by impact on the playtest's complaints per unit of work, and by dependency.

| Rank | Item | Why first | Size | Repo |
| -: | --- | --- | :-: | --- |
| 1 | **Era roofs by dwelling rung** (E1) | It is the largest surface on screen and the seam already says which rung. This directly answers "year 3 looks like day 6". | M | Host |
| 2 | **Gear on pawns: outfit swap, weapon in hand, hostile read** (G3, G2, G5, with G1 sockets) | Raiders become legible, each era's armour shows, and it makes the era-strength lane visible. | M (about 3 days) | Host + Model |
| 3 | **Fire, drawn at all** (X1) | Today a fire is invisible. It is the cheapest fix with the highest stakes. | M | Host |
| 4 | **Map edge: cap the zoom, clamp by footprint, solid background** (W1 a+b) | Removes the "70% void" in an afternoon. The diorama skirt (W1c) follows. | S | Host |
| 5 | **Pawn readability: zoom scale and far markers, including dead and downed** (P1, P5) | Corpses, sleepers and raiders become visible at VS 30 to 60. | S | Host |
| 6 | **Palette-row index per instance** (R5 + M4) | The enabler for stuff walls, faction colours and outfits without the SetPass blow-up. Do it before 7. | M | Host + Model |
| 7 | **Stuff-aware walls, doors and beds** (E2) | Medieval stone and Industrial or Information steel towns finally differ from log camps. | M | Host |
| 8 | **Day and night from HourOfDay, plus an era grade** (W2, E5) | The world moves and each era gets its own light. W2 needs Doug's call on the §3 "fixed daylight" rule. | M | Host |
| 9 | **Procedural pawn motion** (P3 step 1) | The town stops looking frozen. Matrix maths only. | S | Host |
| 10 | **Gap models for the era-strength lane** (§2.1: 5 weapons, 5 projectiles' streak colours, 3 armours as shells, helmet, flak vest), built with **swm batch and templates** (M1, M2) | Fills every def gap that §2's drawing makes visible. M1 and M2 make it, and every later batch, cheap. | M | Model |

Next after the ten:
- Core requests (E4 streets, W3 weather, W4 season, P4 job, X5 ash/rubble/cracks). File them now, because they
  have lead time.
- The dressing layer (E3).
- Far LODs by default (R3).
- The diorama skirt (W1c).
- Aftermath decals (X5) and condition grades (X3).
- Fixing the R1 test.

### Three cheapest high-impact wins

1. **Map edge (W1 a+b):** clamp the pivot by the view footprint, cap max ViewSize at "map fits", and set a
   solid dark-earth background. This changes a few lines in `IsoCamera` and the camera, and it removes the
   void complaint.
2. **Pawn zoom scale and far markers (P1/P5):** one multiply plus one instanced billboard batch. Corpses,
   sleepers and raiders become findable at every zoom.
3. **Outfit palette swap and hostile tint (G3/G5):** a handful of materials keyed by top apparel and faction,
   using swatches the palette already has. Raiders stop looking like colonists, and the armour ladder shows
   from Agrarian to Industrial.

---

## 9. Per-era model shopping list

**Def gaps** are core defs with no model; they must be named exactly as the defName. **Dressing** is host-only
props under the proposed `Resources/Dressing/<Era>/` folder (E3). These are not core defs, so
`check_defnames.py` must skip that folder. **Roof and stuff** are host-side materials or meshes (E1, E2).

| Era | Def gaps (count) | Roof / stuff (host) | Dressing props (Model, 4 variants each) |
| --- | --- | --- | --- |
| No era | Apparel_Shirt, Apparel_Pants, Apparel_TribalRobe, Apparel_Parka as outfit swaps or shells, Beer (5) | – | – |
| SticksAndStones | none (0) | hide and branch roof (Paleo); sod hump (exists) | drying rack, hide stretcher, log seat ring at the campfire, stone circle, woodpile, bone and skull totem |
| Agrarian | Apparel_HideArmor (outfit swap + fur-collar shell), Arrow_Short (streak) (2) | turf longhouse roof (exists) with ridge poles | wattle fence run, granary jar cluster, hay stook, plough, well (rope and stone ring) |
| Bronze | Bow_Recurve, Apparel_SimpleHelmet (shell), Arrow_Recurve (streak) (3) | mud-brick or plaster walls (Wall@Wood swap to `daub`/`plaster`); flat roof with `roof_tile` lip | amphorae, loom frame, kiln stack, reed-mat awning, copper-age standard (banner) |
| Classical | Bow_Great, Apparel_ChainShirt (outfit swap + shell), Arrow_Great (streak) (3) | courtyard house: low-hip `roof_tile` with white plaster | column-and-lintel gateway (dressing for the court entry), fountain basin, statue plinth (reuse Sculpture), market awning, paved court tiles (decal) |
| Medieval | Crossbow, Gun_Musket, Apparel_PlateArmor (outfit swap + helm and pauldron shells), Bolt_Crossbow, Bullet_Musket (streaks) (5) (+ TrapIEDIncendiary, unbuildable) | steep slate or tile gable with chimney; WallGranite, WallLimestone and WallSandstone exist | heraldic banner pole, cart, barrel stack, market stall, well with roof, lantern post |
| Industrial | Gun_BoltActionRifle, Apparel_FlakVest (outfit swap + vest shell), SimpleProstheticLeg, Flake, Bullet_BoltActionRifle, Bullet_Revolver (streaks) (6) (+ Turret_Mini, no blueprint) | slate gable with brick-red chimneys; Wall@Steel (new `Wall@Steel_a..d`: riveted panels) | gas or electric lamp post, crates on pallets, telegraph pole (reads with PowerConduit), smoke stack plume (X1 smoke), water tower |
| Information | Bullet_AssaultRifle (streak) (1) | low hip roof with a parapet; steel walls with glass bands (`Wall@Steel` plus a `glass` row) | street light, satellite dish, solar panel on the roof (roof dressing), parked car block, bus shelter |
| Exotic | none to model (0): **no Exotic content exists**. File a core request for one or two Exotic buildings (a power core, a fabricator) so the final era has something of its own. | flat `plaster` deck with a `glass` canopy; plasteel walls (`Wall@Plasteel`) | hover-light pylon, planter pod, holo-banner (emissive), arcology spire (a large multi-cell dressing at the town centre) |

Gap counts by era, as def gaps that need a model or a drawing path: no era 5, SticksAndStones 0, Agrarian 2,
Bronze 3, Classical 3, Medieval 5 (+1), Industrial 6 (+1), Information 1, Exotic 0. That is **25**, plus 2
the core cannot build. Of the 25, 7 are projectiles best drawn as host streaks rather than models, and 9 are
apparel best drawn as outfit swaps plus four shell meshes (helmet, chain and plate pauldrons, flak vest, fur
collar). The **Model** work for the era-strength lane is therefore 5 held weapons (built as ground models
first, so they also serve as loot) and about 5 shells, plus Beer, Flake and the prosthetic as low-priority
items. The bigger Model job is the dressing set: about 40 props across the eras.

---

## 10. Core requests to file (lead time)

1. **Streets by era** (E4): the settlement lays `Street*` terrain. The defs exist and nothing lays them.
2. **Weather on the map seam** (W3): `WeatherDefName` on `MapViewSnapshot` and `MapViewDelta`.
3. **Season** (W4): season or day-of-year on the map seam.
4. **Pawn activity** (P4): `JobDefName` or an `ActivityKind`, plus `CarriedThingDefName`, on `PawnView`.
5. **Aftermath filth** (X5): `Filth_Ash`, `Filth_RubbleRock` and a cracks filth, or a quake damage record.
6. **Buildability** (§1.1): `Blueprint_`/`Frame_` for TrapSpike, TrapIED, TrapIEDIncendiary and Turret_Mini,
   or retire their models.
7. **Exotic content** (§9): at least one Exotic-era building.
8. **Trees and plants per biome** (W5).
