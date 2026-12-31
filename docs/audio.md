# Audio

The game's sound: one self-installing component, a table, five volume groups, generated clips, and situational
music. Code in `Assets/Scripts/Audio/`, clips in `Assets/Audio/Resources/SimWorldAudio/`, the generators in
`tools/audio/generate_sounds.py` (effects, ambience, the title pad) and `tools/audio/generate_music.py` (the music
loops), tests in `Assets/Tests/EditMode/AudioTests.cs` and `MusicTests.cs`.

## Architecture

| Part | File | What it does |
| --- | --- | --- |
| `AudioDirector` | `AudioDirector.cs` | A MonoBehaviour that installs itself after the scene loads (`RuntimeInitializeOnLoadMethod`, no scene edit), survives loads, owns 12 pooled one-shot voices and one looping source per bed. Adds an `AudioListener` only if the scene has none. |
| `UiSound.Play(UiCue)` | `AudioDirector.cs` | The UI's static, allocation-free door. A no-op with no director (EditMode, tools). |
| `CueTable` | `CueTable.cs` | One row per `SoundCue` and per `LoopBed`: clip name, group, gain, rate limit, priority, pitch jitter, duck. |
| `AudioVolumes` | `AudioVolumes.cs` | Per-user volume per group in `PlayerPrefs` (`simworld.volume.master`, `.music`, `.ambience`, `.world`, `.ui`), cached like `HostOptions.DayNight`. |
| `CueLimiter` | `CueLimiter.cs` | Per-cue minimum interval and a burst cap (2 world sounds in 0.6 s; urgent cues, priority 75 and up, always pass). |
| `GameSounds` | `GameSounds.cs` | Pure detection: `Detect(before, after)` over two `GameSoundState`s (letters, chronicle, era, alerts), `SpeedCue`, `NewlyBuilt`. |
| `AmbienceMix` | `AmbienceMix.cs` | Pure: bed levels from the light's hour, outdoor air, camera ViewSize, storm, rain. |
| `MusicDirector` | `MusicDirector.cs` | Added by `AudioDirector` beside itself. Two looping sources, an equal-power crossfade between them, volume = track gain x fade x Music group x the director's duck. |
| `MusicChoice` | `MusicChoice.cs` | Pure state machine: which `MusicTrack` a `MusicSituation` asks for, with minimum hold, bands and a danger release. No Unity, so its tests run outside the Editor. |
| `MusicFacts` | `MusicFacts.cs` | The god snapshot's music facts (era, great work, threat ticks, alerts, conditions, town lost) and pure `Danger`, `Hardship`, `Celebrates`. |

**Groups are code, not an `AudioMixer` asset.** Unity has no public API to create a mixer or expose its
parameters at runtime; that is done in the Editor's mixer window, which this lane could not open. A voice's
volume is `gain x group x Master x duck`, recomputed each frame from cached floats. To move to a real mixer later,
author `Assets/Audio/SimWorld.mixer` with the five groups and set each source's `outputAudioMixerGroup` by its
`CueSpec.Bus`; nothing else changes.

**Reads, never in the tick.** The director compares the god snapshot the UI shell already took
(`UiShell.LatestSnapshot`, every 0.5 s) with the one before; reads the pacer's `Paused` and `TicksPerSecond`
each frame; and every 4 s reads the open settlement's finished buildings (`MapViewSnapshot.CaptureBuildings`) and
outdoor air (`TemperatureAt`). A first look, a load (a jump over 30,000 ticks) or time running backwards is silent.

**Stacking.** At most 3 cues per refresh, most important first. The raid horn replaces the threat bell; any
specific event replaces the plain news chime. The era fanfare ducks music, ambience and other world sounds to 0.35
(the raid horn to 0.55, threat, death and fire to 0.7 to 0.75) for most of its length, down in 0.08 s and back up
over 0.8 s. When all 12 voices are busy, a cue steals the least important one if it outranks it.

## What sounds, from where

