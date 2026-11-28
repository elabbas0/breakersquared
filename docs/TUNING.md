# Tuning guide (vehicle physics)

All values are SI. Configs live in `Assets/_Project/Configs/Scout/`. Edit them in the inspector; most changes apply on the next Play. Code defaults are in the `*Params` structs (`Assets/_Project/Scripts/Vehicle/Sim`).

## Symptom → knob

| Feels like | Change |
|---|---|
| Floaty, keeps bouncing after bumps | ↑ `ReboundDamping` (Suspension) |
| Harsh, every pebble hurts | ↓ `BumpDamping`, ↓ `DamperFastRatio` (blow-off), ↓ tire `RadialStiffness` |
| Too much body roll | ↑ `AntiRollStiffness`, ↓ `CenterOfMass.y` (Vehicle), ↑ `ForceApplicationHeight` |
| Sits too low / bottoms out | ↑ `Preload` (ride height) or ↑ `SpringRate` (stiffer) |
| Rear snaps out suddenly | Rear tire: ↑ `Lateral.PeakSlip`, ↓ `Lateral.Shape` (flatter after peak), ↑ rear `AntiRollStiffness` less / front more |
| Understeers everywhere | Front: ↑ `Lateral.PeakMu` or ↓ front `AntiRollStiffness` |
| Arcade grip | ↓ `PeakMu`, ↑ `Shape` (more drop after the peak), ↑ `LoadSensitivity` |
| Slides like ice once sliding | ↓ `Shape` (sliding μ ≈ sin(Shape·π/2) × peak) |
| Shakes / jitters when stopped | ↑ tire `LowSpeedDamping` (it is clamped automatically for stability) |
| Creeps on slopes | ↑ `LowSpeedDamping`, ↓ `RelaxationLengthLong` |
| Twitchy steering response | ↑ `RelaxationLengthLat` (tire builds force more slowly), ↓ `SteerSpeed` |
| Curb impacts too violent | ↓ `RadialStiffness`, ↑ `RadialDamping` slightly, ↑ `BumpStopLength` |
| Sharp edges "cog" / step | ↑ `RadialSamples` or ↑ `SampleSphereRadius` (TireConfig) |
| Physics tick too slow | ↓ `RadialSamples` (13), ↓ `LateralColumns` (2) |
| Engine too lazy / strong | `TorqueCurve.Values` (N·m at 0, 500, 1000 … rpm) |
| Engine revs too freely / sluggishly | `Inertia` (crank + flywheel) |
| Engine braking too strong | `FrictionCurve` (upper values) |
| Stalls too easily | ↓ `StallRpm`, ↑ `IdleGainP`/`IdleMaxThrottle` |
| Clutch bites too abruptly | Widen `ClutchEngagedPedal` → `ClutchDisengagedPedal`, or ↓ `ClutchMaxTorque` |
| Auto shifts too early/late | `UpshiftRpmLight/Full`, `DownshiftRpmLight/Full` |
| Auto creeps too much at idle | ↑ `ConverterStallRpm` |

## Tire model in one paragraph

`F = μ·Fz·sin(C·atan(B·s − E(B·s − atan(B·s))))`, with `B` solved so the peak sits exactly at `PeakSlip`. Longitudinal slip is the slip ratio κ and lateral slip is the slip angle α (rad). Combined slip uses the normalised vector `(κ/κpk, α/αpk)`, so a sliding tire loses lateral grip (friction ellipse). `μ` drops with load (`LoadSensitivity`). Transient behaviour comes from relaxation lengths: the tire needs to roll ~σ metres to build force, which also makes standstill behave like a stiff spring instead of a singularity.

## Suspension in one paragraph

Each wheel hub has mass (`UnsprungMass` + tire mass) and moves on the strut, held by spring (`Preload + SpringRate·x`), damper (bump/rebound, slow/fast slope with a knee) and a progressive bump stop. The tire is a radial spring (`RadialStiffness`) in series. Past `Radius − RimRadius` deflection the rim hits (`RimStiffness`). Wheel hop and landing behaviour come straight out of this; there are no fudge factors.

## Expected static numbers (scout)

* Sprung mass ≈ 1324 kg (1550 total − 4 hubs ≈ 226 kg)
* Static compression ≈ 37 % front / 36 % rear of travel
* Ride frequency ≈ 1.35 Hz front and rear (spring and tire in series)
* Tire deflection at rest ≈ 17 mm
