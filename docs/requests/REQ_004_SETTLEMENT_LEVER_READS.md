# REQ 004: reads for the settlement-interior levers

**From:** host, lane `host-orders` (branch `host-orders`, cut from `6ac0bf1`)
**To:** core (`SimWorld.Map.View`)
**Status:** open
**Date:** 2026-11-20
**Core read against:** `189d302`

## Why

`MapCommands` carries nine standing-rule and order commands the player could not reach from the host:
`QueueBill`, `SetBillSuspended`, `SetStockpileFilter`, `UnmarkZone`, `SetHomeArea`, `SetSnowClearArea`,
`SetMedicalCare`, `OrderJob` (both overloads) and `CancelOrder`. The host now offers each of them, through
the command and nothing else, with the core's `Reason` shown verbatim.

But `MapViewSnapshot` carries none of the state those commands change, so every one of them is a
**write-only** control: the player can set a rule and cannot see what it is set to. AGENTS.md §9 asks that
every element answer a question the player is asking; the first question after "set this" is "what is it
set to now", and the seam cannot answer it. The host may not walk the `DefDatabase` or hold a live object,
so it cannot fill the gap itself, and it has not tried to.

Until these land the host shows each control with a one-line note that the state is not readable, and
lists come from fixed tables copied from content and checked against it by EditMode tests (the same
arrangement `BuildPanel.Buildables` already uses).

## Asks

Each is a read only. None needs a new mechanism.

1. **Bills on a bench.** For each Thing carrying `CompBillGiver`, its bills in `BillStack` order: recipe
   `defName`, `suspended`, repeat mode, and for `RepeatCount` the count left. Without it
   `SetBillSuspended(benchCell, billIndex, …)` is a blind control: the host offers Suspend/Resume for
   bill numbers 0..2 and lets the reply say what happened, because it cannot tell which bill is which, or
   that index 0 is often a bill a settlement initiative queued rather than the player's.
2. **A bench's recipes.** The `defName`s of `ThingDef.AllRecipes` for each bill-giving bench defName, so the
   host stops carrying a copy of `recipeUsers`. Ideally with whether each is researched yet, as information
   (not a refusal; `QueueBill` rightly never refuses for research).
3. **Zones.** Per cell, or as a list of zones with their cells: which zone (an id), its kind (stockpile or
   growing) and label. Today the player cannot see where a stockpile or field is, so `UnmarkZone` and
   `SetStockpileFilter` are aimed at ground the player has to remember painting.
4. **A stockpile's filter.** The allowed `ThingDef` defNames of each `Zone_Stockpile`. Also a list of the
   storable defNames the filter can name, so the host does not keep its own goods groups.
5. **Areas.** The home area and the snow-clear area as cell masks (a bit per cell, like the roof layer),
   so the player can see what they painted.
6. **Medical care.** The open map's `medicalCare` value, so the setting shows which option is in force.
7. **Whether a citizen is under orders.** `CitizenLine.ActivityLabel` and `CurrentJobDefName` already say
   what they are doing, and the orders panel shows the first. Missing: whether the current job is
   `playerForced`, and how many directed orders are queued. Without it "Cancel orders" is offered always
   and answers "no orders to cancel" in the core's words when there are none.
8. **Which jobs an order may name.** `OrderJob` takes any `JobDef` defName and the host has hand-picked six
   whose drivers take one target A (`Goto` a cell; `Mine` a rock; `CutPlant`, `Harvest` a plant; `Hunt`,
   `TendPatient` a pawn). A list of JobDefs
   meant to be ordered directly, with whether each takes a cell or a Thing, would replace that guess. The
   core's own doc on `MapCommands.Orders` already names the missing JobDef-to-WorkType link; this ask is
   the narrower, read-side half.
