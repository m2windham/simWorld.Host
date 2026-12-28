# REQ (audio): real music, licensed

> **From:** host audio lane (`host/audio`, 2026-12-06)
> **To:** Doug
> **Status:** decided. Doug, Dec 7: the music stays generated (option 3, no licensed or downloaded music).
> Dec 27: "add additional, atmospheric/situational". Done on `host-next`: six generated loops chosen by the
> situation, see `docs/audio.md`, Music.

## Where it stands

The game has one music bed: `music_pad`, a 48 s generated pad that breathes between a D and a G chord (detuned
sines through a soft low-pass and a long reverb), on the Music group at a low default (0.35). It was made by
`tools/audio/generate_sounds.py` and has never been listened to: the lane that made it cannot hear. It is a
placeholder that keeps the silence from being total, not a score. If it grates, set the Music volume to 0 (or drop
`LoopBed.Music`'s row gain to 0) and nothing else changes.

## The ask

A decision on music, one of:

1. **License a small library**: 6 to 10 calm acoustic tracks (strings, flute, hand percussion, plucked
   instruments; the Whiskerwood/Timberborn register), with a games licence that allows redistribution in a
   commercial build. Asset-store packs or a composer's catalogue. The host plays them through the same Music group;
   a playlist that crossfades between tracks and an era-tinted choice are a small follow-up in `AudioDirector`.
2. **Commission** a composer for an era-tinted set (one theme, re-voiced per era), later.
3. **Keep the generated pad** for now.

Whatever is chosen, files go under `Assets/Audio/Resources/SimWorldAudio/` with their licence beside them.
