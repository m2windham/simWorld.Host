# Audio

The game's sound: one self-installing component, a table, five volume groups, and generated clips.
Code in `Assets/Scripts/Audio/`, clips in `Assets/Audio/Resources/SimWorldAudio/`, the generator in
`tools/audio/generate_sounds.py`, tests in `Assets/Tests/EditMode/AudioTests.cs`.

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
| `music_pad` | 48 s loop: a pad moving from D (D A D F#) to G (G D B D) and back, three detuned sines a voice, low-passed at 1.2 kHz, long reverb. Placeholder; see `docs/requests/REQ_audio_music.md`. |

Loops are seamless by construction: noise is filtered in the frequency domain (circular), events wrap around the
loop's end, every LFO and pad frequency fits whole cycles into the loop. The generator prints each loop's seam
step; all are inside the loop's own sample-to-sample range.
