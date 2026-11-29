# Vehicle modelling guide

How to build the next vehicle model for breaker² (scout car, hauler, rescue truck, helicopter) without
repeating the mistakes made on the first one. Read it before starting a model, and work through the checklist
at the end before calling one done.

The KamAZ-43114 hauler is the worked example throughout: `tools/blender/kamaz_43114/` holds the build, compare,
check, render and export scripts, and its `README.md` has the numbers.

This guide replaces the tank guide the project started from. What changed: wheeled vehicles and soft tyres
instead of tracks and armour, Unity instead of O3DE, and three new sections that the first truck showed were
missing (look development, imperfection, attachment).

---

## 1. What went wrong on the KamAZ, and the rule each mistake produced

The shape was right early: the silhouette matched the drawing to 0.95 after two rounds. Almost everything
that went wrong afterwards was something a silhouette cannot see.

| # | Mistake | How it was caught | Rule |
|---|---|---|---|
| 1 | The requested vehicle (KamAZ-4310) had no drawing on the reference site | Search | **Model the variant you have a drawing for, and say so.** Never blend a drawn variant with a remembered one. |
| 2 | A dimension line was taken for the ground line: wheel centres came out at 1.1 m | Wheel-centre height made no sense | After calibrating, sanity-check one known height (wheel centre ≈ static radius) before measuring anything else. |
| 3 | The sheet draws tyres at their free radius, cutting through the ground line | Circle fit: R 0.63 centred at 0.59 | Drawings show the **laden** vehicle. Rest pose = hubs at static radius with undeformed tyres; the tyre solver makes the flat spot. |
| 4 | A seam line was read as the cab's rear wall (10 cm error) | Red strip in the silhouette diff | Line drawings do not tell seams from outlines. The filled-silhouette diff does. |
| 5 | The top view was drawn from the bare-chassis sheet: frame and platform 0.1–0.2 m off the side view | Views disagreed; printed dimension matched the side view | Views on one sheet can come from different variants. **Printed dimensions win**, then the view that carries them. Record every disagreement in the config. |
| 6 | Boolean cuts collapsed the cab to 9 vertices and nothing reported it | Cab missing from the silhouette | Cut on straight-sided solids, deform afterwards. **Assert a polygon count after every boolean.** |
| 7 | Reference silhouette leaked through faint anti-aliased strokes | Blue tyre halves in the diff | Threshold the reference generously and dilate; check the reference mask itself before trusting an IoU. |
| 8 | First renders looked like a toy: flat paint, uniform clay "mud", white sky, endless plane | User: "arcadish and childish" | **Look development is part of the model** (section 7). Never show a first render on a flat plane under a default sky. |
| 9 | Tread lugs built as separate swept boxes came out as twisted shards | Close-up render | Build repeating surface detail as **one watertight skin on a sheared grid**, so feature edges run along grid lines. |
| 10 | Every edge razor-straight, every panel flat | User: "edges of everything look too perfect" | Run the imperfection pass on every fabricated part (section 8). |
| 11 | Mud only as a height tint; chassis clean | User: "no mud in chassis" | Dirt goes where physics puts it: cast it from the wheels (section 8). |
| 12 | Steered tyre passed through tie rod, leaf spring, fender and step | `check_rig.py` clearance sweep | **Run the clearance check every build.** Steering lock and bump travel are functional requirements. Get the lock from the turning radius, not from a guess. |
| 13 | Mirror bracket mounts hung 13 cm in front of the windscreen: placed as if the pillar were vertical | User: "fix the floating mirror", twice | A mount point on a sloped or curved surface is **computed from that surface and asserted against it** in the build. |
| 14 | The first attachment check passed the mirrors because the bracket touched the cab *somewhere* | User saw it; the check did not | A check that passes while the user can see the defect is the wrong check. Fix the check before fixing the model. |
| 15 | Bumper, steps, tanks, lamps, shocks and more had no physical support; bumper + brackets held only each other | Connectivity walk from the frame | **Every part must be reachable from the frame through touching parts** (section 6). |
| 16 | Lamp lenses were transmissive with nothing behind them: black holes | Render | Give a lens a reflector, or make it opaque. |
| 17 | Build outputs went to `assets/` beside Unity's `Assets/` | Review | Outputs go to `tools/blender/<vehicle>/out/` (git-ignored). Case-insensitive file systems would merge the two folders. |
| 18 | A patch script asserted on a no-op replacement and died after rewriting two of three files | Stale behaviour | Patch scripts: assert every replacement matched exactly once, **and write all files only after every assertion passed**. |
| 19 | A material cache kept Python references across `open_mainfile`; `import bmesh` before `import bpy` | Crashes | See section 10. |
| 20 | Rebuilding while a background render re-reads the `.blend` per shot | Nearly | Verify into a second output folder while renders run. |
| 21 | Interior built from memory: generic gauges under a hood, dark and featureless | User: "model the interior properly", then a photo | **An interior needs a reference as much as the outside does.** Ask for one photo before building it; match its character (shapes of lamps, switches, gauges, wheel), not a generic dashboard. |
| 22 | Lettering on the steering-wheel pad came out upside-down; spokes pointed the wrong way | Render from the photo's viewpoint | Check which way a derived axis actually points before laying text or directional parts along it. Render from the reference photo's own viewpoint to compare. |
| 23 | Lamps were flat glowing plates | User: "they don't look like bulb (halogen) lights" | Build a lamp as what it is: reflector, bulb, glass. Name the glass and the filament (`lens_<id>`, `bulb_<id>`) so the game can light them. |
| 24 | New glass lenses rendered black: they sat inside solid bumper and housing material | Lit close-up render | Transparent parts need a real cavity behind them. Cut the pocket, then render it lit. |
| 25 | Tell-tales and switches were merged into one mesh, so the game could not light or press one | Writing the game code | Anything the game must address individually is its own named object from the start. Write the name list in the README. |