| Cue | Source on the seam |
| --- | --- |
| `LetterInfo` / `LetterChoice` / `LetterThreat` | A new `LetterView.LetterID`: `ThreatBig`/`ThreatSmall` threat; `IsChoice` or `AcceptQuest` choice; otherwise info |
| `EraReached` | `Era.CurrentEraDefName` changes, or an `EraReached` letter |
| `ResearchDone`, `Death` | Their letter kinds; `Death` also a `ChronicleKind.Death` line |
| `Raid` | Chronicle incident `RaidEnemy` or `ManhunterPack` |
| `Trader` | Chronicle incident `TraderCaravanArrival` |
| `Birth` | Chronicle event line starting `Birth: ` (the family manager's wording) |
| `Fire` | `Alert_FireInHomeArea` appears in `Alerts` |
| `BuildingDone` | A `BuildingView.IsComplete` building not complete 4 s before |
| `TimePause` / `TimeResume` / `TimeFaster` / `TimeSlower` | The pacer (`SimHarness`) changes |

Ambience: birds and breeze by day, crickets on a warm night (`TimeOfDay.TargetHour`, so with day and night off it
stays day), a winter wind below about 5 C, wind rising with ViewSize 12 to 60 and with a `Flashstorm`. Rain is built
and mixed, and follows `GodViewSnapshot.AmbienceAt(tile).RainRate` (core PR #163), read with the map every 4 s;
snow is silent (the bed is drops on a hiss).

## Music

The owner's direction: music stays generated (Dec 7), and gets "additional, atmospheric/situational" tracks
(Dec 27). Six loops, chosen by what the player is looking at, crossfaded, never cut:

| Track | Clip | Plays when (first that holds wins) |
| --- | --- | --- |
| `Title` | `music_pad` (the old bed) | No game running (`ContentLoaded` false): the menu. |
| `HardTimes` | `music_winter` | The town is lost (`TownLost`). |
| `Tension` | `music_tension` | Danger near: `Alert_WarPartyComing` or `Alert_FireInHomeArea` up, or a `ThreatBig`/`ThreatSmall` letter, or a `RaidEnemy`/`ManhunterPack` chronicle line, that arrived in the last 8 game hours. |
| `Celebration` | `music_celebration` | For 64 s after a new age (`Era.CurrentEraDefName` changes) or the great work turning `Finished`, between two consecutive looks (not across a load). |
| `HardTimes` | `music_winter` | Outdoor air at or below 0 C (until it is back above 4 C), a `ColdSnap` or `Drought` condition, or `Alert_StarvationColonists`. Low food alone is not hard times. |
| `Night` | `music_night` | The light's hour is night: `AmbienceMix.NightAmount` above 0.65 (until below 0.35). With day and night off it stays day, as the ambience does. |
| `DayA` / `DayB` | `music_day_a` / `music_day_b` | Otherwise. The two voices take turns: each plays 140 s (about two passes) before the other, and each new day opens with the voice the last did not end on. |

**Holding, so it never flaps.** A calm change (day to night, the thaw, a celebration ending, the danger over) waits
until the playing track has had 45 s. Danger and celebration cut in once the playing track has had 6 s. Tension holds
until no danger has been seen for 20 s. The menu and a load switch at once. Fades: 2 s into tension, 2.5 s into a
celebration, 3 s to and from the menu, 6 s between calm moods; no fade is longer than the 6 s gap, so a fade always
finishes before the next change can start. A new track starts from its top. None of these numbers is sourced; they
are a first guess for the owner's ear, pinned in `MusicTests` as bands, all constants at the top of `MusicChoice`.

**Levels.** The loops are made at matched loudness (RMS -18 dBFS by day, -20 for night and winter, -17 for tension
and celebration, peaks under -1 dBFS) and imported with Normalize **off**, so the crossfade keeps the level. Track
gains are in `MusicTracks` (0.85 each, 0.5 for the title pad, which is a Normalize import about 4 dB hotter). The
Music slider (`AudioVolumes`, default 0.35) and Master scale it; the era fanfare and raid horn duck it as before.
The old `LoopBed.Music` row stays (its clip is the title) but `AudioDirector` no longer plays that bed.

**Files.** Mono, 44.1 kHz, Ogg Vorbis (`-q 6`, about 520 to 710 KiB each, 3.6 MiB for all six) because WAV would
have been about 33 MiB; the importer settings match the other clips (Vorbis, quality 100) with Load Type
**Streaming**, so a loop is not held decompressed in memory. Ogg keeps the exact sample count, so the decoded loops are
as long as the PCM and the seam survives (checked by decoding: lengths equal to the sample).

### The loops (composed, not heard)

Every note is written in `generate_music.py`; nothing is sampled, licensed or taken from another game. Instruments are
the effects' palette (marimba, kalimba, chimes, hand bells, brass) plus a plucked gut string, a wooden flute, a bowed
string, a soft pad, frame drum, shaker and tambourine defined there.

| Clip | Length | Design |
| --- | --- | --- |
| `music_day_a` | 68.6 s | Morning fields. D major, 84 bpm, 24 bars. A plucked string turns over broken chords (D G Bm A D G Em A) under a kalimba tune; the flute takes the tune lower with bass and a soft shaker; a quieter middle (G A F#m Bm) where the marimba sings over two chimes; a bar of rest before the top. |
| `music_day_b` | 70.0 s | Afternoon. A G major waltz, 72 bpm in three, 28 bars. Kalimba ostinato, marimba roots, the flute's tune, a marimba answer over C G Am Em, a four-bar coda. |
| `music_night` | 64.0 s | Lanterns. A minor, 60 bpm, 16 bars. A dark pad (Am Fmaj7 C G ...), a slow low kalimba, glassy chimes scattered on the pentatonic, a low breathy flute in the second half; ends on E so it leans back into the top. Darker and quieter (low-passed at 7 kHz). |
| `music_winter` | 68.6 s | The long frost (winter and hard times). D minor, 56 bpm, 16 bars. A bowed D and A drone, a cello-voiced line, then a flute over a cello counter-line (Bb F Gm Dm Bb C A); a far hand bell every four bars. Grave, not hopeless. |
| `music_tension` | 60.0 s | Drums on the ridge. E minor with a flat second, 96 bpm, 24 bars. Frame drums and a low plucked ostinato from bar 1; low horn swells and a shaker in the second eight; tremolo strings and a marimba figure in the third. |
| `music_celebration` | 64.0 s | Festival. C major (the era fanfare's key), 120 bpm, 32 bars. Strummed strings, frame drum, tambourine and a kalimba tune; the flute takes it with marimba arpeggios; a flute and marimba exchange over F G Em Am; the tune once more with the flute a third below; hand bells at the top and at bar 25. |

### Regenerating the music

```sh
uv run tools/audio/generate_music.py                 # all six, into Assets/Audio/Resources/SimWorldAudio/*.ogg
uv run tools/audio/generate_music.py --only music_night --wav /tmp/music   # one loop, plus a WAV to listen to
```

It needs ffmpeg with libvorbis on PATH (Windows: `winget install Gyan.FFmpeg`). The PCM is deterministic from each
loop's seed; the Ogg bytes can differ between ffmpeg builds. It prints each loop's length, RMS, peak, seam step and
size. To change a tune, edit its phrase strings (`"F#5:1 A5:1 ..."`: note and beats, `-` for a rest) or its chord
list; to change when a track plays, the constants at the top of `MusicChoice` and `MusicFacts`.

## Adding a cue

1. Add a value to `SoundCue` (or `LoopBed`).
2. Add its row to `CueTable` in the same position: clip name, group, gain, minimum interval, priority.
3. Add a generator function and a `Sound(...)` line to `tools/audio/generate_sounds.py`, then run
   `uv run tools/audio/generate_sounds.py` from the repo root. Unity imports the WAV on the next refresh.
4. Make it sound: from the UI, `UiSound.Play`; from the game, a case in `GameSounds` with a test in `AudioTests`.

`AudioTests.EveryCueHasARowAndAClipThatLoads` fails until the row and the clip both exist.

## The sounds (designed, not heard)

All 44.1 kHz mono 16-bit. Nobody has listened to them yet; these are the designs, for an ear to judge.

| Clip | Design |
| --- | --- |
| `ui_click` | Dry timber knock: modes at 1150, 2668, 4450 Hz decaying in 30/14/7 ms, a 2 ms noise tick near 2.5 kHz, a short room. Peak -9 dBFS. |
| `ui_hover` | A smaller, brighter tick: 2.4 kHz modes decaying in about 10 ms. Very quiet, -20 dBFS. |
| `ui_open` | Paper unfolding: noise handing from a 1.3 kHz band to a 3.6 kHz band over 0.22 s with a grainy crackle, a soft 720 Hz knock at the end. |
| `ui_close` | The reverse: 3.4 kHz to 1.1 kHz over 0.18 s, a lower 520 Hz knock. |
| `ui_confirm` | Two marimba bars, C5 then G5 70 ms apart (fundamental plus the 3.93x partial). |
| `ui_refuse` | Two muffled thuds at 185 and 150 Hz, 95 ms apart, low-passed at 1.4 kHz. |
| `ui_tab` | A page flick: 60 ms of noise around 4.2 kHz decaying in 12 ms, with a tiny 1.8 kHz tick. |
| `letter_info` | One tubular chime on C6 (partials 1, 2.76, 5.40, 8.93; the fundamental rings 1.1 s), light reverb. |
| `letter_choice` | Two chimes rising, G5 then C6 180 ms apart: a question. |
| `letter_threat` | A cast bell on G4 struck twice, 0.55 s apart: hum, prime, minor tierce, quint, nominal. Grave, not shrill. |
| `event_raid` | A war horn: two additive-brass blasts on G2 (98 Hz), dark spectrum, a lip scoop into each note, the second slurring up a fourth; low-passed at 2.4 kHz, a valley reverb. |
| `event_death` | One deep bell toll on D3, 4.5 s, low-passed at 2.6 kHz. |
| `event_birth` | A kalimba rising C6, E6, G6, 120 ms apart. |
| `event_era` | A brass fanfare in C: a G-C-E triplet pickup and a held G (bright, trumpet-like), then a C-major chord (C3 to C5) swelling over a timpani stroke at 55 Hz; about 3.5 s with tail. Ducks the rest. |
| `event_research` | A marimba run D5, E5, A5, D6, the last one ringing. |
| `event_trader` | A pedlar's hand bell shaken three times (about G6) and two cart clacks. |
| `event_fire` | A hand bell rung six times fast on D6 over a low noise roar and random crackle pops. |
| `event_built` | Three mallet blows on timber (330 to 310 Hz modes, long decay), then a soft C5+E5 marimba dyad. |
| `time_*` | Two wooden ticks: faster rises 900 to 1350 Hz, slower falls; pause falls 420 to 280 Hz (muffled), resume rises. |
| `amb_day` | 24 s loop: pink-noise breeze below 900 Hz breathing slowly, nine distant bird calls (2.6 to 5.2 kHz sweeps). |
| `amb_night` | 16 s loop: four crickets (3.9 to 4.9 kHz carriers, 3 to 4 pulse chirps every 0.7 to 1.15 s, at four distances) over a very low breeze. |
| `amb_wind` | 20 s loop: two pink-noise bands (320 Hz wide, 850 Hz narrower) trading slowly, with gusts. |
| `amb_cold` | 20 s loop: a low rumble and two narrow whistling resonances (780, 1240 Hz) that wander. |
| `amb_rain` | 12 s loop: a hiss band-limited 600 Hz to 7 kHz and 1,400 single drops. |
| `music_pad` | 48 s loop: a pad moving from D (D A D F#) to G (G D B D) and back, three detuned sines a voice, low-passed at 1.2 kHz, long reverb. Now the title music (no game running); the game's music is under Music above. |

Loops are seamless by construction: noise is filtered in the frequency domain (circular), events wrap around the
loop's end, every LFO and pad frequency fits whole cycles into the loop. The generator prints each loop's seam
step; all are inside the loop's own sample-to-sample range.
