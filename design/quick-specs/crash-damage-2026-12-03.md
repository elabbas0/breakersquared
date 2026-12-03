# Quick Design Spec: Crash damage

**Type**: New Small System
**Scope**: What a collision does to a vehicle and the people in it: dents in the body, lamps that break, a sound, and a jolt to the driver. It does not change handling, does not tear parts off and is not synced between players.
**Date**: 2026-12-03
**Estimated Implementation**: 6 h
**Brief**: `design/game-brief.md` (polish list row "Crash physics")

## Overview

Until now a vehicle that hit something stopped (or shoved it) and nothing else happened: no mark, no sound. Measured in play, the shove itself is already about right: a 1.5 t BANZ hitting a braked GROG side-on at about 10 m/s moves it 0.5 m and turns it 7°, which matches the momentum and the GROG's tyre grip, and full throttle against it afterwards moves nothing. So the physics of the push stays. What is added is what the impact leaves behind. `VehicleDamage` puts itself on every vehicle. On each new contact it works out how hard the hit was (the closing speed along the contact normal) and, above a threshold, presses a dent into the body panels round the point of contact, breaks the lamps inside the dent, plays a crash, and, if the local player is aboard and the vehicle's own change of speed was big enough, hurts them through `PlayerCondition.Struck`.

## Core Rules

1. **Hit strength.** Closing speed `v = |relative velocity · contact normal|` (m/s) at the strongest contact of a new collision. Below `DentFrom` nothing happens beyond PhysX's own response.
2. **Share.** The lighter of two vehicles takes more of the dent: `share = clamp(2·m_other / (m_self + m_other), ShareMin, ShareMax)`; a static object (wall, tree, house) counts as `share = 1`.
3. **Dent.** Depth `d = min(MaxDepth, DepthPerMs · (v − DentFrom) · share)`, radius `r = min(MaxRadius, BaseRadius + RadiusPerMs · v)`. Every body vertex within `r` of the contact point moves inward (towards the vehicle's centre of mass) by `d · w · jitter`, where `w = ½(1 + cos(π·dist/r))` and `jitter` is 0.8 to 1.2 from a hash of the vertex's own position, so panels crumple instead of pressing in smooth and split vertices stay together. No vertex ever moves more than `MaxTotal` from where the model has it. Normals are recomputed only for the vertices that moved.
4. **What dents.** The model's rigid parts (MeshFilters) except glass, lamp lenses and bulbs, reflectors, dial faces and needles, the cab interior, mud and generated glare quads. Tyres are skinned and are left alone.
5. **Lamps.** Above `LampBreakFrom`, any lamp whose lens lies within `0.8·r` of the contact goes dark for good (`VehicleElectrics.BreakNear`).
6. **Sound.** Above `DentFrom` a crash plays where it happened: a generated crunch with a metallic ring, a chassis thump, and above 30 % strength a hard metal creak, with loose things rattling in the cab. Strength `s = clamp01((v − DentFrom) / SoundFull)`.
7. **Driver.** If the local player is seated in this vehicle, `PlayerCondition.Struck(Δv · DriverHurt)`, where `Δv = |impulse| / mass` is this vehicle's own change of speed. With the default 0.6 a 45 km/h stop against a wall is serious and 80 km/h is critical; an ordinary knock does nothing.
8. **Rate.** At most one dent per vehicle per `Cooldown` seconds, so scraping along a wall does not grind the body to nothing in a second.

## Tuning Knobs

All are serialized fields on `VehicleDamage`, defaults below.

| Knob | Default | Range | Category | Rationale |
|------|---------|-------|----------|-----------|
| DentFrom | 2.2 m/s | 1–5 | gate | Parking knocks and kerb bumps leave no mark |
| DepthPerMs | 0.022 m per m/s | 0.01–0.05 | curve | 10 m/s into a wall gives about 17 cm |
| MaxDepth | 0.24 m | 0.1–0.4 | gate | One hit cannot fold the cab |
| MaxTotal | 0.38 m | 0.2–0.6 | gate | Repeated hits stop short of passing through the cab |
| BaseRadius / RadiusPerMs / MaxRadius | 0.30 m / 0.035 / 0.95 m | — | curve | Faster hits spread wider |
| ShareMin / ShareMax | 0.25 / 1.6 | — | curve | The truck hardly marks; the car crumples |
| LampBreakFrom | 4 m/s | 2–8 | gate | A lamp survives a nudge |
| SoundFull | 12 m/s | 6–20 | curve | Full volume from a big crash |
| DriverHurt | 0.6 | 0–1 | feel | Belted driver in a cab |
| Cooldown | 0.12 s | 0.05–0.5 | gate | Scraping |

## Acceptance Criteria

- [ ] Driving the BANZ into the workshop wall at about 10 m/s leaves a visible dent at the front, the headlamps on that side dark, and a crash heard
- [ ] The same hit into the side of the FORILLA dents the BANZ far more than the FORILLA
- [ ] Rolling into a wall at walking pace (under 2 m/s) leaves no mark
- [ ] Repeated hits in one place stop deepening at `MaxTotal`
- [ ] No regression: driving, the mud on the body, the lamps and the doors still work on an undamaged vehicle

## Not in this spec

Parts coming off, glass breaking, damage changing handling or the engine, repairing, saving damage, and showing another player's dents. Each is its own change.
