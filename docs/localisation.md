# Localisation

SimWorld launches in English only (decided 2026-12-27). Every word the host
draws goes through one string table, so other languages can follow without a
code change. Planned, in this order of likely demand on Steam:

| Code | Language |
| --- | --- |
| `de` | German |
| `fr` | French |
| `es` | Spanish |
| `pt-BR` | Brazilian Portuguese |
| `zh-Hans` | Simplified Chinese |

None of the five ships yet. This page says how one is added, and what a
translation does and does not reach today.

## How the table works

- `Assets/Scripts/UI/Strings.En.cs` holds English: one `["key"] = "text"` line
  per string, grouped by screen (`title.*`, `menu.*`, `settings.*`,
  `display.*`, `status.*`, `dock.*`, `letters.*`, `recap.*` and so on).
- Code asks for text by key: `Strings.Get("menu.save")`, or with slots
  `Strings.Format("leave.savesOver", slot, when)`.
- Slots are numbered, `{0}`, `{1}`. A translation may put them in any order
  and may repeat one (`time.speedTip` uses `{0}` twice).
- Counts use two lines, `<key>.one` and `<key>.many` (`build.count.cell.one =
  {0} cell`), through `Strings.Count(key, n)`. A language with more plural
  forms says what it can in the `.many` line.
- Some screens keep an English *handle* for a line and show it through the
  table: the cell inspector's line labels (`insp.label.<Label>`), the citizen
  sheet's row labels (`cit.label.<Label>`), the build panel's goods groups
  (`build.goods.<Group>`) and the mark legend (`legend.<Mark>`). The handle is
  what code and tests match on; spaces are dropped from it in the key.
- A text never starts or ends with a space: the file format trims both ends.
- English is always underneath. A key a translation leaves out shows in
  English, so a half-done translation still shows every line.

## Adding a language

1. Get the English file as a starting point: `Strings.EnglishFile()` returns the
   whole table in the translation format, keys in table order. From the Unity
   Editor: `unity command eval 'System.IO.File.WriteAllText("en.txt",
   SimWorldHost.UI.Strings.EnglishFile()); return "ok";'`.
2. Translate it and save it as UTF-8 at
   `Assets/Resources/Strings/<code>.txt` (for example `de.txt`). Refresh the
   Editor so its `.meta` is made, and commit both.
3. Try it: start the game with `-lang de`. Without the flag the game reads the
   per-user setting `simworld.language` (PlayerPrefs), and without that it
   shows English. No menu offers a language yet; that comes with the first
   translation.

### File format

```text
# A comment line. Blank lines are skipped.
menu.save = Speichern
leave.savesOver = Speichert in {0} (ersetzt {1}).
recap.lossBanner = Spiel vorbei.\nNiemand ist mehr da.
```

- One `key = text` per line. The key is everything before the first `=`; the
  text is everything after it, trimmed at both ends.
- `\n` in the text is a line break.
- A key the English table does not have is ignored.

### What a translator should check

- Lengths. Buttons, the dock and the status bar are sized for English at text
  sizes 100 to 120% and UI scale up to 125%. German runs about a third longer;
  check each screen at 120% text and 1280 x 720 before shipping a language.
- Fonts. Marcellus, Source Sans 3 and Barlow Condensed cover Latin scripts.
  Simplified Chinese needs a CJK fallback font added to the TextMeshPro font
  assets first; that is its own task.
- Keys of the form `x.y.<Name>` (`menu.pause.Raid`, `display.window.Borderless`,
  `dock.People`) are built from a value in code. Translate the text, never the
  key.

## What the table covers

The host's own words on these screens (strings lane, 2026-12-28, plus the story
screens before it):

- Title screen, game menu (saves, new world, options, volumes), settings
  (display and interface), credits, the leave prompt, loading, faults.
- The status bar (era badge and gates, the four figures, clock and weather),
  time controls and pause reasons, the dock and its tooltips, the keyboard
  controls list.
