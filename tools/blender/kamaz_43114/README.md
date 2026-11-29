# KamAZ-43114 hauler truck (6×6 flatbed)

The process this build follows, and the mistakes it made first, are in `docs/VEHICLE_MODELLING_GUIDE.md`.

Procedural Blender build of the hauler: measured from a manufacturer drawing, rigged part by part, with soft
tyres driven by the same contact data the vehicle sim already produces.

**Subject.** KamAZ-43114, the direct successor of the KamAZ-4310 on the same chassis (3340 + 1320 mm
wheelbase, 2010 mm track). drawingdatabase.com has no 4310 sheet, so the 43114 was modelled as drawn rather
than a 4310 from memory. Visible differences from a 4310: high-roof sleeper cab, 425/85 R21 tyres instead of
1220×400-533, bumper carried forward on brackets.

**Branding.** The truck carries the game's own make, `FORILLA`, in place of the manufacturer's name: on the front
panel and on the steering-wheel pad, in the same spaced block capitals. It is one constant, `BRAND`, at the top of
`build_kamaz_43114.py`. File, folder and bone names still say `kamaz_43114`, since they describe what was modelled.

## Files

| File | Purpose |
|---|---|
| `build_kamaz_43114.py` | Builds the whole truck and rig. Measured constants at the top, each tagged with the view it came from. |
| `kz_common.py`, `kz_wheel.py` | Mesh, material and rig helpers; wheel and tyre builder. |
| `kz_interior.py` | Cab interior for the first-person view: dashboard, instruments, wheel, seats, door furniture. |
| `tire_solver.py` | Soft-tyre carcass solver, pure Python. Reference for `Assets/_Project/Scripts/Vehicle/Sim/TireCarcass.cs`. |
| `kz_pose.py` | Poses the rig the way the game will (steering, axles, bogie, shafts, hinges, tyres on terrain). |
| `compare_reference.py`, `refmeasure.py`, `refgrid.py` | Reference measuring and silhouette comparison. |
| `check_rig.py` | Functional checks: skinning, tyre settling, wheel clearance through full lock, every part connected to the frame. |
| `render_kamaz.py` | Beauty, rig and tyre renders (Cycles CPU). |
| `export_unity.py` | FBX/GLB export for Unity plus a decimated LOD. |
| `run_check.sh` | Build + compare in one step. |
| `reference_43114.example.json` | View calibration, bounds and known disagreements of the sheet. |

Outputs go to `out/` (git-ignored): `.blend`, `.fbx`, `.glb`, `rig_hierarchy.json`, `wheel_clearance.json`, `lamps.json`,
`build_summary.json`, `export_summary.json`. The game uses `kamaz_43114_game.fbx` (decimated, mud clumps kept), which
is committed with its JSON files under `Assets/_Project/Art/Vehicles/Kamaz43114/` (Git LFS). Re-copy it after
rebuilding the model.

## Running

```bash
pip install bpy numpy pillow scipy        # Python 3.13, Blender 5.x module
python build_kamaz_43114.py
python compare_reference.py ~/refs/kamaz_4310/reference_43114.json out/kamaz_43114.blend /tmp/cmp
python check_rig.py out/kamaz_43114.blend
python render_kamaz.py out/kamaz_43114.blend /tmp/renders front34,mud_hero,tyre_rock_soft --spp 64
python ../common/optimize_export.py out/kamaz_43114.blend out forilla   # copy forilla_game.fbx to Assets/_Project/Art/Vehicles/Kamaz43114/kamaz_43114_game.fbx
```

Reference drawings live in `~/refs/kamaz_4310/` and are never committed. The renders use CC0 Poly Haven HDRIs
and textures from `~/refs/polyhaven/` (`mud_road_4k.hdr`, `brown_mud_03_*`, `weathered_planks_*`); without them
the scripts fall back to a procedural sky and flat colours. `KZ_TEXTURES` overrides the folder.

## Reference and accuracy

Two sheets from drawingdatabase.com/kamaz-43114: the truck four-view (`43114.jpg`) and the bare-chassis sheet
43114-0001029-02 (`kamaz-43114.gif`). Each view is calibrated separately (≈162 px/m, about 6 mm per pixel).

Silhouette match against the truck four-view (red/blue diff images are written by `compare_reference.py`):

| View | IoU |
|---|---|
| Side | 0.966 |
| Front | 0.959 |
| Rear | 0.964 |
| Top | 0.952 |

Known disagreements inside the reference, and how they were resolved:

* The top view is the bare-chassis top view with a platform rectangle drawn on it: its frame ends at the
  chassis' 1335 mm rear overhang and the platform sits 0.10 m further forward than in the side view. The side
  view and its printed 1570 mm overhang win. The top view also has no tilt, so it is compared without it.
* Bumper height is 0.87–1.10 m in the side view and 0.90–1.135 m in the front view: split.
* Front and rear views disagree on the tilt shoulder height (3.07 vs 3.01 m).

Not legible on the sheets and therefore approximate: the exhaust silencer, engine and gearbox under the cab,
steering linkage.

The interior is not on the sheets at all. Its character follows one photo of this cab family supplied by the
project owner (flat black metal dash, framed instrument panel with white-faced gauges and square tell-tales,
square push switches, louvred grille, padded bar with a sub-panel, thin two-spoke wheel, ball-knob gear lever).
Layout and sizes are estimated from that photo and fitted to the measured cab shell; they are not measured.
Gauge faces and the shift-pattern plate are generated images, packed into the `.blend` and written to
`out/textures/`. The chassis sheet states that wiring, steering and brake pipes are not drawn.

