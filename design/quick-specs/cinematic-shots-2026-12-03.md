# Quick Design Spec: Cinematic Shots

**Type**: New Small System (dev tooling + a shot list)
**Scope**: A free camera, a clean 4K render and remote driving for the editor remote, and a first set of
pictures for the store page, wallpapers and showing off the mud. No gameplay change; everything is dev-only.
**Date**: 2026-12-03
**Estimated Implementation**: a few hours

## Overview

Pictures of breaker² have so far been editor screenshots from the player's camera, with the HUD on top and the
Game view's odd 2.26:1 shape. This adds what a photographer needs: a camera that can stand anywhere, ride with the
truck or track it from the roadside; a render straight from that camera at any size with no panels on it; and a way
to drive the truck from the remote (pedals, steering, engine, teleport) so the shots can show it working.

## Core Rules

1. `game cam fixed|ride|track x y z lx ly lz [fov]` takes the view from the player (`cam off` gives it back).
   - **fixed**: a tripod in the world looking at a world point.
   - **ride**: mounted on the vehicle (vehicle-local position and look point), with a little lag so it feels hand-held.
   - **track**: a tripod in the world that keeps a vehicle-local point in frame (drive-bys).
2. While the camera is away, the player's own body is drawn as if seen from outside.
3. `game photo <name> [w h] [frames]` renders the camera into a texture of its own for a dozen frames (temporal AA
   settles), then saves `Library/BreakerShots/<name>.png`. The on-screen panels are not in it. Default 3840x2160.
4. `game hud on|off`, `game engine`, `game pedal t s [b] | off`, `game tp x z yaw`, `game mudspots` drive the scene.
5. All of it is behind `BreakerBuild.Dev`; a player build ignores it.

## Shot List

| # | Use | Shot |
|---|-----|------|
| 1 | Game image | The orange 6x6 three-quarter front, low, golden hour |
| 2 | Game image | Cab interior over the driver's shoulder: dash, wear, road ahead |
| 3 | Game image | The three vehicles together |
| 4 | Background | Wide landscape, truck small in frame, long light |
| 5 | Background | Dusk / blue hour wide |
| 6 | Aesthetic | Close detail: weathered paint, chips and rust on the cab corner |
| 7 | Aesthetic | Low wheel-level drive-by, sun behind |
| 8 | Mud | Truck entering a mud field, wheels sinking |
| 9 | Mud | Ride camera at the rear axle: tyres in the mud, ruts behind |
| 10 | Mud | Track camera drive-by through the mud |

## Acceptance Criteria

- [x] Every shot renders at 3840x2160 with no HUD
- [x] At least one picture per use: game image, background, aesthetic, mud and tyres
- [x] The mud pictures show the tyres in the mud (sinking, ruts or splatter visible), not just a truck on brown ground
- [x] No regression: the seat view comes back after `cam off` (seen). Orbit view after `cam off` not tried

## Result

Eleven 3840x2160 pictures in `marketing/shots/`: three game images (convoy at golden hour, weathered cab
corner, the view from the driver's seat), three for mood (low yard shot, into the sun, forest drive-by), two of
the mud (tyres throwing clods, the truck sunk to the axles with water standing in the ruts behind) and three
aerial backgrounds (day, golden, dusk). By 18.2 h the scene is already black (17.7 h was still lit), so no true blue-hour shot.

Note for later: `game engine` starts the engine directly (`VehicleController.DevStartEngine`); holding the
starter through `HaulerDriverInput.Command` from the editor never reached the simulation, for reasons not found.
