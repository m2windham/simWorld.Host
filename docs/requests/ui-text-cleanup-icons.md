# Icons for the text-cleanup pass

Asked 2026-12-12 by the text-cleanup lane. The rule the host now follows: where an icon exists for a word,
the panel shows the icon and the number, and the word moves to the tooltip. Where no icon exists the word
stays. Each glyph below would let one more word leave the screen. Nothing breaks without them.

Same format as `ui-dusk-icons.md`: white on transparent, 64 x 64, drawn for 18-22 px, tinted in code.

| Folder | Name | Replaces | Where |
| --- | --- | --- | --- |
| `Dusk/Needs/` | `Health` | the word "Health" in the status bar's figures | `SettlementStatusBar` (`StatIcons`, last row) |
| `Speed/` | `Play` | the word "Play" on the pause button while paused | `TimeControls` |
| `Dock/` or a new `Actions/` | `JumpTo`, `Dismiss` | "Jump to" and "Dismiss" on every letter card | `LettersPanel` |
| new `Chronicle/` | one per chronicle category (`ChronicleLine.Category`: "Birth", "Death", "Edict issued", an incident's defName) | the "Category:" prefix on each chronicle line, which moves to the hover | `ChroniclePanel` (the category is on the seam now) |
| new `Subjects/` | one per letter subject: disease (HediffDef), animal (PawnKindDef), raiding faction (FactionDef), research project | the letter kind's icon on a card about one of these | `LettersPanel` (`LetterView.SubjectDefName`) |
| `Letters/` or new `Actions/` | `Late` | the word "late" beside the date on news that reached you late | `LettersPanel.LateMark` |
| new `Weather/` | one per weather def | the weather word in the clock card | `SettlementStatusBar.WeatherText` |

**Delivered 2026-12-14 (UI round 2):** `Dusk/Needs/Health`, `Actions/JumpTo`, `Actions/Dismiss` and
`Actions/Close`, drawn by `tools/art2d/glyphs.py`. Play uses the existing `Speed/Speed1` triangle, so no
`Play` file was needed. Batch 3 added `ChronicleMarks/` (eight family marks beside the whole line; see
`ChronicleMarks.cs`) and put `Actions/Close` on the citizen card and panel. Still open: per-category `Chronicle/`
icons (which would also drop the word), `Subjects/`, `Late`, `Weather/`.

Batch 4 added `Actions/Info` (the help mark before a panel's one-line explanation, whole text on hover:
`UiHelpLine`, used by the work grid's key and the war-party note), `Actions/Expand` and `Actions/Collapse` (the
chevron on the edict list's era fold) and `Actions/Check` and `Actions/Pending` (the era goals' checklist marks,
in place of "Done: " and "Not yet: ").

Batch 5 added `Weather/<WeatherDef>` (one white glyph per weather: Clear, Fog, Rain, FoggyRain,
RainyThunderstorm, SnowGentle, SnowHard), drawn on the clock card in place of the weather's word; the hover keeps
the words. The trade screen's trust line lost its price note to the hover, and the build tool's drag hint is one
short sentence. A new weather in the core shows its word until its glyph is drawn.

A panel picks an icon up as soon as the file imports (`UiArt.Icon` returns null until then).
