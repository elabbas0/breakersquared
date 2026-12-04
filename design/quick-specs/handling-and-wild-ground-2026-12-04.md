# Quick Design Spec: Round mirrors, smooth dents, calmer handling, hard going off the roads

**Type**: Tweak (feel and presentation; no new systems)
**System**: Vehicles (models, damage, driver input, set-up), ground under the wheels
**GDD Reference**: `design/game-brief.md`; `design/quick-specs/crash-damage-2026-12-03.md`; `design/quick-specs/performance-and-look-2026-12-04.md`
**Date**: 2026-12-04

## Change Summary

Play feedback: the BANZ and FORILLA mirrors are square boxes; crash dents leave jagged spikes; the BANZ rolls over too easily; every vehicle reaches full throttle and full braking almost the moment a key is pressed; and driving straight across the forest is nearly as quick as following the road.

## New Rules

1. **Mirrors.** Mirror heads are rounded: the BANZ wears a rounded-rectangle head on its door sail, the FORILLA rounded-rectangle truck heads on its bracket (the GROG's round heads stay). The glass follows the head's outline, so the planar reflection keeps working (`VehicleMirrors` finds the glass by material).
2. **Smooth dents.** A dent is a smooth dish, not a spike:
   - The first time a panel is hit, its mesh copy is refined until no edge is longer than `Refine` (0.07 m), so a dent always has vertices to bend. Edges are split once, globally, so no cracks open between triangles.
   - The per-vertex jitter is gone, and the folds are broader (`FoldSize` 0.22 m) and shallower (`Wrinkle` 0.25).
   - Where the model's surface was smooth, vertices at one place share one normal after the dent, so no seams show.
3. **Pedals with travel and a curve.** Holding a key presses the pedal down over time instead of at once, and letting go lifts it quickly:
   - Throttle: from 0 to full in 1.6 s; released in 0.25 s.
   - Brake: from 0 to full in 1.1 s; released in 0.15 s.
   - What reaches the engine and the brakes goes through a curve, `ThrottleCurve` and `BrakeCurve`. A light press does little, and the last third of travel gives the most. The defaults are pedal^1.8 for the throttle and pedal^1.6 for the brake.
   - A gamepad trigger goes through the same curves.
   - A held steering key turns the wheel less at speed: full lock below 10 km/h, down to `SteerAtSpeed` (45 %) of it at `SteerFadeSpeed` (60 km/h). A gamepad stick is not limited.
   - Brakes stop like the vehicles they are, not at the limit of grip. Full brake torque per wheel: BANZ 1 000 front / 800 rear (was 3 200 / 2 600); FORILLA 4 000 / 4 700 / 4 700 (was 11 000 / 13 000 / 13 000); GROG 5 200 (was 12 000).
4. **BANZ stays on its wheels.** Centre of mass 0.76 m → 0.66 m above the ground, which puts the static stability factor (half-track ÷ centre-of-mass height) at about 1.08. Anti-roll bars: front 5 000 → 12 000, rear 2 000 → 6 000. The axles still cross-articulate.
5. **Wild ground.** Where a wheel is on natural ground (`SurfaceConfig.Wild`: forest floor, grass, wet clay, rock, and gravel, which is also the lake beds and shores), farther than `WildFrom` (8 m) from any road (`RoadNetwork`) and outside every site's yard (`YardReach`, 45 m from the site), the ground gets harder going. The effect builds up to full at `WildFull` (16 m) from the road:
   - rolling resistance × `WildResistance` (2.8), and × a bump term that grows with speed, `1 + WildSpeedDrag · v²` (v in m/s, `WildSpeedDrag` 0.12), at most `WildDragCap` (5). Plain resistance alone cannot make a vehicle crawl, because its engine simply overpowers it; rough ground is slow because of the bumps;
   - grip × `WildGrip` (0.8);
   - ground looser (+0.35).

   A dirt track, asphalt and the yards are never wild. Across the forest a vehicle crawls in a low gear: it can get through, but it is never the short way.

## Tuning Knobs

- `VehicleDamage`: `Refine`, `Wrinkle`, `FoldSize`
- `HaulerDriverInput`: `ThrottleRise`, `ThrottleFall`, `BrakeRise`, `BrakeFall`, `ThrottleCurve`, `BrakeCurve`, `SteerAtSpeed`, `SteerFadeSpeed`
- BANZ set-up (`HaulerTestSceneBuilder.CreateBanzConfig`): centre of mass, anti-roll stiffness; brake torque per axle in `Assets/_Project/Configs/Hauler/Vehicle_*.asset`
- `RoadNetwork`: `WildFrom`, `WildFull`, `WildResistance`, `WildSpeedDrag`, `WildDragCap`, `WildGrip`, `WildLoose`, `YardReach`; `SurfaceConfig.Wild`

## Acceptance Criteria

- [x] BANZ and FORILLA mirrors are rounded and still reflect (`production/qa/evidence/handling-banz-mirror-2026-12-04.png`, `handling-forilla-mirror-…`; FORILLA: 3 glasses found, 3 probes)
- [x] A hard hit leaves a smooth dent with no spikes (`handling-dent-close-2026-12-04.png`; dents made with `game dent`)
- [x] Holding throttle from rest: the vehicle pulls away gently and builds; the brake slows it progressively (`game trial launch`, BANZ: 1 km/h at 1 s, 16 at 2 s, 60 at 6 s; from 72 km/h stopped in 3.8 s over 46 m, was 2.4 s over 30 m. GROG: 0 to 30 km/h in 8 s)
- [x] The BANZ takes a full-lock turn at 40 km/h without rolling over (`game trial roll 40`: most lean 16° against the ground; 37° before the steering limit)
- [x] Off the road the BANZ crawls; on the road it drives normally (`game trial run 12`: open meadow 17–20 km/h, 53 m; road 84 km/h, 165 m. GROG on the meadow: 11 km/h)
- [x] No regression: mirrors reflect, roads and yards drive as before (depot yard: wildness 0)

## GDD Update Required?

No.
