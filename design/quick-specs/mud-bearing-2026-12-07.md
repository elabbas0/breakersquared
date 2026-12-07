# Quick Design Spec: Mud bears a rolling tyre; a spinning one digs itself in

**Type**: Tweak
**System**: Deforming mud (`MudField`), wheel contact (`VehicleController`), the deep mud surface
**GDD Reference**: `design/game-brief.md` (no GDD at workflow minimal); `design/quick-specs/handling-and-wild-ground-2026-12-04.md`
**Date**: 2026-12-07

## Change Summary

Play test of 2026-12-07: "banz sinks easily and gets stuck in mud. this applies to any truck". The mud is to stay hard
going, but a truck driven with care should get through it. A truck that sits spinning its wheels should still dig
itself in.

## Why it happened

1. **The mud bore nothing.** A tyre had no contact with the mud, only with the firm bed under it. The world dug those
   beds 0.34–0.66 m deep, ×0.85–1.15, and deeper in places: up to about 0.75 m. A BANZ tyre has a 0.395 m radius, so
   the wheel went in over the hub, and a HAULER's 0.63 m wheel went in to the hub.
2. **So every truck ploughed with its axles.** With the hubs under the mud, the belly drag came in for the whole
   stretch. It can hold back up to 0.245 of the truck's weight.
3. **The drag added up to more than the grip.** Fresh deep mud at walking pace took about 0.6–0.7 of the weight:
   - rolling resistance 0.02 × 9 = 0.18, or 0.27 against a berm;
   - cling 0.26 at 2 m/s, at full strength because it was scaled by how thick the mud was, not by how far the tyre
     was in;
   - belly up to 0.245.

   Grip in mud is 0.36 × 0.95 ≈ 0.34 of the weight, and about 0.27 in rain. Every truck stopped.

## New Rules

1. **The bearing level.** Each point of the field has a level the mud bears a tyre on: `Sink` below the resting
   surface, never below the firm floor. It starts at `rest − Sink`, so old ruts carry it down with them.
2. **Wheel contact in mud.** After the wheel's own casts, the controller asks the field for the bearing level under
   the tyre's tread. This is the highest bearing point under the tyre's footprint (its width, and a third of its
   radius fore and aft).
   - If the tyre's bottom is below that level by more than the cast found against the floor, the mud is the
     contact:
     - penetration = bearing level − tyre bottom, measured along the field's up;
     - normal = the field's up;
     - point = straight under the hub at that level;
     - no collider and no body.
   - Otherwise the floor stays the contact (the mud is dug through there).
3. **Digging.** A wheel standing in the field digs the bearing level down under its tread when its tread slips over
   the ground by more than `DigFrom` (m/s). It digs by `DigRate × (slip − DigFrom) × dt` and never goes below the
   floor. Rolling, a tyre packs the mud and does not dig.
4. **Healing.** The bearing level oozes back to `rest − Sink` with `HealTime`, the same as the ruts.
5. **Cling by how far the tyre is in.** Cling depth is how far the tyre's bottom is below the mud's resting surface,
   not how thick the mud is: `deep = clamp01(sunk / ClingDepth)`.
6. **Ploughing measured against what a rolling tyre cuts.** The cut is normalised by `min(thick, Sink)`, so a tyre
   rolling at the bearing level through fresh mud still reads as ploughing fresh mud (≈ 1).
7. **The belly** now comes in only when a truck has dug itself down to its axles, and it holds a truck back by at most
   `BellyMax` of its weight (was a fixed 0.245).
8. **Sink by weight.** A tyre carrying `load` on `width` stands on the bearing level shifted by
   `Sink × (1 − s)`, `s = clamp(sqrt(load / width / SinkLoad), 0.5, 1.5)`: the BANZ (about 5 kN on 0.27 m) sinks about
   0.12 m, the HAULER (about 20 kN on 0.425 m) about 0.2 m. Found in play: with every tyre at 0.18 m, the BANZ settled
   into a worn track's old ruts and its axles ploughed the hump between them (stuck 14 m in, flat out).
9. **Deep mud surface:** grip 0.36 → 0.40, rolling resistance ×9 → ×7. The CTIS still reads it as soft ground
   (softness 0.9).

## Expected going (from the formulas)

| Where | Resistance (share of weight) | Grip | Top speed it allows |
|---|---|---|---|
| Fresh deep mud, dry | 0.14 rolling + 0.45 × cling | 0.38 | ≈ 3.3 m/s (12 km/h) |
| Fresh deep mud, rain | 0.20 rolling + 0.45 × cling | 0.30 | ≈ 1.9 m/s (7 km/h) |
| In a cut rut, dry | 0.056 rolling + 0.16 × cling | 0.38 | not the limit |
| Dug to the floor (spun in) | 0.14 + full cling + belly 0.245 | 0.38 | stuck: rock it out, back out down the rut, or winch |

## Tuning Knobs (on `MudField`)

| Knob | Default | Range | Why |
|---|---|---|---|
| `Sink` | 0.18 m | 0.08–0.4 | How far a rolling tyre sinks into fresh mud. 0.18 m leaves the BANZ's axle beams 0.03 m above the resting surface. |
| `SinkLoad` | 40000 N/m | 20000–80000 | Load per metre of tyre width that sinks a tyre the full `Sink` |
| `BellyMax` | 0.15 | 0.05–0.3 | Most the belly can hold a truck back, as a share of its weight |
| `DigRate` | 0.025 | 0–0.15 | Metres dug per metre of slip over `DigFrom`. At 0.025, spinning 4 m/s faster than the ground digs about 0.06 m a second. |
| `DigFrom` | 1.5 m/s | 0.3–3 | Slip a tyre may have before it digs. Ordinary traction slip in mud stays under it. |
| `ClingDepth` | 0.4 m (as before) | 0.2–0.8 | Now measured from the resting surface down to the tyre's bottom. |

Surface `Surface_DeepMud`: Grip 0.40, RollingResistance 7, Mud 1. The world builder writes the same values.

## Acceptance Criteria

- [ ] Driven gently, the BANZ, the HAULER and the GROG cross fresh deep mud in the demo world without stopping. The
      tyres sit about `Sink` deep, the axles stay out of the mud, and the HUD speed reads about 7–13 km/h on a dry day.
- [ ] Held at full throttle with the wheels spinning, a truck digs down and stops within a few seconds. It can back
      out along its own ruts.
- [ ] Ruts are still cut, berms still thrown and water still shows in deep ruts. A rut left alone heals.
- [ ] No regression: on firm ground, roads and the ford, nothing changes (outside a field the mud gives no contact).
