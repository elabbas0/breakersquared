# Quick Design Spec: Vitals as three glowing traces into a scan bar

**Type**: Tweak
**System**: Vitals monitor (`PlayerNeeds` panel, fed by `BodyNeeds`)
**GDD Reference**: none at `workflow: minimal`. Replaces §3 of `design/quick-specs/demo-polish-stand-up-motion-vitals-2026-12-03.md`
**Date**: 2026-12-03

## Change Summary

The vitals panel becomes a dark bedside monitor with three stacked traces that run into a bright vertical scan
bar: **HEART** (green ECG), **WARM** (an ember line, red to orange) and **FUEL** (a soft blue wave for food and
water). The heart icon itself pumps on each beat; the rings around it are gone.

## Motivation

The user's verdict on the last monitor: "still too plain... not creative enough". The reference they gave shows three
neon traces, each dim and thin where it is old and hot, thick and blooming where the scan bar writes it. Thermometers
and round jars read as a set of widgets. One monitor with three living lines reads as *a body*.

## Design Delta

Before (§3 of the earlier spec): a heart with rings, one trace, a thermometer, three round vessels.

Now:

```
 ┌──────────────────────────────────────────────┬────────┐
 │HEART ___/\_____/\_______/\______╱╲___   ●▕ │ ♥ 72    │  green ECG; heart icon pumps lub-dub
 │WARM  ~~-~~~-~~~~-~~~-~~~~-~~~~^~^~~~~   ●▕ │ 36.8°   │  ember line; taller & brighter when warm
 │FUEL  ‿‿⁀‿‿⁀‿‿⁀‿‿⁀‿‿⁀‿‿⁀‿‿⁀‿‿⁀‿‿⁀‿‿   ●▕ │ FOOD 82 │  blue wave; tall when fed, flat & ragged when low
 │                                           ▕ │ WATER 64│
 └──────────────────────────────────────────────┴────────┘
   [ THIRSTY ]   status sticker (kept)        TEA 5 / SANDWICH (kept)
```

## New Rules / Values

- **Face:** near-black, a faint grid. The traces scroll left; the newest sample sits at the head (x = 196 of a
  270 px face), where a warm white **scan bar** with a soft glow stands full height.
- **Every trace:** 150 samples at 60 per second (2.5 s shown). Along its length, from oldest to newest: alpha 0.12 → 1,
  width 0.8 → 2.6 px, colour from a darker shade to the bright head colour. The last 45 % also gets a wide, faint
  glow stroke. At the head: a white core dot inside a coloured **bloom** of overlapping translucent circles, and a
  colour **wash** fading in over the 110 px before the head. How strong the bloom is comes from the channel's value.
- **HEART:** the existing beat shape (`Beat`) at `Body.HeartRate(effort)`. Green; amber above 100 BPM, red above 125.
  Cold makes the beat small; with any need empty (`Spent`) beats are skipped and uneven (as before). The **heart icon
  pumps**: a lub (squash and stretch, 1.0 → 1.3) and a smaller dub 0.2 of a beat later. No rings.
- **WARM:** an ember flicker. Its height is 0.06 + 0.32 × warmth, its colour goes dull red (cold) → orange (warm), and
  its bloom grows with warmth. The shiver adds a jagged tremor. A drink flares it bright for about 2 s (the tea is
  hot). The readout is body °C, amber below 36, red below 35.3.
- **FUEL:** a soft two-sine wave. Its speed follows the body's work (0.45 Hz at rest, up to 1.15 Hz running), and its
  height is 0.15 + 0.6 × fed, with fed = 0.6·min(food, water) + 0.4·mean. When low it gets ragged. The colour is blue,
  amber below 30 %, red below 15 %. A meal or a drink kicks the wave up on a spring. The readouts are FOOD and WATER
  as %, coloured the same way.
- **Kept:** the panel trembles with the shiver and throbs above 120 BPM; frost in the top corners when cold; the
  status sticker; the carry line.
- **ReducedMotion:** no tremble, throb or bloom pulsing. The traces still run, because they are the data.

## Affected Systems

| System | Impact | Action Required |
|---|---|---|
| `PlayerNeeds` panel | redrawn as the trace monitor | code |
| `design/ux/phone-and-vitals.md` | point here | docs |
| earlier quick spec §3 | replaced | note |

## Revision (same day, from the user)

"make them make sense, not just randomly going up or down, show real data". The noise is gone:
- **TEMP** replaces WARM. It is a chart of body °C, one sample a second over 2½ minutes, on a 33.8–37.2 scale with a
  dashed mark at 36°.
- The bottom row is two lines, **FOOD** (wheat) and **WATER** (blue), each its level over the same 2½ minutes. Amber
  below 30 %, red below 15 %.
- HEART keeps the real beat at the real rate. Its only irregularity is the missed beats when a need is empty.
- Also removed at the user's request: the status sticker and the accent edge on the right.

## Acceptance Criteria

- [x] Three traces, each dim and thin on the left and bright, thick and blooming at a visible scan bar.
- [x] HEART spikes on the beat; the heart icon pumps (lub-dub), with no rings around it.
- [x] TEMP steps down when warmth is set low (35.4°), and back up after (36.0°).
- [x] FOOD and WATER lines step down when set low (amber/red) and up on a refill.
- [x] The values (BPM, °C, FOOD %, WATER %) are readable at 1280 × 720.
- [ ] No regression: carry line, panel hiding in menus, and needs Off hiding the panel (not re-checked).

## GDD Update Required?

No.
