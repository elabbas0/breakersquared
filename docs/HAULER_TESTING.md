# Hauler prototype — setup and test guide

A drivable prototype of the 6×6 hauler (badged FORILLA) on a small proving ground, with a camera-only player who
walks, gets in and drives. **Written and compile-checked outside Unity; not yet run in the editor.** Expect to
find things that need adjusting on first play: section 6 says where to look.

## 1. Build the scene

1. Open the project in Unity 6000.3 (see `docs/M1_TESTING.md` for first-time setup). `git lfs install` must
   have been run before cloning, or the truck model is a text pointer instead of an FBX.
2. Menu **Breaker ▸ Hauler ▸ Build Test Scene**. It creates:
   * `Assets/_Project/Configs/Hauler/*.asset` and `Configs/Surfaces/*`: your tuning, commit these;
   * `Prefabs/Vehicles/Hauler.prefab`, `Scenes/Hauler_Test.unity`, `Generated/Hauler/**`: rebuild at any time.
3. Press **Play** and click the Game view to capture the mouse (Esc releases it).

The console prints one line when the model is aligned, for example
`Model aligned: scale ×1, track 2.01 m, front hub height 0.59 m`. If scale is not ×1 or the track is not 2.01 m,
the FBX import went wrong.

## 2. On foot

| Action | Keyboard | Gamepad |
|---|---|---|
| Walk / run | W A S D / Left Shift | Left stick / click |
| Look | Mouse | Right stick |
| Jump | Space | A |
| Get in / out | **F** at a door: left to drive, right to ride (either truck) | Y |
| Two-player menu | F1 (see `docs/MULTIPLAYER.md`) | |
| Third-person test camera | **Tab** (mouse orbits, wheel zooms) | |

Getting out changes nothing on the truck. If the engine is running it stays running, lights stay on, and the
truck rolls away if you left it out of gear without the parking brake.

## 3. Driving

| Action | Keyboard | Gamepad |
|---|---|---|
| Throttle / brake | W / S | RT / LT |
| Steer | A / D | Left stick |
| Clutch | Left Shift | LB |
| Shift up / down | E / Q | RB / X |
| Ignition | I | Y |
| Starter (hold) | T | A |
| **Parking brake valve**: tap = on/off, hold = pull it on gradually | Space | B |
| High / low range (only when stopped) | 1 / 3 | |
| Differential locks (centre + axles) | L | D-pad left |
| **Driving mode**: Automatic → Assisted → Manual | C | Start |
| Lights: off → side → dipped | K | D-pad right |
| Main beam | J | |
| Fog lamps / driving lamps | N / M | |
| Indicators left / right (self-cancel) | Z / X | |
| Hazard | B | |
| Wipers | V | |
| Cab light / searchlight | O / P | |
| Put the truck back on its wheels / at the start | Backspace / F5 | Select |
| Tyre pressure: less air / more air (CTIS) | , / . | D-pad down / up |
| Time of day: scrub, run/stop, next preset | [ ] /  / ' | (none) |

**Starting from cold:** I (ignition, the red tell-tales come on), hold T until it fires, wait for the air: the
air gauges on the sub-panel must pass 4.5 bar before the spring brakes will release, and the red air lamps go
out at 5 bar. Then Space to release the parking brake, E for first gear, and go. The scene starts with 7 bar in
the tanks so you can move off straight away; set `VehicleCabin ▸ Initial Air Pressure` to 0 for the full wait.

**There is no speedometer on screen.** Speed, revs, fuel, temperature, oil pressure, voltage and air pressure
are on the dashboard. The only HUD is a small text panel that fades in when you change gear, range or diff lock,
showing the gear with the range under it, and a one-line prompt for getting in and out.

## 4. What to try

* **Lamps.** Switch the lights on and watch them swell rather than snap; crank the engine with the lights on
  and they go dim and yellow, then brighten when the alternator charges. Indicators fade in and out.
* **Air brakes.** Pump the brake pedal with the engine off: every application costs pressure. Below 4.5 bar
  the truck stops itself.
* **Mud pit** (east of the start, marked MUD). The wheels sink 0.38 m to a firm floor; grip is low and drag
  high. Low range and the diff locks get you through. Tyres come out caked.
* **After the mud.** On the hard pack the caked tyres slip more until you get some speed up and the mud flies
  off. What flies off stays on the chassis.
