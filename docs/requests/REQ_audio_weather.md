# REQ (audio): the open settlement's weather and season on the map seam

> **From:** host audio lane (`host/audio`, 2026-12-06)
> **To:** core (`simWorld`)
> **Status:** Answered by core PR #163 (`GodViewSnapshot.AmbienceAt`); the rain bed follows `RainRate`.

## What the host needs

The ambience should rain when it rains and go quiet under snow. The host already ships the beds
(`amb_rain`, `amb_cold`) and the mix takes a rain amount (`AmbienceMix.Compute(..., rain, ...)`), but the
director passes `0` because nothing on either seam says what the weather is.

The core has it: `WeatherManager` and `WeatherDecider` run the map's weather, and `WeatherDefs` holds
`Clear`, `Fog`, `Rain`, `FoggyRain`, `RainyThunderstorm`, `SnowGentle`, `SnowHard`.

## The ask

1. **`WeatherDefName`** (string, the current weather's defName) on `MapViewDelta` and `MapViewSnapshot`, beside
   `OutdoorTemperature`. A defName, as every handle is.
2. **Optionally, the transition**: the outgoing weather's defName and a 0..1 blend, if the core lerps between
   weathers, so the rain can fade in with the weather rather than start on a refresh.
3. **A season** (or the quadrum/twelfth) on `GodViewSnapshot` or the map seam. The ux plan's C9 asks the same for
   the season grade; audio would use it to pick spring birds against autumn wind. Today it guesses from the outdoor
   air (`TemperatureAt(tile, cell).OutdoorTemperature`, read every 4 s).

## What the host does with it

`AudioDirector.ReadMap` maps `Rain`/`FoggyRain` to rain 0.6, `RainyThunderstorm` to 1 (with the storm wind), snow
to the cold bed and quieter insects. A one-line change in the director; the mix is already tested.
