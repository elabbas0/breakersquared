# GROG (Tatra 813 8×8) — model, rig, checks

The game's GROG is a Tatra 813 8×8 "Kolos" with the cargo body and tilt, built to
`docs/VEHICLE_MODELLING_GUIDE.md`. It shares the primitives, rig builder, wheel/tyre and soft-tyre solver with
the KamAZ (`../kamaz_43114/kz_*.py`, `tire_solver.py`).

    python build_tatra_813.py            # -> out/tatra_813.blend, rig_hierarchy.json, lamps.json (out/ is git-ignored)
    python check_tatra.py out/tatra_813.blend
    python ../kamaz_43114/compare_reference.py <reference_813.json> out/tatra_813.blend <dir>
    python render_tatra.py out/tatra_813.blend <dir> front34 rear34 side cab interior interior_rear chassis
    python ../common/optimize_export.py out/tatra_813.blend out grog   # copy grog_game.fbx to Assets/_Project/Art/Vehicles/Grog/

    python pose_open.py out/tatra_813.blend out/tatra_813_open.blend      # front doors open, for `render_tatra.py ... door door_rear door_R`

Needs the `bpy` module (Blender 5.x). `ROUGH=0` skips the surface-imperfection pass for quick iterations.
With a stand-alone Blender instead of the module, run any of them through `../common/blender_run.py`
(pillow has to be in Blender's own Python for the dial textures):

    blender -b --python-exit-code 1 -P ../common/blender_run.py -- build_tatra_813.py

## Reference

`drawingdatabase.com/tatra-813` → `tatra_813.gif` (side, top, front, rear). Keep it in `~/refs/tatra_813/`, never
in the repository. `reference_813.example.json` holds the calibration; point its `image` at your copy.
The interior follows two photographs supplied by the user (driver's side close-up; whole cab from the rear bench).

| View | Calibrated from | Scale |
|---|---|---|
| side | axle lines 1650 + 2200 + 1450; 8800 overall agrees | 116.4 px/m, ground row 464 |
| top | body length 5000; in register with the side view | 116.5 px/m |
| front, rear | ground line; same scale as the side view | 116.4 px/m |

**Disagreement recorded.** In the front and rear views the printed 2500 (width), 2050 and 2000 (tracks) would give
112–113.5 px/m, but at that scale every height comes out 3 % too tall against the side view and the body 2.44 m
wide against the top view's printed 2290 inside. The views are drawn at 116.4 px/m and those three figures are
not held to scale. Decision: the model keeps the **printed** tracks (2050 / 2000) and takes heights and body
widths from the drawing. That costs a little silhouette score at the tyres in the front and rear views.

## Numbers

| Check | Result |
|---|---|
| Overall length | 8.800 m (printed 8800) |
| Silhouette IoU | side 0.948, front 0.938, rear 0.922, top 0.947 (target 0.95: not reached, see open items) |
| Skinning | 8 soft tyres, weights sum to 1, at most 3 influences |
| Tyre settling at laden load | hub 589 / 587 mm (static radius 590), 41–43 mm deflection |
| Attachment | 164 of 164 parts connected to the backbone |
| Wheel clearance | ≥160 mm bump travel straight ahead; 120 mm at the 25° lock (first contact: fender) |

Geometry: 164 objects, 353 bones, 1.57 M triangles at full resolution, 367 k in the game FBX.

## Rig

Every bone's rest axes are the vehicle axes (+X forward, +Y left, +Z up).

* `frame` — root (backbone tube and upper frame).
* `halfaxle_<1..4><L|R>` — **swinging half-axles**: rotate about X through the bone head; the wheel rises by
  `arm_m · sin(angle)` and leans with it. Left: + = up. Right: − = up. Limits −9°…+11°.
* `knuckle_<1|2><L|R>` — steering on the first two axles; the second turns 0.57 of the first (`steer_ratio` in
  `rig_hierarchy.json`). Lock 25° / 14.5°.
* `wheel_<n><s>` and 32 tyre ring bones `ts_<n><s>_00…31` each, exactly as on the KamAZ.
* `cab` with `steering_wheel`, `needle_speed|tacho|air|oil`, `stalk_turn`, `stalk_wiper` (on the column under the
  wheel), `gear_lever`, `transfer_lever` (on the engine cover behind it), `handbrake`, `pedal_*`, `wiper_L|R`;
  jewel lamps `tell_<name>`, switches `switch_<name>`, the tyre-inflation valve `ctis_valve`.
* `door_L`, `door_R` — the front doors, cut out of the shell (x 0.24…1.08, the bottom edge following the wheel arch),
  hinged on the front edge at x 1.08, y ±1.079 about the vertical. Left opens with a **negative** angle about +Z,
  right with a positive one, to 70°. Each carries `door_glass_<s>`, `door_handle_<s>`, `door_hinge_<s>` and
  `door_inner_panel_<s>`. In Unity (left-handed, y up) that is +70° / −70° about up, as on the KamAZ.
* `bed`, `tailgate`. Tilt bows and canvas are in the `tilt` collection.

Lamps follow the KamAZ naming (`lens_<id>`, `bulb_<id>`, `reflector_<id>`; `lamps.json`).

## Approximations and open items

* **Tyres** are the shared 425/85 R21 mesh (free radius 630, section 425). The sheet draws about 620 × 360.
  This is the largest part of the missing silhouette score in the front and rear views.
* **Branding**: raised `GROG` capitals on the front panel and the tailgate, where the real truck reads TATRA.
* **Not legible on the sheet**, placed by function: exhaust and silencer (kept inboard of the steered tyres after the
  clearance check), torsion bars, shock absorbers, steering box, tanks' exact outline.
* **The rear crew doors are part of the cab shell** (raised beads mark them); they do not open. The front doors do.
* **Placed by function, not from the photographs**: the two column stalks, the auxiliary gearbox lever and the
  tyre-inflation valve on the console's upper cover plate. The wiper toggle on the console (`switch_wiper`) stays.
* **No thrown-mud pass yet** (the KamAZ has one). The imperfection pass (bevels, waviness, dents) is applied.
* **Not in the game yet.** The Unity adapter (`VehicleRig`) poses solid axles; the GROG needs a swing-axle branch,
  an eight-wheel config and a prefab. The FBX, `rig_hierarchy.json`, `wheel_clearance.json`, `lamps.json` and the
  dial textures are in `Assets/_Project/Art/Vehicles/Grog/` ready for that.