* **Wet clay** (CLAY): slippery, cakes the tread, no sinking.
* **Logs** (LOGS): alternate sides, to watch the axles articulate and the tyres wrap.
* **Boulders, steps, the 20 % climb and the 25 % side slope.**

## 5. Tuning

All in `Assets/_Project/Configs/Hauler/`: tyre, the two suspension configs, engine, transmission, vehicle.
**Breaker ▸ Hauler ▸ Reset Hauler Configs To Code Defaults** rewrites them from `HaulerPresets`.
Lamp output and filament timing are on `VehicleElectrics`; instrument ranges on `VehicleCabin`; mud pickup and
shedding in `MudState` (defaults) and `VehicleMud`.

## 6. Known limits and first things to check

Unverified until someone plays it:

* **Model import.** Bones are found by name and the model is aligned from its own axle and wheel bones, so
  FBX axis conventions should not matter, but the import itself has not been run.
* **Signs.** Steering-wheel direction, needle direction, pedal and lever directions and wiper sweep were
  derived on paper. If one runs backwards, flip the sign in `VehicleCabin`.
* **Light levels.** Lamp intensities are in candela and emissive values in nits for HDRP; they may need
  scaling to your exposure settings.
* **Lamp glass.** Imported materials are opaque, so lenses glow (emissive) rather than show the bulb through
  clear glass. Making `lamp_glass_*` transparent in HDRP is a material setup step.
* **Suspension.** Each wheel is sprung on its own in the sim; the rig then draws solid axles through the two
  wheel positions. The bogie's load sharing between its two axles is not modelled.

By design, for now:

* **Mud is a surface, not a volume.** The pit is a hard floor under a mud-coloured sheet; ground does not
  deform and there are no ruts (roadmap M4).
* **Mud on the truck** (`VehicleMudDeposits`) is made of lumps with volume, each fixed to the part it hit. On a
  tyre a lump rides that tyre's ring bone: it goes round with the wheel, bulges with the carcass and is pressed
  flat in the contact patch. On the chassis it belongs to the axle, knuckle, mud flap or body piece it struck.
  Lumps thicken while the wheel works in mud, tear off with wheel speed (thick wet ones first), part of what is
  thrown lands on chassis points facing that wheel, wet lumps creep downhill and drip, and everything dries paler
  in about four minutes. Firm ground squeezes the tread clean. Not modelled: whether a panel stands between the
  wheel and a landing point; washing (there is no water yet, `Wash()` exists); mud is not synchronised between
  players. The FBX must be imported readable (the scene builder sets it).
* **Interior controls are keys, not mouse clicks.** Every switch, gauge, lamp and lever moves and reads true,
  but you operate them from the keyboard.
* **Sound covers the engine, starting, the door and a rattle only** (see "Sound" below): that is what there are
  recordings for. The mix levels on `VehicleAudio` are a first guess.
* **The third-person camera is a test tool**, not part of the game.

## Tyres do not turn or deform

If the rims spin and the tyres stand still, Unity imported the truck without its skin weights. Select
`Assets/_Project/Art/Vehicles/Kamaz43114/kamaz_43114_game.fbx`, open the **Rig** tab, set **Animation Type** to
**Generic** and **Avatar Definition** to **No Avatar**, press **Apply**, then run **Breaker ▸ Hauler ▸ Build Test Scene**
again. The builder sets this itself and logs `Soft tyres: 6 skinned tyre meshes found` when it worked.

## Central tyre inflation (CTIS)

Press `,` and `.` (D-pad down and up) to step the selector between **ROAD** (4.3 bar), **DIRT** (2.8), **MUD** (1.8)
and **SAND / SNOW** (0.9). The six tyres move toward the target on their own, with a small panel bottom-left showing each
tyre. Letting air out is quick; putting it back takes a few minutes because it comes from the brake reservoir, so
keep the engine running, and inflation stops below 6 bar so the brakes always keep their air.

What changes with pressure:

* **Softer tyre**: it squashes under the load, the ride gets lower, and a very low tyre on a heavy corner can bottom
  out on the rim. The visual tyre sags with it.
* **Soft ground**: a longer contact patch means more grip and less sinking. Mud and clay are far easier at DIRT or MUD.
* **Hard ground**: low pressure costs rolling resistance and grip, and steering and traction answer later (the tyre
  squirms). Go back to ROAD before driving fast on a hard surface.

