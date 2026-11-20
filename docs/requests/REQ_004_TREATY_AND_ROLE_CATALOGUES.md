# REQ 004: Treaty and role catalogues on the god-view seam

**From:** host, civilization-levers lane (branch `host/2026-10-08-playable`)
**To:** core
**Status:** Landed in core 7e4d3dc; host consumes it (Diplomacy Sign treaty, Roles tab)
**Date:** 2026-11-20

The host now has Research, Trade, Diplomacy and Story screens in the register. Two commands the core already
supports still cannot be offered, because the seam gives the host no list of the defNames they take. The host
may not hold a `Def` or read `DefDatabase` (seam rule), so it cannot build the list itself.

## Asks

1. **A treaty catalogue for `GodCommands.SignTreaty(civId, treatyDefName)`.** `FactionRelationView.Treaties`
   lists only treaties already signed, so there is no way to offer a treaty that has not been. Wanted: a read,
   e.g. `GodViewSnapshot.TreatyOptions` or a `TreatyCatalogue.Treaties()` like `StorytellerCatalogue`, giving per
   treaty its `DefName`, `Label`, `Description`, `NonAggression`, `TradeAccess` and duration in days (0 for
   open-ended). Ideally per civilization as well: whether `SignTreaty` would refuse it with that civilization
   now and the core's reason (today the only refusal is "permanent enemy"), so the Diplomacy screen can show
   the reason instead of a button, as edicts do with `EdictOption.Reason`.
2. **A role catalogue for `GodCommands.ApplyRoleToSettlement(tile, roleDefName)` and
   `ApplyRoleToCivilization(roleDefName)`.** Wanted: each `RoleDef`'s `DefName`, `Label`, `Description` and the
   work types it emphasises (labels are enough), in a stable order.
3. **Which role is in force.** A role is a standing rule (`Pawn_WorkSettings.Role`), so a screen that applies
   one should be able to show which role each citizen, or most of a settlement, currently holds. A
   `RoleDefName` on `CitizenLine` or `WorkPriorityRow` would do.

## What the host does meanwhile

- The Diplomacy screen offers Declare war and Make peace only; no Sign treaty control exists. Signed treaties
  are listed as the seam reports them.
- No roles screen exists. `ApplyRoleToSettlement` and `ApplyRoleToCivilization` still have no caller in the
  host UI.
