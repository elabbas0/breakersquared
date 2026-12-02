# breaker² — Roadmap

Status key: ☐ not started · ◐ in progress · ☑ done (verified in Unity by elabbas0)

Each milestone ends with a **test scene**, a **"what good feels like"** checklist, and updated docs.

**Demo release:** see [DEMO_RELEASE_PLAN.md](DEMO_RELEASE_PLAN.md) for the itch.io demo (map art, multiplayer menu and roles, the scout + truck contract, vehicle textures, store launch).

---

## M1 — Single vehicle, full-wheel tire model ◐
**Goal:** one scout car driving on a test terrain with a curb, rocks, a ramp and a flat area. Every force is visible in the debug overlay.

- ☐ Project skeleton, assemblies, docs
- ☐ Pure C#: `TireModel` (Pacejka-lite, combined slip, load sensitivity, relaxation, Mz)
- ☐ Pure C#: `SuspensionSim` (unsprung hub, bump/rebound damping, bump stops, ARB, tire + rim spring)
- ☐ Pure C#: `EngineSim` (torque/friction curves, starter, idle control, stall, limiter)
- ☐ Pure C#: `DrivetrainSim` (clutch, manual/auto gearbox, torque converter, diffs open/locked/LSD, AWD/4×4, brakes as constraints)
- ☐ Pure C#: `VehicleSim` sub-stepped integration
- ☐ EditMode unit tests for all of the above
- ☐ `WheelContactSampler`: batched multi-sphere-cast full-wheel contact with effective plane
- ☐ `VehicleController`, input (keyboard/gamepad), first-person camera, dev orbit camera
- ☐ ScriptableObject configs (vehicle, tire, suspension, engine, transmission, surface)
- ☐ Debug overlay: contact points, force vectors, slip ratio/angle, suspension travel, drivetrain
- ☐ Editor menu: build test terrain scene + scout car prefab + default configs
- ☐ Verified in Unity (elabbas0)

## Hauler prototype (out of sequence) ◐
A drivable 6×6 hauler ahead of M2, to judge the truck, its tyres and its cab. See `docs/HAULER_TESTING.md`.

- ◐ Hauler model, rig, soft tyres (`tools/blender/kamaz_43114`, `VehicleRig`, `TireCarcass`)
- ◐ Hauler sim presets: diesel, 5-speed + range, permanent 6×6 with lockable centre diff (`HaulerPresets`)
- ◐ Lamps as filaments, flasher, battery/alternator voltage (`VehicleElectrics`)
- ◐ Working cab: gauges, tell-tales, switches, pedals, lever, wipers; air-brake reservoir (`VehicleCabin`)
- ◐ Mud that packs tyres and cakes the chassis (`MudState`, `VehicleMud`), ahead of M4's deforming ground
- ◐ Camera-only player: walk, get in and out, third-person test camera (`PlayerRig`)
- ◐ Gear indicator that fades in on a shift (`GearIndicator`); no other driving HUD
- ☐ Verified in Unity (elabbas0)

## M2 — Networked 2-vehicle driving ☐
- Fish-Net install, `NetworkBootstrap` (host / join / solo)
- Transport abstraction: Tugboat (local/LAN) now, FishySteamworks (Steam P2P) behind the same interface
- Hauler truck config (6×6, heavier, diesel, low range)
- Owner-simulated vehicle, host validation, 30 Hz snapshots, 100 ms interpolation buffer, kinematic proxies
- Seat/ownership handoff; solo vehicle switching
- Net debug overlay (RTT, snapshot buffer, corrections)

## M3 — Winch + on-foot ☐
- First-person character controller, enter/exit vehicles, hold/drop/hand-over items
- Winch: drum, cable (verlet rope visual + a single distance constraint for physics), hook carried by hand, anchors (trees, rocks, ground anchor, the other vehicle), snatch block (later)
- Same-peer simulation while two vehicles are cabled (ownership transfer)

## M4 — Mud surfaces + deformation ☐
- Surface database: terrain layers → `SurfaceConfig`
- Rut RT per tile + CPU mirror, stamping from tire contacts, sinkage, bulldozing
- Weather stub (wetness slider) feeding grip and mud depth

## M5 — Tire damage ☐
- `TireState` (pressure, leak, puncture, blowout, temperature, wear) on the host
- Pressure → stiffness, radius, grip. Rim contact.
- Flat-tire audio + feel (wobble, pull)

## M6 — Repair + tools ☐
- Parts (tire, battery, radiator, fuel pump, suspension) with health and effects
- Toolbox on the scout, physical tools, networked repair state machine with progress and failures

## M7 — Walkie-talkie ☐
- `SignalModel` (distance, terrain occlusion, antenna height) + `RadioDsp` (band-pass, static, dropouts) – pure C#, tested
- PTT, channels, in-hand and vehicle-mounted radios
- `IVoiceTransport`: Steam Voice adapter (default), Dissonance adapter optional

## M8 — Weather + wind ☐
- Weather state machine (rain, wetness, temperature, time of day), replicated
- Wind field (base + gust noise + local zones), `AeroBody` on vehicles

## M9 — Dirt visuals ☐
- Dirt mask RTs (body + tire), accumulation, drying, washing; HDRP shader graph

## M10 — Solo / 4-player modes ☐
- Solo: vehicle switching, winch-to-anchor flows, AI-less
- 4-player: passenger seats/roles, convoys, one rescue vehicle per session (ambulance truck **or** semi-sim helicopter)

## Later
- 10 × 10 km world streaming (tile manager, LODs, interest points). Some streaming is needed as soon as the first real map exists (between M4 and M6).
- Steering wheel + force feedback (`Mz` is already computed)
- Engine thermals/fluids, fuel system, openable trunk/hood/doors with cargo
- Small plane / drone using the same wind system
