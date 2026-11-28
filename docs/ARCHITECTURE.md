# breaker² — Architecture

> Living document. Update it in the same commit as any change that breaks what it says.

## 1. Pillars and constraints

* **Co-op off-road sim.** Scout car (light, fast, fuel/spares/**the only toolbox**), hauler truck (heavy, cargo, winch), and in 4-player mode one rescue vehicle per session (helicopter **or** ambulance truck).
* **First-person only** for players. Free/chase cameras exist only as dev tools.
* **Cars, trucks and the environment are full sim.** Engines are fully modelled (torque curve, friction, starter, stalling, clutch, manual or automatic chosen at session start). Aircraft are **semi-sim**.
* **One codebase.** Solo = host with no clients. 2-player co-op is the design target, and 4-player adds passengers, convoys and the rescue vehicle.
* **Solo dev.** Pure logic lives in plain C# (`noEngineReferences`) so it is unit-testable outside Play Mode. Unity-side code is a thin adapter.

Target hardware baseline: i5-12400F / RTX 3060 Ti 8 GB / 16 GB at 1080p–1440p, 60 fps.

Engine: **Unity 6000.3 LTS, HDRP 17.3**, Input System, Unity Test Framework. Networking: **Fish-Net** with a **Steamworks P2P** transport (FishySteamworks), stubbed with Fish-Net's local `Tugboat` transport until Steam is wired up.

## 2. Tick rates

| Loop | Rate | Owner | Notes |
|---|---|---|---|
| Render / input sampling | variable (vsync) | every peer | Inputs are sampled in `Update` and latched for the next physics tick. |
| **Physics (PhysX + vehicle)** | **100 Hz fixed** (`Time.fixedDeltaTime = 0.01`) | the simulating peer | Rigidbody chassis, wheel casts, tire forces. |
| Vehicle sub-steps | 8 × per physics tick (800 Hz) | same | Scalar-only: wheel spin, tire slip relaxation, unsprung hub, drivetrain constraints. No casts. |
| **Network tick** | **30 Hz** (Fish-Net `TimeManager`) | host + clients | State snapshots and RPCs. Fully separate from physics. Fish-Net physics mode = `Unity` (Fish-Net does not step physics). |
| Remote-vehicle interpolation | render rate, 100 ms buffer | observers | Hermite position interpolation, slerp rotation, wheel state lerp. Extrapolation capped at 250 ms. |
| Radio signal model | 10 Hz | each listener locally | LOS/terrain sampling is amortised over frames. |
| Voice frames | 50 Hz (20 ms Opus) | backend | Steam Voice or Dissonance behind `IVoiceTransport`. |
| Weather state | 1 Hz sim, replicated on change | host | Rain, wetness, temperature, wind base. |
| Wind gust field | evaluated on demand | every peer | Deterministic noise from `(seed, worldPos, serverTime)`, so no replication beyond seed and base vector. |
| Mud/rut deformation | physics rate, written in batches | the simulating peer | Rut RT updated per tick; CPU height-delta mirror for physics. |

## 3. Network authority (hybrid model)

PhysX is not deterministic and Fish-Net prediction with replay on rigidbody vehicles is a jitter and time sink. We therefore use a **hybrid, host-validated** model:

| State | Authority | Replication |
|---|---|---|
| A vehicle's chassis/wheel physics **while a player drives it** | **Driver's peer simulates it locally** (zero input lag) | Owner → host → others at 30 Hz snapshots. The host validates (speed, teleport and penetration sanity) and can force a correction. |
| Unoccupied vehicles, winch rope, towed vehicles | Host simulates | Host snapshots. While a winch connects two vehicles, **both are simulated by the same peer** (ownership transfer) so the rope constraint is solved in one physics scene. |
| Tire pressure, part health, damage events | **Host** | SyncVars and events. The simulating peer *reports* impacts (impulse, sharp-object id); the host decides on punctures and blowouts and broadcasts them. |
| Repairs, tools, item ownership, toolbox inventory | **Host** | Server RPC request → host validates (has tool, in range, part state) → progress broadcast → result. |
| Items in hand / dropped physics items | Host (physics when dropped), holder (while held) | Snapshots; ownership transfer on pick-up and hand-over. |
| On-foot characters | Owning client (kinematic controller) | Owner snapshots 30 Hz, host sanity checks. |
| Weather, time of day, wind base and seed | Host | SyncVars. |
| Terrain ruts | Each peer deforms locally from replicated wheel tracks (deterministic stamping) | Host sends compact rut stamps for late joiners and corrections. |
| Radio channel, PTT state | Owning client | SyncVars. Signal quality is computed **locally by each listener**, so no replication is needed. |

**Solo** is the same code with the host as the only connection. **Switching vehicles** in solo is an ownership change on the host itself.

**Authority invariants**

1. Only the host mutates persistent gameplay state (damage, inventory, repairs).
2. The simulating peer of a vehicle is the only one that writes its Rigidbody. Everyone else has it **kinematic** and driven by the interpolator.
3. All pure-logic systems take explicit inputs and `dt` and own no global state, so the same code runs on host, client and in tests.

## 4. Systems and data flow

```
           ┌──────────── Input (Update) ────────────┐
           ▼                                        │
 VehicleInput (latched) ──► VehicleController (FixedUpdate, 100 Hz)
                              │ 1. WheelContactSampler: SpherecastCommand batch
                              │    (N radial × M lateral casts per wheel)
                              │ 2. Build ContactPatch per wheel (effective plane)
                              │ 3. VehicleSim.Step(dt)  ── pure C# ───────────┐
                              │      8 sub-steps:                             │
                              │        Suspension hub (unsprung mass)         │
                              │        TireModel (Pacejka-lite, relaxation)   │
                              │        Drivetrain solver (engine/clutch/      │
                              │          gearbox/diffs/brakes as constraints) │
                              │ 4. Apply averaged forces to Rigidbody  ◄──────┘
                              │ 5. Telemetry ring → DebugOverlay
                              ▼
                 Surface/Mud system ◄── contact positions (ruts, sinkage)
                 Damage system      ◄── impacts, overheating (host)
                 Wind field         ──► Aero forces (vehicles, aircraft)
                 Weather            ──► surface grip, mud depth, dirt drying
```

### 4.1 Vehicle physics (Milestone 1)

**Chassis.** A Unity `Rigidbody` (sprung mass) with box/convex colliders for the body only. Its centre of mass and inertia tensor are set from config, never left automatic. Wheels have **no colliders**: contact is computed by our own casts.

**Full-wheel contact (`WheelContactSampler`).** Per wheel, the tire is sampled with `M` lateral columns across the tread width (default 3). Each column has `N` radial sphere casts in the wheel plane, spread over ±90° around "down" (default 11). Casts start at the hub (offset along the axle per column) and travel `R − r_s`. All casts of a vehicle go in **one `SpherecastCommand.ScheduleBatch`** (persistent NativeArrays, zero GC).

For each hit, the sampler computes an **exact planar penetration**, independent of which ray found the surface:

```
δ_i = R·sqrt(1 − (n_i·axle)²) − dot(origin_i − p_i, n_i)
```

The hits are fused into one **effective contact plane**: `δ = max δ_i`, `n = normalize(Σ δ_i n_i)`, `p = Σ δ_i p_i / Σ δ_i`. This is the same idea as the *effective road plane* in MF-Swift's tandem-cam enveloping model, done with casts. On a curb, the forward samples hit the edge, the normal tilts backwards, and a driven wheel climbs. A rock under one shoulder only hits one column.

**Suspension (`SuspensionSim`).** Each wheel hub has **unsprung mass** and moves along the strut axis `u`. Per sub-step:
`m_u·ẍ = F_tire·u − F_spring(x) − F_damper(ẋ) − F_bumpstop(x) + m_u·(g·u − a_chassis·u)`.
The tire is a radial spring/damper (`k_t`, `c_t`). Past the sidewall limit, `R − R_rim`, the much stiffer **rim** spring takes over (this reuses directly for flats in Milestone 5). Damping is split into bump and rebound with a slow/fast knee. The anti-roll bar couples left and right on each axle. The chassis receives the strut force along `u`, and the off-axis components of the contact force at the contact point.

**Tire forces (`TireModel`).** Simplified Pacejka (Magic Formula, `B, C, D, E` per axis) with:
* load sensitivity `μ(Fz) = μ0·(1 − k·(Fz/Fz0 − 1))`;
* combined slip through the normalised slip vector (friction-ellipse behaviour);
* **slip relaxation lengths** (first-order transient slip), integrated implicitly, so standstill and parking on slopes are stable without hacks, plus low-speed damping;
* pneumatic trail giving self-aligning torque `Mz` (used later for force feedback and steering feel);
* rolling resistance and surface multipliers (grip, rolling resistance), with sinkage in Milestone 4;
* hooks for pressure (stiffness, radius, grip), which Milestone 5 drives.

**Soft-tyre visuals (`TireCarcass`).** Tyre meshes are skinned to a ring of bones under the spinning wheel bone (32 on the hauler's 425/85 R21). `TireCarcass` takes the same per-ray penetrations the contact sampler already produced and returns one small pose per ring bone: radial flattening, patch tilt, sidewall bulge, lateral lean and wind-up. It is pure C#, allocation-free and visual only: `WheelSim` owns the forces, and because both read the same penetrations the flat spot on screen is the deflection the physics computed. Pressure (Milestone 5) feeds both through `StiffnessScale`. The rig, its bone list and the reference Python solver are in `tools/blender/kamaz_43114/`.

**Drivetrain (`DrivetrainSim`).** Rotating bodies are the engine and each wheel. Massless components (clutch, gearbox, transfer case, differentials, brakes) are **velocity constraints solved with sequential impulses** (8 iterations). Friction-limited constraints (clutch capacity, brake torque, LSD/locker capacity) clamp their accumulated impulse, which gives exact lock-up with no oscillation:
* clutch: `ω_e − G·ω_shaft = 0`, |T| ≤ pedal·T_clutchMax;
* open diff: torque split is implicit in the Jacobian weights (`ω_in = s·ω_a + (1−s)·ω_b`);
* locked diff / LSD: `ω_a − ω_b = 0` with infinite / bounded capacity;
* brakes and handbrake: `ω_w = 0` with |T| ≤ brake torque;
* automatic: a torque converter (explicit fluid coupling with torque multiplication), lock-up clutch as a constraint, shift scheduler, and Park as an unbounded output lock.

**Engine (`EngineSim`).** Wide-open-throttle torque curve and friction/pumping torque curve (both LUTs), inertia, an idle PI controller, rev limiter, starter motor, ignition and fuel flags, and **stall** below the stall RPM. Fuel flow and temperature hooks are reserved for Milestone 6 (fuel pump, radiator).

**Ordering inside `FixedUpdate`.** Inputs → casts (pose from the end of the previous PhysX step) → `VehicleSim.Step` → `AddForceAtPosition` → PhysX steps. Wheel visuals are placed in `LateUpdate` from the interpolated rigidbody plus suspension travel.

### 4.2 Surfaces, mud and ruts (Milestone 4)
* `SurfaceConfig` covers grip, rolling resistance, sinkage rate, mud depth, deformability, dust/mud emission and wetness response. Lookup order: rut/mud map at the contact point, then terrain layer weights (splat), then collider `PhysicsMaterial` via `SurfaceDatabase`, then the default.
* **Ruts:** each terrain tile has an R16 **deformation render texture** (≈ 10 cm/texel near players, using a sliding window). Wheels stamp `depth = f(load, slip, soil softness, wetness)` through a compute shader. A **CPU-side mirror** of the same window (Burst job) gives wheel casts a height offset, so the physics feels the rut without re-baking colliders. Unity Terrain colliders are never rewritten at runtime. HDRP terrain displacement (tessellation or vertex offset) renders the ruts.
* Sinkage: wheels in deep mud get extra rolling resistance, a lower effective radius and a bulldozing force.

### 4.3 Wind and aero (Milestone 8)
`IWindField.Sample(worldPos, time) → (velocity, turbulence)` is the single entry point. It combines:
1. a base vector from weather;
2. a gust field from domain-warped 3D noise scrolled with the base wind;
3. local `WindZone` volumes (ridge speed-up, valley channelling and shelter) placed in the world.

`AeroBody` (vehicles) uses a cross-section area per axis (front, side, top) and Cd/Cs/Cl. `AeroSurface` (aircraft and rotor discs, Milestone 10+) uses the same sampler. The helicopter is **semi-sim**: collective, cyclic and pedals, momentum-theory rotor thrust, ground effect, translational lift, wind drift, simplified vortex-ring state, and an optional stability assist.

### 4.4 Tire damage (Milestone 5)
`TireState` covers pressure, temperature, wear, a leak rate, and punctured/blown flags. Pressure scales radial stiffness, rolling radius, the cornering stiffness `B`, peak μ and rolling resistance. Below ~0.3 bar, rim contact dominates: the rim spring, metal-on-ground grip, wobble from tire-bead slip and a "flop" audio cue. The host owns all state transitions. Impacts (`δ` overshoot × speed), sharp-surface tags and over-temperature drive punctures and blowouts.

### 4.5 Parts, repair and tools (Milestone 6)
`Part` (health, wear rate, failure effects) covers tires, battery, radiator, fuel pump, suspension, and later starter and alternator. Effects are plain multipliers consumed by the sims: a weak battery lowers starter torque, a damaged radiator raises engine temperature, and a failing fuel pump caps fuel flow (engine sputter and stall). **Tools are physical, networked items** (wrench, jack, tire iron, tyre plug kit, multimeter) that spawn only in the scout's toolbox. A repair is a host-run state machine: `Request → Validate (tool in hand, in range, part accessible) → Progress (hold, interruptible) → Success | Fail (skill/roll, part damage)`. Clients only predict the progress bar.

### 4.6 Walkie-talkie (Milestone 7)
The pipeline is backend-agnostic:
```
Mic → IVoiceTransport (Steam Voice | Dissonance) → per-listener RadioReceiver
    → SignalModel.Quality(tx, rx, terrain) → RadioDsp (band-pass 300–3000 Hz,
      bit-crush/saturation, static noise bed, gated dropouts, squelch tail)
    → AudioSource on the in-hand radio
```
`SignalModel` is pure C#. It combines free-space path loss with a terrain-obstruction term from `K` samples along the path against the heightmap (Fresnel-zone-lite knife-edge loss) and an antenna-height bonus (roof antenna versus handheld). `RadioDsp` is pure-C# DSP (biquads, noise, gate) driven from `OnAudioFilterRead`, allocation-free. Proximity voice is disabled at transport level. **Default backend:** Steam Voice, with Dissonance as an alternative. Only the transport adapter differs.

### 4.7 Dirt visuals (Milestone 9)
Per-vehicle **dirt mask** RTs (body UV space and tire UV space) hold channels R = wet mud, G = dry dust, B = wetness. Wheel contacts with mud write into the tire masks, and spray particles hitting the body write via projected stamps. Drying is driven by temperature, sun and wind, and washing by rain intensity and water volumes. A custom HDRP Lit shader graph blends dirt layers by these masks.

### 4.8 World and streaming (10 × 10 km)
* The map is **centred on the origin** (±5 km, about 7 km at the corners), where float precision is ≈0.5 mm. That is acceptable for PhysX and rendering. **No floating origin**: the host runs a single physics scene for players who can be kilometres apart, and a floating origin cannot serve them all.
* The terrain is a grid of tiles (e.g. 20 × 20 tiles of 500 m) in addressable scenes. A `StreamingManager` keeps a **set of interest points** (every player and every simulated vehicle):
  * **host:** loads *collision + gameplay* for tiles around **every** interest point, and *rendering* only around its own camera;
  * **client:** loads collision and rendering around its own player only.
  * Tiles with no interest point are unloaded completely.
* LOD rings: full detail within 500 m, impostors and terrain LOD beyond. Ruts persist per tile as compressed stamp lists, so unloading loses nothing.

### 4.9 Characters (Milestone 3+)
First-person kinematic character controller (capsule sweep, slopes, stairs). It handles entering and exiting vehicles, physical item hold (spring-joint carry), hand-over, interacting with vehicle parts (doors, hood, trunk, fuel cap, winch hook), and kneeling at a wheel. Owner-simulated, host-validated.

## 5. Folder layout and assemblies

```
Assets/_Project/
  Scripts/
    Core/            Breaker.Core            (pure C#)  math, LUT curves, interfaces (IWindField…)
    Vehicle/Sim/     Breaker.Vehicle.Sim     (pure C#)  tire, suspension, engine, drivetrain, VehicleSim
    Vehicle/Runtime/ Breaker.Vehicle         (Unity)    configs (SO), VehicleController, contact sampler, input, cameras
    DebugTools/      Breaker.DebugTools      (Unity)    overlay, telemetry graphs, dev cameras
    Editor/          Breaker.Editor          (Editor)   test-scene builder, config defaults, menus
    (later) Net/ Surfaces/ Weather/ Wind/ Damage/ Repair/ Items/ Radio/ Characters/ Streaming/
  Tests/
    EditMode/        Breaker.Tests.EditMode  pure-logic tests (tire, suspension, drivetrain, engine)
  Configs/           ScriptableObject assets (vehicles, tires, engines, surfaces)
  Scenes/            test scenes (generated by Breaker ▸ menu)
  Art/ Audio/        (LFS)
docs/                ARCHITECTURE.md, ROADMAP.md, TUNING.md, SETUP.md, VEHICLE_MODELLING_GUIDE.md
tools/blender/       per-vehicle Blender build, compare, check, render and export scripts (outputs in out/, git-ignored)
tools/checkbuild/    off-Unity compile + test harness for the pure assemblies (dotnet)
```

Dependency rule: `Core ← Vehicle.Sim ← Vehicle ← DebugTools`, and `Editor` depends on all. Pure assemblies never reference `UnityEngine`. Config structs are `[Serializable]` plain structs defined in the pure assemblies and embedded in ScriptableObjects, so there is one source of truth and no copy step.

## 6. Performance rules

* No allocations in `FixedUpdate`/`Update`: preallocated arrays, persistent `NativeArray`, no LINQ, no closures, no `string` building outside debug UI.
* One batched `SpherecastCommand` job per vehicle per tick (≈ 132 casts for 4 wheels at the defaults). Later, all vehicles share one batch through `VehicleSimulationRunner`.
* Vehicle sub-steps are scalar structs, which are cache-friendly and Burst-able later if profiling asks for it. The current cost estimate is ≈ 20 µs per vehicle per tick.
* Ruts, signal LOS sampling and wind noise use Burst jobs where they process large batches.
* The debug overlay is IMGUI and does allocate. It is a dev tool and toggled off by default in builds.

## 7. Known trade-offs (honest list)

| Wanted | What we do | Why |
|---|---|---|
| Fully deformable terrain physics | Collision mesh stays static. A rut height **offset** is applied to wheel casts, and visual displacement is done in the shader. | Re-cooking terrain colliders at runtime is too slow and breaks networking determinism. |
| Pure host authority | Owner-simulated vehicles, host-validated | Input lag on P2P and non-deterministic PhysX |
| Exact tire carcass simulation | Effective-plane enveloping from multi-cast samples plus Pacejka-lite | A real FE or flexible-ring tire costs far more than a 100 Hz × N-vehicle budget allows, and the feel difference is small. |
| Full-sim helicopter | Semi-sim (momentum theory and empirical effects) | Blade-element rotors are a project of their own. |
| 10 km world without floating origin | Origin-centred, ±5 km | Multi-player host physics in one scene |
| Engine thermals/fluids "like real life" | Lumped models (one coolant mass, one oil temperature) | They drive failures convincingly at negligible cost. |

## 8. Git

* Git LFS for all binary assets (see `.gitattributes`). Run `git lfs install` once per machine.
* Use UnityYAMLMerge for scenes and prefabs. Add this to `.git/config` or the global config:
  ```
  [merge "unityyamlmerge"]
      name = Unity SmartMerge
      driver = "'C:/Program Files/Unity/Hub/Editor/6000.3.29f1/Editor/Data/Tools/UnityYAMLMerge.exe' merge -p %O %B %A %A"
  ```
* Small commits. The subject line says what changed and the body says why or how.
* `data.md` at the repo root is an **untracked** session-context file for handing work between agents. Never commit it.
