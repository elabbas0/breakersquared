# M1 — Setup and test guide

Milestone 1 covers one scout car with the full-wheel tire model, suspension and a fully modelled drivetrain, on a generated test pad.

## 1. One-time setup

1. **Unity Hub → Installs → Install Editor → 6000.3 LTS** (6000.3.29f1 or any later 6000.3.x). Windows Build Support is included by default.
2. In a terminal:
   ```bash
   git lfs install
   ```
   ```bash
   git clone https://github.com/elabbas0/breakersquared.git
   ```
   Then `cd breakersquared` and check out the current development branch.
3. **Unity Hub → Projects → Add → Add project from disk →** select the `breakersquared` folder, then open it with 6000.3.
   * The first import takes a while (HDRP shader compile, 5–15 min).
   * If the **HDRP Wizard** opens, click **Fix All**.
   * If Unity asks to enable the new Input System backend and restart, click **Yes**.
4. Check two settings (they are already set in the repo; confirm they survived):
   * *Edit ▸ Project Settings ▸ Time ▸ Fixed Timestep* = **0.01**
   * *Edit ▸ Project Settings ▸ Tags and Layers ▸ User Layer 8* = **Vehicle**
5. **Run the unit tests:** *Window ▸ General ▸ Test Runner ▸ EditMode ▸ Run All*. Expect **36 green** tests in `Breaker.Tests.EditMode`.
6. **Build the test scene:** menu **Breaker ▸ M1 ▸ Build Tire Test Scene**. It creates:
   * `Assets/_Project/Configs/Scout/*.asset` and `Configs/Surfaces/*.asset`: **commit these**, because they hold your tuning;
   * `Assets/_Project/Scenes/M1_TireTest.unity`, `Prefabs/Vehicles/ScoutCar.prefab` and `Generated/M1/**`: git-ignored, rebuild them at any time.
7. Press **Play**. Click the Game view to capture the mouse (Esc releases it).

> Re-running the builder rebuilds the scene and prefab but **keeps your config assets**. To return to the code defaults, use **Breaker ▸ M1 ▸ Reset Scout Configs To Code Defaults**.

## 2. Controls

| Action | Keyboard | Gamepad |
|---|---|---|
| Throttle / brake | W / S (or ↑ / ↓) | RT / LT |
| Steer | A / D (or ← / →) | Left stick |
| Clutch (manual) | Left Shift (fast press, slow release) | LB |
| Shift up / down | E / Q | RB / X |
| Handbrake | Space | B |
| Starter (hold) | T | A |
| Ignition on/off | I | Y |
| Transfer 2H / 4H / 4L | 1 / 2 / 3 (4L only below 5 km/h) | D-pad ↑ / ↓ |
| Rear locker | L | D-pad ← |
| Clutch assist on/off | C | – |
| Look | Mouse (click to capture) | Right stick (click = recentre) |
| Unflip in place / respawn | Backspace / F5 | View button |
| Debug overlay / detail level | F1 / F2 | – |
| Dev orbit camera (RMB orbit, wheel zoom) | F3 | – |

**Manual gearbox:** sequential R ← N → 1 → … → 5. Without clutch assist you must hold the clutch (≥ 60 % pedal) to engage a gear, otherwise it **grinds** and the shift is refused. **Clutch assist** (on by default; toggle with C) operates the clutch for you at low RPM and during shifts.

The engine starts **off**: hold **T** for about a second.

## 3. Test lanes (spawn faces north, +Z)

```
            z=72..102  dirt MOGULS (cross-axle)              x≈71: twin 30 cm RUTS (dirt, z −60..60)
   z=42..66  [15° slope]      [25° slope]      [35° slope]
   ─────────────────────── concrete slab 120 × 120 m ────────────────────────
   x=−50 parallel curb │ x=−36 curbs │ x=−18 bumps │ x=0 open │ x=18 ramps │ x=36 rocks
                       │ 10cm  z=−35 │ 3 bumps     │ straight │ 15° up/    │ 45 rocks
                       │ 20cm  z=−20 │ washboard   │ (spawn   │  down      │ + boulder
                       │ 30cm  z=−5  │ static log  │  z=−50)  │ 25° kicker │
                       │ 40cm  z=10  │ 80 kg log   │          │  z=2       │
```

## 4. Test checklist — what *good* feels like

Use **F2** to cycle the overlay. Level 3 shows every contact sample: grey = no hit; yellow→red = penetrating. The large yellow dot is the fused contact point. Arrows: **blue** = normal force, **red** = longitudinal, **green** = lateral. The struts are coloured blue (droop) → red (bump stop).