- The alerts strip's and letters page's own labels, the second-press confirm
  faces.
- The story recap, ending offer, great work card, outlaw card and town-lost
  card.
- The build panel (tabs, headings, costs, zones, areas, rules, marks, mode
  lines), the cell inspector, the citizen sheet and card, the era panel and era
  path page, the objective card, the build-finished notice, the stock readout,
  the storyteller panel and the mark legend (strings-2 lane, 2026-12-28).

A test (`StringsAndStoryTests.TheTableScreensCarryNoPlayerWordsOfTheirOwn`)
fails if any of these files gains a hard-coded player string, and
`EveryKeyTheCodeAsksForIsInTheTable` fails on a key the table lacks.

## Not covered yet

### Host screens still to move

These still carry English literals in code. Each joins
`StringsAndStoryTests.TableFiles` when converted:

Counts are literals the no-hard-coded-text matcher finds today (2026-12-28):

- Chronicle marks (58), trade panel (30), roles (24), edicts panel (20),
  diplomacy (15), needs-you list (13), bench bills (13), zone labels (12),
  orders (12), first-days hints (12), decision chip (12), research panel (11),
  work priorities (10), roster (10), first steps (10), strike panel (9),
  chronicle panel (9), loss tally (7), research notice (5), era banner (5),
  alert places (5), letter fold (4), settlement picker (3), zone, area and
  designation overlays, rectangle preview, event markers (2 each).
- The term helpers that turn core values into words: `AgeTerms`, `CreedTerms`,
  `EdictTerms`, `KinTerms`, `NeedTerms`, `QuestTerms`, `ResearchTerms`,
  `StoryTerms`, `StrikeTerms`, `TradeTerms`, `TreatyTerms`, `GearText`
  (about 100 literals between them, `StrikeTerms` 27 and `ResearchTerms` 15
  the most).
- The save and load reports `SimHarness` writes ("Saved to ...", "Load failed:
  ...", 25 literals), shown on the menu's report line.

The matcher skips one-word literals that are not handed straight to a label,
so a converted screen can still hold a single English word passed through a
helper (a line label, a tab name). Read each screen, not only the test.

### English grammar still in code

A few helpers shape English around a word from the core, and need a look
with each language:

- `EraPanel.EraName` and `EraPathPage.AgeText` test the core's label for a
  leading "The" and a trailing "age" or "era" before choosing
  `era.nameThe`, `era.nameTheNoun` or `era.nameNoun`.
- `BuildFinishedNotice.Ordinal` makes "4th" from English suffixes
  (`notice.ordinalN`); first to third are table lines.
- The cell inspector lower-cases a goods group for "some food"
  (`insp.keepsSome`), right for English, wrong for German nouns.
- Lists are joined with ", " in code.

### Text that comes from the simulation core

The host shows these exactly as the core sends them, and they stay English
until the core has its own table. They come through the two view doors,
`SimWorld.God.View` and `SimWorld.Map.View`:

- Names and labels of things, buildings, items, research projects, eras and era
  paths, factions, storytellers and difficulties, with their descriptions (from
  the core's content XML: each def's `label` and `description`).
- Dates and seasons: `DateShortLabel`, `DateTimeLabel`, season and weather
  labels, a condition's time left.
- Letters: label, body, cause and choice labels; quest offers and refusals.
- Every refusal reason (`EdictOption.Reason`, a `GodCommandResult.Reason`).
- The chronicle's entries, the recap's headlines and moments, citizens' names,
  traits, needs and moods.

Moving those is a core task: the content XML already keeps each label in one
field, which is where a per-language overlay would apply.

### Numbers and dates

Numbers are written with the invariant culture (`1,204`), and the save list's
date uses `menu.dateFormat` (`d MMM HH:mm`) with English month names. A
translation can change the pattern; month names in the player's language need
a culture per language, to be added with the first translation.
