# Quick Design Spec: The demo's ending, glass that breaks, parts that come off

**Type**: Addition (three small pieces, the last ones before the freeze)
**System**: Story (day 1's end) · Crash damage
**GDD Reference**: `design/game-brief.md` (Features: "Ending after day 1", "Crashes and visible damage"); `design/quick-specs/crash-damage-2026-12-03.md`
**Date**: 2026-12-06

## Change Summary

Day one now ends the demo: after the results card come Thanks for playing and the credits, then the main menu.
A hard enough crash now also breaks the glass near it and knocks off mirrors, mudflaps, aerials, number plates,
beacons, steps and, at speed, bumpers and wings.

## Motivation

- The demo stopped at "DAY ONE DONE" and let you drive on with nothing left to do. A publisher demo has to end, and
  the FMOD licence asks for its logo in the credits.
- Crashes dented the body and broke lamps, but the windows stayed whole and nothing came off, so a big hit looked
  like a small one.

## New Rules

### The ending

1. The day-results card goes as before (any key, after 2 s). When it goes at the end of day one, the ending starts.
2. The screen fades to black over `FadeSeconds` (2 s); the game's time stops and its sound pauses.
3. The credits roll up the screen at `ScrollSpeed` (42 px/s), from `Assets/Resources/Credits/credits.txt`:
   a `## ` line is a big title, a `# ` line a small heading, `[fmod]` the FMOD logo, an empty line a gap, any other
   line plain text. Text first: THANKS FOR PLAYING.
4. Any key (or the pad's A, B or Start) after `SkipAfter` (1.5 s) jumps to the end of the roll. At the end a line
   says ANY KEY · MAIN MENU; a key then loads the main menu (scene 0), with time and sound back on, as the pause
   menu's MAIN MENU does.
5. The pause menu does not open while the ending runs.

Credits carried: FMOD (logo and "Made with FMOD Studio by Firelight Technologies Pty Ltd."), Poly Haven (CC0
textures and models), Freesound CC0 sounds (johnnydekk, Nox_Sound), Unity. The file is plain text so names can be
changed without code.

### Glass

1. Glass is every part of the model drawn in a material whose name starts with `glass` or `mirror` (`M_glass` too; not lamp glass,
   which the lamps already handle).
2. A hit with a closing speed of at least `GlassFrom` (6 m/s) breaks each pane of glass that comes within
   `reach = min(GlassReachMax, GlassReach + GlassReachPerMs · (closing − GlassFrom))` of the point of contact
   (defaults 0.9 m, 0.12 m per m/s, 2.6 m). A pane is one connected piece of a glass mesh, so a body with all its
   windows in one mesh loses only the panes near the hit.
3. A broken pane is gone from the frame; glass shards fall from where it was (`ShardsPerM2` 26 per m², 3 to 14 per
   pane, at most `MaxShards` 60 at once per vehicle), and lie for `ShardLife` (14 s). A shatter is heard where it
   happened, louder the harder the hit.

### Parts coming off

1. Loose parts are found by name below the model (a `p_` pivot counts as its part), outermost first:

   | Part names start with | Comes off from (m/s) |
   |---|---|
   | `antenna` | 6 |
   | `mirror_L`, `mirror_R`, `mirror_head` | 7 |
   | `beacon` | 7 |
   | `mudflap` (not brackets or hangers) | 8 |
   | `number_plate` | 8 |
   | `cab_step` | 11 |
   | `front_bumper`, `rear_bumper` | 13 |
   | `fender` | 15 |

2. A hit whose point of contact is within `PartReach` (0.6 m) of a part shakes it by `severity = closing · share`
   (share as for dents). It comes off when one hit's severity reaches its threshold, or when the shaking it has had
   adds up to `WearToFall` (2.2) times its threshold.
3. A part that comes off breaks the lamps on it, takes the vehicle's speed at that point plus a kick of `Kick`
   (1.6 m/s) outwards, tumbles, and lies where it lands for `PartLife` (300 s). It weighs `Density` (110 kg/m³) of
   its box, 0.5 to 60 kg. It does not collide with the vehicle it came from, and wheels do not ride on it.
4. A part that has come off takes no more dents from the vehicle's hits.

## Tuning Knobs

On the components, in the inspector: `DemoEnding` (FadeSeconds, ScrollSpeed, SkipAfter), `VehicleBreakage`
(GlassFrom, GlassReach, GlassReachPerMs, GlassReachMax, ShardsPerM2, MaxShards, ShardLife, Parts table, PartReach,
WearToFall, Kick, Density, PartLife). The credits are `Assets/Resources/Credits/credits.txt`.

## Affected Systems

| System | Impact | Action Required |
|---|---|---|
| Story (`StoryDirector`) | the day-one results card starts the ending when it goes | code |
| Results card (`DayResults`) | can say when it has gone | code |
| Pause menu | stays shut during the ending | code |
| Crash damage (`VehicleDamage`) | hands each hit to `VehicleBreakage`; forgets panels that came off | code |
| Vehicle sound | a glass shatter, made in code like the crunch | code |
| Co-op | each machine breaks its own glass and drops its own parts: what one player sees fall the other may not | none for the demo |

## Acceptance Criteria

- [ ] After the day-one results card goes, the screen fades, the credits roll with the FMOD logo, and a key at the end gives the main menu; NEW GAME from there starts normally.
- [ ] Escape during the credits does not open the pause menu.
- [ ] A 7 m/s hit into a tree with the BANZ's front corner breaks the windscreen side nearest it, not the rear glass; shards fall and a shatter is heard.
- [ ] A 9 m/s side hit takes off the mirror on that side; it falls and lies on the ground; driving on, the wheels do not bump on it.
- [ ] A light 3 m/s knock breaks nothing and takes nothing off.
- [ ] No regression: dents, lamp breaking, the crash sound and the driver jolt as in crash-damage-2026-12-03.md.

Not checked in play yet: built without starting the Unity editor (you asked), checked by the off-Unity compile only.