| # | Test | Good |
|---|---|---|
| 1 | **Settle** after spawn, engine off | Drops and settles within ~1 s with at most one soft rebound. Suspension ≈ **35–40 %** on all wheels. Fz ≈ **3.9 kN front / 3.7 kN rear** per wheel (sum ≈ 15.2 kN = 1550 kg). Numbers steady, no creep and no jitter. |
| 2 | **Start**: hold T | Cranks at ~280 rpm, catches in ~0.2 s, settles at **850–900 rpm**. Let go of T too early and it can die again. |
| 3 | **Pull away** (assist ON): E, then W | Smooth launch, no stall. 1st runs out at ~50 km/h. Shift around 3000–4000 rpm. |
| 4 | **Real clutch** (C → assist OFF) | With Shift held, E selects 1st. Releasing Shift gently with a little W gives a progressive bite. Releasing it with no throttle **stalls** (red *STALLED!*). Shifting without the clutch adds a **grind** and is refused. |
| 5 | **Acceleration** (lane C) | 0–100 km/h in roughly **9–11 s** in 2H at full throttle, shifting at ~6000 rpm (sim without aero: 9.0 s 2H / 7.9 s 4H). There is real wheelspin in 1st on a full-throttle launch. Rev limiter at 6300 rpm. |
| 6 | **Braking** from 80 km/h, full S | The fronts lock first (slip κ → −1, front friction circles at the rim). **No ABS**: steering while locked does nothing. Stops in ≈ **30–40 m**. No pitch oscillation after stopping. |
| 7 | **Cornering** at 40 km/h | Lateral dots move out on the friction circles. Inner wheels unload (Fz drops) and the body rolls a little. Lifting off mid-corner tucks the nose in mildly. |
| 8 | **Curbs** (lane A), straight on | **10 cm**: a thump at any speed. **20 cm**: climbs at walking pace in 1st 2H, and at level 3 you see the forward samples hit the edge and the blue normal arrow lean back towards the car. **30 cm**: needs momentum or 4L. **40 cm**: stops the car at crawl speed (the edge is near hub height), with no jitter, no tunnelling and no launch into the air. At speed, any curb drives the strut to red (bump stop) without exploding. |
| 9 | **Parallel curb** (x = −50), left wheels on top | The body leans, the left struts are more compressed than the right, and it stays stable. |
| 10 | **Speed bumps** at 20 / 50 km/h | Two clean thumps at 20, settling quickly. At 50 the front lifts briefly and lands softly. |
| 11 | **Washboard** at 30–60 km/h | The wheels chatter, Fz flickers hard and the car may skip sideways a little but stays controllable. Visible wheel-hop at certain speeds is correct. |
| 12 | **Logs** | Climbs the static log with a double bump. The 80 kg dynamic log rolls and gets shoved by the tire, showing ground reaction forces. |
| 13 | **Ramps** (lane D) | Up, plateau and down are smooth. The kicker at ~40 km/h gives a short jump; landing compresses to the bump stops without bouncing back up. |
| 14 | **Rock garden** in 4L + locker (3, L) | Wheels articulate independently and contact points jump between rocks. It never jitters, sinks into a rock or gets launched. Hits per wheel stay small (1–15). |
| 15 | **Slopes**: 15 / 25 / 35° | **15°**: holds with brake or handbrake with zero creep, and restarts uphill. **25°**: climbs in 1st 2H on concrete. **35°**: needs 4L (rear wheels close to the grip limit). Coming down in 4L 1st, engine braking keeps the speed low. |
| 16 | **Moguls** (dirt, north) | 2H with an open front axle: diagonally unloaded wheels spin and progress stalls (watch ω rpm on the lifted wheel). Rear locker (L) plus 4H/4L: it walks through. This is the off-road feel test. |
| 17 | **Ruts** (x ≈ 71, dirt) | Once in the ruts, steering wants to follow them. Climbing out needs speed and steering, and the shoulder columns hit the rut walls (level 3). |
| 18 | **Stall on a slope in gear** | On 15° with the engine off and 1st selected (assist OFF, clutch released) it holds or creeps very slowly (engine compression). |
| 19 | **Performance** | The overlay's *Physics tick* should be **< 0.5 ms** on the i5-12400F. The Profiler shows **0 B GC Alloc** under `FixedUpdate` (IMGUI allocates in `OnGUI` only while the overlay is visible). |

## 5. If something is wrong

| Symptom | Check |
|---|---|
| Car falls through the slab | Layer 8 must be named *Vehicle* and the car on it. The VehicleController *Ground Mask* must exclude *Vehicle*. |
| Pink / black materials | *Project Settings ▸ Graphics*: a HDRP asset must be assigned. Run *Window ▸ Rendering ▸ HDRP Wizard ▸ Fix All*, then rebuild the scene. |
| No input | *Project Settings ▸ Player ▸ Active Input Handling* = *Input System Package (New)* or *Both*. |
| Compile errors about `Unity.InputSystem` | Package Manager: install Input System 1.20.x. |
| Shaking at standstill | Note which wheel's Fx/κ oscillates in the overlay. Increase `LowSpeedDamping` on the tire config. |
| Car "skates" sideways when parked | Check the lateral numbers. `RelaxationLengthLat` smaller = stiffer hold. |
| Physics tick > 1 ms | Lower `RadialSamples` (13) or `LateralColumns` (2) on the tire config. |

## 6. What to send back

* Pass/fail per test #1–19, plus anything that felt wrong (describe it like a driver: "floaty", "snappy", "sticky").
* These numbers: settle Fz per wheel; idle rpm; 0–100 time; 80→0 distance; which curb heights climb in 2H and 4L; whether 35° is climbable.
* Any console errors (copy the first one in full).

Tuning knobs and what they do are in [TUNING.md](TUNING.md).
