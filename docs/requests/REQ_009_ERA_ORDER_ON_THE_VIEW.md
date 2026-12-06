# REQ 009: The era's place in the order, on the view

**From:** host, UI dusk lane (branch `host/ui-dusk`)
**To:** core
**Status:** Answered by core PR #163 (`6ec1b99`, `EraOutlook.CurrentEraOrder`); the host bands by it (`UiTheme.ForEra(int)`).
**Date:** 2026-12-06

The host now dresses its UI per era (B4 "era chrome", approved by Doug 2026-12-06): a stone-age theme up to and
including Agrarian, the "Dusk" theme for Bronze, Classical and Medieval, a slate-and-brass theme from Industrial on.
`EraOutlook` gives the current era's `CurrentEraDefName` and label, but not where that era stands in the sequence,
so `Assets/Scripts/UI/UiTheme.cs` (`UiTheme.ForEra`) names the core's eight defNames from
`Data/Core/Defs/EraDefs/Eras.xml` by hand. An era the core adds or renames falls back to Dusk until the host is
edited.

## Ask

1. **`EraOutlook.CurrentEraOrder`** (and `NextEraOrder`, or null at the last era): the `EraDef`'s index in the
   ordered era list the core already walks for progress, so the host can band themes by order ("before Bronze",
   "Industrial or later") instead of by name. Plain ints; no `Def` crosses the seam.

Nothing in the host blocks on this; it is a robustness ask.