---

### Added on the second vehicle (Tatra 813)

| What happened | Rule |
|---|---|
| Front and rear views gave 3 % less px/m from their printed widths than the side view. Heights then disagreed between views. | **Cross-check every view's scale against a second quantity** (a height from the side view, a width from the top view) before trusting the dimension printed on it. Record which figure you decided is not to scale. |
| The cab floor was put above the wheel wells, leaving 1 m of headroom. Photographs showed seats standing on the arch boxes and a floor 35 cm lower. | **Seat the driver before building the interior**: window sill − about 0.45 m = cushion top; if the floor that gives is impossible, the floor is wrong, not the person. |
| Tyres passed straight through a low floor, the steps, the exhaust and the door seams; the clearance check found each one. | **Run the clearance sweep before detailing anything near a wheel**, and again after every interior change: interior parts collide with tyres too. |
| The site served a bot check to scripted fetching. | Fetch the page with the normal fetch tool for the image URL, then download the image itself; do not script around a challenge page. |

## 2. Before modelling: identify and gather

1. **Pin the vehicle down.** Write the exact designation, variant and year at the top of the build script,
   with the look-alikes and how they differ. If the drawing is of a sister variant, the model is of that
   variant.
2. **Get a scale reference.** In order of preference: manufacturer overall-dimension sheet, kit four-view,
   orthographic photos. drawingdatabase.com answers its WordPress API
   (`/wp-json/wp/v2/search?search=<name>`) when the HTML search is behind a challenge page. Keep drawings in
   `~/refs/<subject>/`, never in the repo.
3. **Collect printed dimensions** off the sheet first (wheelbase, track, overhangs, heights, static radius,
   clearance), then other sources. Note which are laden and which kerb values.
4. **Write the feature list per view.** Anything not visible on this variant's reference does not get
   modelled. Where the game needs something the sheet does not show (interior, engine, wiring), build it,
   keep it plausible, and list it as approximate in the README.

---

## 3. Measuring the reference

