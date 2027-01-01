# Now: what to do next in this repository

This is the one file that changes as the work moves. `AGENTS.md` is the standing
brief. It does not change often, and its §4 table is a snapshot from before lane
zero, so do not plan from it. Plan from this file.

_Updated 2027-01-01._

## Public roofs by age, tall buildings (2027-01-01, branch `lane/h1-buildings`, core `pzod/project-thread-pmmn25`)

Follows the kit below and fixes its two open points. Compile-checked outside Unity (Runtime, Editor, Tests, PlayMode: 0
errors, 0 warnings); the pure tests (`TallBuildingTests`, `BuildingKitTests`, `HouseKitTests`, `BuildingCardTests`)
pass headless. Not yet run in the Editor.

- **Roofs** (`BuildingRoofs.cs`, pure): a public building is a roof plot with the style of its age and family, one of
  the house styles, so no new material. Thatch only for the first ages' humble buildings (shrine; Bronze smith, craft
  shop, scribes' school, chief's hall); the Bronze temple and every Classical building in clay tile; steep slate on
  medieval ones; slate on Industrial ones; flat from Information on. A dense home (`Home_*`) takes its age's house
  style (row house plaster hip, shop house medieval slate, terrace and tenement slate), the apartment block flat. On a
  public roof the house kit lays its covering but no cottage chimney, a stone gable under tile or slate, and no house
  windows or posts.
- **Storeys** (`Storeys.cs`, pure): `RoofBlocks.Plot` carries `Storeys` and `IsPublic`. The roof's eaves lift one
  `Storeys.Step` (1.0) a floor (`RoofBlocks.FormOf`, so the mesh, the house kit, the building kit and the cell picker
  all meet the same roof). Walls in a tall plot are stacked in `MapRenderer.EmitChunk`: each floor above is the wall's
  own model again, stretched to one step and set on the top of the one below (its top read from the mesh, so a 0.89
  stone wall and a 1.03 brick one both close up), and the top keeps the one-storey gap under the eaves. A door stays
  one floor; the wall above it is the floors of the wall beside it. Dense homes get windows on every floor, none on
  party walls, and taller corner posts. String courses at each floor line (`Storeys.Step`).
- **Cutaway**: the ground floor is squashed as before; an upper floor in front of the selected cell is taken away
  (drawn as a speck under the ground), reaching further back the higher it stands (`Storeys.Cut`), in the map and
  both kit layers. The lifted roof and the roof pieces on the selected building are as before.
- **Wiring**: `BuildingKitLayer.Plots`/`Version` from its slow read; `MapRenderer` appends them after the dwelling
  plots, rebuilds the roof mesh when they change, and redraws every chunk when the set of tall plots changes
  (`Storeys.KeyOf`). `MapRenderer.PublicPlots` for `CellPicker`, whose wall columns also rise with the floors.
- **Look at in the Editor** (ViewSize 12 and 30): a Classical forum and market hall in tile, a medieval guildhall and
  great church in slate (stone gables, the tower's deck over the steeper ridge), an Industrial town hall and bank in
  slate with the clock tower and portico, an Information civic centre flat; a terrace, a tenement (4) and an
  apartment block (6): seams between floors (none should show, fidelity textures included), the stretched floor on
  stone walls, the wall over each door, windows on every floor and none on party walls; the roof sitting on the top
  floor; the cutaway on a tall building (nothing left hanging); clicking a tall roof picks the cell under it; frame
  cost with a town of tall buildings.

## Public buildings kit and building card (2026-12-31, branch `lane/h1-buildings`, core `pzod/project-thread-pmmn25`)

Lane H1 of the buildings plan (simworld backlog 138-147). Needs the core's `BuildingRole.Public` (buildings lanes
B1-B6). Compile-checked outside Unity (Runtime, Editor, Tests, PlayMode: 0 errors, 0 warnings); the pure tests
(`BuildingKitTests`, `BuildingCardTests`, and `HouseKitTests` as a control) pass headless against stand-in vector
types. Not yet run in the Editor.

- **Kit** (`BuildingKit.cs`, pure): the `Kit_Bldg_*` pieces over a finished public building, by family and the era
  of its plan, on its wall faces by `Facing` and bounds; doors from the map (front middle when none is known). Forge:
  stone stack to Medieval, brick stack and works stack from Industrial, open forge beside the door before the works,
  anvil sign. Care: porch over each door, leaf sign, tall windows on the Industrial hospital. Market: stalls on the
  open Bronze market place, an arcade on the Classical hall. Money: iron-banded door, barred windows, portico on the
  Industrial bank. Learning: book sign (not Information), tall windows from Classical, a bell on the ridge of the
  grammar school and the schoolhouse. Hall: steps at each door, a portico on the forum and the town hall (columns on
  the lines between cells, so no column stands in a doorway), a clock tower from Industrial. Faith: finials (Bronze,
  Classical), a corner bell tower and spire on the medieval great church, scaled so its deck clears the ridge.
- **Storeys**: string courses only where the walls are drawn that tall (now drawn: see the section above).
- **Layer** (`BuildingKitLayer.cs`): `CaptureBuildings()` every 2.5 s, a new layout only when a public building
  changes (doors from one full map read then), instanced draw. Roof pieces hide with the roofs and on the building
  whose roof is lifted for the selection; wall pieces come down in the cutaway; signs, windows, doors and bands are
  left out past ViewSize 40. Three lines in `MapRenderer`.
- **Art**: `Resources/Kits/Building/Kit_Bldg_*.fbx` (29, from simWorld.Model `out/building_kit`), **without .meta
  files**: refresh the Editor and commit the metas it writes. `Icons/Buildings/<Family>` and `Renewal` glyphs
  (`tools/art2d/glyphs.py`, metas included).
- **Card** (`UI/BuildingCard.cs`, words in `UI/BuildingTerms.cs`, keys `bcard.*`): at the top of the inspector for a
  public building: family mark and word, era icon and name, finished or being built, and what replaces it or what it
  replaces; the rest on hover. The inspector's lines keep the size and the roof for a public building.
- **Look at in the Editor**: every piece in its place on each plan and facing (the kit frames are from the recipe's
  docstring, not measured after import); the great church's corner tower against its walls; the portico's columns against the
  door models; the card at 100% and 120% text; frame cost with a town of public buildings.

## Cards that close, research page (2026-12-30, branch `lane/ui-dec30` on PR 88)

The owner's playtest: "some menus won't clear, such as outlaws. Its card stays" and "research looks messy".
Compile-checked outside Unity (Runtime, Editor, Tests, PlayMode: 0 errors, 0 warnings). Not yet run in the Editor.

- **Every card over the map closes.** A small cross (glyph `Actions/Close`, hover from the table) on the outlaw card,
  the great work card, the decision card, the research notice and the objective (`AffairsUi.CloseButton`,
  `AffairsUi.CornerClose`). A closed card stays closed until something new about it happens (`UI/CardAside.cs`, per
  session, not saved): the band's phase (on the roads, attacking the town, paid off or quiet, watch out); the great
  work's phase or stage; the objective's era or next gate or goal; the next decision to arrive (the one put aside still
  waits on its page); the next finished research. Escape over the map closes the research notice, then the celebration,
  ending offer, great work and outlaw cards in that order, and only then opens the menu. The choice cards also stand
  down while the game menu is open (same corner), and move up into the objective's place when it is closed. Five levers
  appended: `HideOutlawCard`, `HideGreatWorkCard`, `PutDecisionAside`, `CloseResearchNotice`, `HideObjective`.
- **Research page** (`UI/ResearchPanel.cs`, new `UI/UiPage.cs`). Studying (one block: age icon, name, mark, percent,
  days left, bar, description), Next, Locked (N) folded under a chevron, Done (N) with the names on hover, each under a
  small ruled heading. One line of fixed columns per project: age icon (`Icons/Eras/<EraDefName>`), name, mark
  ("Era goal", "Next era") with its reason on hover, what it takes or needs, Study. The letters and build menu headings
  take the same look (`UiPage.Heading`).
