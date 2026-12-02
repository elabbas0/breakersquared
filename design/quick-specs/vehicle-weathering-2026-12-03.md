# Quick Design Spec: Weathered vehicles (baked rust, worn paint, metal and height detail)

**Type**: New Small System
**Scope**: An editor bake that makes texture sets for worn vehicle surfaces and puts them on the three vehicles' materials, dashboards included. It does not change the models, glass, lamps, instruments, tyres or the driver.
**Date**: 2026-12-03
**Estimated Implementation**: 4–6 hours

## Overview

The Hauler (6×6 truck), Grog and Banz come out of Blender with flat factory colours, so in the cold light of the
demo they look like new toys. The world is a remote northern depot and these are working machines. `CarWeathering`
bakes procedural, tileable texture sets at 1024² for each kind of surface:
- a **height map**, with a **normal map** derived from it;
- an HDRP **mask map**: metallic in R, occlusion in G, detail in B, smoothness in A;
- a **colour map**.

It then gives every vehicle material a weathered copy that wears them. The copies keep the material's own colour as a
tint, so a green truck stays green, only old. The models have no reliable UVs, so the textures go on with HDRP Lit's
**triplanar mapping in object space**: they move with the vehicle and don't smear.

## Core Rules

1. Each vehicle material is sorted into a **surface class** by its name (and its colour and metallic, if the name
   says nothing):
   - **Paint:** body, cab, doors, bonnet, wings, bed, tank, boxes. The paint fades and has a fine orange-peel. Chips
     show grey primer, and bare steel inside the bigger chips. Rust blooms grow out of the chips (brown-orange, rough,
     raised and pitted). There are vertical rain streaks and grime, darker low down.
   - **Steel:** chassis, frame, axles, springs, bumpers, winch, exhaust. Dark mill-scale steel with heavy rust
     patches, oily grime and scratches. Partly metallic.
   - **Dash:** dashboard, panels, consoles, interior plastic, seats. A fine leather/vinyl grain, a shine worn in where
     hands go (from noise), dust in the low parts, hairline cracks.
   - **Rubber/trim:** black trim, mats, seals, hoses. A matt grain with dust.
   - **Skip:** glass, lamps and lenses, mirrors, dials, plates, needles and pointers, emissive parts, tyres and
     wheels' rubber, the driver, decals.
2. The height map is the source of the normal map (a Sobel filter). The same height drives the mask map's occlusion
   (pits and grooves darker) and the colour's grime (dirt settles in low places).
3. Weathering amounts per class live in `Assets/_Project/Configs/vehicle_weathering.json`. If the file is missing,
   the code defaults (below) are used and written out.
4. The textures go to `Assets/_Project/Generated/Weathering/` (Generated, rebuilt on demand) and the material copies
   to `Assets/_Project/Generated/Weathering/Materials/<Vehicle>/`. The prefabs are edited in place. Building a hauler
   prefab again (`HaulerTestSceneBuilder`) weathers it again.
5. The bake is repeatable: the same seed gives the same textures. It runs from **Breaker ▸ Vehicles ▸ Weather Vehicles**
   and the editor remote (`weather-cars`).

## Tuning Knobs

| Knob | Default | Range | Category | Rationale |
|------|---------|-------|----------|-----------|
| paint.fade | 0.22 | 0–0.6 | look | sun-bleached, not a new colour |
| paint.chips | 0.12 | 0–1 | look | a few chips gathered in worn zones, clean paint between |
| paint.rust | 0.08 | 0–1 | look | rust only in the worst chips, and freckles; none inside the cab |
| paint.streaks | 0.18 | 0–1 | look | rain streaks from the rust down |
| paint.grime | 0.30 | 0–1 | look | dirty working truck |
| steel.rust | 0.40 | 0–1 | look | chassis rusts hardest |
| dash.wear | 0.35 | 0–1 | look | worn shine and dust on the dash |
| tile.metres | 2.4 | 0.5–4 | scale | one repeat per 2.4 m (1.6 m read as a pattern) of the vehicle |
| normal.strength | 0.9 | 0–2 | look | relief at grazing light |
| size | 1024 | 512–2048 | cost | texture resolution |
| paint.scratches | 0.5 | 0–1 | look | branch scrapes (level bundles) and short scratches; also bright scratches on steel |
| paint.dents | 0.5 | 0–1 | look | a few shallow dents per tile, felt in the light only |
| paint.dust | 0.4 | 0–1 | look | a dust film over everything outside |
| paint.mud | 0.3 | 0–1 | look | dried mud specks, more on the frame |
| paint.spots | 0.3 | 0–1 | look | dried water drops |
| dash.scuffs | 0.4 | 0–1 | look | scuffs on dash, trim and rubber; a few tea rings on the dash |

All values live in `Assets/_Project/Configs/vehicle_weathering.json`.

## Revision (same day, from the user)

"dont you think wear is too visible and harsh??" and "not only rust, add more detail". The rust and chips are
now about a third of what they were, softer and partly see-through, with none inside the cab. The detail now
comes from many small things instead of rust blotches:
- **Paint:** branch scrapes, short scratches, shallow dents, a dust film, dried mud specks, water spots and rust
  freckles.
- **Steel:** brushed marks, oil stains, bright scratches and dust.
- **Dash:** scuffs and tea rings.
- **Rubber:** scuffs and crazing.
- **Cloth:** pilling.

## Acceptance Criteria

- [x] From 3–5 m outside each vehicle: worn, chipped paint with rust blooms and streaks. It is not one flat colour.
- [x] At grazing light, the paint and steel show relief from the normal map: pitting, chip edges and orange-peel.
- [x] The chassis and running gear read as rusty steel (seen under the Hauler's bed, browner and less of it after the revision).
- [x] First person in the cab: the dashboard has grain, wear and dust. The dials, needles and glass are unchanged.
- [x] Each vehicle keeps its own colour.
- [ ] No regression: glass, lamps, instruments, tyres and the driver look as before; the demo builds.

## Systems Index

There is no systems index (`workflow: minimal`). This system is below the tracking threshold, so this quick spec is
enough.
