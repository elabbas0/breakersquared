# Quick Design Spec: Demo polish: setting the mug down, motion with life, the vitals monitor

**Type**: Addition
**System**: the procedural body (`PlayerBody`, `PlayerRig`), the mug (`HeldCup`, `HutStart`), the vitals panel (`PlayerNeeds`)
**GDD Reference**: no GDD; the design record is `docs/DEMO_RELEASE_PLAN.md` §4.0 (the morning in the hut), §4.9 (the vitals panel), §6A.3 (motion that looks real), and the briefs `design/ux/morning-at-the-table.md`, `design/animation/walk-and-grip.md`, `design/ux/phone-and-vitals.md` §8
**Date**: 2026-12-03

## Change Summary

Three things reported from play before the demo: getting up from the table pops the body upright while the mug
is still in the hand; every movement eases the same smooth, even way and reads as mechanical; and the vitals panel
is a plain box of pips. This pass makes getting up a real action, gives the body's motion springs, anticipation
and idle life, and turns the vitals panel into a small, lively monitor.

## Motivation

The hut is the first minute of the demo, and it is where people decide whether the game feels alive. A body
that pops upright, a mug that shrinks away in the hand, and a dull corner box all read as a test build.

## Design Delta

`morning-at-the-table.md` §2 says:

> Any walk key or jump stands them up beside the bench; the mug stays on the table.

and its open check:

> Standing up from the bench seen from outside: the body goes from sitting to standing in one frame; only the eyes rise smoothly.

This spec changes that to the **getting-up sequence** below. §6A.3's principles (min-jerk reaches, springs instead
of linear blends, anticipation, overlap, life in stillness) become rules in code for the hut set and the walk.

## New Rules / Values

### 1. Getting up from the table (about 1.9 s, can't be interrupted)

A walk or jump key while seated starts it. The look stays free throughout.

| Beat | Time | What happens |
|---|---|---|
| Put down | until the mug has left the hand (about 0.6 s; longer if it was mid-sip, because the sip first comes down) | A sip under way is brought down, not cut off. The mug slides a few cm forward and out on a small arc, touches down on the table and settles. The fingers open and the hand lifts off it. The mug **stays on the table as an object** where it was put. |
| Hands to the edge | from release, 0.35 s | Both hands go to the table edge in front, palms down. |
| Anticipation | 0.35 s | The chest tips forward over the knees (about 22°) and the eyes come forward about 12 cm and down about 5 cm: weight over the feet. |
| Rise | 0.75 s | The hands push off. The eyes rise to standing height on a min-jerk curve, going up before they go back. The body steps back out of the bench as the hips come up. It overshoots by about 1.5 cm and settles on a spring. |
| Free | end | Walking takes over with no jump in the eyes or the body. |

- The mug left on the table is the one you take up again: **DRINK TEA** at the table, or the flask key, takes it
  from there (it disappears from the table as it comes to the hand).
- From outside (orbit, the other player): the arm sets the mug down, the hands push on the table, and the body
  leans and rises out of the bench. No frame shows a pop.

### 2. Motion with life (every body movement)

- **Second-order springs** (frequency, damping, response) replace the exponential lerps for the mug, the
  getting-up eyes, the hips' height and sway, and the chest's lean. Settings: the mug f 3.2 Hz, ζ 0.62; the chest
  lean f 2.2 Hz, ζ 0.45, with r < 0 for a counter-move first; the eyes rising f 2.6 Hz, ζ 0.7.
- **Min-jerk** (10t³ − 15t⁴ + 6t⁵) replaces smoothstep for reaches and foot swings. The foot's lift is skewed
  early, so the toe clears first and the foot comes down softly.
- **Lean from acceleration, not speed:** starting off tips the chest back, then into the walk; stopping pitches
  it forward and back to upright, with overshoot.
