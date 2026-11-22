# REQ 007: Dwelling plots, room temperature and roof kind in the map view

**From:** host, dwellings-as-rooms lane (branch `host/2026-10-08-playable`)
**To:** core
**Status:** Landed at core `97785c7` (integration `bc07a75`); the host consumes all four asks since 2026-11-22
**Date:** 2026-11-22

Core `0d77578` (`integration/2026-11`) made every `House_*` rung a `DwellingDef`: a plan of real walls, a door and
beds raised through blueprints and frames, then roofed by `AutoBuildRoofAreaSetter`. The host now draws those parts
through the ordinary per-thing renderers and puts a roof over every block of built roof it reads from
`MapViewSnapshot.Roofs` (`Assets/Scripts/RoofBlocks.cs`). What it cannot do is say which house a cell belongs to,
whose it is, or how warm it is: none of that crosses the seam. Before `0d77578` a click on a house showed its rung
("windbreak hut") because the house was one `ThingView`; now it shows a wall or a bed.

Meanwhile the inspector shows, under a built roof, "Under this roof: 6 x 6 cells, 3 beds, 1 door" (the block read
off the roof grid and the things in it), and for a citizen on the cell their `CitizenLine.HouseholdName`. Earthen
roofs are recognised by the defName `RoofEarth`, which ask 3 would replace.

## Asks

1. **Dwelling plots on `MapViewSnapshot`** (and on `MapViewDelta` when they change), one entry per
   `Dwelling` in `DwellingUtility.DwellingsOn(map)` order: the `DwellingDef` defName and label, the footprint
   (`OccupiedMin`, `OccupiedSize` as `ThingView` carries them), the `Rot4`, whether it `IsComplete`, beds
   standing / beds planned, and the household (`householdId` and the same name `CitizenLine.HouseholdName` gives,
   or null while vacant). The host would then title the inspector with the rung and household, and could draw a
   plot still going up as a plot rather than as loose walls.
2. **Room temperature per cell or per room**: the `RoomTracker` temperature of the room a cell is in (null for
   outdoors), and the outdoor temperature beside it, so the inspector can say "18 C inside, 34 C outside" on a
   house in a heat wave. That is the decision the shelter ladder is about, and the player has no way to read it.
3. **`RoofView.IsEarthen`** (`RoofDef.isEarthen`), beside `IsNatural` and `IsThickRoof`, so the host draws an
   earthen roof as a heap without naming `RoofEarth`.
4. **Flick state on `ThingView`** for anything with `CompFlickable` (the electric Cooler), and refuel level for
   `CompRefuelable` (campfire, passive cooler), so a switched-off cooler or a cold hearth can be drawn as such.
   Lower priority than 1 and 2.

## Consumed by the host (2026-11-22)

- **Ask 1**: the inspector, on any cell of a house's plot, titles it by rung (`DwellingView.Label`), then the
  household or "vacant", "Under construction" while `IsComplete` is false, and beds built of planned. It replaces
  the host's own "Under this roof" line there (kept for roofed blocks that are no house, such as the dormitory).
  `MapRenderer` uses the plot's facing to bank earth against a pit house's back and sides, leaving its door side
  open (`RoofBlocks.AddBerm`).
- **Ask 2**: a house shows "Air: 18 °C inside, 34 °C outside" from `IndoorTemperature` and `OutdoorTemperature`,
  or "open to the outdoors" when it is finished but not closed. Any other closed room shows its air from
  `MapViewSnapshot.TemperatureAt` on click. Nothing under the open sky.
- **Ask 3**: earthen roofs are drawn as a hip by `RoofView.IsEarthen`; the host no longer names `RoofEarth`.
- **Ask 4**: a thing with a switch shows "Switched: on/off" (`SwitchedOn`), one that burns fuel "Fuel: N%" or
  "out" (`FuelFraction`).