Tuning is in `CtisSystem` (`Sim/Ctis.cs`). `VehicleCtis.PunctureWheel(i)` flattens one tyre if you want to test a flat.

## Sound

Nothing is synthesised. `tools/audio/build_hauler_library.py <folder of recordings>` cuts field recordings into
`Assets/_Project/Audio/Vehicles/Hauler` and writes `library.json` there, saying where every clip came from.

| Clip | From | How |
|---|---|---|
| `engine_0602`, `engine_0803`, `engine_1123`, `engine_1539`, `engine_2177` | truck with trailer, idle (soft), start-and-rev, idle (loud), start-and-rev | the stretches where the engine holds one speed, cut to a whole number of engine cycles and cross-faded into a loop; the number is the measured rpm |
| `starter_engage_1`, `starter`, `engine_start_1` | start-and-standby | solenoid clack, 0.3 s of cranking looped, the engine catching |
| `engine_start_2`, `engine_start_3` | the two start-and-rev recordings | the engine catching |
| `engine_stop`, `engine_stall` | the idle loop | slowed to a stop (there is no recording of a shut-down) |
| `door_open_1`, `door_close_1` | cab door | cut apart |

`VehicleAudio` cross-fades the five engine loops by crank speed and bends their pitch in between, so one recording
never has to stretch far. The recordings are all off-load, so load is played: with the pedal up at speed the engine
drops 5 dB and is low-passed, and opens up under power (`Overrun Db`, `Overrun Cutoff`).

**Still silent, because there is no recording for them yet:** turbo, air brakes, parking brake, governor blow-off,
CTIS hiss, low-air buzzer, gear engage/grind/whine, tyres (road, mud, scrub), wind, chassis creaks (`creak_soft_1` …, `creak_hard_1` …)
and rattle (`rattle_shot_1` …), panels (`panel_open_1`, `panel_close_1`), seats (`seat_enter_1`, `seat_exit_1`), suspension thump, relay, switch, wiper. Drop a `.wav` with the matching name into the audio folder (the scene builder's log lists the
names it did not find) and rebuild the scene; repeated one-shots take `_1`, `_2`, `_3` suffixes for takes.

**Licence.** The source files are preview downloads from commercial sound libraries (128 kbit MP3), apart from
the truck-with-trailer recording, whose licence you should check where you got it. They are fine for hearing whether
the system works; buy the full files before a build leaves your machine, and think before pushing the cut clips to a
public repository.

**Local placeholders.** `Assets/_Project/Audio/Vehicles/Hauler/Local/` is git-ignored. A clip there wins over the
library clip of the same name, so it is the place for sounds you may not publish (extracted from another game or a
sound mod) while you look for ones you may. `tools/audio/import_local_sounds.py <folder of .wav>` fills it; its
`MAP` says which file becomes which clip. Delete a file there to get the shipped clip, or silence, back.

The mix follows a few fixed rules (from the game-audio principles sheet):

* **Takes.** A one-shot with several takes never plays the same one twice running, and each play is detuned by a
  few percent.
* **Hierarchy.** Buses sit at fixed levels: one-shots −3 dB, engine −4, driveline −9, tyres −10, cab −12,
  ambience −15. Change them on `VehicleAudio ▸ Mix`.
* **Ducking.** A stall, a door slam or the parking brake pushes everything else down 5 dB for half a second.
* **Distance and the cab.** Outside sounds lose their top end with distance, and are low-passed and turned down
  from inside the cab.
* **Silence.** A loop that has faded out is paused, not left running at zero.

## Driving modes

**C** cycles them; the gear panel names the one you are in.

| Mode | Gears | Clutch | Can it stall? |
|---|---|---|---|
| **Automatic** (default, for learning the truck) | shifts itself; E/Q move a selector R – N – D | automatic | no |
| **Assisted** | you shift with E/Q | automatic | no |
| **Manual** | you shift with E/Q | Left Shift, and you must use it | yes, and it grinds if you miss the clutch |

The automatic shifts up later the harder you press, never into a gear that would leave the engine labouring, and
down when it is about to. It is the same five-speed box with someone else working it, not a different gearbox, so
range, diff locks and the parking brake are still yours.

## Parking brake