Vehicle frame: **+X forward, +Y left, +Z up, metres, origin on the ground under the front axle centre.**

- **Calibrate each view separately** from printed dimensions (axle spacing for the side and top views, track
  or overall width for front and rear). Write scale, origin pixel and axis signs into
  `reference_<veh>.json` with a note saying which lines were used. A top view of a left-facing truck has
  +Y pointing *down* the image.
- **Read numbers with code.** `refmeasure.py` finds long straight lines (extension lines, ground line) and
  column runs; `refgrid.py` crops a view with a metric grid for *finding* features. Take dimensions from the
  grid, not from an unscaled crop.
- **Fill a key-dimension table** and put it at the top of the build script as named constants, each tagged
  with the view it came from (`[dim]`, `[side]`, `[front]`, `[rear]`, `[top]`).

---

## 4. Building geometry

Follow `build_kamaz_43114.py`: constants → materials → frame and fittings → powertrain → axles, suspension,
wheels → cab → interior → platform → imperfection and mud → rig → checks.

- **Derive, don't type.** Mount points come from the surface they sit on (`ws_x(z)`, `cab_half_width(z)`),
  dependent dimensions from the measured ones.
- **Cut, then deform.** Booleans on clean prisms, tumblehome and bevels afterwards.
- **Fabricated parts are sheet and section, not blocks.** A fender is a 14 mm pressed sheet with lips, not a
  65 mm band; a step is a box with an opening and a tread.
- **Small fittings are separate objects**, built where they mount, with the bracket that carries them.
- **The game is first-person.** The interior is not optional: dashboard, instruments, steering wheel, pedals,
  levers, seats, door trims.
- **Print the overall numbers** at the end of the build and compare them with the sheet.

---

## 5. Verification loop (after every geometry change)

```bash
tools/blender/<veh>/run_check.sh                      # build + silhouette compare
python tools/blender/<veh>/check_rig.py out/<veh>.blend
```

1. **Silhouette IoU per view**, rasterised straight into the reference's pixel grid. Red = drawing only,
   blue = model only. Red on one side and blue on the other is a calibration offset: fix the config. A band
   along one edge is a shape error: fix the model. Target ≥ 0.95 in every view.
2. **Column profiles** at the features being worked on (`--profile side x1 x2 …`). Aim for 1–3 cm.
3. **Functional checks** (section 6).
4. **A close render of anything the user called out**, and of anything a check just changed, before saying it
   is fixed.

Report numbers, not adjectives.

---

## 6. Rig rules and functional checks

Rig as you build: every object goes through `rig.add(obj, mount_bone, sub=False)`.

- **Every bone's rest axes equal the vehicle axes** (bones point along +Y with zero roll). Game code then
  works in the vehicle frame; `rig_hierarchy.json` gives head, parent, kind, axis and limits per bone.
- **Mechanism bones** (`cab`, `door_*`, `axle_*`, `knuckle_*`, `wheel_*`, `bogie_*`, `propshaft_*`,
  `sideboard_*`, `tailgate`, …) are owned by the first object registered on them.
- **Every other independent part gets its own bone** `p_<object>` under whatever it is bolted to.
- **Sub-parts** (glass, seals, lenses, ribs, clips) stay on their host's bone.
- **Deforming parts are skinned**: tyres, leaf springs, shock absorbers, torque rods, mud flaps. At most 4
  influences per vertex, weights summing to 1.
- **Solid axles** translate by the mean travel of their two wheels and roll by the difference.
- **Keep bone names stable**: game code drives them by name.

`check_rig.py` must pass before anything is shown as finished:

1. **Skinning** normalised, ≤ 4 influences.
2. **Tyres**: at the laden wheel load the hub settles at the drawing's static radius, no tread vertex is
   under the ground, patch length matches the chord.
3. **Wheel clearance**: steered wheels swept through lock × bump travel × articulation against everything
   that does not move with the axle. Writes `wheel_clearance.json`, which the game must respect.
