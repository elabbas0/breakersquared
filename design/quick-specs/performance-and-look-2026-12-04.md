# Quick Design Spec: Frame rate, anti-aliasing, mirrors, guide line, vehicle model pass

**Type**: Tweak (performance and presentation; no rule of play changes)
**System**: Rendering, vehicles, story wayfinding
**GDD Reference**: `design/game-brief.md`; `design/quick-specs/story-wayfinding-2026-12-03.md`
**Date**: 2026-12-04

## Change Summary

The game runs at about 15 fps on the developer's laptop (Intel Core Ultra 7 155U with integrated graphics, 1080p). It should run at 30 fps there without looking much worse. Edges are jagged because there is no anti-aliasing. The mirrors show nothing. After Marta names a place, the player should be able to follow a subtle line of light along the road to it. The vehicle models get a pass for faults.

## Measured (the `-perfbench` build, 1080p, four fixed views)

| Setting | Mean frame time | fps |
|---|---|---|
| High Fidelity (what this laptop was given at first start) | 68.7 ms | 14.6 |
| Performant, before | 45.8 ms | 21.8 |
| Performant, terrain trees off | 35.8 ms | 27.9 |
| Performant, sun shadows off | 41.6 ms | 24.0 |
| Performant, grass off / fog volumes off | about 44.6 ms | 22.4 |
| Performant with TAA, render scale 100 % / 67 % / 50 % | 49.8 / 38.8 / 34.7 ms | 20.1 / 25.8 / 28.8 |
| **Performant, after (budget below)** | **33.4–35.6 ms** | **28–30** |
| Balanced, after | 43.7 ms | 22.9 |
| High Fidelity, after | 67.9 ms | 14.7 |

The frame is GPU-bound, and the laptop's power limit moves a run by ±1.5 ms. The real trees cost about 8 ms at any range from 50 to 85 m. Their geometry is small (about 1 000 triangles near); the cost is the overdraw of their layered, alpha-tested boughs. The scanned props planted among them (rocks, a stump, branches, ferns, shrubs) had 6 000 to 63 000 triangles each and one level of detail; they now have a far level of 900 to 2 500 triangles (`WorldProps`, `tools/blender/common/prop_lod.py`). Once TAA and STP run, pixels matter: going from 100 % to 60 % render scale saves about 12 ms.

## New Rules

1. **First start picks the right level.** A machine with integrated Intel graphics or less than 3.5 GB of video memory starts on Performant, under 7 GB on Balanced, otherwise High Fidelity. Levels are found by name. Before this, the list order was misread and weak machines were given High Fidelity.
2. **Each quality level has a render budget** (`RenderBudget.Levels`):

   | Level | Render scale | LOD bias | Real trees to | Grass | Grass to | Sun shadows to | Cascades | Terrain error | Blended ground to | Effects off |
   |---|---|---|---|---|---|---|---|---|---|---|
   | Performant | 60 % | 0.5 | 65 m | 45 % | 35 m | 50 m | 2 | 14 px | 60 m | fog volumes, contact shadows, SSR, SSGI, motion blur, depth of field, chromatic aberration |
   | Balanced | 80 % | 0.75 | 115 m | 80 % | 60 m | 100 m | 3 | 9 px | 130 m | SSGI |
   | High Fidelity | 100 % | 1.0 | 150 m | 100 % | 70 m | 150 m | 4 | 7 px | 220 m | none |

   Beyond the real-tree range, the far-forest cards take over. Trees cast one-sided shadows on every level (two-sided doubled the cost for no visible gain). Beyond "blended ground", the terrain is drawn from its one pre-blended picture.
3. **Anti-aliasing.** Every world camera uses temporal anti-aliasing. Below 100 % render scale, STP upscales the picture and anti-aliases it at the same time. HDRP dynamic resolution runs in software mode, because hardware mode did nothing on the Intel driver.
4. **Mirrors.** While the local player sits in a vehicle, each piece of its mirror glass gets a planar reflection probe and becomes polished metal. Reflections are 256 px on Performant and Balanced and 512 px on High, drawn to 160 m without shadows or effects. Mirrors are redrawn one at a time, every frame on Balanced and High and every second frame on Performant. Only the player's vehicle has them. High Fidelity also turns on screen-space reflections (wet paint, glass, standing water); Balanced and Performant do not (`RenderTuning`).
5. **Guide line.** A thin (0.28 m), dim, additive line of cyan light lies on the road along the way to the story's place, broken into dashes that drift forward. It shows the next 140 m, narrows to nothing at both ends, follows the roads only (`RoadNetwork`, saved from the map's plan by `bake-roads`), and disappears within 45 m of the goal or when the player is more than 60 m from any road.
6. **Vehicle model pass.** The game models are checked by `tools/blender/mesh_audit.py`. The faults came from `optimize_export.py`'s reduction, not the Blender sources, so the export now mends each part after reducing it (`tools/blender/common/fix_faults.py`): faces of no area and doubled faces are removed, and a face that both runs the wrong way round its edges and faces against its neighbours is turned back. A part that mending would leave worse (by the count of edges whose faces disagree) is kept as it was. Result against the previous game models: BANZ front bumper 6 → 1 flipped edges, FORILLA battery box 17 → 2, FORILLA frame rails 39 → 34, nothing worse anywhere. BANZ wheel wells: the cabin side panels, the raised floor boxes over the rear wheels and the engine-bay sides ran down through the arches and showed as walls where the springs should be. Each arch now has a liner (`wheel_tub_*`: chassis black toward the wheel, trim or bay paint on the far side) with its inner wall at 0.33 m, inboard of the springs, and every cabin part that reached into the well is cut back to it (`build_banz.py` `well_cut`). The headrests sat in the headliner and the rear ones floated without posts; all are lowered clear of it and the rear ones have posts. GROG had no faults. A backup of every vehicle model, texture, prefab and Blender source is in `backups/vehicles-2026-12-03/`, and the commit before it is tagged `before-model-pass-2026-12-03`.

## Tuning Knobs

- `RenderBudget.Levels` (table above)
- `VehicleMirrors`: `Resolution`, `EveryFrames`, `Range`, `Reflectance`
- `GuidePath`: `Length`, `Width`, `Lift`, `Colour`, `Drift`, `HideWithin`

## Acceptance Criteria

- [~] `-perfbench` at Performant, 1080p: mean ≥ 30 fps on the developer's laptop: 28–30 fps measured (from 15), within the laptop's ±1.5 ms power-limit noise of the line
- [x] No visible jagged edges on vehicle outlines or wires at any level (TAA, STP below 100 %; `model-*-2026-12-04.png`)
- [x] The left and right mirrors show the road behind while driving, on all three vehicles (`mirror-*-2026-12-04.png`)
- [~] With a story goal, a faint line on the road leads to it (`guide-line-depot-2026-12-04.png`; every road sample is now reachable). The turn at a junction is not yet seen in a shot
- [~] No regression: the HUD and the story goal show in every shot above; dents and lamps not rechecked

## GDD Update Required?

No.