The handle is a graduated air valve on spring brakes, as on the truck. A tap of Space throws it right over. Holding
Space pulls it back gradually for a gentle stop on the spring brakes; let go before the latch and it springs forward
again. The brake comes on as fast as air can leave the chambers and comes off only as fast as the reservoir can
refill them (about a second), and below about 5 bar it cannot come fully off: the truck drags until the compressor
catches up. The red lamp flashes while it is on.

## Instruments

The dial faces are textures in `Assets/_Project/Art/Vehicles/Kamaz43114/Textures`, drawn by
`tools/blender/kamaz_43114/make_dial_textures.py` (before this the faces were blank in Unity: the pictures had never
left Blender). Speedometer with an odometer, tachometer with green, amber and red zones, fuel, temperature, oil
pressure, volts and two air gauges with their working zones. The instrument lighting shines through the print.
The speedometer and tachometer needles have mass: they lag, overshoot slightly, waver at a crawl and tremble at
a lumpy tick-over.

## Exhaust smoke

A warm diesel running properly shows almost nothing, and so does this one. Smoke you can see means something:

* blue-white for about 20 s after a cold start, and while cranking;
* black for a second or two when the pedal is stamped down (easing it down makes none);
* black for as long as the engine is lugged below about 1000 rpm at full pedal;
* one last breath when it stops or stalls.

It is one continuous stream of fumes, not puffs: several hundred ragged, nearly transparent sprites a second
(`Art/Effects/smoke_wisp.png`, four different shapes) leave the pipe millimetres apart, so no single one can be
seen; together they are a jet that slows, billows to about a dozen times its width, leans with the wind and thins
away. On `VehicleExhaust`: `Clean Haze` (how visible a healthy engine's exhaust is), `Density`, `Spread`,
`Sprites Per Second` (below about 200 it breaks into puffs again) and `Wind`. `Mode ▸ Both` adds HDRP fog volumes
under heavy smoke; they are off by default because they showed as blobs.

## Cab mounts

The cab sits on stiff rubber: it moves about a centimetre and nods about half a degree under hard braking, and
settles without bouncing. If you want more or less, `VehicleCabMount ▸ Amount` scales all of it; the frequencies
(4.5 Hz, lower = floatier) and damping (0.8, lower = bouncier) are beside it.

## Lamps

Headlamps are 24 V tungsten: about 2950 K, shown as a warm yellow-white (`VehicleElectrics ▸ White Point Kelvin`;
lower it for whiter lamps, raise it for yellower). The beams use a pattern (soft cut-off and hot spot for dipped,
round hot spot for main, a flat band for fog) instead of a plain cone. If they are still too bright or too dim,
`Low Beam Candela`, `High Beam Candela`, `Lens Nits` and `Filament Nits` are the four numbers to change.

## Round 6: mouse controls, new HUD, lamps, mud that sticks, BANZ

Rebuild the test scene first (**Breaker > Hauler > Build Test Scene**): it creates the HUD, its panel settings,
the lamp glass materials and the new components, and re-imports the three models readable.

* **Pointing at things.** The dot in the middle of the screen is the pointer; hold **ALT** to use the mouse instead.
  Outside: point at a door (LMB get in, RMB open/close), the bonnet, tailgate or barn doors (LMB open/close).
  Inside: point at a control. Ignition: click = key, hold = starter. Every tag shows the keyboard key that does the
  same; all the old keys still work. **F1** opens the two-player panel. See `design/ux/hud.md`.
* **Lamps.** Lenses are fluted (headlamps) or prismatic (signals) and milky; lit, they show a hot spot instead of an
  even plate, and each lamp has a glare that grows with brightness and vanishes from behind.
* **Sounds.** Indicator relay tick/tock, switch clicks, wind at speed, forest and gusting wind in the scene, and on
  FORILLA and BANZ a pump hum from ignition-on until the engine runs. These come from the bank mod and are in the
  git-ignored `Local/` folder (`tools/audio/import_local_sounds.py`): fine to play with, not to publish.
* **Mud.** Drive through the pit: lumps build on the tread and sunk sidewalls, go round with the wheel, flatten in
  the contact patch, fly off with speed and land on the arches, axles and flaps. See the limitations list below.
* **BANZ** is the third vehicle (light 4x4, two rigid axles). Its tuning is a first guess and it reuses the truck's
  engine recordings, which are far too low and slow for it.
* **Models.** All three game FBXs now come from `tools/blender/common/optimize_export.py`; per-object numbers are in
  `docs/optimize/`.