4. **Attachment**: starting at the frame rails, walk the graph of touching parts (6 mm tolerance). Anything
   not reached is floating, including groups that only hold on to each other.

The attachment walk works between objects. Inside one object, assert mount points against the surface they
bolt to at build time.

### Soft tyres

One watertight tyre skin, weighted to a ring of bones under the spinning wheel bone: tread fully, sidewall
progressively less, bead on the wheel. `TireCarcass` (pure C#) turns the contact sampler's per-ray
penetrations into ring-bone poses: flattening, patch tilt, sidewall bulge, lateral lean, wind-up. It is
visual only and reads the same penetrations as `WheelSim`, so the flat spot on screen is the deflection the
physics computed. Set the tyre's radial stiffness so the laden wheel load reproduces the drawing's static
radius, and keep `tire_solver.py` and `TireCarcass.cs` in step.

---

## 7. Look development

A correct shape under bad light reads as a toy. Before showing any render:

- **Light with a photographed HDRI** and let it be the backdrop. Poly Haven (CC0) is reachable from the cloud
  sandbox; keep downloads in `~/refs/polyhaven/`. Set exposure per HDRI.
- **Ground is textured terrain to the horizon**, sampled from a height function the tyres also stand on.
- **Materials are layered**: base colour with slow drift → rust → chips → crevice grime (AO) → edge wear
  (inside-AO) → rain streaks → dust on up-facing faces → mud that thins with height. Underbody materials take
  far more mud than paint. Tyres and rims use object-space mud with no height gradient: wheels turn.
- **Stand the vehicle on the ground with the solver**, steer the wheels a little, load the bed.
- **Camera at eye height or lower**, 40–60 mm.
- Cycles on CPU: about 3 minutes per 1500×940 shot at 40 samples with denoising. Preview at 24 samples and
  1100 px first; run final batches in the background.

These shaders are Cycles-only. Only base colour, metallic and roughness export; bake before the asset goes
into HDRP.

---

## 8. Imperfection and dirt

Nothing on a working truck is straight or clean. After the geometry is verified and before the rig is built:

- **`K.roughen`** on every pressed or fabricated part: bevel razor edges, subdivide, then displace by a
  smooth *vector* field (the same field for every part, so doors and their openings stay aligned) plus a few
  real dents. Displace by a vector per position, not along normals, or thin plates pinch instead of bending.
  Amplitudes: 1.5 mm waviness on cab skin, 3 mm on boards, fenders and bumper; dents 5–18 mm.
- **Leave precise parts alone**: glass, mirrors, lenses, rims, tyres, lettering.
- **Mud is thrown, not painted**: cast rays from each wheel in the directions a tyre flings mud and leave a
  flattened clump where each lands, parented to the part it hit. Keep them in a `mud` collection so a clean
  truck or the game export can leave them out. Make clumps small and flat; large round ones read as pebbles.
- Re-run the silhouette compare afterwards: the pass must not move the outline.

---

## 9. Exports and data files

`tools/blender/<veh>/out/` (git-ignored): `.blend`, `.fbx`, `.glb`, `_lod1.fbx`, `rig_hierarchy.json`,
`wheel_clearance.json`, `build_summary.json`, `export_summary.json`.

`export_unity.py` yaws the model so vehicle +X becomes Unity +Z, drops the `mud` and `tilt` collections unless
asked to keep them, and writes a decimated LOD. Commit the scripts, the example reference config and the
README; never the outputs or the drawings.

An asset is not game-ready until it has been imported in Unity, its bone axes confirmed, textures baked and
a LOD chain made. Say which of those are still open.

---

## 10. Tooling pitfalls (cloud sandbox, `bpy` module)

- `pip install bpy` in a Python 3.13 venv. Cycles on CPU is the only engine.
- `import bpy` before `import bmesh`.
- Never keep Python references to Blender data across `open_mainfile`; look materials up by name.
- The exact boolean solver fails silently on bent n-gons: assert the result.
- `recalc_face_normals` can flip a single open n-gon; `BVHTree.FromObject` is object-local.
- Bone-parented objects keep their world transform only if `matrix_world` is reassigned after parenting.
- Sky texture types are `MULTIPLE_SCATTERING` / `SINGLE_SCATTERING`; `ShaderNodeMix` sockets must be picked
  by name *and* type.
- `pkill -f <pattern>` kills the shell running it if the pattern is in the command line.
- Unity's `Assets/` and a lowercase `assets/` collide on Windows and macOS.
- The .NET SDK installs from `dot.net/v1/dotnet-install.sh`; the pure assemblies and EditMode tests then build
  and run with a throwaway `.csproj` outside the repo (`*.csproj` is git-ignored).

---

## 11. Working with the user

- Show renders early, with the reference overlay, and send them as files.
- When the user says something is wrong, **look at that region at high zoom first.** If you cannot see what
  they see, your view is too coarse, not their eyes.
- When the user reports a defect a check should have caught, write or fix the check, run it over the whole
  model, and fix everything it finds, not only the reported instance.
- When a reference or a permission is missing, say so once and carry on with what does not depend on it.
- Commit after each verified round. If the session cannot push, hand over a patch.

---

## 12. Checklist for a new vehicle

**Identify**
- [ ] Exact vehicle, variant and year; look-alikes and differences listed
- [ ] Scale reference stored outside the repo; printed dimensions and per-view feature list written down

**Measure**
- [ ] Each view calibrated separately; config written; one known height sanity-checked
- [ ] Key-dimension table as named, source-tagged constants
- [ ] Disagreements between views recorded with the decision taken

**Build**
- [ ] Mount points derived from the surfaces they sit on; boolean results asserted
- [ ] Rest pose = laden hub height, undeformed tyres
- [ ] Interior built for first-person view
- [ ] Only features visible on this variant's reference, plus listed approximations

**Verify**
- [ ] Silhouette IoU ≥ 0.95 in every view; profiles within ~3 cm at key stations
- [ ] `check_rig.py` passes: skinning, tyre settling, wheel clearance, attachment
- [ ] Close renders of every area the user flagged

**Rig**
- [ ] Every independent part on its own bone under what it is bolted to; deforming parts skinned
- [ ] `rig_hierarchy.json` and `wheel_clearance.json` written; rig-pose and exploded renders checked
- [ ] Mechanism limits set from measured clearance

**Look**
- [ ] Imperfection pass and thrown mud applied; silhouette unchanged
- [ ] HDRI light, textured ground, vehicle settled by the solver
- [ ] Beauty, tyre, rig and interior renders produced

**Ship**
- [ ] FBX/GLB and LOD exported; README updated with numbers and open items
- [ ] Solver tests pass off-Unity; committed, and pushed or handed over as a patch

## Game export: reduce by measured error, not by ratio

`tools/blender/common/optimize_export.py <blend> <out> <name>` replaces the blanket "collapse everything to 22 %"
of the per-vehicle `export_unity.py` scripts. Per mesh it (1) cleans losslessly: coincident vertices, loose and
zero-area geometry, coplanar faces dissolved; (2) collapses edges at the smallest ratio for which the two-sided
deviation from the original surface stays under a tolerance in millimetres (1.0, tyres 1.5). A flat panel then
costs almost nothing and a tyre lug or lamp bowl keeps what it needs. `optimize_report.json` lists every object's
triangles before and after with the deviation measured. Lenses, glass and gauge faces are only cleaned.

## Bodies with curvature: loft sections, do not extrude outlines

A car body extruded from its side outline has flat faces and square edges wherever two outlines meet (screen to
roof, wing to bonnet). Build it as one loft of cross-sections that all have the same runs of points, round the
breaks of the side profile before sampling it, and put extra stations through every radius (see
`landcruiser_78/build_lc78.py`). Cut the openings afterwards and give them corner radii of 60 mm or more.
