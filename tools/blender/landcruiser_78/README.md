# BANZ (Land Cruiser 78 Troop Carrier) — model, rig, checks

The game's BANZ is a 70-series long-wheelbase wagon with the 2007 face, built to `docs/VEHICLE_MODELLING_GUIDE.md`.
It shares the primitives, rig builder and tyre mesh with the trucks (`../kamaz_43114/kz_*.py`).

    python build_lc78.py                                   # -> out/lc78.blend, rig_hierarchy.json, lamps.json, textures/
    python check_lc78.py out/lc78.blend
    python ../kamaz_43114/compare_reference.py <reference_lc78.json> out/lc78.blend <dir>
    python render_lc78.py out/lc78.blend <dir> front34 rear34 side interior chassis
    python ../common/optimize_export.py out/lc78.blend out banz    # copy banz_game.fbx to Assets/_Project/Art/Vehicles/Banz/

## Reference

`drawingdatabase.com/toyota-land-cruiser-2010` -> `Toyota_Land_Cruiser_2010.gif` (side, top, front, rear). Keep it in
`~/refs/landcruiser/`, never in the repository. The sheet has **no printed dimensions**: every view is scaled from
the 2980 mm wheelbase (246.3 px/m), which gives a height of 2.10 m against the catalogue's 2.115 m.
The drawing is stippled with faint outlines, so its config sets `threshold` 240 and `dilate` 3 (both new options of
`compare_reference.py`).

## Numbers

| Check | Result |
|---|---|
| Silhouette IoU | side 0.952, top 0.966, front 0.929, rear 0.921 (target 0.95: front and rear not reached) |
| Skinning | 4 soft tyres, weights sum to 1, at most 3 influences |
| Attachment | 108 of 108 parts connected to the frame |
| Wheel clearance | 80 mm bump travel straight ahead, 60 mm at the 32 deg lock (first contact: arch flare) |

Front and rear views lose most of their score under the body: the drawing shows axles, springs and steering gear
there in more detail than the model has.

## Body

The shell is one loft from nose to tail (`section()` in the build script): every station has the same seven runs
of points, so the wings, bonnet step, raked screen, leaning cabin sides and roof are one smooth-shaded surface.
The profile's breaks are rounded (`top_z`), which is what makes the screen header roll into the roof. Openings are
cut afterwards; glass, rubber seals, flares and bumpers are separate parts.

## Rig

`frame` root; `axle_1`, `axle_2` rigid axles (heave + roll); `knuckle_L|R`; `wheel_FL|FR|RL|RR` with 32 tyre ring
bones `ts_<wheel>_00..31`; `body` with `steering_wheel`, `needle_speed|tacho|fuel|coolant`, `gear_lever`,
`transfer_lever`, `handbrake`, `pedal_*`. The tyre is the shared truck tyre scaled to 7.50 R16 (0.403 m free radius).

## Open items

* The offline tyre-settling check (`kz_pose`) is sized for the truck tyre and is not run for this model.
* Under-body detail is sparse (no steering linkage, brake lines or panhard rod).
* Rims are the truck's scaled down, not the 70-series six-stud steel wheel.