- **The walk:** the hip drops on the swing side (about 4°), the shoulders counter-roll, and the head stays level
  (counter-rotating the chest's roll).
- **First-person eyes on foot:** a small bob (about 1.2 cm down at each heel strike, 0.25° roll) tied to the
  body's real steps, settled by a spring. Off with `UiTheme.ReducedMotion`.
- **Life when seated:** breathing in the chest and shoulders, deeper and slower than standing, at about 0.25 Hz. A
  weight shift every 4–9 s (the hips slide 1–2 cm, the spine leans, the head tilts) moves on a spring. The free
  hand drums or flattens on the table now and then. The mug hand turns the mug a little on the table between sips.
- **The sip:** a small dip before the lift (anticipation), an arc up, a blow over the tea before the first sip of
  a hot mug, the tip, and down. Arrival at the mouth and at the table overshoots slightly and settles.

### 3. The vitals monitor (top right)

> **Replaced** by `design/quick-specs/vitals-trace-monitor-2026-12-03.md` (three live traces).

A pocket monitor that is honest to `BodyNeeds`. Nothing on it is invented: every movement comes from a value.

```
 ┌───────────────────────────────────────────┐
 │  ♥   ╱╲  ·  ·  phosphor trace on a grid  ● │  heart swells each beat, a ring ripples out from it
 │ 72 BPM                     ▕█▏  36.8°      │  big BPM; thermometer column, mercury on a spring
 │ ( ~~~ )   ( ~~~ )   ( ▲ )                  │  three round vessels: FOOD, WATER, WARMTH
 │  FOOD      WATER     WARM                  │  liquid sloshes; refill = rise + bubbles
 │ [ THIRSTY ]                                │  status sticker pops in on a spring, slight tilt
 └───────────────────────────────────────────┘
```

- **Heart and trace:** the trace is drawn like phosphor on a faint grid. The newest part is bright with a glowing
  head dot, and older parts fade. The heart swells on each beat (squash and stretch) and sends out a fading ring.
  Pulse colour: accent, amber above 100, red above 125. With any need at empty (`Spent`), beats are skipped and
  uneven: a reader learns that the heart is in trouble.
- **Thermometer:** a mercury column from 34 °C to 38 °C that rises and falls on a spring, cold blue to warm
  orange. Below 36 °C, **frost** grows in from the panel's corners as the shiver grows. A hot drink sends two
  steam wisps up from it for a few seconds.
- **Vessels:** each need is a round vessel with liquid at its level. The surface is a wave that sloshes when the
  body moves (walking speed) and lies still at rest. A refill raises the level on a spring with a splash and
  rising bubbles. Below 30 % the liquid is amber; below 15 % it is red, and the vessel's outline pulses. The
  warmth vessel holds a flame instead of liquid; it burns at the level of the warmth and gutters in the cold.
- **Status:** the words from `Body.Status()` as a sticker that pops in on a spring with a slight tilt, and drops
  away when the status clears.
- **The whole panel:** it trembles with the shiver (as now). Above 120 BPM it swells a little on each beat.
  `ReducedMotion`: no sloshing, ripples, panel pulse or tremble; values still animate.
- What is carried (tea, sandwiches, with their keys) stays as a dim line under it.

## Affected Systems

| System | Impact | Action Required |
|---|---|---|
| `PlayerRig` | the stand-up becomes a timed sequence; the eyes bob on foot | code |
| `PlayerBody` | rising pose, idle life, springs, min-jerk swings, hip drop | code |
| `HeldCup` | put down and leave it on the table; anticipation, blow, springs, fidget | code |
| `HutStart` | waits for the sequence instead of the mug vanishing | code |
| `PlayerNeeds` panel | redrawn as the monitor | code |
| `morning-at-the-table.md`, `phone-and-vitals.md` | point to this spec; tick the stand-up check | docs |

## Acceptance Criteria

- [x] From outside: pressing a walk key while seated shows the mug set down on the table and released, then a
      lean, then a rise out of the bench. No two consecutive frames 0.1 s apart differ by a pop of the whole body.
- [ ] After getting up, the mug stands on the table where it was put; DRINK TEA takes it up again.
- [ ] Getting up mid-sip: the mug comes down to the table first, then the sequence goes on.
- [ ] First person: the eyes do not jump at the end of the rise; walking has a small bob; ReducedMotion removes it.
- [ ] Seated, held still for 10 s from outside: breathing and at least one weight shift are visible.
- [~] (replaced by vitals-trace-monitor-2026-12-03.md) Vitals: a phosphor trace with a glowing head, a heart that swells with a ring, a thermometer, three
      vessels with liquid, and the status sticker, all readable at 1280 × 720 and at TextScale 1.4.
- [~] (replaced) Needs set low (`game needs 0.1 0.2 0.2`): amber and red vessels, frost in the corners, uneven beats at empty.
- [ ] No regression: sipping while seated, the phone taking the hand, climbing into a cab, and the walk all still
      work.

## GDD Update Required?

No GDD. The two briefs get a line pointing here and their checks ticked once seen.
