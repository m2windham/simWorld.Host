# REQ 006: The trade-trust refusal sentence on the caravan view

**From:** host, civilization-levers lane (branch `host/2026-10-08-playable`)
**To:** core
**Status:** Landed at core `b1fef17`; the Trade screen shows `TrustReason` verbatim since 2026-11-21
**Date:** 2026-11-20

The Trade screen hides Buy and Sell when `VisitingTraderView.TrustAllowsTrade` is false, as asked. The core's own
reason for that ("X will not trade with us: we are at war." / "... they are hostile (goodwill N).") is built inside
`GodCommands.ResolveTrade` and reaches the host only after a refused click. The view carries the tier and the
goodwill but not the sentence, so the host currently shows a line of its own made from those two facts:
"X will not buy or sell with us at Hostile; only a gift is accepted."

## Ask

1. `VisitingTraderView.TrustReason` (string): the exact refusal `BuyFromTrader` / `SellToTrader` would give on
   trust grounds right now, or "Ready to trade." when `TrustAllowsTrade` is true, read from the same check the
   commands use, as `FactionRelationView.TreatyReason` and `TreatyOfferView.Reason` are. The host will then show
   it verbatim in place of its own line.