- **Tests**: `CardCloseTests`, `ResearchLayoutTests`; `PanelsUsabilityTests` updated for "Locked (N)".
- **Look at in the Editor**: the cross on each card (size, overlap with the outlaw and great work titles, the objective's
  goal line and Study button now 24 px narrower, the decision card's kicker); the research page at 1280x720 and 1920x1080,
  100% and 120% text (row alignment, the era icons on the light page, the tag column width, the bar's left inset under
  the icon, the chevron); Escape order over the map.

## Story screens and town choices (2026-12-28, branch `host-next` on PR 87, core `d7332781`)

Compile-checked outside Unity against core `d7332781` (Runtime, Editor, Tests, PlayMode: 0 errors, each built only
against what its `.asmdef` lists). Not yet run in the Editor.

- **String table** (`UI/Strings.cs`, `UI/Strings.En.cs`). The host's newer player text by key; English in code, a
  translation as `Resources/Strings/<code>.txt` (`key = text`) over it, English underneath. English only at launch.
  Everything below takes its words from it; older screens are not converted. `StringsAndStoryTests` fails on a key the
  code asks for that the table lacks, and on a player word written straight into one of the table screens.
- **Story recap** (`UI/StoryRecapCard.cs`): the core's `Recap` at a loss (with "Game over. No one is left.") and after
  the player ends the story. Pages: the story (closing line, cause, totals with icons, the core's labels on hover), one
  per age with its moments (icon per kind, day, line; who and where on hover), the people remembered. Back/Next and the
  arrow keys; Keep watching (loss) or Keep playing (ending), Load a save (loss), Exit to title. Pauses ("Story"). The
  town-lost card is now its fallback when the core gives no recap.
- **Ending offer** (`UI/EndingOffer.cs`): a card while `Ending.Available`: the core's label and line, Later (back when
  the offer changes), a prompt before `EndStory()`, then the recap.
- **Great work** (`UI/GreatWorkCard.cs`): Start (greyed with the core's `StartReason`), stage, bar and percent,
  `WaitingOn`; a celebration card when it is raised while watched (never on a load).
- **Outlaws** (`UI/OutlawCard.cs`): band size or quiet days, the core's line, Pay (asks twice), Pardon, Watch roads /
  End watch, each greyed with the core's reason, its cost on hover; the core's answer under them for 6 s.
- The three cards stack left of the alert chips under the objective card (`ReleaseShell.PlaceAffairs`) and stand down
  while a page or card of the shell is up. Twelve new levers (appended, so saved scenes keep their values).
- Peace offers arrive as an ordinary choice letter, which the letters panel and the decision card already show.
- Recap glyphs: `Icons/Recap/*` (tools/art2d/glyphs.py).
- **Music** (`Audio/MusicDirector.cs`, `MusicChoice.cs`, `MusicFacts.cs`; `docs/audio.md`, Music): six generated
  loops (two day voices, night, winter and hard times, tension, celebration; the old pad is the title), chosen from
  the god snapshot and the light's hour, crossfaded with holds so it never flaps. `tools/audio/generate_music.py`
  (needs ffmpeg). Not yet heard: listen in the Editor.

## Release shell (2026-12-27, branch `pzod/project-thread-k3lsnt`, needs the core's town-lost and faults PR)

Release blockers from the Dec 27 audit, host side. Not yet run in the Editor; compile-checked outside Unity.

- **A built game carries its content.** `Editor/ShipCoreData.cs` (after every player build) copies the core's
  `Data` folder into `<game>_Data/StreamingAssets/SimWorldData` and fails the build when there is no content.
  `CoreContentBootstrap.ResolveDataDirectory`: `SIMWORLD_DATA`, then a player's own copy, then the sibling repo,
  then the core's search. The release player no longer needs `SIMWORLD_DATA` (it still wins when set). A failed
  load is logged and shown by the error notice instead of throwing out of `Awake`. `Editor/ShipLicences.cs` puts
  the font licences in a `Licences` folder beside the exe.
- **Leaving.** The game menu's second row: Settings (gear), Title (house), Quit (power). With unsaved progress
  (`SimHarness.HasUnsavedProgress`: the clock ran since the last save, load or start) Exit to title, Quit and the
  window's close (`Application.wantsToQuit`) ask Save / Don't save / Cancel (`UI/SessionFlow.cs`). Batch, verify,
  frame-cost and soak runs are never asked. The refusal happens before `quitting`, so `QuitCrashWorkaround` is
  untouched.
- **Town lost** (`UI/TownLostCard.cs`): once per loss, a card with the core's line and the day; pauses; Keep
  watching / Load a save / Exit to title.
- **Errors** (`UI/FaultNotice.cs`): a warning mark and "Something went wrong. The game kept running." for a core
  fault (written to the log), "... The game paused." for a tick that threw out of the simulation (the harness now
  catches it, logs it, pauses), the missing-data line for a failed content load. Detail and log path on hover.
- **Loading card** (`UI/LoadingVeil.cs`) for New world and Load (two frames drawn first). Not in measured runs.
  The backdrop world at launch still generates before any UI exists.
- **Settings** (`UI/SettingsPanel.cs`, `DisplayOptions.cs`, `GraphicsQuality.cs`, `TextScaler.cs`): window mode,
  resolution, VSync, frame cap, graphics Low/Medium/High (Medium: 2048 shadow map; Low: also 80% render scale and
  no SSAO; on a runtime copy of the URP asset, restored when play ends), UI scale 80-125%, text size 100-120%.
  Saved per user (`simworld.display.*`); nothing is applied until the player changes it; measured runs apply none.
- **Title**: version (`Application.version`) in the lower left, a Credits page. `submitAnalytics` off.
- **Fixes**: the weather line drops the season rather than cut it ("Permanent s..."); the finished-building card
  reads the hint card's height after a layout rebuild, so it no longer covers it.
- **Tests**: `ShippedContentTests`, `ReleaseShellLogicTests`, `ReleaseShellTests`; the project's first Play-mode
  test, `Tests/PlayMode/NewGameSmokeTest` (new world through the menu, 300 frames at top speed, no errors).

## Dusk UI, round five: first-days hints, era page room, IL2CPP release (2026-12-08, branch `host/ui-dusk`, core `419d4b4`)

- **Core `419d4b4`.** The host compiles against it with 0 errors. The View has no new fields since `c45ae5d`: #169 (the
  war party's name) only changes the words of `QuestOfferView.IfRefused`. The decision card now shows those words
  under a demand's title ("If refused: ...") when the letter asks for silver (`dd9b764`, `DecisionChip.StakesOf`).
  It is covered by a test but not yet seen with a real tribute demand in a capture.
- **First-days hints** (`4676b7f`). A small Dusk card above the dock, one hint at a time, each shown once per player:
  first stockpile, first field, first blueprint (counted by the build panel when the core accepts the command),
  first research pick waiting, the first letter of a game (letters already in a save are the baseline), and the
  first caravan. A hint never pauses. "Got it" closes it; "Hints off" turns all of them off, and the game menu has a
  "Hints: on/off" button. Seen hints are a bit mask in PlayerPrefs (`simworld.hintsSeen`, `simworld.hints`), like the
  first-steps guide, because a hint teaches the player, not the save. The card waits while a page, the title, the
  era path page or the raised stock card is where it would be, and comes back afterwards. Levers `DismissHint` and
  `SetHints`. Tests: `FirstDaysHintsTests` (3). Captures `docs/baseline/2026-12-08_hint_letter_{1280,1920}.png` and
  `2026-12-08_menu_hints_*`.
- **Era path page at 1280x720** (`45cf18e`). The page ran over the stock card and the objective card. While it is open
  the stock corner (`PlaceCorner`) and the objective now stand down. Captures `2026-12-08_erapath_clear_*`.
- **IL2CPP release** (`H:\dev\_builds\release-2026-12-07-il2cpp\`, build at `ea581d8`). IL2CPP x64 with Minimal
  stripping. No `link.xml` was needed: no reflection or stripping failure showed up in verify or the soak.
  - One IL2CPP failure: `QuitCrashWorkaround` passed a capturing lambda to `EnumThreadWindows`, and IL2CPP can only
    marshal static `[MonoPInvokeCallback]` methods, so the quit guard never went in (a `NotSupportedException` at
    startup). It is fixed in `ea581d8`, and the soak's player logged the guard working at quit and exited 0.
  - `-verify` (733 s): the combined report passed 25 of 25 (exit 0, 0 exceptions). The populated run alone passed
    25 of 25. The solo run alone passed 24 of 25, failing economy because no trader came, as on Mono in round four.
  - Soak, 15 min windowed at 1920x1080 with vsync (`...il2cpp\soak15`): 0 exceptions, 0 errors, 2.69M ticks.
    Compared with the Mono 45-minute soak of round four:

    | | Mono | IL2CPP |
    |---|---|---|
    | Frame ms median / p90 / p99 | 8.35 / 13.15 / 21.45 (45 min) | 8.35 / 8.35 / 15.75 |
    | Main-thread CPU ms median / p90 | 5.55 / 10.55 (45 min) | 4.15 / 6.75 |
    | GPU ms median | 4.75 | 5.25 |
    | Ticks/s at speed 5 (asks 3,000) | 2,999.5 (minutes 1-15) | 2,999.5 |
    | Clock slowdowns, first 15 min | 6 | 4 |
    | Post-GC managed heap at minute 15 | 75.1 MB | 67.2 MB |
    | Native allocated at minute 15 | 189.0 MB | 154.1 MB |
    | Working set, peak in 15 min | 828 MB | 836 MB |
    | Shippable size | 141 MB | 155 MB |

    Both builds keep up with the fastest speed, so ticks/s is capped at what the speed asks. The CPU time per frame
    is where the difference shows. The Mono CPU and p99 figures cover 45 minutes, including the heavier late game,
    so the comparison flatters IL2CPP a little.
  - **IL2CPP is now the release default** (`bcaf471`: Standalone scripting backend IL2CPP, managed stripping Minimal,
    set through the Editor). A full IL2CPP build takes about 3 minutes; an incremental one takes about 35 s. Do not
    ship `simWorld_BackUpThisFolder_ButDontShipItWithYourGame` (1.2 GB of generated C++ and symbols) or the
    `*_DoNotShip` folder.
- EditMode at `bcaf471` (IL2CPP default set): 945 of 945 passed, 0 compile errors.

## Dusk UI, round four: pause by kind, memory soak, REQ_010, polish (2026-12-07, branch `host/ui-dusk`, core `c45ae5d`)

- **Pause by kind** (`1d3c39b`). "Pause on decisions" is now six toggles in the game menu ("Pause the game for"):
  Raids, Letters (quests, tribute, other choices), Treaties, Era path, Traders, Research. `HostOptions.PauseOn(kind)`
  reads `simworld.pauseOn.<Kind>`. A player with no per-kind setting who saved the old `simworld.pauseOnDecisions`
  keeps its meaning for every kind, research included. With no setting at all, everything pauses except a research
  pick, which only waits on the decision card (the scholars pick within a day) and no longer opens the notice.
  Raids are new: a `ThreatBig`/`ThreatSmall` letter newer than any seen pauses (`ThreatWatch`). Before this round a
  raid never paused the game. Measured runs still never pause.
- **Memory soak, 45 min** (`H:\dev\_builds\soak-2026-12-07\soak45`, build at `9b9e8ce`). Windowed 1920x1080,
  vsync, launched without focus. 8.05M ticks (134 game days), 0 exceptions. Frame median 8.35 ms, p90 13.15, p99 21.45.
  Each minute `SoakDriver` now also logs the heap after a full collection and counts of GameObjects, TMP texts,
  textures, meshes, materials, pawns, things and letters.
  - **Verdict: no leak.** The post-GC heap climbs in steps and is flat between them: 35 MB, 53 MB (minutes 4-13),
    75 MB (15-20), then 83-88 MB from minute 21 to 45, while pawns grew 35 to 52 and letters 53 to 100.
    GameObjects held at 2,288 and TMP texts at 880 from minute 33. Textures (149-169) and materials (110) were flat.
    Native memory was 174 to 196 MB, flat after minute 21, and the working set held at about 880 MB.
  - The steps are pages built the first time they open: a trader opened Trade at minute 15 (+396 objects) and a
    quest opened Letters at minute 21 (+495). The pre-GC "mono used" figure swings 88-110 MB with uncollected
    garbage, which is what last round's "late rise" was.
  - The one list that grew with game time was the Letters page: one row per letter card, and the core keeps every
    letter until it is dismissed. It now draws 40 cards, newest first, with an "Older letters (N more)" button for
    the rest (`d0b2518`, `Lever.ShowOlderLetters`). The page goes back to 40 when it is left.
- **REQ_010** (core PR #172). Effect lines on the era path page carry the core's side: "+" in the good ink, "−" in
  the bad ink, a bullet in muted ink for neutral, so the side is not told by colour alone. The core's words go
  inside `<noparse>`. `EraOutlook.PathHistory` shows as "Paths taken: Bronze age · Palace economy (default)" on the
  page and on the badge's tooltip. Captures: `docs/baseline/2026-12-07_erapath_sides_{1280,1920}.png`.
- **Demography gate** (core verdict). Deaths are information, not a gate (`VerifyRunner`, `8fb1f94`). Births stay
  gated.
- **Polish pass** (`a50dd3f`). Every register page, the sheet, build, edicts, stock, menu, era path, pick, title and
  new world were captured at 1280 and 1920 (`StageDusk` gains `sheet`, `build`, `edicts`, `stock` and `tab-<Tab>`).
  Fixed:
  - Register pages covered the badge's "Path:" line: they now start under it (`RegisterTop`).
  - The citizen sheet was covered by the objective card at its top and the stock card at its foot: both stand down
    while the sheet is open.
  - In build mode at 1280 the stock card sat on the dock: it rises above the dock when it would overlap
    (`UiShell.StockOverDock`).
  - The decision card peeked out behind the era path page: hidden while the page is open.
  - The work grid's first header was cut ("ire watch"): left-aligned.
  - No hover or press feedback on the badge, the path line, roster rows, roster sort heads and the edicts header:
    `UiStyle.HoverTint`.
  - Missing tips: the date, the run state, Back to settlement. The cut-off weather line ("Permanent summer · ...")
    shows in full in its tip.
  - Before and after captures: `docs/baseline/2026-12-07_polish_{before,after}_{sheet,build,roster,work,erapath}_{1280,1920}.png`,
    plus the new pause toggles in `2026-12-07_polish_after_menu_*.png`.
- **Release**: `H:\dev\_builds
elease-2026-12-07\` at `d0b2518`, Mono, 140 MB, one warning (the expected "No
  RuntimePipelineConfig"; the CS0618 warnings are gone).
- **Proof**: EditMode 941 of 941 at `d0b2518` on core `c45ae5d`. Zero compile errors. `-verify` on the release
  (`verifyB`, 877 s): combined report 25 of 25, exit 0, 0 exceptions. The solo scenario alone was 24 of 25: no
  trader came in its 61 days, so economy was exercised only by the populated run (same on the `abcf275` build).
  Deaths were 0 in both scenarios, now reported, not gated.
- **Left**: the era path page still overlaps the stock card at 1280.
  IL2CPP still needs its module.

## Dusk UI, round three: title polish, release build, soak, quit hang, era paths (2026-12-06, branch `host/ui-dusk`, core `b86cfa4`)

- **Title polish**: while the title is up, `MapOverlays.Hidden` stops the zone hatching, designations, the drag
  rectangle and event markers. They keep polling while hidden, so they are current when they come back. The
  selection and any pending placement are cleared. The camera frames the settlement at ViewSize 16
  (`TitleScreen.BackdropViewSize`), below the far map's pawn markers. The overlays come back when the title closes.
  The streaks on the river are `MapRenderer`'s water glint (world art in another lane's file), not rain, so they
  stay. Capture: `docs/baseline/2026-12-06_dusk3_after_title_*.png`.
- **Release build**: `H:\dev\_builds\release-2026-12-06\` (Windows x64, Release, **Mono**), 140 MB.
  - IL2CPP: the project could use it, but the Windows IL2CPP module is not installed in `H:\tools\Unity`
    (`PlaybackEngines/windowsstandalonesupport/Variations` has only the Mono players).
  - Time: about a minute for the first build; rebuilds take 3–17 s from the build cache.
  - Warnings: three. The editor bridge's "No RuntimePipelineConfig" (expected: the bridge is off in players) and two
    CS0618 obsolete `FindObjectsByType(FindObjectsSortMode)` at `Verify/VerifySession.cs:63`.
  - The final build is at `757a972` (everything in this round). The soak ran on the `d71bcd6` build (kept at
    `release-2026-12-06_d71bcd6`); since then only the era-path UI, the measured-run pause fix and the verify edict
    fix have changed. Built with `H:/dev/_builds/ui-dusk/BuildReported.cs`, the same build as
    `tools/unity/BuildPlayer.cs` but writing the BuildReport to `release-2026-12-06_build_report.txt`. The five
    settings files the build rewrites were checked out again afterwards.
- **Soak driver** (`Assets/Scripts/SoakDriver.cs`). With `-soak <dir> [-soak-minutes N]` it plays the shipped game
  through its own buttons: title, New world, Start, then the fastest speed. Each minute it writes frame median and
  p90, memory, tick and exceptions to `soak_minutes.tsv`, and `soak.txt` at the end. It presses the speed again when
  a decision pauses the clock, and logs what was waiting. Autosave is off, so a soak never rotates the player's
  autosaves. `-soak-quit` presses the title's Quit after three seconds. Neither flag counts as a measured run, so the
  title shows.
- **Soak** (`H:/dev/_builds/release-2026-12-06_runs/soak30b`; windowed 1920x1080, vsync on, 120 Hz display):
  - 30.0 min wall, 5,299,375 ticks (88 game days), achieved ~3,000 ticks/s throughout.
  - Frame time median 8.35 ms, p90 16.65, p99 33.35. Main-thread CPU median 6.45 ms, p90 12.45. GPU median 3.75, p90
    4.45.
  - Mono heap 41 to 104 MB. It was flat at 53–67 MB from minute 5 to 26, then rose to 102 MB over the last four
    minutes; whether that is the world growing or a leak is not known yet (open item). Native 174 to 198 MB. Working
    set (sampled from outside) 869 MB at minute 5, 892 MB at minute 25, 964 MB at the end.
  - Exceptions 0, errors 0 in Player.log.
  - The clock stopped 55 times. Most stops were research picks under "Pause on decisions": every finished project
    pauses the game, about every 25,000 ticks early on (a UX question). The rest were quests and traders, and about
    ten drops to 1x/3x with nothing waiting. Those drops were keys 1 and 2 reaching the player, which held the
    foreground. Later launches use `SW_SHOWNOACTIVATE` (`H:/dev/_builds/ui-dusk/launch_noact.ps1`).
- **Quit hang: found and fixed** (`QuitCrashWorkaround`). The first soak hung at quit after "destroying the main
  window", with the process idle.
  - A full dump (`soak30/hang_8408.dmp`, taken with `comsvcs.dll MiniDump` on that PID only) shows the main thread in
    `DestroyWindow`, then Unity's window procedure at `WM_DESTROY`, then `UIAutomationCore!UiaDisconnectAllProviders`,
    then `combase!CoWaitForMultipleHandles`. It was waiting on an out-of-process UI Automation client, of which this PC
    runs several.
  - The guard that refuses UIA root queries now goes on at startup instead of at quit, so no client ever connects.
    That leaves nothing to disconnect and nothing to wait on. The second soak refused 45 queries over 30 minutes and
    quit cleanly. Five title-Quit runs (`quit1..5`, `-soak-quit`) all exited in 9–10 s, with the full three-line
    workaround log and no crash.
  - The game uses none of Unity's accessibility API. A client still gets the window's default MSAA object.
- **Verify on the release player** (`-batchmode -nographics -verify`, both scenarios, 61 days each):
  - **First run: stalled.** `release-2026-12-06_runs/verify` reached tick 23,135 of 3,660,000 in four hours and
    timed out. The shell paused the clock for the first research pick ("Pause on decisions", a per-user preference
    that a batch player also reads). Fix: a measured run (`-verify`, `-framecost`) never pauses on a decision.
  - **Second run** (`verifyB`): 23 of 25 groups. god failed because the runner rescinded its edict at the half-way
    mark, when it had already lapsed ("Hunter's mandate was not in force"). The runner now rescinds a day after
    issuing.
  - **Final build** (`verifyC`, 755 s): **24 of 25 groups pass**, exit 2.
    - Economy, combat and quests pass in populated.
    - simcore's save, load, save round trip is equal in both scenarios.
    - demography fails solo: 2 births and 0 deaths in 61 days. The gate wants one of each. populated saw 3 deaths
      but does not judge the group.
    - 0 exceptions.
- **Era paths** (UX 2.5, 4.4; core PR #165 `b86cfa4`):
  - **Decision card.** The core's `DecisionKind.EraPath` decision shows on the card ("A new age · 3 days left",
    "Choose the path") and opens the path page.
  - **Path page** (`EraPathPage`): a framed parchment page with the age by name and the path the town took, plus the
    time to choose. It has one card per path: label, in-force and default tags, description, "What it changes" (the
    core's `Effects` lines verbatim), and Choose or Keep (`GodCommands.ChooseEraPath`; refusals shown verbatim, and
    a path that cannot be taken shows the core's reason). It replaces the new-era card while open and carries that
    card's "This age opens" lines.
  - **Badge.** It grows a "Path: X" line under the era; clicking it opens the page at any time.
  - **Ceremony** (`EraCeremony`). When an era is reached within a game, the camera eases to the settlement (1.6 s,
    keeping the zoom). When the era brings new chrome, the shell dims to 15%, takes the new theme and comes back
    (0.75 s). A load or a new game swaps the theme at once as before. The era check now runs after `FollowMap`, so a
    load into a later era is not celebrated.
  - **Not done.** Gain and cost colouring of the effect lines, and a path history: the seam does not say which way a
    line cuts, and past paths have no labels. Both are filed as `docs/requests/REQ_010_ERA_PATH_EFFECT_SIDES_AND_HISTORY.md`.
  - Captures: `2026-12-06_dusk3_after_erapath_*.png` (the Bronze save predates paths, so staging opens the choice
    with the core's own `EraPaths.Notify_EraReached`), and `_hud_*.png`.
- **Proof**: EditMode 925/925 on core `b86cfa4`, including `EraPathTests` (7) and the title's overlay asserts, at `757a972`. Five more title-Quit runs on the final build exited cleanly too (`quitC1..5`). Zero
  compile errors. Play runs with staging and the ceremony logged 0 errors and 0 warnings.

## Dusk UI, round two: sound, title, research pick, guide, polish (2026-12-06, branch `host/ui-dusk`, core `ba5b1a2`)

- **Audio merged** (`host/audio`): one cue per press (`UiCues`: a press clicks unless its own cue sounds in that
  frame; flushed in `UiShell.LateUpdate`). Tabs Tab, pages and the build column Open/Close, letter choices, edicts
  and trade Confirm or Refuse on the core's answer, hover Hover. The speed buttons are silent (the director voices
  them). Five volume sliders (Master, Music, Ambience, World, UI) in the game menu, through `AudioVolumes.Set`. The
  rain bed follows `AmbienceAt(tile).RainRate` (snow stays silent: the clip is drops). The clock carries a season ·
  weather · air line from `AmbienceAt`.
- **Title screen** (UX 1.1, 1.2, 1.5; `TitleScreen`): at the start of play, over the world the harness generated, the
  camera drifting in a slow circle (the pivot is moved; `IsoCamera` is untouched). Continue (the newest of the slots
  and autosaves), New world (the menu's setup box), Load, Options, Quit. The HUD hides under it; a world started or
  loaded closes it, paused and framed on the settlers. Not shown in batch mode, measured runs or with `-noTitle`.
- **Objective card** (`ObjectiveCard`) under the clock: "Reach Classical: 14 of 16 · Next: Kingship" from
  `EraOutlook`, with Study (`SetResearchProject`) when the next gate can start; the alert chips start under it.
- **Research pick** (UX 2.2, core PR #164, `ba5b1a2`): the core's Research decision opens the research notice in pick
  mode: the scholars' choice under Keep (confirms it), up to three alternatives with era gates first, and the time
  left. It stays up until it is answered or the window closes; the decision card stands aside meanwhile.
- **Guide and tooltips** (UX 1.3, 1.4): `FirstSteps` is a five-step guide (select a citizen, open Build, mark a
  stockpile, pick research, set the speed), each step ticked off when the player does it their own way, with Skip
  step and Skip guide, and its place kept per user (`HostOptions.GuideStep`). `UiTip`/`UiTips` put a tooltip on every
  dock button, figure, time control, top button, the badge, the weather line, the stock and Needs-you heads, the
  decision button (the core's summary) and the Study buttons (the project's own description).
- **Polish**: the roster orders lowest mood first, a column head orders by it and a second click turns it (the
  untracked and the dead last), with mood and health bars. The citizen card's leader line is there. Stone and Slate
  cards use the art pass's frames (`Themes/Stone|Industrial/Card`); Dusk keeps the drawn one, which is the same shape.
  The scene's dead canvas, `GodViewBootstrap` and `EdictPanel` are removed (in the Editor). Fixed on the way: the
  menu's setup and confirm boxes had hung off screen since the menu moved to the right edge in round one.
- **Proof**: EditMode 918/918 on core `ba5b1a2` (the FidelityLit test passes here too). Zero compile errors; a play
  run over all staged scenes logged 0 errors and 0 warnings. Captures at 1280
  and 1920: before `docs/baseline/2026-12-06_dusk2_before2_*.png`, after `2026-12-06_dusk2_after_*.png` (hud, roster,
  decision, letters, stone, bronze, industrial, title, newworld, menu, guide, pick; `tools/unity/StageDusk.cs`).
- **Left**: nothing from the round-two list. The staging notes file holds only the last partial run (guide, pick).
  The Editor's bridge wedged twice more after full EditMode runs and
  recovered the same way (WM_CLOSE, `unity open --non-interactive`).

## Dusk UI: TextMeshPro, era themes, the Nightwatch HUD (2026-12-06, branch `host/ui-dusk`, core `dd543aa`)

- **Stack**: TextMeshPro on the code-built uGUI (TMP ships in `com.unity.ugui` in Unity 6; essentials imported).
  Every `Text` under `Assets/Scripts/UI` is a `TextMeshProUGUI`. OFL faces with their licences in
  `Assets/Art/Fonts/` (Marcellus, Source Sans 3 regular/bold/italic, Barlow Condensed); TMP assets in
  `Resources/UiFonts/`, built by `tools/unity/MakeUiFonts.cs`, which also freezes them Static (no dynamic-atlas
  churn in git) and gives Source Sans a 1.18 em line box.
- **Themes** (`UiTheme`, set through `UiStyle.SetTheme`, swapped live on an era change by `UiShell.Refresh`): Stone
  (before Bronze), Dusk (Bronze to Medieval), Slate (Industrial on). Colours, display face, caps, corner radii and
  border feel per theme; the parchment page colours are shared. `UiStyle.Retheme` carries every graphic across by
  colour role, so nothing holds a stale colour. Corner and frame sprites are generated (`UiSprites`). AA 4.5:1 for
  every pairing, cards composited over a light map: `UiShellTests.EveryThemesTextClearsAAOnItsOwnGround`.
  The era bands are named by defName here; REQ_009 asked for the order on the view.
- **HUD (B3 Nightwatch)**: badge (name, era line, progress ring, era glyph) and 2x2 stats top left; date, pause and
  speeds top right; the decision card top centre (`DecisionChip`: kicker with days left, title, one button; hidden
  while a page stands where it would; a new decision still opens its page, and pauses with "Pause on decisions");
  alert chips down the right edge; the pinned citizen card (`CitizenCard`: mood, role and activity, top three
  thoughts signed, Order / Full sheet / Close; follows the pawn, flips and clamps, keeps under the decision card,
  falls back to the right side off screen); "Needs you" bottom left (`NeedsYou`: up to four, Go recentres, "all
  people" opens the roster); the dock bottom centre (`RegisterTabs`: People, Build, Work, Research, Letters with
  its count, Realm, Chronicle); stock bottom right (`StockReadout`, top four, "all N" expands). Edicts and Menu sit
  as two small buttons left of the clock; Esc, F5 and F9 as before. Roles, Trade and Story are ledger tabs on
  their page's frame (`RegisterWindow`). Clicking a citizen pins the card instead of the inspector.
- **Pages (B2 Hearth)**: dark frame, thin accent edge, parchment page, ledger tabs on the frame. Map cards are dark
  at the theme's opacity.
- **Art pass merged** (`assets/art-pass`, REQ_008): Dusk glyphs on the dark cards through
  `UiArt.Icon(folder, handle, dark)` (falls back to the parchment icon), tinted by the theme; dock glyphs inked like
  their labels. The theme frame sprites are not used yet (the generated ones carry the radii). Rocks and healroot
  import onto `M_VertexColour` (colour on every vertex, no UVs, normals Import); `MapRendererTests` now picks a baked
  model by matrix and accepts `M_VertexColour` for UV-less rocks. `frames.py make_all` keeps the 36 `Themes/`
  slices (checked).
- **Proof**: EditMode 836/836 (round 8, before the contrast test; its 3 cases pass on their own). Zero compile
  errors; zero errors and warnings in the console over a play run of the playtest-4 Bronze save. Captures, before
  and after, at 1280 and 1920: `docs/baseline/2026-12-06_dusk_{before,after}_*.png` (hud with a citizen pinned,
  roster, decision, letters; after also stone, bronze, industrial, forced by `tools/unity/StageDusk.cs`).
- **Core PR #163 bound** (core `6ec1b99`): the theme bands by `EraOutlook.CurrentEraOrder` (REQ_009 answered);
  "Needs you" is `GodViewSnapshot.NeedsYou(tile)` as the core ranks it (the host only shortens the reason); the
  decision card reads `PendingDecisions` (letters, quests, traders, lapsing treaties, with the core's titles and
  time left) plus the signable-treaty offers that list does not carry. EditMode 846/846. Play: no game errors
  (one pipeline-bridge timeout logged by a polling eval during load). "Needs you" no longer lists low mood outside
  a break band (playtest-4 save: 0 of 23, where the host's own rule had listed Ivorine at 34%).
- **Left**: theme frame sprites; the dead scene canvas and `EdictPanel` (not removed); `AmbienceAt` (a weather
  line by the date) and the stock's priority order (`SettlementSummary.Stock`) not used yet. The Editor's bridge
  wedged twice after a full EditMode run (the runner logs the run as cancelled); closing the Editor with
  WM_CLOSE and `unity open --non-interactive` recovered it both times.

## Core views: build catalogue, buildings, food days, rock (2026-11-25, branch `host/core-views`, core `6345600`)

- **Build tab** (`MapViewSnapshot.CaptureBuildables()`): the hard-coded list is gone. Every catalogue option, in
  the catalogue's order inside five host groups (walls and doors, beds and furniture, stores, workshops, other;
  `BuildPanel.GroupOf`, by defName, since the option carries no category), in a list that scrolls at 150 high. A
  greyed option is clickable: it places nothing and shows the core's `Reason` verbatim, "Needs research: ..." and its
  cost of its default stuff. A chosen option shows "Bed, 1 x 2 · era", "Cost: Wood 8 of 377 held" (short: "only N
  held", in the refusal tone) and a stuff button per `Stuffs` entry when `StuffCount > 0`. The stuff chosen goes to
  `PlaceBlueprint`. The catalogue is re-read on switching to Build and every 5 s while it shows.
- **Buildings** (`CaptureBuildings()`, `BuildingAt`): a click anywhere in a building names it as the core does:
  heading the label ("Communal hall", "Storehouse"), "Kind: workbench" when the role differs, "Size: 12 x 10 cells",
  "Finished" / "Under construction", and for a hall or room "Inside: 23 beds, 1 door". A house keeps its dwelling
  lines plus Size. A bench or store standing alone is one heading with its own lines. The interior (pawns, things)
  follows, as the renderer already lifts the selected building's roof. The ux5 roofed-block guess ("Sleeping hall",
  `RoofedBlockName`) is gone. Read on click and on the inspector's 2 s refresh, not per frame.
- **Rock** (`ThingView.IsNaturalRock`): "Sandstone / Natural rock", no Ground and no Overhead line. `IsSolidRock`
  is gone.
- **Food** (`SettlementSummary.FoodDays`): "Food in store 86 days" ("1 day", "under a day"); with nobody to feed
  (null) it falls back to the stored nutrition number.
- **Older fixes**: roster columns shrink before "Doing" does (1280 with the citizen panel); a letter's date keeps its
  width and a long title wraps; alert chip labels best-fit down to 11 so "Citizen needs rescue" and "Citizen needs
  treatment" no longer both read "Citizen needs"; Back to settlement is placed every frame, so it never sits on a
  citizen's orders; the first-steps card stands aside while the inspector or a citizen panel is open.
- **Core requests**: a category on `BuildableOption` (the host groups by defName words); a blueprint's stuff on its
  `ThingView` (`StuffDefName` is null for a blueprint, so the inspector cannot say what a planned wall will be made
  of; the test reads `Blueprint.stuffToUse`); `BuildingRole` labels are lower case ("communal hall"), fine, but
  the hall's name is the role.
- **Tooling**: `run_tests` has its own `timeout` (default 300 s), separate from the CLI's; the full suite takes about
  6 min, so pass it after `--`: `unity command --timeout 1300 run_tests --mode EditMode -- --timeout 1200`. When the
  command's timeout fires mid-run the pipeline wedges the Editor (bridge silent, 0% CPU) or quits it.
- Captures `docs/baseline/2026-11-25_views_*.png` (before/after, 1280 unless named 1920; every scene at both sizes in
  `H:\dev\_builds\core-views-captures`), staged from the playtest-4 Bronze save by `tools/unity/StageCoreViews.cs`.
  The alerts "before" is the same state with chip best-fit switched off live (the only code difference). EditMode: `CoreViewsTests` (43); suite 772 -> 808. Mutations
  (greyed options dropped, stuff not passed, `BuildingAt` skipped, stale refusal, greyed cost) each fail tests.

## Gear, the core's goal lines, naming round 3 (2026-11-25, branch `host/gear-view`, core `2aa37aa`)

- **Gear** (`CitizenView.Gear`): the citizen panel has a "Gear" section (heading key "era · condition"), one row per
  piece: "recurve bow (in hand) | Bronze age · 100%", worn below 50% in the bad tone. The inspector's Holding/Wearing
  lines on a citizen come from the same view, compact: "parka, shirt (40%), pants, hide coat (Agrarian)" (era only when
  the view gives one, condition only when not whole). Wording in `GearText`. Non-citizen pawns keep the defName lines.
  No roster column: `CitizenLine` carries no gear and `Citizen(id)` is not to be looped (core request below).
- **Era panel**: each goal is `EraConditionLine.Text` whole, marked "Done: " / "Not yet: " from `IsMet`; the host's
  own composition (`IsShare`, `Amount`) is gone.
- **Fit fixes from naming round 3**: know-how entries no longer break mid-entry (the list rows' label column is 130,
  and its min width follows); work cells 50 wide and unwrapped so "Later" is whole; the time panel's state is small
  type on one line ("Speed 5" and "Paused" had lost their last letters).
- **Checked, unchanged**: edict drawer with the field-work sentence, quest offer (reward, risk, how long; Reject
  works), earthquake letter, "Clear growth"/"Carry first", "Overhead: Cave ceiling", "Speed 5 (behind)", all at
  1280x720 and 1920x1080. `tools/unity/StageGearView.cs` stages every scene from a loaded save.
- **Core requests**: gear (or a weapon line) on `CitizenLine`; the earthquake letter to name who was hurt or killed;
  apparel and weapons in the playtest-4 Bronze save are all at 100% (does wear ever fall?); the Break-the-sod reason
  is a bare "In force." straight after a load until the sim ticks; "Reward: nothing." on a tribute demand.
- Captures `docs/baseline/2026-11-25_gear_*.png`. EditMode in `GearViewTests` (21), suite 768 -> 772.

## Fifth UX round, playtest 4 fixes (2026-11-25, branch `host/ux5`, core `52f0459`)

- **Settings (lane 0, recorded here)**: `ProjectSettings.asset` `resizableWindow: 0 -> 1`, the one line. The windowed
  player had no thick frame and no maximise box (style 0x14CA0000); the tester maximised anyway and the player died
  about 90 s later in `D3D12SwapChain::ReinitializeBackbuffer` (E_INVALIDARG, from `ScreenManagerWin::HandleWindowResize`;
  symbolised from the crash dump). No host script holds a screen-sized resource (the tilt-shift's textures come from
  the render graph). Not reproduced in about 3,600 forced resizes of the playtest-4 build.
- **Autosave**: still called once a game day by the core, now written no sooner than `SimHarness.AutosaveMinRealSeconds`
  (300 s) after the last; the call waits rather than being dropped. A save of the 23-pop Bronze town is 6.9 MB and
  ~100 ms, nearly all serialization.
- **Speed 5**: `TickPacing.BudgetFor` gives speeds 4-5 a 24 ms tick budget (was 12); `MapRenderer` reads the map at
  most 15 times a second while a read finds >= 12 ticks gone by, and rebuilds changed chunks under a 1 ms budget a
  frame (newest view each, oldest first). Profiler markers `MapRenderer.*` split the per-frame work.
  `tools/unity/SpeedProbe.cs` and `tools/unity/ProfileTop.cs` measure it in play. Editor, playtest-4 Bronze save
  (pop 23), VS 18: speed 5 went from 1595 ticks/s (53%, frame 21.6 ms, ticks 12.7 ms of it) to 2038 (68%, frame
  32.1 ms, ticks 24.5 ms); `MapRenderer.Update` 5.5 -> 3.5 ms a frame. Speed 4 89%, speed 3 100%. The rest is the
  core: 0.37 ms a tick in play in the Editor, so 3000 ticks/s cannot fit in any frame there.
- **Roofs** lift below ViewSize 20 (`RoofHideViewSize`, was 13). A roofed block that is no house titles its click
  ("Sleeping hall" with beds, else "Roofed building") ahead of whatever stands on the cell.
- **Inspector**: no `Category` line; no `Ground` inside solid rock (natural roof over a stuff-less building).
- **Panels**: stock "Food in store" and "+N more"; the answered edict scrolls to the top of the drawer; the research
  notice sits over the game menu while a register screen is open; research letters have an icon (open book,
  `tools/art2d/icons.py`); a far-map marker legend; tilt-shift capped at 0.35; far-zoom nights lifted
  (`TimeOfDay.FarLifted`); a dismissible "First steps" card (edicts, research, the era panel; `HostOptions.FirstStepsDone`).
- EditMode in `UxFiveTests`.

## Storage forms, metal walls, roof clicks (2026-11-25, branch `host/storage-forms`, core `b8c1117`)

- **The seven era stores have art**: `Granary`, `Storehouse`, `Horreum`, `TitheBarn`, `Warehouse`,
  `DistributionCentre`, `AutomatedDepot`, four variants each, settlement register, from
  `simWorld.Model` `recipes/meshlib/store_forms.py` (branch `assets/storage-forms`). 245-1144 tris with UCX; budgeted
  in `measure_triangles.py` like `StorageHut`. No `Blueprint_`/`Frame_` art for them yet.
- **Metal walls and doors read as their metal** (`MapRenderer.StuffTone`): the swatch's chroma is halved and its value
  held in a band (strongest channel <= 0.27, luminance >= 0.09, linear) before the plank division. Under full sun tin
  was white, copper and bronze a clipped orange and yellow, iron black; now tin is a pale grey, iron a dark grey,
  copper a red-brown apart from bronze's amber. The stone blocks' doors stop going orange too.
- **A click on a roof meets the drawn roof** (`CellPicker.AddRoofs`, `RoofBlocks.FormOf`/`TopAt`): a roofed cell
  stands at the roof's height over its centre instead of a flat 1.3 (a stone town house's ridge is 3.45), the march
  starts at the highest roof, and the selected house's lifted roof is not picked. In play at VS 30, 51 roofed cells:
  51 picks on the clicked house (44 before).
- **Staging**: `tools/unity/StageStores.cs` spawns the stores and a wall and door of each stuff and captures VS 6/12/30.

## Fourth round, host side (2026-11-24, branch `host/playtest-ui`, core `73ef9a0`)

One commit per item, EditMode in `PlaytestFourTests` (and `EventPlacesTests` for the notice).

- **Jump to follows the subjects** (`LettersPanel.JumpSpotFor`): with `LetterView.LookTargetsNow` non-empty, it goes
  to the subject nearest the middle of those on the first one's settlement (so the selected cell has a raider on
  it and the inspector names them); with none left on a map, to `Location` as before, and only then does a threat or
  visitor card say "Jump to shows where they arrived." The round-2 "they may have moved since" line is gone. Tested
  with a real raid (`RoughOutlanders`, brought explicitly: a young game's own enemies may not raid yet).
- **Research letters are quiet**: no card of their own. Side-by-side `ResearchFinished` letters fold into one card,
  "Research done: A, B", no text, one Dismiss for them all; the tab counts cards. `ResearchNotice` now shows the
  letters ("Research done: X", gathering any that come while it is up) instead of diffing the research overview,
  so a scenario's starting technology or a debug finish no longer pops a notice (the core sends no letter for those).
- **Era filter** (`CellInspector.InCurrentEra`): through `EraView.IsAvailableInCurrentEra`; no host script names
  `SimWorld.Research.EraAvailability` now (a test reads the sources). The no-game guard went too: with no game the
  core's era is null and everything is shown.
- **Probe**: `-framecost-playtest2` ends with `raid` (a 300-point raid on the open settlement, time running) and
  `raidjump` (paused, Jump to on the raid letter, register closed so the map shows).
- **Seen** in windowed Release player `r4` (`-framecost-tick 20000`, captures in `H:/dev/_builds/host-ui/r4_out`,
  `docs/baseline/2026-11-24_round4_raid_jump.png`): the raid letter arrived at (0,45), its raiders stood at (1,38),
  (1,44), (2,38); Jump to went to (1,38), following, and selected it: the inspector reads "Ashford, Kind: Raider,
  Faction: Rough outlanders". The Letters screen showed "Research done: Fire" as one card with only Dismiss. The
  player quit by itself cleanly (`Application.Quit`). Not seen: the notice itself on screen (no capture fell in its
  10 seconds), and a fold of two or more research letters (only one had come).

## Third round, host side (2026-11-24, branch `host/playtest-ui`, core `669781d`)

One commit per item, EditMode in `PlaytestThreeTests`, seen in windowed Release players `pt3` and `pt3b`
(`-framecost-playtest2 -framecost-tick 120000`; captures in `H:/dev/_builds/host-ui/pt3_out`, `pt3b_out`;
`docs/baseline/2026-11-24_round3_*.png`: the cutaway, the mountain shade, the new world).

- **Orders** (`OrdersPanel`): the buttons shown are the core's `LeverCatalogue.OrderableJobsFor(citizen)`; with none,
  the status says "<name> cannot take orders now". Seen: an adult offered the core's list. Not seen: a baby (none
  was born by tick 120000 in either run); the core's own tests cover the baby case.
- **"open on tile 608"** was `SimHarness.Status`, shown by the game menu: now "<Settlement> is founded and open." (the
  tile stays in the log line only).
- **Same settlement every new game**: the setup box opened with the running seed (`simworld-host`), so Start made
  the same world. It now offers a fresh seed; type one to replay a world. Seen: Blackland, then Hartgate
  (`world-457226`), Zones counts reset to 0 stockpiles, 0 fields.
- **Wall cutaway** (`MapRenderer.CutsAway`): with a cell selected and ViewSize 24 or less, `Wall*` instances up to 3
  cells in front of it toward the camera and within 2 cells of the line of sight draw at 15% height, in the frame's
  instance copy only (no rebuild, no allocation). Seen: the body on the corner bed at (81,88), hidden in round 2.
- **Black patch** east of the river: open soil under a thick natural (mountain) roof, which the roof overlay shaded
  at 0.13 grey and 0.88 alpha. Now 0.22 at 0.6 (thin rock roof 0.30 at 0.4). Seen in `pt3b`: the probe's
  screen points there read `Soil, roof RoofRockThick`; the patch is now a grey shade with the ground showing.
- **Seen in the player**: the save-overwrite question ("Overwrite Slot 1? It holds a world saved today 01:07..."),
  recenter (the method Home, C and the button call, from a far pivot back to the settlement; keys themselves not
  pressed), the new-game Zones reset.
- **Quit hang**: `pt3`'s `Application.Quit` hung again (2 of 6 probe quits so far; the title bar's X 2 of 2 fine),
  again before the `QuitCrashWorkaround` result line. That class now logs before it looks for the window and before
  `DestroyWindow`, so the next hang's log says which side it stopped on. `pt3b` quit cleanly with all three
  lines. Next hang: read which line is last, then take a dump of the process.

## Second playtest, host side (2026-11-24, branch `host/playtest-ui`, core `f8261fd`)

The second playtest's eleven host findings, one commit each (`b871764`..`68520a4`), EditMode in
`PlaytestTwoTests`, and `FrameCostProbe -framecost-playtest2`, which captures one scene per fix in a windowed player.

- **Bodies on beds** (`MapRenderer`): a rest grid per chunk gives each cell the height of the low furniture on it
  (60% of the model's top, for models up to 0.8 tall); corpses and lying pawns (asleep, downed) lie at that height
  instead of inside the bed's mesh. Seen: a corpse on open ground; a corpse on a bed cell, confirmed by the
  inspector ("Bed ... Dead human"). A bed against the south wall is behind that wall from the iso camera, which may
  be what the playtest also met: the probe now picks a back-row bed. Not fixed: a bed against
  the south or west wall is behind that 1-high wall from the fixed 30° pitch, 45° yaw camera (a body 0.25 up, half a
  cell in, needs the ray to climb 0.75 in 0.7 cells; it climbs 0.4). The probe's corpse at (81,88) is exactly that
  bed, so the capture shows the inspector's "Dead human", not the body. The playtest's bed was most likely the
  same. Fix next: walls on the camera side drawn low near the focus (a cutaway), a renderer change of its own.
- **Top bar** (`SettlementStatusBar`): each value takes its own one-line width and all shrink together when the bar
  is too narrow (cut, never overlapping); the time absorbs spare width. The time panel's own label drops "(at N%)".
- **Inspector**: header is the place in words (the first heading, else the ground), never "Cell x, z · tick";
  height capped to the room under the register buttons (it may cover the stock list) with the body scrolling; a
  second click on the shown cell or Escape closes it.
- **Recenter**: Home or C, handled in `UiShell` with the other keys (the `IsoCamera` check is gone), and a
  "Back to settlement (Home / C)" button at the bottom centre, hidden while the register window is open.
- **Save and load**: Load and F9 ask first ("Load Slot 1? The running world ends..."); Save and F5 ask before
  writing over a slot that holds a game (straight in when empty). A second F5 or F9 is the yes; Escape or Cancel
  takes it back. The buttons read "Save F5" and "Load F9". Window close: the title bar's X
  (WM_CLOSE) closed a fresh pt2b player and the long pt2c run with exit 0, `Application.Quit` closed pt2 and pt2d
  with exit 0, but pt2b's `Application.Quit` hung once: the process idle, its `UnityWndClass` window hidden, the log ending before the
  `QuitCrashWorkaround` line, so it stopped between `Quit` and the end of `DestroyMainWindow`. Not reproduced in
  three more tries; no debugger here to take its stack. If the X fails again, take a dump of the hung player.
- **Work grid**: the names are a frozen column too (a pinned copy over the rows' left edge that follows vertical
  scroll), with a pinned "Citizen" corner over the header.
- **Research percentages**: `ProgressPercent` is a 0-1 fraction on both seam types despite its name; the research
  panel read it as 0-100 (59% showed as "1%"). Both now format through `ResearchPanel.Percent`.
- **New era** (`EraBanner`): a card in the middle of the screen, the era's icon from `Icons/Eras`, "A new era: X",
  what is next, "Onward" (or Escape, or 12 s). The first read of a game is only the baseline, so loads and new games
  do not announce.
- **New game**: the build panel forgets its last answer and recounts zones when the map session changes.
- **Zones**: hatch and furrows at 0.9 alpha (was 0.55), edges opaque and 0.2 wide.
- **Jump to**: threat and visitor cards (`ThreatBig`, `ThreatSmall`, `NeutralEvent`, `PositiveEvent`) say "Jump to
  shows where they arrived; they may have moved since." The view carries the event's place, not its pawns.

Seen: windowed Release players `H:/dev/_builds/host-ui/pt2c` and `pt2d`, `-framecost-playtest2 -framecost-tick
120000`, captures in `pt2c_out` and `pt2d_out`; `docs/baseline/2026-11-24_playtest2_*.png` (era banner, load confirm, the body-on-bed frame).
Not seen: Jump to on a real manhunter letter (none arrived in the runs), the save confirm (only the load one was
captured), Home and C keys (no keyboard input in a probe run).

Core requests: the pawns of an event (or their current cells) on `LetterView`, so Jump to can go where they are now.

## Playtest fixes, host side (2026-11-23, branch `host/playtest-ui`, core `f8261fd`)

The fresh-eyes playtest's findings, bound to the core's `playtest-view` data. One commit each, `e0f563b`..`5fbd191`.

- **Citizen detail** (`CitizenPanel`): opened from a roster row, an alert's culprit button or a click on a
  citizen's cell. Activity, job, role, mood with the core's thoughts worst first and stacked ("x2"), break risk
  against the core's thresholds, health with bleeding and tending, needs, traits, skills. While it is open the
  register window ends left of it.
- **Era** (`SettlementStatusBar`): "Toward Sticks and stones 4/8" from `GodViewSnapshot.Era`; clicking it drops the
  missing gating projects with can-start-now or what each waits on.
- **Events**: letters are cards (`LetterCard` frame, stripe by kind) with "Jump to" where the core gives a cell
  (opens the settlement, `IsoCamera.FocusCell`, selects the cell); `EventMarkers` pulses recent events on the map
  for 45 s; `ResearchNotice` says "Research finished: X" (the core sends no letter for that, see requests).
- **Map overlays** (`ZoneOverlay`): stockpiles hatched, fields furrowed, edged; rebuilt only when the levers change.
  The keep list in the inspector judges only goods of the current era (`EraAvailability`, outside the seam doors).
- **Icons** on stock lines (`Icons/Things/<DefName>`) and alert chips (`Icons/Alerts/<DefName>`).
- **Speeds 4 and 5**: 1,000 and 3,000 ticks/s (a day a minute, a day in 20 s); keys 4 and 5. Ticks per frame are
  capped by count and by a 12 ms budget (`TickPacing`), so a slow sim slows the game, not the frame; the label adds
  "(at N%)" when it falls behind. Headless Editor measured 2,892 ticks/s on a band of 20 (`TickRateProbe`), so
  speed 5 is at the limit and will run behind on a busy frame.
- **Corpses**: `Corpse_<race>` draws the race's model lying down (`MapRenderer.LyingMatrix`, shared with downed pawns).
- **Picking** (`CellPicker`): every map pick (select, build, hover, orders) marches the iso ray through a heightfield
  (structures 1, trees by growth up to 1.6, built roofs 1.3 while drawn), so a click on a wall top picks the wall.
- **Camera**: pivot held to the map plus 8 cells, zoom keeps the ground under the cursor, Home recentres.
- **Alerts**: the strip holds still while the pointer is on it; a click where it just vanished is swallowed, not
  passed to the map; Escape or a map click closes an explanation.
- **Game menu**: three save slots (slot 1 is the old file), a fixed-height report naming the slot with the full
  report (path) on hover (`UiHover`), and "New game" opens a setup box (seed, storyteller, difficulty, Start/Cancel)
  beside the menu that moves nothing. Keys are ignored while a text field has focus.
- **Work grid** column names are frozen above the scrolling rows; the research and edict answers retire once what
  they said stops being true.
- **`FrameCostProbe`**: `-framecost-citizen` opens the first settler's detail and the era gates and captures both.

Seen: Release player pt1 (`H:/dev/_builds/host-ui/pt1`), batchmode `-framecost-ui -framecost-citizen -framecost-tabs
letters,work,research,citizens -framecost-tick 120000`, zero exceptions; captures in `H:/dev/_builds/host-ui/pt1_out`; `docs/baseline/2026-11-23_playtest_citizen_era.png` and `_work_grid.png` (taken before the register made room for the citizen panel).
Not seen (no pointer in a probe run): hover, zoom-to-cursor, alert hold, the setup box. EditMode covers them.

Core requests: a letter or view field for a finished research project; era availability of a defName through a
view door (the host calls `SimWorld.Research.EraAvailability` directly).

Left: the cell inspector, anchored bottom left, grows up over the left column when tall; named (typed) save slots.

## REQ 007 consumed, and the quest gate judges the path (2026-11-22, core `bc07a75`)

The core's main tree is at integration `bc07a75`; REQ 007 landed at `97785c7` (`DwellingView`, `OutdoorTemperature`,
`TemperatureAt`, `RoofView.IsEarthen`, `ThingView.SwitchedOn`/`FuelFraction`).

- **Inspector** (`CellInspector`): on any cell of a house's plot, the rung as a heading ("Pit house"), "Household:"
  the name or "vacant", "Under construction" while not `IsComplete`, "Beds: N of M built", and "Air: 19 °C inside,
  22 °C outside" (or "open to the outdoors, N °C" on a finished house that is not closed; nothing while it is going
  up). That replaces "Under this roof" on a house; a roofed block that is no house (the dormitory) keeps it, plus
  "Room air" from `MapViewSnapshot.TemperatureAt` when the room is closed. Nothing under the open sky. Any thing
  with a switch shows "Switched: on/off", any that burns fuel "Fuel: N%" or "out".
- **Roofs**: earthen by `RoofView.IsEarthen` (`MapRenderer.EarthenRoofSwatch` "moss"); the host no longer names
  `RoofEarth`. `RoofColour(defName, earthen)`.
- **Pit house mounds** (`RoofBlocks.AddBerm`, `Plot`): an earthen rectangular roof block that a dwelling plot
  overlaps gets earth banked from under its eaves to the ground 1 cell out (`BermRun`) on its back and sides, cut
  square at the front so the door side stays open; the plot's facing says which side that is (North: front on
  low z). Same submesh and material as the roof, so no extra draw. It hides the salmon `WallEarth` fallback cubes
  on three sides; the street-facing fronts still show them until `WallEarth` has art. Compare
  `2026-11-22_dwellings_meso_vs12.png` (before) with the new capture.
- **`FrameCostProbe`**: `-framecost-inspect-house` (after the ViewSizes, picks a finished house with a household,
  selects its middle cell, captures `<label>_inspect_house.png` and writes the inspector lines to the report); the
  report now lists the dwelling plots with facing, beds, household and indoor air.
- **Quest gate** (core note `docs/host/verify-quest-gate.md`: about one 61-day solo run in three offers no quest,
  the storyteller's 5-in-80 pick): `quests` is now judged in both scenarios. With a quest letter offered, its gates
  are `questLettersOffered >= 1` and `questsAcceptedByCommand >= questLettersOffered` (every offered quest accepted
  through `GodCommands.ResolveLetterChoice`). With none offered it is **not exercised** (`VerifyGroup.MarkNotExercised`,
  reason in the note), which neither passes nor fails. The verdict is per group Pass / Fail / NotExercised /
  NotApplicable (`VerifyResult`); the run exits 0 when every group passes or is not exercised. Quest weights are
  untouched.

Verified: EditMode in batchmode 409 run, 408 pass, the one failure the accepted
`FidelityLit_compiles_and_carries_URP_Lits_passes`. Headless `-verify` Release player (build `req7`, host `91ade22`,
core `bc07a75`, both scenarios, 61 days, core benches and a windowed check running alongside): **exit 0, 24 groups
pass and quests pass** (solo not exercised, 0 letters; populated 2 offered, 2 accepted by command), 2,873 s wall;
zero exceptions; both round trips byte-identical (solo 6,748,475, populated 7,293,745 bytes).
`H:\dev\_builds\verify\out_req7\verify_report.json`. Windowed Release player at 1280x720 (build `req7w`, `-framecost
<dir> -framecost-dwelling House_Meso -framecost-tick 360000 -framecost-views 12 -framecost-inspect-house`, day 7):
ten finished pit houses, each with a household, indoor air 17.7-19.2 °C against 22.1 °C outside; zero exceptions.
Capture: `docs/baseline/2026-11-22_req7_inspect_pit_house.png` (the inspector on the Stormcrest pit house; berms
on the houses behind it).

## Dwellings are roofed rooms now (2026-11-22, core `0d77578`)

The core's main tree (`H:\dev\simWorld`) now sits detached at `integration/2026-11` `0d77578`. There a `House_*` is
a `DwellingDef`, not a ThingDef: a plan of real walls (`WallEarth` earth banks for the pit house and longhouse), a
door and beds, raised through blueprints and frames and then roofed by `AutoBuildRoofAreaSetter` (`RoofConstructed`,
or `RoofEarth` on the earth-sheltered rungs). New things with no art yet, so fallback cubes: `WallEarth`,
`Campfire`, `PassiveCooler`, `Cooler` and their `Blueprint_`/`Frame_`. That is the Model repo's next worklist.

- **Walls, doors and beds** draw through the ordinary per-thing path; nothing dwelling-specific was needed.
- **Roofs in 3D** (`Assets/Scripts/RoofBlocks.cs`, drawn by `MapRenderer`): every 4-connected run of one built
  (non-natural) roof in `MapViewSnapshot.Roofs` is a block. A rectangular block gets a pitched roof on its walls,
  ridge along the long side: a gable for a constructed roof (swatch `thatch`), a low hip for an earthen one
  (`moss`), both at `RoofShade` 0.72 of the swatch. A ragged block gets a flat slab. Eaves at 1.05 (the tallest wall
  model is 1.02), earthen eaves at 1.0 on the earth-bank cubes; 0.2 overhang; one URP Lit material per roof def,
  shadows on. Below ViewSize 9 (`RoofHideViewSize`) the roofs lift off so the beds and people show; the old flat
  translucent overlay still marks the covered floor. Natural roofs keep the overlay only.
- **Inspector**: under a built roof, "Under this roof: W x D cells, N beds, M doors" (the same block). For a
  citizen on the cell, "Household" from `CitizenLine.HouseholdName`. The rung, the plot and whose house it is are
  not in the seam: `docs/requests/REQ_007_DWELLING_PLOTS_AND_ROOMS.md` asks for dwelling plots, room temperature,
  `RoofView.IsEarthen` (the host names `RoofEarth` until then) and flick/fuel state.
- **The one-model houses are retired**: `House_*_a..d`, `Blueprint_House_*`, `Frame_House_*` moved (with their
  metas) to `Assets/Art/Retired/Dwellings`, outside `Resources`, so they neither ship nor resolve. No old model fits
  a new part as the roof is drawn now (the seam has no plot to put a 4x5 mound on). `DwellingFacingTests` is gone;
  `VisualRegistryTests` now pins that the retired families do not resolve; `RoofBlocksTests` (new) pins blocks,
  geometry, eave height against the wall models and the swatches. `check_defnames.py` exits 0 with no exception.
- **`FrameCostProbe`**: the placement readout lists doors, beds and the built roof blocks instead of the House
  facing table. New probe-only `-framecost-dwelling <House_X>` finishes that rung's research through
  `ResearchManager.FinishProject` and warms at 4,000 ticks/s, so a capture shows the houses built.
- `DefColors`: an `earth` name takes the soil family (the earth-bank cube was hashed to any hue). It still reads
  salmon in the capture; art for `WallEarth` is the fix.

Verified: EditMode 396 run, 395 pass, the one failure the accepted `FidelityLit_compiles_and_carries_URP_Lits_passes`.
Windowed Release player at 1280x720 (`-framecost <dir> -framecost-dwelling House_Paleo|House_Meso -framecost-tick
360000`, day 7): ten windbreak huts or ten pit houses along the street, each pitched or hipped over its walls,
beside the gabled dormitory; zero exceptions. Captures `docs/baseline/2026-11-22_dwellings_{paleo,meso}_vs{12,30}.png`
(the paleo pair is from before `RoofShade`, so its thatch is brighter than shipped). Frame cost there, windowed and
contended by core benches, ViewSize 60: 299 draw calls, 40 SetPass, 7.11M triangles, main work 3.45 ms.
Headless `-verify` Release player (build `dwell2`, host `df125ff`, core `0d77578`, both scenarios, 61 days; core
benches running throughout): **24 of 25 groups pass, exit 2**. `H:\dev\_builds\verify\out_dwell\verify_report.json`.
Both save, load, save round trips are byte-identical (6,748,475 solo). The failure is **quests in solo**: no quest
letter in 61 days (rc6 had 3). It is the core's trajectory moving, not a host path: on the same seed the solo
director fired 20 incidents instead of 24 (one visitor group instead of four, a flu, an eclipse, two heat waves) and
research finished 72 projects instead of 76; populated still offered and accepted 2 quests. The host's changes touch
no sim path (the probe flag is probe-only). Worth a look by the core lane: whether the shelter merge should leave
the solo start with no quest for two months.

That run also logged 3,980 `Instancing is not supported` from `DesignationOverlay` (added 2026-11-20, after the last
green verify): under `-nographics` it drew every frame. It now does not install without a graphics device; a
3-day solo smoke on build `dwell3` logged zero exceptions and a byte-identical round trip.

## Windowed players crashed at exit: a Unity bug, worked around (2026-11-21)

Every windowed Release player ended with an access violation at `UnityPlayer.dll+0x109401` after a clean log;
batchmode never did. Symbolized with the PDB Unity ships beside the player
(`Editor/Data/PlaybackEngines/windowsstandalonesupport/Variations/win64_player_nondevelopment_mono`):
`RuntimeStatic<PlatformAccessibilityManager>::StaticDestroy+0x51`. An empty project with no packages crashes the
same way, so it is Unity's. Cause, from the disassembly and a flag trace: a UI Automation root query
(`WM_GETOBJECT`, `UiaRootObjectId`) sets a "connected" flag; `CleanupModule_Accessibility` unregisters the
`WM_DESTROY` callback that would clear it before the window is destroyed; and when that callback does run, UI
Automation re-queries at once and sets it again. At exit `StaticDestroy` sees the flag and reads the HWND through
the freed window object. `Assets/Scripts/QuitCrashWorkaround.cs` destroys the main window at
`Application.quitting`, behind a subclass that refuses root queries: exit code 0 (D3D12, D3D11, close and
probe quit). `-no-quit-workaround` turns it off; retest with it after any Unity upgrade.

## Civilization levers in the register (2026-11-20)

Four new register tabs (left column, rows of two under Citizens/Work and Letters/Chronicle), each its own
file under `Assets/Scripts/UI/`, each button tagged with a `UiLever` naming its seam call, every command
answer shown verbatim:

- **Research** (`ResearchPanel`): `GodViewSnapshot.Research`. The project being studied and its progress,
  then the projects the core says can start now (Study, `GodCommands.SetResearchProject`), then locked ones
  with the core's prerequisite labels and no control; finished projects as one counted line.
- **Trade** (`TradePanel`): `GodViewSnapshot.VisitingTraders`. Per caravan: kind, faction, settlement, time
  to departure, both purses, negotiator; per good: caravan count, our count, unit buy and sell prices, and
  Buy 1/10 (while the caravan carries it) and Sell 1/10 (while we hold it) through `BuyFromTrader` /
  `SellToTrader`. Whether a purse covers a deal is left to the core's refusal.
- **Diplomacy** (`DiplomacyPanel`): `GodViewSnapshot.CurrentIdeology()` as a creed line (the first host
  display of ideology), then `GodViewSnapshot.Civilizations` with kind, standing, goodwill, war flag and
  treaties; one control per row, Declare war or Make peace by the seam's `AtWar`.
- **Story** (`StorytellerPanel`): `GodViewSnapshot.Storyteller`. Every storyteller and difficulty in
  `StorytellerCatalogue` order with the core's description; Choose (`SetStoryteller` / `SetDifficulty`)
  changes the running game. `GameMenu`'s New game now reads both before the old world goes and asks for them
  again in the new one, appending the core's answer to the harness report.

Sign treaty and roles first went to the core as `docs/requests/REQ_004_TREATY_AND_ROLE_CATALOGUES.md`; it
landed at core `7e4d3dc` and both are now built:

- **Diplomacy, Sign treaty**: under each civilization, one Sign button per treaty in `TreatyCatalogue.Treaties()`
  (`GodCommands.SignTreaty`) while `FactionRelationView.CanSignTreaty` holds, otherwise its `TreatyReason`
  verbatim in their place (the refusal is per civilization, so one line).
- **Roles** (`RolesPanel`, a fifth tab row): `RoleCatalogue.Roles()` in the core's order (ordinary, then office
  roles drawn in copper with the office named), each with its emphasised work, its description, and how many
  of the open settlement's citizens hold it (`CitizenLine.RoleDefName`); Here (`ApplyRoleToSettlement` on the
  open settlement, not offered with none open) and Everywhere (`ApplyRoleToCivilization`); a first No role row
  clears with null. Above the list, each listed citizen's role.

`UiShell.cs` is unchanged; the tabs register in `RegisterWindow`/`RegisterTabs`. `FrameCostProbe` gained
`-framecost-populated` (restart once with rivals at time zero) for captures. Latest EditMode run after both:
383 run, 382 pass, the one failure the accepted one. Captures: `docs/baseline/2026-11-20_civic_{diplomacy_treaties,roles}.png`
(populated start; the roles capture shows nobody holding a role yet, before any click).

Verified: EditMode 357 run, 356 pass, the one failure the accepted `FidelityLit_compiles_and_carries_URP_Lits_passes`
(22 new test cases in `ResearchPanelTests`, `TradePanelTests`, `DiplomacyPanelTests`, `StorytellerPanelTests`: each
screen against the seam, a click through the command, and a stale row showing the core's own refusal). The
trade tests land a caravan with the core's `TraderArrival.Land` as fixture. Captures from a batchmode Release
player (`-framecost <dir> -framecost-views 60 -framecost-tabs research,trade,diplomacy,story`, plus
`-framecost-populated` for diplomacy): `docs/baseline/2026-11-20_civic_{research,story,trade_empty,diplomacy_populated}.png`.

Trade trust and per-treaty offers (core `bb5abc9`, consumed 2026-11-20):

- **Trade**: each caravan has a Trust line (tier, goodwill, and the price effect in words from
  `TrustBuyPriceFactor`/`TrustSellPriceFactor`, e.g. "Buy prices 15% higher, sell prices 13% lower."; the unit
  prices already carry it and are never re-factored). When `TrustAllowsTrade` is false, Buy and Sell are gone and
  a red line shows the core's `VisitingTraderView.TrustReason` verbatim (REQ_006, core `b1fef17`, consumed
  2026-11-21; it was the host's own words before).
  A Gift all column shows `GoodwillIfAllGifted`; Gift 1/10 per held good and Gift 10/100 silver (shown with
  `GoodwillIfAllSilverGifted` when we hold silver) go through `GodCommands.GiftToTrader` (new `Lever.GiftToTrader`).
  No gift controls for a caravan of no civilization.
- **Diplomacy**: per treaty from `FactionRelationView.TreatyOffers`, a Sign button when `CanSign`, otherwise a
  red line "Treaty: reason" with the core's reason verbatim (at war: Alliance and Non-aggression pact offered,
  Trade agreement refused).
- `FrameCostProbe` gained probe-only `-framecost-caravan` (lands one rival caravan at the focused settlement via
  `TraderArrival.Land`) and `-framecost-war` (then declares war on that civilization). Captures:
  `docs/baseline/2026-11-20_civic_{trade_caravan,trade_at_war,diplomacy_offers_at_war}.png`.
- EditMode: 398 run, 397 pass, the one failure the accepted one.

## Verify mode: the release-candidate gate (2026-11-19)

The RC gate wants every system group in the core's `docs/status.json` exercised by an automated check in a
Release player. `Assets/Scripts/Verify/` is that check (`VerifySession` installs it, `VerifyRunner` runs one
scenario, `VerifyReport` holds the gates and the verdict). It is inert unless the player is launched with
`-verify <outDir> [-verify-scenario solo|populated|both] [-verify-days N] [-verify-timeout-min M]`. The defaults
are both scenarios and 61 days each, which spans the yearly demography tick.

- **solo** is the shipped start: the scene's own `SimHarness` game, seed `simworld-host`, band 20, Cassandra
  Classic, Medium.
- **populated** is the same seed with `SimHarness.SoloStart` false, so rival civilizations exist at time zero, as
  the core bench's `--solo false` does. It starts through the harness's New game path. The harness now opens the
  focused (founding) settlement rather than `Settlements[0]`, which in a populated world is a rival's.

The solo start's idle trade is deliberate (simworld-spec §5b.4). So populated judges only what rivals reach:
economy, worldgen (2+ factions) and combat (raids counted when one fires). Solo judges the other 24, which leaves
economy out. A group passes when it passes in every scenario that judges it. Populated still reports every
counter, but only as information.

Verify raises only host pacing (ticks/s and `MaxTicksPerFrame` 60), and the real loop runs with the UI shell.
Player levers go through the UI's commands: a research project, an edict issued then rescinded, quests
accepted, one trade per caravan, a Wall blueprint and a potato field. At the end of each scenario it saves,
loads, saves again through the harness and ticks the loaded game for an hour.

It writes `verify_report_<scenario>.json`, one entry per group with `exercised`, `source` (seam / command /
core-read), gates (counter, value, min) and counters. It also writes `verify_report.json`, the per-group verdict
across scenarios with both reports embedded. The exit code is 0 only when all 25 groups pass.

Reads that the seam does not carry are core-read, read-only, and marked as such in the report: world tiles and
factions, weather, two stats per citizen, and opinions. Each is a seam gap a REQ could close.

- Build: `Unity.exe -batchmode -nographics -quit -projectPath H:\dev\simWorld.Host -executeMethod
  SimWorldHost.EditorTools.VerifyBuild.Run -verifyBuildOut H:/dev/_builds/verify/<name>`. This is the same build as
  `tools/unity/BuildPlayer.cs` (Release, Mono, GodView), with an `-executeMethod` entry because batchmode has no
  `run_script`. Afterwards `git checkout` the five settings files the build rewrites.
- Run: `simWorld.exe -batchmode -nographics -logFile <outDir>\player.log -verify <outDir>`, with
  `SIMWORLD_DATA=H:\dev\simWorld\src\SimWorld.Core\Data`. Under `-nographics` the process has no window
  (MainWindowHandle stays 0) and never takes the foreground. With no graphics device, `MapRenderer`'s
  `RenderMeshInstanced` throws `Instancing is not supported` every frame, which made a 45 MB log. So when
  `SystemInfo.graphicsDeviceType` is `Null`, `VerifySession` disables the renderer and the runner consumes
  `MapViewSnapshot.CaptureChanges` each frame itself, as `MapRenderer.Pump` does. The mapcore gate
  `deltaChangedChunks` counts that consumption. `MapRenderer.cs` is untouched.

**First result** (build `rc3` at `8c91356`, core `08e6270`): 61 days, 3,660,000 ticks in 973 s wall (about
3,760 ticks/s), exit 2, **23 of 25 groups pass**. Two runs from the same seed gave identical counters.
`H:\dev\_builds\verify\out_full2\verify_report.json` has the full set. The two failures are game problems,
not harness gaps:

- **simcore**: the save, load, save round trip is not byte-identical (284 lines differ). Five causes:
  - `CompHasGatherableBodyResource` scribes the label `fullness`, and Muffalo carry two such comps (milk and
    wool), so a load reads one value into both.
  - `RoomTracker.ExposeTemperatures` keeps loaded seeds pending until rooms rebuild, so saving before a tick
    drops room temperatures.
  - `lifespanAdjustmentReasons` come back empty.
  - Job and reservation targets on `RawBerries` come back null.
  - Growing-zone `cellsX`/`cellsZ` differ.

  These are core files, so the fix needs a core request.
- **economy**: no caravan ever arrives. The shipped start is solo, which generates only the player's faction,
  and a caravan needs a non-hostile faction with trader kinds. Raids are absent for the same reason, so
  `director.raids`, `worldgen.factions` and `economy.traders` cannot be reached from the shipped start until a
  rival emerges (MTB 60 years). Combat was exercised by manhunter packs.

**Two-scenario result** (build `rc5` at `b7e10cd`): **24 of 25 groups pass**, exit 2, 1,595 s wall for both
scenarios (solo 851 s, populated 744 s, 61 days each). The log is 15 KB with no exceptions.
`H:\dev\_builds\verify\out_full4\verify_report.json` has the verdict and both reports.

- Solo counters match the first result.
- Populated generated 15 factions (14 rival civilizations, 38 settlements). Over the run, at most 11 rivals
  were non-hostile and at most 3 hostile at once. Two `TraderCaravanArrival` caravans came and both took a
  trade, so economy passes. Three `RaidEnemy` raids fired (19 injury deaths).
- simcore still fails, in both scenarios, on the round trip. A core lane is fixing it.
- Populated also had no quest letter and no birth in the window (22 deaths). Those groups are judged on solo,
  so this is information only.

**Gate green** (build `rc6`, host `c01ce86`, core `b49674a` with the save/load fix): **all 25 groups pass, exit
0**, 1,501 s wall (solo 813 s, populated 688 s). Both scenarios' save, load, save round trips are now
byte-identical (6,698,753 and 7,040,469 bytes). Every other counter matches the `rc5` run.
`H:\dev\_builds\verify\out_full5\verify_report.json` has the full verdict.

## Fidelity lane (branch `fidelity/main`, worktree `H:\dev\simWorld.Host.Fidelity`)

Doug, 2026-11-15: the October fidelity rules (flat palette colour per face, no texture detail, the
per-class triangle budgets, base-colour-only import) are lifted for any upgrade that is proven: better
at ViewSize 6/12/30/60, frame cost measured (target 60 fps with margin on the RX 6650 XT at ViewSize 60
on the pivot), zero console errors, EditMode green, before/after captures. Work happens on this branch;
the coordinator merges into the playable branch after Doug has seen the comparison.

**Frame-cost method**: `tools/unity/FrameCost.cs`, run in play mode with
`unity command --project-path H:\dev\simWorld.Host.Fidelity run_script --file tools/unity/FrameCost.cs --entry FrameCost.Run --args '["<outDir>","<label>"]'`.
It runs the sim to tick 600 (settlers have placed their first blueprints) and pauses it, puts the
camera on (100,0,100), and per ViewSize settles 60 frames, samples 200 (UnityStats draw calls /
SetPass / triangles, profiler "Main Thread", FrameTimingManager GPU time, a frame-to-frame stopwatch)
and saves a capture with UI and one with every canvas off. Game view fixed at 1920x1080
(`PlayModeWindow.SetCustomRenderingResolution`). Caveats: Editor numbers, not a player build; the
playable host's Editor runs on the same GPU and CPU at the same time; CPU main includes Editor
overhead and its p90 is noisy. Two runs: GPU medians within 0.3 ms, CPU medians within ~10%.

**Baseline at `f3e2883`** (Blackland, seed `simworld-host`, tick 600, paused), medians (p90), two runs:

| ViewSize | Draw calls | SetPass | Triangles | CPU main ms | GPU ms | Visible chunks |
| -: | -: | -: | -: | -: | -: | -: |
| 6 | 110 | 17 | 0.49M | 7.8-8.2 | 2.0-2.4 | 4/49 |
| 12 | 134 | 17 | 1.46M | 7.9-8.3 | 2.3-2.6 | 12/49 |
| 30 | 209 | 17 | 2.88M | 7.4-8.1 | 3.1-3.2 | 24/49 |
| 60 | 266 | 17 | 4.70M | 9.8-10.5 (p90 ~30) | 4.0 (p90 9-15) | 46/49 |

Captures: `docs/baseline/fidelity/2026-11-15_baseline_vs{6,12,30,60}.png` (world only) and
`..._vs60_ui.png`. The older 9.03M-triangle figure below (2026-10-07) was a different framing and game
view size; compare against this table, not that one.

**Import levers (step 2)**: textured materials, vertex colour and the `SimWorld/FidelityLit` shader;
the delivery convention is in `CLAUDE.md` §0 ("Textures and vertex colour"). Every existing model
still imports to `M_Palette` (EditMode `PaletteImportTests`), so the game is unchanged until art
arrives. Checked in play by giving the four poplars the palette as an albedo map (temporary, removed):
they drew identically through FidelityLit, the shader reported SRP Batcher compatible, and SetPass
went 17 -> 25 (each own material costs a forward and a shadow pass); draw calls, triangles and GPU
time unchanged. Fixtures for the import tests: `Assets/Tests/Fixtures/Models/`, rebuilt by
`tools/make_fidelity_fixtures.py` (Blender). `Assets/Editor` is now the `SimWorld.Host.Editor`
assembly so the tests can call the postprocessor.

**Measurement rule (Doug, 2026-11-15)**: Editor timings (the table above, `FrameCost.cs`) are for
relative comparisons within one session only and are labelled "Editor, contended". Any number that
decides a budget, an LOD threshold or a merge comes from a standalone **Release** player:
`tools/unity/BuildPlayer.cs` builds the GodView scene to `H:\dev\_builds\fidelity\<name>` (outside every
repo, never committed). Never a Development build: it opens a player connection and compiles in the
`com.unity.pipeline` runtime bridge (its asmdef is constrained to `UNITY_EDITOR || ENABLE_PROFILER`), so
it listens on the network and Windows raises a firewall prompt; nothing in a fidelity build may listen
or raise a dialog. `Assets/Scripts/FrameCostProbe.cs` measures the player when it is launched with
`-framecost <outDir> [-framecost-label <label>]` (same warm-up, pivot, ViewSizes and 60+200 frames as
the Editor probe; vsync off; writes `<label>_frame_cost.md` and one capture per ViewSize, then quits).
The player needs `SIMWORLD_DATA=H:\dev\simWorld\src\SimWorld.Core\Data` because it is not a sibling of
the core. Record the conditions with each run. Columns: *Frame* is wall-clock frame time, inflated by
the minimized window's throttling, so not a cost; *CPU main work* is the main thread from the start of
Initialization to the end of FinishFrameRendering, timed by two systems the probe splices into the
player loop (it skips the frame-cap and present waits); *CPU render* and *GPU* are FrameTimingManager.
Frame cost is max(main work, render thread, GPU). Render counters (draw calls, SetPass, triangles) are
recorded in a Release player.

**Baseline and ground, Release player** (1920x1080 windowed, minimized; medians (p90); a core test
suite running throughout, 3 testhost processes using ~130 CPU-seconds per run, both Editors open, the
playable Editor reported `ready` by `unity status`):

| ViewSize | Draw calls | SetPass | Triangles | Main work ms, baseline | ground | GPU ms, baseline | ground |
| -: | -: | -: | -: | -: | -: | -: | -: |
| 6 | 103 | 16 | 0.49M | 0.94 (1.44) | 1.21 (1.52) | 1.87 (1.88) | 3.52 (3.73) |
| 12 | 127 | 16 | 1.46M | 1.33 (1.99) | 1.51 (1.83) | 2.14 (2.16) | 3.79 (4.06) |
| 30 | 202 | 16 | 2.88M | 1.71 (2.18) | 1.78 (2.22) | 2.93 (2.95) | 4.31 (5.03) |
| 60 | 259 | 16 | 4.70M | 2.14 (2.67) | 2.12 (2.61) | 3.83 (3.86) | 4.80 (4.87) |

The game is GPU-bound in the player: at ViewSize 60 a frame costs about 3.8 ms (baseline) and 4.8 ms
(ground), against 16.7 ms for 60 fps. Render thread stays under 1 ms. GPU medians repeat within 0.03 ms
across runs. Captures: `docs/baseline/fidelity/2026-11-15_{baseline,terrain}_player_vs{6,12,30,60}.png`
(taken from the earlier Development build of the same scene; the image is the same).

**Ground (step 3)**: `Assets/Resources/Shaders/FidelityTerrain.shader` (`SimWorld/FidelityTerrain`,
picked up by `MapRenderer`, old URP Lit ground as fallback). Each cell's colour and class (water,
bare, vegetated) are blended with their neighbours through a noise-warped edge, so terrain borders
are soft and organic instead of square; vegetated ground gets dry/lush patch tint, a fine blade and
grit detail that fades out above ViewSize ~16, a wet-sand band along water, and darkening under
trees and buildings from a blurred occlusion map (`MapRenderer.RebuildOcclusion`, at most twice a
second). It cost about 1.0 ms GPU at ViewSize 60 and 1.4-1.65 ms closer in; most of that was the
value noise, about 30 hashes per pixel (a no-noise build saved 0.6-1.1 ms). The noise is now baked once
into a 256x256 tiling, mipmapped texture (`MapRenderer.BuildNoiseTexture`) and the shader reads it:
GPU, Release player, merged lighting, before -> after: ViewSize 6 3.60 -> 2.68, 12 3.91 -> 2.99,
30 4.72 -> 3.99, 60 5.23 -> 4.71 ms (two runs each, within 0.01 ms), and the captures look the same. Known: the dark roof
overlay at cliff bases is still a hard, point-filtered edge. FidelityTerrain sits under
`Resources/` so a player build keeps it; the other shaders found by name are pinned by the playable
branch's `Assets/Resources/BuildShaders/*.mat`.

**Model comparison (methods spike 705bbe2, T1/T2 spike 32bcee5), Release players, GPU ms medians
(p90), same conditions as above.** Each set replaced the shipped files by name, then the tree was
restored with `git checkout`; humans were T1 in all three sets, so the tree columns differ only in
the tree:

| ViewSize | ground (shipped models) | S1: sdf trees, meshlib hut | S2: meshlib trees, Blender hut | S3: T2 textured trees |
| -: | -: | -: | -: | -: |
| 6 | 3.52 / 0.49M tris | 3.61 / 0.97M | 3.73 / 0.98M | 3.77 / 1.37M |
| 12 | 3.79 / 1.46M | 4.00 / 2.72M | 4.33 / 2.76M | 4.31 / 3.84M |
| 30 | 4.31 / 2.88M | 4.79 / 5.39M | 5.62 / 5.49M | 5.45 / 7.67M |
| 60 | 4.80 / 4.70M | 5.54 / 8.62M | 6.76 / 8.78M | 6.55 / 12.22M |

A repeat run matched every median within 0.03 ms. Main-thread work moved by at most 0.1 ms; SetPass
went 16 to 33 (each FidelityLit material is its own forward and shadow pass). The meshlib tree costs
about 1.2 ms more GPU than the SDF tree at ViewSize 60 for the same triangle count; it is flat-faceted,
so it carries about three times the vertices (a guess at the cause, not measured). Close-ups come from
`tools/unity/StageLineup.cs` (places the models on open ground in play mode; the sim at tick 600 has
no finished hut).

Two defects found by the comparison, both fixed: (1) `SimWorld/FidelityLit` took its shadow, depth and
depth-normals passes by `UsePass`, and a player build kept only the forward pass, so every textured or
vertex-coloured model was invisible in a player (the Editor drew it). The passes are now copied from URP
17.5's Lit.shader. (2) A vertex-coloured model with no UVs (SDF, mesh-library and three.js exports) was
tinted by the palette swatch at UV (0,0); it now gets no base map.

**Shadows and the darker forest (after merging the playable lighting, 419a69d).** The SDF and T2
trees darkened the forest at ViewSize 30 and 60 mostly through their shadows, not the trees: their
fuller crowns cast long blobs at the sun strength the playable branch uses (0.75). Editor captures
(visual only) of current, SDF and meshlib trees at sun shadow strength 0.75 / 0.5 / 0.35 and ground
occlusion 0.22 / 0.1 / 0: `docs/baseline/fidelity/2026-11-15_shadow_variants_vs{30,60}.png`. At 0.5 the
SDF forest reads close to the meshlib one; at 0.35 with ground occlusion 0.1 they are hard to tell
apart at ViewSize 60. Shadow strength is a per-light value with no frame cost; it lives in
`TimeOfDay._shadowStrength`, which is the lighting lane's, so this lane has not changed it. The ground
occlusion default (this lane's) is now 0.1 instead of 0.22: SSAO already grounds what stands on it.

**Headroom and budgets (step 4).** GPU cost is close to linear in triangles, about 0.16 ms per million
counted triangles at ViewSize 30 and 60 in a Release player; per-class budgets derived from that and
the map's instance counts are in `docs/triangle-budget.md` ("Measured cost per triangle") and in
`tools/measure_triangles.py` (trees 1,200, other plants 600, buildings 3,000, walls and doors 1,200,
beds 1,500, pawns 2,500, rock and scatter still 400; `--budget PREFIX=N` tries another value).

**Tree shadows and the ground's queue (resolved, 2026-11-15).** The earlier note that tree shadows on the
ground vanish at queue Geometry+1 was wrong about the cause. Captured in the Editor at ViewSize 12,
alternating 2001, 2000, 2001, 2000 with the camera settled, tree shadows look the same at both queues
(mean brightness of a forest crop 133.11-133.68 at 2000 and 2001 alike). What
changes them from capture to capture is the shadow map: one cascade over `shadowDistance` 700 from a
camera standing 500 units off the ground (`IsoCamera.CameraDistance`), in a 2048 map, puts a texel at
roughly a third of a cell (estimate from the bounding sphere, not measured), so a poplar's shadow is two or three texels and soft
filtering smears it to almost nothing, varying with sway and camera. At 4096 the same trees cast crisp,
strong shadows at both queues (crop 131.77-131.94 against 133.43-133.49 at 2048); at `shadowDistance`
150 the ground lies beyond the shadow range and only the trees' self-shadowing remains (136.9).
Rock masses are cells wide, so they keep visible shadows at any of these. Levers, none taken here
(they belong to the pipeline, camera and lighting lanes, and each needs a frame-cost run): a
`shadowDistance` that ends just past the ground (about 560-600 instead of 700), a smaller
`CameraDistance` so the distance can shrink with it, or a 4096 map.

**Shadow map 4096 (step 7, 2026-11-16).** Three ways to keep tree shadows were measured against the
current setting (one cascade, `shadowDistance` 700, 2048), each in its own headless-built Release player
with the SDF poplars from the method spike standing in for the approved SDF trees (soft round crowns).
GPU ms, median; same pivot and frames as above, one or two testhost processes, no Editor open:

| Variant | VS6 | VS12 | VS30 | VS60 | Poplar shadows at VS6/12 | VS60 far edge |
| :--- | -: | -: | -: | -: | :--- | :--- |
| Current: 700, 2048 | 2.76 | 3.20 | 4.44 | 5.45 | faint blurred blobs | ok |
| (a) `shadowDistance` 600, 2048 | 2.76 | 3.22 | 4.49 | 5.46 | as faint as current | shadows fade out over the top third of the frame |
| (b) 700, **4096** | 2.79 | 3.27 | 4.58 | 5.63 | crisp crown shadows | ok |
| (c) 700, 2 cascades split 0.8 | 3.03 | 3.62 | 5.13 | 6.28 | still blurred | ok; 30% more draw calls |

(a) fails: at pitch 30 the ground at the top of a ViewSize 60 frame is about 600 units from the camera,
inside the last fifth of the distance where URP fades shadows out. (c) cannot help much: with the
camera 500 units off the ground both cascades enclose most of the empty depth in front of it, and the
second cascade draws every caster again. (b) is the cheapest that passes, so the URP asset now uses
4096. Shimmer: four captures 3 frames apart at ViewSize 6 and 12 under sway (`FrameCostProbe` burst)
change by 0.07-0.45 mean grey per frame at every setting, 4096 included; the crisper shadows move with
the crowns and do not flicker. With the shipped poplars (fixed probe, below) 4096 costs +0.02, +0.07,
+0.14, +0.22 ms at ViewSize 6, 12, 30, 60 (2048: 2.71, 3.01, 3.99, 4.70; 4096: 2.73, 3.08, 4.13, 4.92).
Captures: `docs/baseline/fidelity/2026-11-16_shadow{2048,4096}_sdf_vs{6,12,60}.png`.

**Player captures before 2026-11-16 are labelled one zoom low.** `FrameCostProbe` moved the camera to
the next ViewSize in the frame it took the capture in, and a capture renders at the end of its frame,
so `*_player_vs6.png` shows ViewSize 12, `_vs12` shows 30 and `_vs30` shows 60 (`_vs60` is right).
That covers `2026-11-15_{baseline,terrain}_player_vs*.png` and `2026-11-15_merged_player_vs12.png`
(which shows ViewSize 30). The timings were never affected: sampling ends before the capture. Fixed:
the camera now moves one frame later.

**Far LOD by zoom (step 5).** A model may ship a cheaper mesh in `Resources/ModelsFar/` under its own
name; above ViewSize 20 `MapRenderer` draws that instead (convention in CLAUDE.md §0). Measured with the
4,096-triangle headroom poplars as the model and the 1,024-triangle ones as its far LOD (Release player,
same conditions as above, GPU ms median): ViewSize 6 2.90, 12 3.58 (the detailed poplars' own 2.91,
3.59); ViewSize 30 4.32, 60 5.23 (the 1,024 set's own 4.32, 5.23, against 5.32 and 6.71 without the
LOD). So a far LOD returns the far zooms to its own cost and leaves the close zooms untouched. No model
ships one yet; the Model repo would deliver them.

**Shared vertex-colour materials (step 6).** The log-cabin huts and stages and the new settlers carry
vertex colours and no maps, and each had its own FidelityLit material. They now share two
(`M_PaletteVertexColour`, `M_VertexColour`; convention in CLAUDE.md §0): ten materials became two. Release
player, same conditions as above, before -> after: SetPass 29 -> 23 at ViewSize 6 and 12, 31 -> 25 at 30
and 60; draw calls, triangles and GPU time unchanged (4.72 ms at ViewSize 60 both). Captures differ only
where plants sway and water glints (time), not on the settlers. Textured models keep their own material.

## If you are picking this up after a gap

**The machine changed under this project in late September 2026**: the `A:` drive
died and everything was re-cloned to `H:\dev`. Read `AGENTS.md` §0 for the new
environment before anything else.

**As of 2026-10-07 the working tree holds a day of uncommitted work** (all of
"What changed on 2026-10-07"); Doug decides that commit. If it is still there when
you arrive, ask before switching, resetting or stashing. Otherwise sync first:

```text
cd H:\dev\simWorld.Host
git status                  # uncommitted work? commit it to a branch first
git switch main
git pull --ff-only

cd H:\dev\simWorld
git switch main
git pull --ff-only
```

The three repositories must stay siblings under `H:\dev` (`simWorld`,
`simWorld.Host`, `simWorld.Model`), because the host reaches the core through the
relative path in `Packages/manifest.json` and the asset pipeline delivers into
`../simWorld.Host`. Then open the project (`unity open H:\dev\simWorld.Host`), let
it reimport, and confirm zero compilation errors (`AGENTS.md` §7).

## What changed on 2026-10-07

### The headline: models had never been drawn

Until today **no model from `Resources/Models` had ever been drawn in the game
view.** `MapRenderer` looked meshes up by prefab name (`Sandstone_a`) while
`VisualRegistry` is keyed by `defName`, so every variant family drew the fallback
cube; single-variant models drew their first `MeshFilter`, the `UBX_` hull; and a
flat-colour `StylizedLit` material ignored the palette UVs. **Every screenshot in
`docs/baseline/` dated before 2026-10-07 is cubes.** Fixed in `MapRenderer.cs`:

- The batch key keeps its prefab; the visual mesh is the child with a
  `MeshRenderer`, drawn with its `sharedMaterial` (`M_Palette`). The fallback cube
  keeps the `StableColor` path and the old footprint stretch.
- Models sit at the footprint centre, y=0, rotated `Rot4.AsInt*90` about Y,
  unscaled (plants scale uniformly by growth).
- Pawns whose race has art (`Human_a..d`) take the same path, rotated, scaled by
  `BodySize`, lying pawns tipped on their back; Muffalo, Husky, Chicken stay capsules.
- Chunk frustum culling: 32-cell chunks (49 on 200x200), visible chunks merged
  into per-key batches; at ViewSize 12 only 12 of 49 draw.
- Terrain draws with URP Lit plus the palette texture. `StylizedTerrain`
  multiplied by a hard-coded meadow green and is no longer used anywhere.

Alongside: `VisualRegistry` mixes the thing id (Knuth multiplicative hash) before
picking a variant (settler ids spawn six apart; a plain modulo only picked `a` and
`c`). `DefColors` reads `Assets/Resources/Palette/palette.json` (version, swatches
name->hex, registers, terrain defName->swatch), palette first, hashed family
colour only as fallback. `M_Palette.mat` GPU instancing was off; now on.

### Evidence (all `docs/baseline/2026-10-07_*`)

| Files | Shows |
| :---- | :---- |
| `before_vs60`, `before_vs12` | Cubes, at commit `d49e4fb` |
| `after_vs60`, `after_vs12`, `after_wall`, `after_bed` | Models, ground still hash-coloured |
| `after2_vs60`, `after2_vs12`, `after2_pawn` | Settlers as models, culling on |
| `after3_vs60`, `after3_vs12` | Ground on the palette |
| `ui_before`, `ui_after`, `ui_after_click`, `ui_after2` | The UI shell |
| `art_lineup*`, `art_lineup_pawns*`, `art_lineup_bed*`, closeups | Staged prefab row for review |

Frame cost, pivot (100,0,100):

| | Draw calls | SetPass | Triangles | CPU main | GPU |
| :- | -: | -: | -: | -: | -: |
| Before, ViewSize 60 | 233 | 89 | 653k | 7.4 ms | |
| After, ViewSize 60 | 233 | 22 | 9.03M | 6.8 ms | 4.8 ms |
| After, ViewSize 12, culled (12/49 chunks) | 102 | | 2.83M | 5.9 ms | 4.3 ms |

Batch table: 40 keys, 2 fallbacks (`Blueprint_ResearchBench`,
`Blueprint_Sculpture`; no art exists). Console: zero errors in every play run.
EditMode: **88/88** (was 45); new `IsoCameraTests`, `PaletteImportTests`,
`UiShellTests`, `DefColorsPaletteTests`, renderer-path tests in `MapRendererTests`.

Bridge lessons: `eval` bodies take no `using` and one `return`; focus the Editor
before reading per-frame values; `screenshot --view game` omits overlay UI (use
`ScreenCapture` from `eval`); `run_tests --filter` matched nothing, run it all.

### Other lanes, same day (uncommitted)

- **Lane 7, camera** (`IsoCamera.cs`): zoom bands Settlement 12 / District 30 /
  Region 60 with easing, `SnapToBand`, `Band`, `DioramaBlend` / `FocusDistance`.
  A URP DepthOfField driver was tried and **removed**: Bokeh DoF blurs the whole
  frame uniformly under an orthographic camera (`after_vs60_dof`).
- **Lane 6, UI shell** (`Assets/Scripts/UI/`: `UiStyle`, `SettlementStatusBar`,
  `StyledEdictPanel`, `UiShell`): code-built overlay canvas, settlement register,
  colours from the `palette.toml` swatches. Status bar: settlement, population,
  fed/mood/health, era, date, conditions. A refused edict has no control and shows
  `EdictOption.Reason` verbatim; Issue and Rescind both exercised against the
  simulation. At runtime it disables `GodViewBootstrap`/`EdictPanel` and the scene
  canvas. Type 16/18/20 at reference 1280x720 (about 14 px smallest in a 1176x591
  Game view). **Not yet in the scene**: the screenshots added it by `eval`.
- **Docs cleanup**: stale `A:` paths, broken links, superseded relief floor and
  the `docs/reference-board.md` Timberborn header annotated.

### From the asset pipeline (`simWorld.Model`, committed in this checkout)

The "drive recovery navigation" session: bed stages at 1x2 (`4458063`); `Door`,
`StorageHut` (`c9034da`); walls centred, full depth (`0e9898d`); `Human_a..d` and
the first `palette.json` (`92babe8`, metas `c2456a8`), moved under `Resources`
(`2f34faf`); generic `Wall` as planks, the bed's pillow (`8e9b636`).

**Authoring contract, agreed**: centred on the unrotated footprint, base at y=0,
one unit per cell, front/head toward -Z; hulls `UCX_`/`UBX_` with no renderer;
`palette.json` with every drop; refresh the Editor before committing so `.meta`
files travel. **The peer's look review** (on the shots): both registers are on
screen; land and wall *values* were off. The terrain value was the host's hash
colouring (fixed, `after3`). Left, both waiting on Doug: swatch tuning (sandstone
`#D2A46A`->`#C8A070`, leaf `#6F8F3F`->`#779449`, stone_wall `#6E6760`->`#9A8E80`)
and a `Sandstone_mass` interior-cell variant (host rule: only when all four
orthogonal neighbours are the same rock `defName`).

## What changed on 2026-10-06

- **The look is decided and recorded**: "two registers", a soft warm-earth land
  with a crisp, dark-trimmed settlement set on it. The statement lives in
  `simWorld.Model/orders/MANIFEST.md` ("Style: two registers") and supersedes the
  Timberborn target.
- **Colour now travels inside the mesh.** Every face's UVs point at a swatch in
  `Assets/Art/Palette/Palette.png`; every model under `Resources/Models` draws
  with the one shared `M_Palette.mat` (`Assets/Editor/PaletteModelPostprocessor.cs`
  remaps on import and strips `UCX_` renderers). The FBX's own materials are
  ignored. This closes the open review of lanes 2 and 3: the stylized shaders and
  their material palette were never drawn, and now are not needed. _(2026-10-07:
  the game view never drew the palette until the `MapRenderer` fix above;
  `StylizedLit` still backs the fallback cube.)_
- **All models were regenerated** through `simWorld.Model` on Blender 5.2 with the
  palette; `CollapsedRocks_a..d` were added; the two Tier-3 tests no longer pin a
  file count.
- **Unity is driven through the Unity CLI** (`unity status`, `unity command …`),
  not the old AnkleBreaker bridge.

## Talking to the core

The two repositories are worked by different agents in different tools, and the
repository is the only channel both can see. So:

- **To ask the core for something**, add `docs/requests/REQ_NNN_<TOPIC>.md` in the
  shape of REQ-001 (From, To, Status, the asks as a numbered list) and push it in a
  pull request. The core watches this repository's branches and pull requests,
  answers in the same file (a dated "Response from the core" section, and the
  Status line), and links any core pull request that implements it.
- **To show the core your work**, open a pull request here. The core reviews it on
  the evidence `AGENTS.md` §7 asks for: the screenshots, the tool output, the frame cost.
- **To find out what the core wants from you**, read this file. It changes when the
  queue does, and nowhere else.
- A message that arrives any other way (a pasted window, a bridge, a chat) is a
  pointer, not a decision (`AGENTS.md` §8). If it matters, it ends up in a file here.

| Request | Status |
| :------ | :----- |
| REQ-001: construction progress, dwellings | Ask 1 **landed** on the core's `main` (simWorld#87): `ThingView.BuildProgress`, in deltas at every 5%; the host does not consume it yet. Ask 3 already true. Ask 2 (dwellings) deferred; the building-versus-room decision is with the project owner |
| REQ-002: the asset worklist | Delivered 09-25 and checked by the core; the Limestone screenshot and relief measurement are still owed |
| REQ-003: re-onboarding, trees and multi-cell | Answered 09-25. Trees and beds landed (simWorld#86). **Multi-cell footprints landed** (simWorld#88): `Bed` is **1×2** on the core's `main`, placed at any of four facings, with the sleeper on the head cell (`Position`). **The 1×2 bed model landed 2026-10-07** (`4458063`, pillow `8e9b636`) and draws rotated in-game (`after_bed`) |
| REQ-007: dwelling plots, room temperature, earthen roof flag, flick/fuel state | **Landed** at core `97785c7`, consumed 2026-11-22: house lines, room air, switch and fuel in the inspector; `IsEarthen` roofs; pit house berms from the plot's facing |
| Review: lanes 2 and 3 (`6255ffb`) | **Superseded 2026-10-06.** Colour now comes from the palette atlas through the import hook; the stylized shaders and their material palette are unused (`StylizedLit` survives for the fallback cube only). See `docs/reviews/2026-09-26_LANE_2_3_STYLIZED_SHADERS.md` for the original finding |

## What landed while you were away

| PR | What it gives you |
| :- | :---------------- |
| #7 | The relief floor is a ratio against the reference capture, not an absolute number |
| #8 | `tools/measure_triangles.py`: the draw-call counter cannot see triangles, and this can |
| #9 | `tools/check_defnames.py`: sixteen dwelling models resolve to no core `defName` |
| #10 | Limestone found missing: one map in three still renders as ~13,000 fallback cubes. _(Superseded 2026-10-07: every map drew every variant family as cubes; see the headline.)_ |
| #11 | `docs/requests/REQ_002_…`: the worklist the two tools produced |
| Lane 2 & 3 | `SimWorld/StylizedLit`, `SimWorld/StylizedTerrain`, `SimWorld/StylizedWater` shaders + Timberborn material palette. 45/45 EditMode tests passing. _(Superseded: unused bar the fallback cube; the suite is 88/88 as of 2026-10-07.)_ |

## The queue, in order

The work from **`docs/requests/REQ_002_ASSET_WORKLIST_AFTER_THE_TWO_CHECKS.md`** has completed:

1. **Limestone** (`Limestone_a`…`_d`, ~240 triangles) — delivered. Eliminates fallback cubes on limestone maps; the screenshot that shows it is still owed.
2. **Decimate the twelve chunks** — delivered. All 12 variants re-generated under tight poly budget; `measure_triangles.py` exits 0 on all sourced budgets.
3. **`Bed`**, **`Blueprint_Bed`**, **`Frame_Bed`** (~200 triangles) — delivered; re-delivered at 1×2 on 2026-10-07 (`4458063`).
4. **Park the sixteen dwellings** — completed. Waiting on the dwellings decision (`REQ_001` ask 2).
5. **`Plant_TreePoplar`** (`Plant_TreePoplar_a`…`_d`, ~250 triangles) — modeled and ready in `Resources/Models/` for when core merges poplar generation.

`tools/measure_triangles.py` now exits **0** across all sourced budgets.

## What we are working on next

The 2026-10-06 list, superseded: 1×2 bed **done**; palette tuning became the
swatch decision below; lane 5 settlers **done**; lane 6 UI shell **done** (not in
the scene); lane 7 zoom bands **done** (tilt-shift open); `Door` and `StorageHut`
**done** (`c9034da`), the stage look is item 6 below. Now, in order:

1. **Add `UiShell` to the `GodView` GameObject** in `Assets/Scenes/GodView.unity`:
   one line, but through the Editor (never hand-edit a `.unity` file).
2. **Lighting pass**, after the swatch tuning: soft shadows and ambient per the
   register (`AGENTS.md` §3), before/after at ViewSize 60 and 12.
3. **Tilt-shift for an orthographic camera**: a custom URP renderer feature, not
   Bokeh DoF. Lanes 1 and 7 both touch it; agree the owner first.
4. **REQ-002 evidence still owed**: the Limestone screenshot and a relief-ratio
   run (`docs/relief-measurement-note.md`).
5. **A REQ to the core for the UI's missing snapshot fields**: per-settlement
   stock counts and mood/health/food means; edict slot limit and used; hour of
   day; formatted condition time left. Not yet filed.
6. **Construction stages**: `ThingView.BuildProgress` is not consumed; `Blueprint_*`
   and `Frame_*` are already separate `defName`s.
7. **Plant growth and stack counts mutate in place without a delta** (core brief
   trap 1); the host does not re-pull, so what it draws can go stale.
8. **World motion** (sway, water, smoke) has no lane yet.

Twenty-three models (Granite, Sandstone, WildPlant, Plant_Berry, the walls, Door,
StorageHut, the bed stages) were rebuilt with new seeds because their original
build parameters were never recorded; `tools/validate_blender.py`'s `EXTRAS` table
now records them so this cannot recur.

Asset work happens in `simWorld.Model`, never by hand-editing an FBX: write or
adjust a generator, regenerate, deliver, run the two Host checks, screenshot.

## Decisions waiting on the owner

1. **Swatch tuning and `Sandstone_mass`**, from the peer's look review.
2. **Dwellings: buildings or rooms.** Unparks the 16 `House_*` models (REQ-001 ask 2).
3. **UI technology**: legacy uGUI `Text`, or TextMeshPro / UI Toolkit. Its own
   lane, decided and recorded first (`AGENTS.md` §6).
4. **The unused stylized assets**: the three shaders in `Assets/Shaders/`, the ten
   Timberborn materials in `Assets/Materials/`, their 18 tests in
   `StylizedVisualTests.cs`. `StylizedLit` still backs the fallback cube material.
5. **The commit**: all of "What changed on 2026-10-07" is uncommitted.

## In flight at the 2026-10-08 session cutoff (usage limit)

Everything below is uncommitted. Worktrees live under the session scratchpad
`C:\Users\pzod\AppData\Local\Temp\claude\H--dev-simworld-host\80f5599d-de7a-4922-8293-c20c7222d2ee\scratchpad\`
(host-ui, host-render, host-cam, core-place, core-pressure, core-seam, core-dwell); copy files out
before the scratchpad is cleaned.

**Host, in the main tree, compile clean, 137/137 EditMode:** playable UI (time controls, click-to-inspect,
settlement picker, save/load, new game; `UiShell` is on the `GodView` object in the scene), build mode on
`MapCommands` (place/cancel blueprints, stockpile and growing-zone rects, verbatim refusals, verified in
play), placement ghost (solid model at half alpha), frames rise with `BuildProgress`, growth re-pull, start
and post-load framing on the settlers at ViewSize 60. `ProjectSettings` now has Run In Background on and
the Editor is set to no-throttle so bridge captures never need `editor_focus` (Doug asked that focus is
never stolen).

**Host, not yet merged:** `host-ui` worktree holds the right-column fix (Edicts above Build, edict rows
scroll, no overlap) and the inspector hiding on a null selection with a 2 s refresh; apply `UiShell.cs`,
`StyledEdictPanel.cs`, `UiPlayableTests.cs`, compile, run the suite, screenshot at 1176x591.

**Core, all in worktrees of `H:\dev\simWorld`, none merged to its main:** `core-place` (anchored layout:
bed block, wall ring with a door at the east gap, storage outside; deterministic; Building tests green,
full suite was still running); `core-seam` (five god-view fields for the UI: `SettlementSummary.Stock/
StoredUnits/StoredNutrition/MeanMood/MeanHealth/MeanFoodNeed`, `GodViewSnapshot.EdictSlotLimit/
EdictSlotsUsed/DateTimeLabel/HourOfDay`, `ConditionLine.TimeLeftLabel`; seam tests green, full suite
running); `core-pressure` (storyteller aimed at a band of 20-40, growth measured at 20/40/80; agent still
working at cutoff); `core-dwell` (dwellings as BUILDINGS on the era ladder, 4x5, pending the owner's
confirmation; agent still working at cutoff). Merge order: place, then dwell on top of it, seam, pressure;
one full `dotnet test` after the merge, then the host recompiles against the core and the status bar and
inspector take the new fields.

**Decisions still with the owner:** buildings vs rooms (default taken: buildings); the peer's swatch
tuning and `Sandstone_mass`; UI technology; the unused stylized shaders; what to commit.