## Rig

345 bones, all with rest axes equal to the vehicle axes (+X forward, +Y left, +Z up), so game code can work
in the vehicle frame. `rig_hierarchy.json` lists every bone with its head, parent, kind, axis and limits.

* `frame` (root) → `cab` (tilts 42°), `bed`, `axle_1..3`, `bogie_L/R`, `propshaft_*`, `spare_wheel`, `mudflap_*`.
* `axle_1` → `knuckle_L/R` (kingpin axis, ±28°) → `wheel_FL/FR` → 32 ring bones `ts_FL_00..31`.
* `axle_2`, `axle_3` → `wheel_ML/MR/RL/RR` → ring bones.
* Cab: `door_L/R`, `roof_hatch`, `mirror_L/R`, `wiper_L/R`, `searchlight`.
* Interior: `steering_wheel`, `stalk_turn`, `stalk_wiper`, `gear_lever`, `handbrake`, `pedal_*`, `glovebox_lid`,
  `visor_L/R`, `window_crank_L/R` and eight gauge needles (`needle_speed`, `needle_tacho`, `needle_fuel`,
  `needle_coolant`, `needle_oil`, `needle_volt`, `needle_air_front`, `needle_air_rear`). A needle rotates about
  its bone's `axis`: 0 is the minimum mark, the negative `sweep_deg` limit is full scale.
* Bed: `sideboard_L1/L2/R1/R2`, `tailgate`, `tilt`.
* Every other independent part has its own `p_<object>` bone under whatever it is bolted to.
* Skinned (deforming) parts: tyres, leaf springs, shock absorbers, torque rods, mud flaps.

Solid axles: translate `axle_n` in Z by the mean travel of its two wheels and roll it about X by
`atan((zL − zR)/track)`. `kz_pose.Poser` is the worked example, including the bogie balancers and prop shafts.

## Lamps, tell-tales and switches

Every lamp is a real unit, not a glowing plate: a chromed reflector bowl, a halogen capsule on its stem and a
glass lens (fluted on the rectangular headlamps, ringed on the round ones, moulded and coloured on the signals).
The game finds them by object name: `lens_<id>` is the glass, `bulb_<id>` the filament, `reflector_<id>` the
rest. Ids: `low_L/R`, `high_L/R`, `fog_L/R`, `drive_L/R`, `park_L/R`, `turn_FL/FR`, `side_FL/FR`, `turn_RL/RR`,
`stop_L/R`, `reverse_L/R`, `marker_roof_L/R`, `marker_id_0..2`, `marker_side_L/R`, `search`, `dome`.
`lamps.json` lists each with its position and facing.

On the dashboard, each tell-tale is its own object `tell_<name>` (`turn_left`, `turn_right`, `high_beam`,
`lights`, `diff_lock`, `low_range`, `oil`, `charge`, `coolant`, `air_front`, `air_rear`, `park_brake`, `stop`)
and each push switch its own `switch_<name>` (`lights`, `fog`, `drive_lamps`, `hazard`, `wiper`, `diff_lock`,
`low_range`, `dome`, `search`, `starter`, `ignition`).

## Soft tyres

The tyre is one watertight skin (chevron tread on a sheared grid) weighted to 32 ring bones: the tread follows
its ring bones fully, the sidewall progressively less, the bead stays on the wheel. Per tick:

1. `WheelContactSampler` casts N radial × M lateral rays per wheel (already in `docs/ARCHITECTURE.md`). The
   penetration of each ray goes into `TireCarcass.Table` (`SetFromFan` resamples a ±90° fan onto the ring).
2. `TireCarcass.Solve(columnOffsets, AvgLatForce, AvgLongForce, pressureRatio)` gives per hub direction:
   radial flattening, patch tilt, sidewall bulge, lateral lean, circumferential wind-up.
3. `SampleBone(i, wheel.SpinAngle)` resamples that onto the spinning bones; the adapter writes each bone's
   local position, rotation and scale using `RestDirections`.

The solver is visual only: `WheelSim` still owns the forces. Because both read the same penetrations, the
flat spot shown is the deflection the physics computed. `TireParams.HaulerOffroad` sets the radial stiffness
so the laden wheel load gives the drawing's 630 → 590 mm static radius.

Measured on the rig by `check_rig.py` (flat ground, laden):

| Pressure | Hub height | Deflection | Patch length | Section width |
|---|---|---|---|---|
| nominal | 591 mm | 39 mm | 0.41 m | 0.446 m |
| ×0.5 | 556 mm | 74 mm | 0.54 m | 0.470 m |
| ×0.3 | 509 mm | 121 mm | 0.67 m | 0.526 m |

## Limits of this asset

* **Not yet verified in Unity.** The FBX exports, and the Unity-side adapter (`VehicleRig`, which drives the
  axles, wheels and tyre ring bones) compiles against Unity 6000.3.29f1's libraries, but none of it has been run
  in the editor. See `docs/HAULER_TESTING.md`.
* **Materials are procedural Cycles shaders.** Only base colour, metallic and roughness export. Paint wear,
  grime and mud must be baked to textures (needs UVs, which the build does not create) before the truck can
  look in HDRP the way it does in these renders.
* **Polygon count.** About 1.4 M triangles at full resolution (dented panels and seven dense tyres) and 0.36 M
  in `kamaz_43114_lod1.fbx`. A proper LOD chain is still to do.
* Mud clumps (`mud` collection) and the tilt (`tilt` collection) are left out of the export by default.
