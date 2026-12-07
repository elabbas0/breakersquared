# Quick Design Spec: Fixes from the play test of 2026-12-06

**Type**: Tuning and tweaks
**System**: Graphics settings · Brakes · Vehicle sound · Phone · Story wayfinding
**GDD Reference**: `design/game-brief.md`; `design/quick-specs/performance-and-look-2026-12-04.md`, `handling-and-wild-ground-2026-12-04.md`, `story-wayfinding-2026-12-03.md`
**Date**: 2026-12-06

## What you said, and what changes

| You said | Change |
|---|---|
| Scaling should be a setting, not automatic | New setting **RENDER SCALE** (50–100 % in steps of 10, default 100 %), under GRAPHICS in settings. The graphics level no longer sets it (`GameSettings.RenderScale`, saved as `settings.render_scale`). |
| Shadows are cut off in a ring round the player | The sun's shadows reach farther on the lower levels, and fade out over the last fifth of their range instead of stopping at a hard edge (`RenderBudget.ShadowFade` 0.2). Shadow range: Performant 50 → 100 m, Balanced 100 → 140 m, High 150 → 180 m. |
| The vehicles won't stop; the brakes are too weak | Full brake torque per wheel: BANZ 1 000 / 800 → 1 800 / 1 350 (about 0.8 g); FORILLA 4 000 / 4 700 → 7 000 / 6 400 (about 0.6 g); GROG 5 200 → 7 800 (about 0.55 g). A held brake key now floors the pedal in 0.45 s (was 1.1 s, `BrakeRise` 2.2), and the pedal curve is pedal^1.25 (was ^1.6), so a press bites sooner. |
| The tyre screech is too loud | Tyres sliding on a hard road 10 dB quieter (`VehicleAudio.SkidDb` −10). |
| Something like "blah blah" to show talk on the phone | While a call's subtitle is up, the caller is heard in the earpiece as babble: made-up syllables at the caller's pitch (Marta higher and quicker, the unknown caller low and slow), falling at the end of each line, through a phone's narrow band. Made in code (`PhoneVoice`), the same line always sounds the same, at `Phone.VoiceVolume` 0.7. |
| I followed the line but couldn't tell what to do at the bridge | (1) While the bridge is out, the guide line never leads over the gap: the road samples within 3 m of the missing span are left out of the way (`RoadNetwork.GapMargin`), so it goes by the ford, or shows nothing rather than a dead end. (2) Once in the place with a vehicle, the line under the compass says what to do there: at the washout with the section, "HERE: STOP BY THE BROKEN BRIDGE AND HOLD STILL. THE SECTION GOES IN"; in the village with a load, "HERE: STOP IN THE VILLAGE AND HOLD STILL TO UNLOAD"; in a yard with nothing on, "HERE: STOP IN THE YARD, THEN PRESS 4 TO TAKE THE LOAD" (the key as bound). |

### Later the same day: "at high speed the BANZ makes weird sounds"

Three road-speed sounds misbehave on the only vehicle fast enough to reach them:

- The tyre squeal counted sideways slide in m/s, so at 110 km/h a 3° steering correction read as a skid. The squeal now starts `SquealSpeedAllow` (0.08) m/s later per m/s of road speed: at 30 m/s, from 4.2 m/s of slide instead of 1.8.
- The gearbox whine rose to 2.6× its recorded pitch and the tyres' roar to 1.8×. Both now bend over smoothly and stop at `RoadPitchMax` (1.45×).

## Acceptance Criteria

- [ ] The BANZ flat out on a straight road: no squeal, no shrill whine; the engine and wind carry the sound.

- [ ] RENDER SCALE shows in settings, changes the sharpness at once, keeps its value after a restart, and changing GRAPHICS does not change it.
- [ ] On Performant, shadows reach about 100 m and fade out; no hard ring.
- [ ] Each vehicle stops from 50 km/h on gravel in a clearly shorter distance than before; a light tap still slows gently.
- [ ] Tyre screech on a hard stop is clearly quieter than the engine.
- [ ] Every call is heard as babble while its subtitles show, and stops when the line ends or the call drops.
- [ ] Day 1: the guide line to the mast does not end at the broken bridge; at the washout with the section, the line says to stop and hold still, and doing so puts the span back.

Not checked in play: built without the editor, checked by the off-Unity compile and a batch-mode build.
