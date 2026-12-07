# REQ 010: Which way an era path's effect cuts, and the labels of the paths taken

**From:** host, UI dusk lane (branch `host/ui-dusk`)
**To:** core
**Status:** Done in core PR #172 (`c45ae5d`); wired in the host 2026-12-07
**Date:** 2026-12-06

The host's era path page (`Assets/Scripts/UI/EraPathPage.cs`, on core `b86cfa4`, PR #165) shows one card per
`EraPathOption`, with the core's `Effects` lines under "What it changes". The design wants them as the card's gains
and costs, in the good and bad inks. The host shows them in plain ink instead, because the seam does not say which
way a line cuts. "One more edict can stand at once" is a gain and "Research costs 10% more" is a cost, but a stat line
such as "Pain shock threshold +10%" depends on the stat. Working that out in the host would be a second description
of the mechanism that could drift from the core's, which CLAUDE.md §2 rules out.

There is a smaller gap too. `EraOutlook.PathsTaken` gives the defNames of past paths, but a past era's options are
not on the view, so the host has no label for them. The planned path history ("Tillage, then the palace, then
letters") on the badge tooltip or the chronicle needs one.

## Ask

1. **The side of each effect.** For example, `EraPathOption.EffectSides`, parallel to `Effects`, with +1 for a gain,
   -1 for a cost and 0 for neutral. Or `Effects` as a small record of `(string Line, int Side)`. The core already
   knows the sign of each factor and the direction of each stat, as `EdictOption` does. The same field on
   `EdictOption.Effects` would let the edicts drawer colour its lines too.
2. **Labels for the paths taken.** For example, `EraOutlook.PathsTakenLabels`, parallel to `PathsTaken`.

## What the host does until then

The effect lines are shown verbatim in plain ink. The badge shows only the current path
(`EraPathView.CurrentPathLabel`). There is no path history yet. Nothing blocks on this.
