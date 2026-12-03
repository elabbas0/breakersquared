"""Tatra 813 8x8 "Kolos" with cargo body and tilt (1967-82).

Subject      : Tatra 813 8x8 heavy truck/artillery tractor, four-door crew cab, drop-side cargo body with tilt
               bows, as on the overall-dimension sheet.
Look-alikes  : Tatra 813 6x6 (three axles, shorter), Tatra 813 TP 4x4, Tatra 815 (1983-on: different, taller cab,
               rectangular lamps), Tatra 138/148 (bonneted). None of those is modelled; nothing is carried over.
Reference    : drawingdatabase.com/tatra-813 -> tatra_813.gif (side, top, front, rear; 1659x1037). Kept in
               ~/refs/tatra_813/, never committed. Calibration: reference_813.example.json.
Chassis      : the Tatra concept. A central backbone tube carries the drive; every wheel sits on its own swinging
               half-axle that pivots about the tube, so a wheel moves on an arc and leans as it rises. No rigid
               axles, no prop shafts in the open. Axles 1 and 2 steer.
Frame        : +X forward, +Y left, +Z up, metres, origin on the ground under the front axle centre.

Run: python build_tatra_813.py [out_dir]      (needs `bpy`, Blender 5.x; default out_dir ./out, git-ignored)
"""
import json
import math
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "kamaz_43114"))       # shared helpers: primitives, rig, wheel

import bpy
from mathutils import Matrix, Vector

import kz_common as K
import kz_wheel as W

OUT = os.path.abspath(sys.argv[1] if len(sys.argv) > 1 and not sys.argv[1].startswith("-") else os.path.join(HERE, "out"))
os.makedirs(OUT, exist_ok=True)

# ----------------------------------------------------------------------------------------------- measured constants
# [dim] printed dimension, [side]/[front]/[rear]/[top] measured in that view (side 8.6 mm/px, front/rear 8.9 mm/px).
AXLE_X = (0.0, -1.650, -3.850, -5.300)   # [dim] 1650 + 2200 + 1450
TRACK = (2.050, 2.050, 2.000, 2.000)     # [dim] front 2050, rear 2000
HUB_Z = W.R_STATIC                       # [side] wheel centres at z 0.60; the shared tyre's laden radius is 0.59
FRONT_X = 1.946                          # [dim] 8800 overall: tow hook face
REAR_X = -6.854                          # [dim] 8800 overall: hitch
NOSE_X = 1.580                           # [side] cab front panel
CAB_REAR = -1.280                        # [side]
CAB_HALF_W = 1.075                       # [front]/[top] cab side below the belt line
CAB_SILL = 1.150                         # [side] bottom of the cab side behind the arch
BELT_Z = 1.880                           # [side] window sill line
ROOF_Z = 2.580                           # [side] roof skin; [dim] 2690 is over the roof hatches
HATCH_Z = 2.690                          # [dim]
SCREEN = ((1.500, 1.930), (1.275, 2.555))  # [side] windscreen bottom and top
FENDER_HALF_W = 1.260                    # [dim] 2500 overall + lips: the fender lips stand just outside the tyres
WELL_R = 0.880                           # wheel well inside the cab: room for the full swing travel (set by check_tatra.py)
ARCH_R = 0.700                           # [side] wheel-arch opening about the hub of axles 1 and 2; the fender lip runs out to 0.82
BODY_X0, BODY_X1 = -1.650, -6.650        # [dim] 5000 body
BODY_HALF_W = 1.200                      # [dim] 2290 inside + two 50 mm boards; [top]/[rear] agree at 2.39-2.40
BODY_FLOOR = 1.500                       # [side] floor top; bearers below to 1.30
BOARD_TOP = 2.580                        # [side]
TILT_TOP = 2.985                         # [dim]
TILT_EAVE = 2.620                        # [front]/[rear] where the bows start to turn in
BACKBONE_Z = 0.640                       # [front]/[rear] diff housings centred just above the hubs
BACKBONE_R = 0.150
RAIL_Y, RAIL_Z = 0.420, (1.020, 1.200)   # [rear] upper frame rails
PIVOT_Y = 0.140                          # [front] half-axle pivots either side of the tube
BRAND = "GROG"                           # the game's own make: raised capitals on the front panel and the tailgate (the real truck reads TATRA)

rig = K.Rig("tatra_813_rig")
K.reset_scene()
M = K.material
TEX = os.path.expanduser(os.environ.get("KZ_TEXTURES", "~/refs/polyhaven"))


def texset(name, **kw):
    d = {k: os.path.join(TEX, f"{name}_{s}.jpg") for k, s in (("diffuse", "Diffuse"), ("rough", "Rough"), ("normal", "nor_gl"))}
    return dict(d, **kw) if all(os.path.exists(v) for v in d.values()) else None


PAINT = M("paint_cab", (0.105, 0.125, 0.062), 0.48, dirt=0.9, wear=1.0, coat=0.1, streaks=0.9, mud=1.0, mud_top=2.0, mud_pow=1.9, bump=0.02, bump_scale=220)  # army green
PAINT_IN = M("paint_cab_inside", (0.27, 0.31, 0.19), 0.5, dirt=0.6, wear=0.5, mud=0)
PAINT_BED = M("paint_bed", (0.098, 0.118, 0.06), 0.55, dirt=0.9, wear=1.0, streaks=0.6, rust=0.5, mud=0.9, mud_top=2.1, mud_pow=1.6)
FRAME_BLACK = M("paint_frame", (0.022, 0.024, 0.02), 0.55, dirt=0.7, rust=0.6, wear=0.6, bump=0.1, bump_scale=90, mud=1.6, mud_top=2.3, mud_pow=1.15)
STEEL = M("steel", (0.30, 0.29, 0.28), 0.42, metal=0.85, dirt=0.8, rust=0.45, mud=1.3, mud_top=2.2, mud_pow=1.3)
RIM_PAINT = M("paint_rim", (0.085, 0.10, 0.05), 0.5, dirt=0.9, rust=0.4, mud=1.0, mud_all_round=True)
DARK = M("dark_metal", (0.028, 0.028, 0.03), 0.5, metal=0.6, dirt=0.6, rust=0.3, mud=1.2, mud_top=2.0, mud_pow=1.4)
RUBBER = M("rubber", (0.012, 0.012, 0.013), 0.80, dirt=1.0, bump=0.12, bump_scale=260, mud=1.0, mud_all_round=True)
GLASS = M("glass", (0.80, 0.90, 0.87), 0.02, transmission=1.0, ior=1.5, mud=0)
MIRROR = M("mirror", (0.9, 0.9, 0.9), 0.03, metal=1.0, mud=0)
REFLECTOR = M("reflector", (0.9, 0.9, 0.9), 0.06, metal=1.0, mud=0)
GLASS_LAMP = M("lamp_glass_clear", (0.96, 0.96, 0.94), 0.03, transmission=1.0, ior=1.5, mud=0)
GLASS_AMBER = M("lamp_glass_amber", (0.95, 0.40, 0.03), 0.05, transmission=1.0, ior=1.5, mud=0)
GLASS_RED = M("lamp_glass_red", (0.70, 0.03, 0.02), 0.05, transmission=1.0, ior=1.5, mud=0)
BULB_GLASS = M("lamp_bulb_glass", (0.95, 0.95, 0.95), 0.02, transmission=1.0, ior=1.5, mud=0)
FILAMENT = M("lamp_filament", (0.85, 0.80, 0.70), 0.35, mud=0, emission=((1.0, 0.70, 0.38), 0.0))
CANVAS = M("canvas", (0.115, 0.135, 0.095), 0.9, dirt=0.6, bump=0.5, bump_scale=700, mud=0.5, streaks=0.5)
WOOD = M("wood_floor", (0.25, 0.17, 0.10), 0.8, dirt=0.6, mud=0.4, image=texset("weathered_planks", scale=0.55, normal_strength=1.2))
SEAT = M("seat_vinyl", (0.07, 0.06, 0.04), 0.55, mud=0, bump=0.2, bump_scale=250, dirt=0.4)
INTERIOR = M("interior_paint", (0.33, 0.35, 0.29), 0.62, mud=0, dirt=0.5, bump=0.15, bump_scale=300)
PLASTIC_IN = M("plastic_interior", (0.035, 0.035, 0.037), 0.6, mud=0, bump=0.05, bump_scale=350)
ENGINE = M("engine_cast", (0.14, 0.15, 0.145), 0.6, metal=0.4, dirt=0.9, rust=0.2, mud=1.4, mud_top=2.0, mud_pow=1.2)
NEEDLE = M("needle_paint", (0.93, 0.27, 0.05), 0.4, mud=0)

LAMPS, WHEELS = [], {}


def add(ob, mount, sub=False, pivot=None):
    return rig.add(ob, mount, sub, pivot)


def pb(ob):
    """Bone that carries `ob`."""
    for o, b in rig.parts:
        if o is ob:
            return b
    raise KeyError(ob.name)


def boolean(ob, cutter, op="DIFFERENCE"):
    before = len(ob.data.polygons)
    md = ob.modifiers.new("b", "BOOLEAN")
    md.object, md.operation, md.solver = cutter, op, "EXACT"
    K.apply_modifiers(ob)
    bpy.data.objects.remove(cutter, do_unlink=True)
    least = 6 if op == "INTERSECT" else max(6, before // 3)        # an intersection keeps only the piece asked for
    assert len(ob.data.polygons) >= least, f"boolean destroyed {ob.name}: {before} -> {len(ob.data.polygons)} faces"
    return ob


def offset_poly(pts, d):
    """Offset a closed 2D polygon inwards by d (mitred)."""
    n = len(pts)
    area = sum(pts[i][0] * pts[(i + 1) % n][1] - pts[(i + 1) % n][0] * pts[i][1] for i in range(n))
    s = 1.0 if area > 0 else -1.0
    out = []
    for i in range(n):
        p0, p1, p2 = Vector(pts[i - 1]), Vector(pts[i]), Vector(pts[(i + 1) % n])
        e0, e1 = (p1 - p0).normalized(), (p2 - p1).normalized()
        n0, n1 = Vector((-e0.y, e0.x)) * s, Vector((-e1.y, e1.x)) * s
        out.append(tuple(p1 + (n0 + n1) * (d / max(0.5, 1.0 + n0.dot(n1)))))
    return out


def round_lamp(lamp_id, centre, fwd, dia, mount, glass=None, depth=0.07):
    """Reflector bowl, bulb on its stem and a ringed glass lens: lens_<id>, bulb_<id>, reflector_<id>."""
    c, f = Vector(centre), Vector(fwd).normalized()
    r = dia / 2
    bowl = K.lathe("bowl", [(-0.008 - depth * t, r * math.sqrt(max(0.05, 1 - 0.95 * t))) for t in (0, 0.2, 0.4, 0.6, 0.8, 1.0)], REFLECTOR,
                   origin=tuple(c), axis=tuple(f), seg=28, close_ends=False)
    back = c - f * (0.008 + depth)
    stem = K.cyl("stem", tuple(back - f * 0.004), tuple(back + f * 0.022), 0.008, DARK, 10)
    cap = K.cyl("capsule", tuple(back + f * 0.018), tuple(back + f * 0.050), 0.009, BULB_GLASS, 12)
    add(K.join(f"reflector_{lamp_id}", [bowl, stem, cap]), mount, sub=True)
    add(K.cyl(f"bulb_{lamp_id}", tuple(back + f * 0.020), tuple(back + f * 0.044), 0.0065, FILAMENT, 8), mount, sub=True)
    prof = [(-0.008, 0.0), (-0.008, r), (0.0, r)] + [p for q in range(5, 0, -1) for p in ((0.002 + 0.004 * (1 - q / 5.5), r * q / 5.5 + r * 0.03), (0.0045 + 0.004 * (1 - q / 5.5), r * q / 5.5 - r * 0.04))] + [(0.008, 0.0)]
    add(K.lathe(f"lens_{lamp_id}", prof, glass or GLASS_LAMP, origin=tuple(c), axis=tuple(f), seg=28, smooth=50.0), mount, sub=True)
    LAMPS.append(dict(id=lamp_id, function=lamp_id.rsplit("_", 1)[0], lens="lens_" + lamp_id, bulb="bulb_" + lamp_id,
                      position=[round(v, 4) for v in c], facing=[round(v, 3) for v in f]))


def box_lamp(lamp_id, xr, yr, zr, glass, mount, facing):
    (x0, x1), (y0, y1), (z0, z1) = sorted(xr), sorted(yr), sorted(zr)
    add(K.box(f"lens_{lamp_id}", (x0, x1), (y0, y1), (z0, z1), glass, 0.004), mount, sub=True)
    c, f = Vector(((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2)), Vector(facing).normalized()
    add(K.cyl(f"bulb_{lamp_id}", tuple(c - f * 0.022), tuple(c + f * 0.004), 0.005, FILAMENT, 8), mount, sub=True)    # its holder passes through the lamp back
    LAMPS.append(dict(id=lamp_id, function=lamp_id.rsplit("_", 1)[0], lens="lens_" + lamp_id, bulb="bulb_" + lamp_id,
                      position=[round(v, 4) for v in c], facing=[round(v, 3) for v in f]))


def both(fn):
    """Call fn(side sign, side letter) for left and right."""
    return [fn(1, "L"), fn(-1, "R")]


# =============================================================================================== CHASSIS
rig.bone("frame", (-2.6, 0, BACKBONE_Z), None, note="root; the Rigidbody/chassis (backbone tube and upper frame)")

parts = [K.cyl("tube", (1.15, 0, BACKBONE_Z), (-6.05, 0, BACKBONE_Z), BACKBONE_R, FRAME_BLACK, 24)]
for x in AXLE_X:                                            # axle drive housings on the tube [front]/[rear]
    parts.append(K.lathe("diff", [(-0.28, 0.0), (-0.28, 0.15), (-0.18, 0.20), (0.0, 0.225), (0.18, 0.20), (0.28, 0.15), (0.28, 0.0)], FRAME_BLACK,
                         origin=(x, 0, BACKBONE_Z), axis=(1, 0, 0), seg=24))
    parts.append(K.box("flange", (x - 0.012, x + 0.012), (-0.24, 0.24), (BACKBONE_Z - 0.24, BACKBONE_Z + 0.24), FRAME_BLACK, 0.02))
parts.append(K.lathe("nose", [(0.0, BACKBONE_R), (0.10, 0.12), (0.16, 0.0)], FRAME_BLACK, origin=(1.15, 0, BACKBONE_Z), axis=(1, 0, 0), seg=20))
parts.append(K.box("gearbox", (-2.30, -3.20), (-0.30, 0.30), (BACKBONE_Z - 0.20, BACKBONE_Z + 0.36), ENGINE, 0.05))    # auxiliary box between axles 2 and 3
backbone = add(K.join("backbone", parts), "frame")

rails = []
for s in (1, -1):
    rails.append(K.box("rail", (1.45, -6.35), (s * RAIL_Y - 0.04, s * RAIL_Y + 0.04), RAIL_Z, FRAME_BLACK, 0.008))
for x in (1.40, 0.55, -0.80, -1.65, -2.75, -3.85, -4.60, -5.30, -6.30):      # crossmembers, and pylons down to the tube
    rails.append(K.box("cross", (x - 0.05, x + 0.05), (-RAIL_Y, RAIL_Y), (RAIL_Z[0] + 0.02, RAIL_Z[1] - 0.02), FRAME_BLACK, 0.008))
for x in AXLE_X + (0.75, -2.75, -4.60):
    for s in (1, -1):
        rails.append(K.prism("pylon", [(x - 0.11, RAIL_Z[0] + 0.01), (x + 0.11, RAIL_Z[0] + 0.01), (x + 0.07, BACKBONE_Z + 0.05), (x - 0.07, BACKBONE_Z + 0.05)],
                             s * 0.10, s * (RAIL_Y + 0.03), FRAME_BLACK, axis="y", bev=0.006))
frame_rails = add(K.join("frame_rails", rails), "frame")

# ----------------------------------------------------------------------------------------------- half-axles and wheels
KPI = math.radians(7.0)
for ai, x in enumerate(AXLE_X):
    steer = ai < 2
    for s, sn in ((1, "L"), (-1, "R")):
        wn = f"{ai + 1}{sn}"
        c = (x, s * TRACK[ai] / 2, HUB_Z)
        hb = f"halfaxle_{wn}"
        pivot = (x, s * PIVOT_Y, BACKBONE_Z)
        arm_len = abs(c[1]) - PIVOT_Y
        rig.bone(hb, pivot, "frame", axis=(1, 0, 0), limits=dict(swing_deg=(-9.0, 11.0), arm_m=round(arm_len, 4)),
                 note="swinging half-axle: rotate about X through `head`; the wheel rises by arm*sin(angle) and leans with it. "
                      "Left side: + angle = wheel up; right side: - angle = wheel up")
        inner = (x, s * (PIVOT_Y + 0.04), BACKBONE_Z)
        outer = (x, s * (abs(c[1]) - (0.27 if steer else 0.26)), HUB_Z + 0.005)
        body = [K.cyl("tube", inner, outer, 0.085, FRAME_BLACK, 16, r1=0.070),
                K.lathe("trumpet", [(0.0, 0.16), (0.10, 0.12), (0.22, 0.088)], FRAME_BLACK, origin=inner, axis=(0, s, 0), seg=18, close_ends=False),
                K.box("seat", (x - 0.09, x + 0.09), (s * 0.50, s * 0.66), (HUB_Z + 0.06, HUB_Z + 0.11), FRAME_BLACK, 0.008)]
        parent = hb
        if steer:
            kp = (x, s * (abs(c[1]) - 0.20), HUB_Z)
            body.append(K.lathe("yoke", [(-0.13, 0.0), (-0.11, 0.08), (-0.05, 0.13), (0.0, 0.145), (0.05, 0.13), (0.11, 0.08), (0.13, 0.0)], FRAME_BLACK, origin=kp, axis=(0, 1, 0), seg=18))
            add(K.join(f"halfaxle_{wn}_body", body), hb)
            kn = f"knuckle_{wn}"
            rig.bone(kn, kp, hb, axis=(0.0, -s * math.sin(KPI), math.cos(KPI)), limits=dict(steer_deg=(-25, 25) if ai == 0 else (-14.5, 14.5)),
                     note="steer about `axis` (kingpin); + = left turn. The second axle turns about 0.57 of the first (Ackermann for 8x8)")
            add(K.join(f"knuckle_{wn}_body", [
                K.cyl("k", (x, s * (abs(c[1]) - 0.23), HUB_Z - 0.15), (x, s * (abs(c[1]) - 0.17), HUB_Z + 0.15), 0.05, FRAME_BLACK, 14),
                K.cyl("hub", (x, s * (abs(c[1]) - 0.22), HUB_Z), (x, s * (abs(c[1]) - 0.12), HUB_Z), 0.15, FRAME_BLACK, 20),
                K.box("arm", (x - 0.30, x - 0.02), (s * (abs(c[1]) - 0.28), s * (abs(c[1]) - 0.23)), (HUB_Z - 0.19, HUB_Z - 0.15), FRAME_BLACK, 0.008)]), kn)
            parent = kn
        else:
            body.append(K.cyl("hub", (x, s * (abs(c[1]) - 0.28), HUB_Z), (x, s * (abs(c[1]) - 0.12), HUB_Z), 0.17, FRAME_BLACK, 20))
            add(K.join(f"halfaxle_{wn}_body", body), hb)
        wb = f"wheel_{wn}"
        rig.bone(wb, c, parent, axis=(0, 1, 0), note="spin about +Y (rolling forward = positive)")
        rim = W.build_rim(f"rim_{wn}", (RIM_PAINT, DARK, RUBBER))
        tire = W.build_tire(f"tire_{wn}", RUBBER)
        if s < 0:
            for o in (rim, tire):
                for v in o.data.vertices:
                    v.co.y = -v.co.y
                o.data.flip_normals()
        for o in (rim, tire):
            K.transform(o, Matrix.Translation(c))
        add(rim, wb)
        prefix = f"ts_{wn}"
        for i in range(W.SECTORS):
            a = 2 * math.pi * i / W.SECTORS
            rig.bone(f"{prefix}_{i:02d}", (c[0] + W.R_CARCASS * math.sin(a), c[1], c[2] - W.R_CARCASS * math.cos(a)), wb, kind="tire_sector")
        rig.skin(tire, W.tire_weights(tire, c, s, wb, prefix))
        WHEELS[wn] = dict(centre=c, side=s, axle=hb, bone=wb, knuckle=parent if steer else None, prefix=prefix, steer_ratio=(1.0, 0.57, 0, 0)[ai])
        add(K.cyl(f"brake_chamber_{wn}", (x - 0.09, s * (abs(c[1]) - (0.24 if steer else 0.34)), HUB_Z + 0.05), (x - 0.09, s * (abs(c[1]) - (0.24 if steer else 0.34)), HUB_Z + 0.26), 0.065, FRAME_BLACK, 14), parent)

# springs [side]/[rear]: torsion bars for the two steered axles, a half-elliptic leaf pack shared by each rear pair
for s, sn in ((1, "L"), (-1, "R")):
    for ai in (0, 1):
        x = AXLE_X[ai]
        add(K.join(f"torsion_bar_{ai + 1}{sn}", [K.cyl("bar", (x + 0.10, s * 0.30, HUB_Z + 0.20), (x - 1.10, s * 0.30, HUB_Z + 0.20), 0.024, STEEL, 10),
                                               K.box("anchor", (x - 1.16, x - 1.04), (s * 0.24, s * 0.46), (HUB_Z + 0.14, RAIL_Z[0] + 0.02), FRAME_BLACK, 0.008),
                                               K.box("bearing", (x + 0.06, x + 0.14), (s * 0.24, s * 0.46), (HUB_Z + 0.14, RAIL_Z[0] + 0.02), FRAME_BLACK, 0.006),
                                               K.cyl("shock", (x + 0.22, s * 0.44, HUB_Z + 0.16), (x + 0.22, s * 0.44, RAIL_Z[0] + 0.06), 0.035, DARK, 12)]), "frame")
    xm = (AXLE_X[2] + AXLE_X[3]) / 2
    leaves = []
    for k in range(9):
        half = 0.80 - 0.065 * k
        pts = [(xm + half * t, HUB_Z + 0.115 + 0.012 * k + 0.07 * (1 - t * t) * 0 + 0.10 * (t * t)) for t in (-1, -0.6, -0.25, 0, 0.25, 0.6, 1)]
        prof = [(px, pz) for px, pz in pts] + [(px, pz + 0.011) for px, pz in pts[::-1]]
        leaves.append(K.prism("leaf", prof, s * 0.52, s * 0.64, STEEL, axis="y"))
    leaves.append(K.box("trunnion", (xm - 0.10, xm + 0.10), (s * 0.40, s * 0.66), (HUB_Z + 0.10, RAIL_Z[0] + 0.02), FRAME_BLACK, 0.01))
    add(K.join(f"spring_bogie_{sn}", leaves), "frame")

# steering: drag links from a box on the frame to both steered knuckles' arms (rigid stand-ins on the frame)
add(K.join("steering_box", [K.box("b", (0.95, 1.15), (0.44, 0.62), (0.86, RAIL_Z[0] + 0.02), FRAME_BLACK, 0.02),
                            K.cyl("col", (1.05, 0.56, 1.02), (1.02, 0.60, 1.55), 0.022, DARK, 10)]), "frame")

# tanks and boxes between the second and third axles [side]: fuel left, batteries and air right
add(K.join("fuel_tank", [K.box("t", (-2.42, -3.12), (0.50, 1.16), (0.72, 1.22), DARK, 0.06),
                         K.box("strap1", (-2.58, -2.54), (0.49, 1.17), (0.71, 1.23), STEEL, 0.004), K.box("strap2", (-3.00, -2.96), (0.49, 1.17), (0.71, 1.23), STEEL, 0.004),
                         K.cyl("cap", (-2.70, 1.00, 1.22), (-2.70, 1.00, 1.27), 0.05, STEEL, 14),
                         K.box("hang1", (-2.60, -2.52), (0.42, 0.56), (1.00, 1.24), FRAME_BLACK, 0.006), K.box("hang2", (-3.02, -2.94), (0.42, 0.56), (1.00, 1.24), FRAME_BLACK, 0.006)]), "frame")
add(K.join("battery_box", [K.box("b", (-2.42, -3.12), (-1.14, -0.50), (0.76, 1.22), PAINT, 0.02),
                           K.box("hang1", (-2.60, -2.52), (-0.56, -0.42), (1.00, 1.24), FRAME_BLACK, 0.006), K.box("hang2", (-3.02, -2.94), (-0.56, -0.42), (1.00, 1.24), FRAME_BLACK, 0.006)]), "frame")
add(K.join("air_tanks", [K.cyl("a", (-4.20, s * 0.62, 1.10), (-4.95, s * 0.62, 1.10), 0.11, DARK, 18) for s in (1, -1)] +
           [K.box("h", (-4.60, -4.52), (s * 0.40, s * 0.70), (1.00, 1.24), FRAME_BLACK, 0.006) for s in (1, -1)]), "frame")
# exhaust [side]: not legible on the sheet. Silencer under the frame beside the tube, inboard of the steered tyres
# (check_tatra.py found the second axle's tyre reaching anything outboard of the rails at full lock).
add(K.join("exhaust", [K.cyl("silencer", (-1.00, -0.27, 0.93), (-1.76, -0.27, 0.93), 0.085, STEEL, 18),
                       K.tube("pipe", [(0.30, -0.27, 1.00), (-0.50, -0.27, 0.95), (-1.00, -0.27, 0.93)], 0.04, STEEL, 10),
                       K.tube("tail", [(-1.76, -0.27, 0.93), (-1.96, -0.30, 0.90), (-2.06, -0.40, 0.74)], 0.035, STEEL, 10),
                       K.box("hang1", (-1.14, -1.08), (-0.40, -0.24), (0.93, 1.03), FRAME_BLACK, 0.005), K.box("hang2", (-1.68, -1.62), (-0.40, -0.24), (0.93, 1.05), FRAME_BLACK, 0.005),
                       K.box("hang0", (0.52, 0.58), (-0.40, -0.24), (0.97, 1.05), FRAME_BLACK, 0.005)]), "frame")

# front end [side]/[front]: bumper beam with four round lamps, tow hooks, winch fairlead, skid plate
bumper = K.join("front_bumper", [K.box("beam", (NOSE_X - 0.14, NOSE_X + 0.02), (-FENDER_HALF_W, FENDER_HALF_W), (0.95, 1.26), PAINT, 0.02),
                                 K.box("mountL", (1.36, NOSE_X - 0.10), (RAIL_Y - 0.05, RAIL_Y + 0.05), (1.00, 1.20), FRAME_BLACK, 0.006),
                                 K.box("mountR", (1.36, NOSE_X - 0.10), (-RAIL_Y - 0.05, -RAIL_Y + 0.05), (1.00, 1.20), FRAME_BLACK, 0.006)])
for s in (1, -1):
    for y in (0.86, 1.09):
        boolean(bumper, K.cyl("pocket", (NOSE_X + 0.05, s * y, 1.105), (NOSE_X - 0.10, s * y, 1.105), 0.097, PAINT, 24))
add(bumper, "frame")
for s, sn in ((1, "L"), (-1, "R")):
    round_lamp(f"low_{sn}", (NOSE_X + 0.012, s * 1.09, 1.105), (1, 0, 0), 0.19, pb(bumper))
    round_lamp(f"high_{sn}", (NOSE_X + 0.012, s * 0.86, 1.105), (1, 0, 0), 0.19, pb(bumper))
    box_lamp(f"turn_F{sn}", (NOSE_X + 0.02, NOSE_X + 0.045), (s * 0.60, s * 0.72), (1.06, 1.15), GLASS_AMBER, pb(bumper), (1, 0, 0))
add(K.join("tow_gear", [K.box("plate", (NOSE_X, NOSE_X + 0.10), (-0.22, 0.22), (0.90, 1.08), FRAME_BLACK, 0.01),
                        K.cyl("pin", (FRONT_X - 0.10, 0, 0.90), (FRONT_X - 0.10, 0, 1.10), 0.03, STEEL, 12),
                        K.box("jaw_top", (NOSE_X + 0.08, FRONT_X), (-0.09, 0.09), (1.04, 1.09), FRAME_BLACK, 0.008),
                        K.box("jaw_bot", (NOSE_X + 0.08, FRONT_X), (-0.09, 0.09), (0.91, 0.96), FRAME_BLACK, 0.008)]), pb(bumper))
add(K.prism("skid_plate", [(NOSE_X - 0.02, 0.96), (NOSE_X - 0.02, 0.91), (1.02, 0.84), (0.80, 0.84), (0.80, 0.89), (1.00, 0.89), (NOSE_X - 0.12, 0.96)],
            -0.72, 0.72, PAINT, axis="y", bev=0.006), pb(bumper))

# rear end [side]/[rear]
rear = K.join("rear_crossmember", [K.box("beam", (-6.36, -6.24), (-1.10, 1.10), (0.95, 1.22), FRAME_BLACK, 0.01),
                                   # departure plates under the tail [side]: from the frame down and back to the tube end
                                   K.prism("skidL", [(-5.92, 1.20), (-6.36, 1.20), (-6.36, 0.66), (-6.22, 0.62)], 0.30, 0.36, FRAME_BLACK, axis="y"),
                                   K.prism("skidR", [(-5.92, 1.20), (-6.36, 1.20), (-6.36, 0.66), (-6.22, 0.62)], -0.36, -0.30, FRAME_BLACK, axis="y"),
                                   K.box("skid_tie", (-6.36, -6.20), (-0.36, 0.36), (0.62, 0.70), FRAME_BLACK, 0.006)])
add(rear, "frame")
add(K.join("hitch", [K.box("plate", (-6.44, -6.36), (-0.20, 0.20), (0.86, 1.10), FRAME_BLACK, 0.01),
                     K.cyl("body", (-6.44, 0, 0.97), (-6.72, 0, 0.97), 0.07, DARK, 14),
                     K.box("jaw_t", (-6.70, REAR_X), (-0.08, 0.08), (1.03, 1.08), DARK, 0.008), K.box("jaw_b", (-6.70, REAR_X), (-0.08, 0.08), (0.87, 0.92), DARK, 0.008),
                     K.cyl("pin", (REAR_X + 0.07, 0, 0.86), (REAR_X + 0.07, 0, 1.10), 0.025, STEEL, 12)]), pb(rear))
for s, sn in ((1, "L"), (-1, "R")):
    box_lamp(f"stop_{sn}", (-6.385, -6.36), (s * 0.92, s * 1.06), (1.03, 1.17), GLASS_RED, pb(rear), (-1, 0, 0))
    box_lamp(f"turn_R{sn}", (-6.385, -6.36), (s * 0.76, s * 0.90), (1.03, 1.17), GLASS_AMBER, pb(rear), (-1, 0, 0))
    add(K.box(f"mudflap_{sn}", (-6.10, -6.08), (s * 0.78, s * 1.22), (0.42, 1.24), RUBBER, 0.004), pb(rear))
    add(K.box(f"mudflap_hanger_{sn}", (-6.28, -6.06), (s * 0.80, s * 1.20), (1.22, 1.26), FRAME_BLACK, 0.004), pb(rear))

# =============================================================================================== CAB
rig.bone("cab", (0.15, 0.0, CAB_SILL), "frame", note="crew cab on its mounts; everything inside is its child")

# side profile [side], clockwise from the lower front corner
CAB_PROFILE = [(NOSE_X, 1.24), (NOSE_X, 1.86), (SCREEN[0][0] + 0.03, SCREEN[0][1]), (SCREEN[1][0], SCREEN[1][1]), (SCREEN[1][0] - 0.10, ROOF_Z),
               (CAB_REAR + 0.06, ROOF_Z), (CAB_REAR, ROOF_Z - 0.06), (CAB_REAR, CAB_SILL), (0.86, CAB_SILL), (0.86, 1.24)]
shell = K.prism("cab_shell", CAB_PROFILE, -CAB_HALF_W, CAB_HALF_W, PAINT, axis="y")
shell = boolean(shell, K.prism("hollow", offset_poly(CAB_PROFILE, 0.035), -CAB_HALF_W + 0.035, CAB_HALF_W - 0.035, PAINT_IN, axis="y"))
# wheel arch through the cab floor and sides [side]
for x in (AXLE_X[0], AXLE_X[1]):
    arch = [(x + WELL_R * math.cos(a), HUB_Z + WELL_R * math.sin(a)) for a in [math.radians(k) for k in range(0, 181, 12)]]
    boolean(shell, K.prism("arch", [(x + WELL_R, 0.5)] + arch + [(x - WELL_R, 0.5)], -1.4, 1.4, PAINT, axis="y"))
# glazing [side]/[front]: windscreen in two panes, three side windows and a quarter light each side, rear window
SIDE_WINDOWS = [(0.98, 0.30, 1.95, 2.46), (0.20, -0.14, 1.95, 2.46), (-0.24, -0.96, 1.95, 2.46), (-1.02, -1.16, 2.00, 2.42)]
for x0, x1, z0, z1 in SIDE_WINDOWS:
    boolean(shell, K.box("cut", (x1, x0), (-1.3, 1.3), (z0, z1), PAINT, 0.03))
sx = lambda z: SCREEN[0][0] + (SCREEN[1][0] - SCREEN[0][0]) * (z - SCREEN[0][1]) / (SCREEN[1][1] - SCREEN[0][1])      # windscreen plane x at height z
for s in (1, -1):
    boolean(shell, K.prism("screen_cut", [(sx(2.00) + 0.2, 2.00), (sx(2.00) - 0.2, 2.00), (sx(2.50) - 0.2, 2.50), (sx(2.50) + 0.2, 2.50)],
                           s * 0.05, s * 1.00, PAINT, axis="y", bev=0.03))
boolean(shell, K.box("rear_cut", (CAB_REAR - 0.1, CAB_REAR + 0.1), (-0.70, 0.70), (2.00, 2.40), PAINT, 0.03))
boolean(shell, K.box("engine_hole", (-0.33, 1.45), (-0.42, 0.42), (1.05, 1.30), PAINT))       # the engine stands up through the floor under its cover
assert len(shell.data.polygons) > 150, "cab shell lost its openings"
# Front doors [side]: cut out of the shell with their window, x 0.24..1.08, top 2.50. The bottom edge is the sill
# ahead of the wheel and then follows the arch, 25 mm clear of the fender sheet, so the open door passes over it.
DOOR_X, DOOR_TOP, DOOR_SILL, DOOR_ARCH_R, DOOR_GAP = (1.08, 0.24), 2.50, 1.30, WELL_R + 0.05, 0.005
_a0, _a1 = math.acos(DOOR_X[1] / DOOR_ARCH_R), math.asin((DOOR_SILL - HUB_Z) / DOOR_ARCH_R)
DOOR_OUTLINE = [(DOOR_X[0], DOOR_SILL), (DOOR_X[0], DOOR_TOP), (DOOR_X[1], DOOR_TOP)] + \
               [(DOOR_ARCH_R * math.cos(_a0 + (_a1 - _a0) * k / 8), HUB_Z + DOOR_ARCH_R * math.sin(_a0 + (_a1 - _a0) * k / 8)) for k in range(9)]
doors = {}
for s, sn in ((1, "L"), (-1, "R")):
    d = shell.copy(); d.data = shell.data.copy(); d.name = f"door_{sn}"; d.data.name = d.name
    bpy.context.scene.collection.objects.link(d)
    doors[sn] = boolean(d, K.prism("leaf", offset_poly(DOOR_OUTLINE, DOOR_GAP), s * 0.80, s * 1.40, PAINT, axis="y"), "INTERSECT")
for s in (1, -1):
    boolean(shell, K.prism("opening", DOOR_OUTLINE, s * 0.80, s * 1.40, PAINT, axis="y"))
assert len(shell.data.polygons) > 150, "cab shell lost its openings"
add(shell, "cab")
glass = []
for x0, x1, z0, z1 in SIDE_WINDOWS[1:]:                    # the first window is in the front door
    for s in (1, -1):
        glass.append(K.box("g", (x1 - 0.01, x0 + 0.01), (s * (CAB_HALF_W - 0.022), s * (CAB_HALF_W - 0.016)), (z0 - 0.01, z1 + 0.01), GLASS))
for s in (1, -1):
    glass.append(K.prism("ws", [(sx(1.99) - 0.012, 1.99), (sx(1.99) - 0.018, 1.99), (sx(2.51) - 0.018, 2.51), (sx(2.51) - 0.012, 2.51)], s * 0.04, s * 1.01, GLASS, axis="y"))
glass.append(K.box("rw", (CAB_REAR + 0.016, CAB_REAR + 0.022), (-0.71, 0.71), (1.99, 2.41), GLASS))
add(K.join("cab_glass", glass), pb(shell), sub=True)
for s, sn in ((1, "L"), (-1, "R")):
    yo, yi = s * CAB_HALF_W, s * (CAB_HALF_W - 0.035)       # outer skin, inner face
    db = f"door_{sn}"
    rig.bone(db, (DOOR_X[0], s * (CAB_HALF_W + 0.004), 1.80), "cab", axis=(0, 0, 1), limits=dict(open_deg=(-70, 0) if s > 0 else (0, 70)),
             note="front door, hinged on its front edge: the left one opens with a negative angle about +Z, the right one with a positive angle")
    assert len(doors[sn].data.polygons) > 10, "door boolean failed"
    add(doors[sn], db)
    x0, x1, z0, z1 = SIDE_WINDOWS[0]
    add(K.box(f"door_glass_{sn}", (x1 - 0.01, x0 + 0.01), (s * (CAB_HALF_W - 0.022), s * (CAB_HALF_W - 0.016)), (z0 - 0.01, z1 + 0.01), GLASS), db, sub=True)
    add(K.box(f"door_handle_{sn}", (0.27, 0.41), (yo, yo + s * 0.03), (1.70, 1.74), DARK, 0.006), db, sub=True)
    add(K.join(f"door_hinge_{sn}", [K.cyl("pin", (DOOR_X[0], yo + s * 0.004, z - 0.05), (DOOR_X[0], yo + s * 0.004, z + 0.05), 0.014, DARK, 8) for z in (1.50, 2.10)]), db, sub=True)   # on the hinge line
    add(K.join(f"door_inner_panel_{sn}", [K.box("panel", (0.30, 1.03), (yi - s * 0.012, yi), (1.53, 1.90), INTERIOR, 0.004),
                                         K.box("pull", (0.45, 0.60), (yi - s * 0.035, yi - s * 0.010), (1.80, 1.83), DARK, 0.006),
                                         K.box("release", (0.36, 0.40), (yi - s * 0.030, yi - s * 0.010), (1.70, 1.78), DARK, 0.005)]), db, sub=True)

# engine air louvres in the front panel [front] z 1.30..1.84, and the panel seam
slats = [K.box("slat", (NOSE_X - 0.004, NOSE_X + 0.014), (-1.02, 1.02), (1.30 + 0.036 * k, 1.318 + 0.036 * k), PAINT, 0.003) for k in range(16)]
slats += [K.box("frame", (NOSE_X - 0.004, NOSE_X + 0.018), (y - 0.015, y + 0.015), (1.28, 1.86), PAINT, 0.004) for y in (-1.04, -0.52, 0.0, 0.52, 1.04)]
add(K.join("front_louvres", slats), pb(shell))
# the maker's name: a bar across the top of the louvres with raised block capitals, and again on the tailgate
def lettering(name, text, centre, size, spread, facing, mat):
    """Raised capitals in the y-z plane. facing = +1 reads from the front of the truck, -1 from behind."""
    out = []
    for k, ch in enumerate(text):
        y = (-spread / 2 + spread * k / (len(text) - 1)) * facing
        cu = bpy.data.curves.new("txt", "FONT")
        cu.body, cu.size, cu.extrude, cu.offset, cu.align_x, cu.align_y = ch, size, 0.006, 0.003, "CENTER", "CENTER"
        to = bpy.data.objects.new("txt", cu)
        bpy.context.scene.collection.objects.link(to)
        to.matrix_world = Matrix(((0, 0, facing, centre[0]), (facing, 0, 0, centre[1] + y), (0, 1, 0, centre[2]), (0, 0, 0, 1)))
        bpy.context.view_layer.update()
        me = bpy.data.meshes.new_from_object(to.evaluated_get(bpy.context.evaluated_depsgraph_get()))
        me.transform(to.matrix_world)
        lo_ = bpy.data.objects.new("letter", me)
        bpy.context.scene.collection.objects.link(lo_)
        me.materials.append(mat)
        bpy.data.objects.remove(to, do_unlink=True)
        out.append(lo_)
    return K.join(name, out)


add(K.join("brand_bar", [K.box("bar", (NOSE_X + 0.010, NOSE_X + 0.026), (-0.46, 0.46), (1.665, 1.845), PAINT, 0.006)]), pb(shell))
add(lettering("brand_letters", BRAND, (NOSE_X + 0.030, 0.0, 1.755), 0.125, 0.62, 1, DARK), pb(shell))

# roof hatches [top]/[side], beacon, wipers, door furniture, steps
add(K.join("roof_hatches", [K.cyl("h", (x, y, ROOF_Z - 0.01), (x, y, HATCH_Z), 0.30, PAINT, 28) for x, y in ((0.49, -0.62), (-0.84, 0.62))] +                    # [top] front right and rear left
           [K.box("hinge", (x - 0.34, x - 0.28), (y - 0.08, y + 0.08), (ROOF_Z, HATCH_Z + 0.01), DARK, 0.005) for x, y in ((0.49, -0.62), (-0.84, 0.62))] +
           [K.tube("ring", [(x + 0.29 * math.cos(2 * math.pi * k / 24), y + 0.29 * math.sin(2 * math.pi * k / 24), ROOF_Z - 0.04) for k in range(24)], 0.022, RUBBER, 8, closed=True) for x, y in ((0.49, -0.62), (-0.84, 0.62))]), pb(shell))
add(K.join("roof_gutter", [K.box("g", (CAB_REAR, SCREEN[1][0] - 0.08), (s * (CAB_HALF_W - 0.005), s * (CAB_HALF_W + 0.022)), (ROOF_Z - 0.07, ROOF_Z - 0.045), PAINT, 0.004) for s in (1, -1)]), pb(shell))
door_bits = []                                             # the rear crew doors are part of the shell: beads mark them (the front doors are real, above)
for s in (1, -1):
    for x in (-0.90,):
        door_bits.append(K.box("handle", (x - 0.07, x + 0.07), (s * CAB_HALF_W, s * (CAB_HALF_W + 0.03)), (1.70, 1.74), DARK, 0.006))
    for x, z in ((-0.20, 1.50), (-0.20, 2.10)):
        door_bits.append(K.cyl("hinge", (x, s * (CAB_HALF_W + 0.004), z - 0.05), (x, s * (CAB_HALF_W + 0.004), z + 0.05), 0.014, DARK, 8))
    for x0, x1 in ((-0.22, -1.00),):                    # door outline: a shallow raised bead instead of a painted line
        for xx in (x0, x1):
            door_bits.append(K.box("seam", (xx - 0.004, xx + 0.004), (s * (CAB_HALF_W - 0.002), s * (CAB_HALF_W + 0.004)), (1.26 if xx > 0.9 else 1.50, 2.50), DARK))
add(K.join("door_furniture", door_bits), pb(shell))
for s, sn in ((1, "L"), (-1, "R")):
    add(K.join(f"cab_step_{sn}", [K.box("tread", (-0.74, -0.91), (s * (FENDER_HALF_W - 0.20), s * FENDER_HALF_W), (0.70, 0.73), STEEL, 0.004),
                                  K.box("hang1", (-0.745, -0.725), (s * (FENDER_HALF_W - 0.03), s * (FENDER_HALF_W - 0.005)), (0.70, 0.86), FRAME_BLACK, 0.003),
                                  K.box("hang2", (-0.925, -0.905), (s * (FENDER_HALF_W - 0.03), s * (FENDER_HALF_W - 0.005)), (0.70, 0.86), FRAME_BLACK, 0.003)]), pb(shell))
    # mirror on a two-leg bracket from the screen pillar [front]: the feet sit on the cab skin
    foot = Vector((sx(2.20) - 0.06, s * CAB_HALF_W, 2.20))
    head = Vector((foot.x + 0.02, s * 1.30, 2.30))
    add(K.join(f"mirror_{sn}", [K.tube("arm1", [tuple(foot), tuple(head)], 0.011, DARK, 8),
                                K.tube("arm2", [(foot.x, foot.y, 2.40), tuple(head + Vector((0, 0, 0.06)))], 0.011, DARK, 8),
                                K.cyl("shell", tuple(head + Vector((0.012, 0, 0.03))), tuple(head + Vector((-0.012, 0, 0.03))), 0.105, DARK, 22),
                                K.cyl("glass", tuple(head + Vector((-0.012, 0, 0.03))), tuple(head + Vector((-0.016, 0, 0.03))), 0.095, MIRROR, 22)]), pb(shell))
    # side marker / spot lamp on the corner below the screen [side] x 1.65, z 1.93
    stalk = K.join(f"corner_lamp_{sn}", [K.cyl("pod", (NOSE_X + 0.03, s * 1.16, 1.93), (NOSE_X - 0.09, s * 1.16, 1.93), 0.085, PAINT, 18),
                                         K.box("foot", (NOSE_X - 0.08, NOSE_X - 0.02), (s * (CAB_HALF_W - 0.01), s * 1.16), (1.90, 1.96), PAINT, 0.005)])
    add(stalk, pb(shell))
    round_lamp(f"park_{sn}", (NOSE_X + 0.034, s * 1.16, 1.93), (1, 0, 0), 0.14, pb(stalk), depth=0.04)
    wp = Vector((sx(2.00) + 0.03, s * 0.52, 1.985))
    rig.bone(f"wiper_{sn}", tuple(wp), "cab", axis=(SCREEN[1][1] - SCREEN[0][1], 0, SCREEN[0][0] - SCREEN[1][0]), limits=dict(sweep_deg=(0, 80)), note="wiper: sweep about the screen normal")
    add(K.join(f"wiper_{sn}_arm", [K.cyl("pivot", tuple(wp - Vector((0.02, 0, 0))), tuple(wp + Vector((0.012, 0, 0))), 0.014, DARK, 8),
                                   K.tube("arm", [tuple(wp + Vector((0.012, 0, 0))), (sx(2.36) + 0.022, s * 0.30, 2.36)], 0.006, DARK, 6)]), f"wiper_{sn}")
add(K.join("beacon", [K.cyl("base", (1.17, 0.30, ROOF_Z - 0.01), (1.17, 0.30, ROOF_Z + 0.05), 0.05, DARK, 14),
                      K.cyl("dome", (1.17, 0.30, ROOF_Z + 0.05), (1.17, 0.30, ROOF_Z + 0.17), 0.045, GLASS_AMBER, 14)]), pb(shell))
# fenders over the first two axles [side]/[front]: sheet at the arch radius with a deep rolled lip out to 0.82
for ai in (0, 1):
    x = AXLE_X[ai]
    ring = lambda r, a0=6 if ai == 0 else 32, a1=175: [(x + r * math.cos(math.radians(k)), HUB_Z + r * math.sin(math.radians(k))) for k in range(a0, a1, 9)]
    for s, sn in ((1, "L"), (-1, "R")):
        sheet = K.prism("sheet", ring(WELL_R + 0.025) + ring(WELL_R)[::-1], s * 0.70, s * FENDER_HALF_W, PAINT, axis="y")       # the well: clear of the tyre at full bump
        lip = K.prism("lip", ring(WELL_R + 0.025) + ring(ARCH_R)[::-1], s * (FENDER_HALF_W - 0.02), s * FENDER_HALF_W, PAINT, axis="y")   # the visible arch, outside the tyre
        add(K.join(f"fender_{ai + 1}{sn}", [sheet, lip]), pb(shell) if ai == 0 else "frame")
# skirt between the arches and under the rear doors [side]: louvred panel z 0.85..1.15
for s, sn in ((1, "L"), (-1, "R")):
    add(K.join(f"side_skirt_{sn}", [K.box("panel", (-0.72, -0.93), (s * (FENDER_HALF_W - 0.02), s * FENDER_HALF_W), (0.84, CAB_SILL + 0.30), PAINT, 0.004),
                                    K.box("tie2", (-0.76, -0.89), (s * (CAB_HALF_W - 0.02), s * (FENDER_HALF_W - 0.01)), (CAB_SILL + 0.22, CAB_SILL + 0.28), PAINT, 0.004)] +
               [K.box("slat", (1.52, 0.80), (s * (FENDER_HALF_W - 0.02), s * FENDER_HALF_W), (0.86 + 0.045 * k, 0.885 + 0.045 * k), PAINT, 0.003) for k in range(8)] +
               [K.box("post", (xx - 0.015, xx + 0.015), (s * (FENDER_HALF_W - 0.03), s * FENDER_HALF_W), (0.84, 1.26), PAINT, 0.004) for xx in (1.52, 0.82)] +
               [K.box("top", (1.56, 0.74), (s * (CAB_HALF_W - 0.02), s * FENDER_HALF_W), (1.235, 1.26), PAINT, 0.004)]), pb(shell))
# cab mounts on the frame rails
add(K.join("cab_mounts", [K.box("m", (x - 0.06, x + 0.06), (s * RAIL_Y - 0.07, s * RAIL_Y + 0.07), (RAIL_Z[1] - 0.01, CAB_SILL + 0.04), FRAME_BLACK, 0.01) for x in (1.30, -1.10) for s in (1, -1)] +
           [K.box("sub", (1.36, -1.16), (s * RAIL_Y - 0.03, s * RAIL_Y + 0.03), (CAB_SILL - 0.03, CAB_SILL + 0.04), FRAME_BLACK, 0.006) for s in (1, -1)]), "frame")

# ----------------------------------------------------------------------------------------------- interior (first person)
# From two photographs of the cab (driver's side close-up, and the whole cab from the rear seats): a very roomy
# steel box. Low floor; the front seats sit on the wheel-arch boxes; a wide padded cover over the engine between
# them; a small grey instrument console in front of the driver only, with a row of jewel lamps along its top, one
# big chrome-rimmed speedometer and small gauges; a huge thin-rimmed wheel lying fairly flat with one broad ribbed
# bar across it; a tall gear lever with an ivory ball and a rubber boot; bare ribbed roof with a radio box and hatch.
GREY = M("int_dash_grey", (0.48, 0.49, 0.48), 0.55, mud=0, dirt=0.7, wear=0.6, bump=0.08, bump_scale=420)
LEATHER = M("int_engine_cover", (0.24, 0.13, 0.075), 0.6, mud=0, dirt=0.5, bump=0.25, bump_scale=160)
SEAT_GREEN = M("seat_vinyl", (0.22, 0.31, 0.09), 0.5, mud=0, bump=0.2, bump_scale=250, dirt=0.5)
IVORY = M("int_ivory", (0.78, 0.74, 0.62), 0.4, mud=0, dirt=0.4)
CHROME = M("int_chrome", (0.85, 0.85, 0.85), 0.12, metal=1.0, mud=0, dirt=0.3)
BLACK = M("int_black", (0.02, 0.02, 0.022), 0.45, mud=0, dirt=0.3)
FLOOR_Z, WELL_TOP, IN_W = CAB_SILL + 0.035, 1.50, CAB_HALF_W - 0.04
floor_parts = [K.box("footwells", (1.47, 0.80), (0.44, IN_W), (FLOOR_Z - 0.03, FLOOR_Z), INTERIOR, 0.004),       # ahead of the wheels, either side of the engine
               K.box("footwells", (1.47, 0.80), (-IN_W, -0.44), (FLOOR_Z - 0.03, FLOOR_Z), INTERIOR, 0.004),
               K.box("floor", (0.83, -0.77), (0.44, 0.49), (FLOOR_Z - 0.03, FLOOR_Z), INTERIOR, 0.004),          # between the arch boxes (the tyres are under the rest)
               K.box("floor", (0.83, -0.77), (-0.49, -0.44), (FLOOR_Z - 0.03, FLOOR_Z), INTERIOR, 0.004),
               K.box("kick", (1.47, 1.50), (-IN_W, IN_W), (FLOOR_Z, 1.92), INTERIOR, 0.004),
               K.box("rear_platform", (-0.80, CAB_REAR + 0.04), (-0.46, 0.46), (WELL_TOP - 0.03, WELL_TOP), INTERIOR, 0.004),
               K.box("rear_riser", (-0.80, -0.77), (-0.46, 0.46), (FLOOR_Z, WELL_TOP), INTERIOR, 0.004)]
for s in (1, -1):       # wheel-arch boxes: the seats stand on them [photo]
    floor_parts += [K.box("well_top", (0.80, CAB_REAR + 0.04), (s * 0.46, s * IN_W), (WELL_TOP - 0.03, WELL_TOP), INTERIOR, 0.004),
                    K.box("well_side", (0.80, CAB_REAR + 0.04), (s * 0.46, s * 0.49), (FLOOR_Z, WELL_TOP), INTERIOR, 0.004),
                    K.box("well_front", (0.80, 0.83), (s * 0.46, s * IN_W), (FLOOR_Z, WELL_TOP), INTERIOR, 0.004)]
floor = K.join("cab_floor", floor_parts)
add(floor, "cab")
cover = K.prism("engine_cover", [(-0.44, FLOOR_Z), (-0.44, 1.62), (-0.38, 1.71), (-0.24, 1.75), (0.24, 1.75), (0.38, 1.71), (0.44, 1.62), (0.44, FLOOR_Z)], -0.35, 1.47, LEATHER, axis="x", bev=0.012)
boolean(cover, K.box("hollow", (-0.32, 1.44), (-0.41, 0.41), (FLOOR_Z - 0.10, 1.72), LEATHER))
boolean(cover, K.box("opening", (-0.29, 0.60), (-0.30, 0.30), (1.66, 1.90), LEATHER))           # behind the levers
add(cover, pb(floor))
# The air-cooled V12 under it, on its own bone (the game rocks it on its mounts); its top shows when the lid is up.
import kz_engine
ENGINE_ALU = M("engine_alu", (0.55, 0.55, 0.54), 0.40, metal=0.85, dirt=0.8, mud=0)
ENGINE_ACCENT = M("engine_accent", (0.75, 0.55, 0.04), 0.45, mud=0, dirt=0.6)
rig.bone("engine", (0.25, 0, 1.02), "frame", note="engine on its mounts: the game rocks it with the firing pulses and the torque")
add(K.join("engine_v12", kz_engine.v12_aircooled(0.78, -0.32, 1.02, dict(cast=ENGINE, alu=ENGINE_ALU, steel=STEEL, dark=DARK, plastic=PLASTIC_IN, hose=RUBBER, accent=ENGINE_ACCENT))), "engine")
add(K.join("engine_mounts", [K.box("m", (x - 0.05, x + 0.05), (-0.20, 0.20), (BACKBONE_Z + BACKBONE_R - 0.02, 0.83), RUBBER, 0.008) for x in (0.65, -0.20)]), "frame")
LID_X = (-0.285, 0.595)
rig.bone("engine_lid", (LID_X[0], 0.0, 1.75), "cab", axis=(0, 1, 0), limits=dict(open_deg=(-75, 0)), note="engine cover lid: hinged along its rear edge, the front lifts")
add(K.join("engine_cover_lid", [K.box("lid", LID_X, (-0.295, 0.295), (1.722, 1.752), LEATHER, 0.008),
                                K.box("latch", (LID_X[1] - 0.03, LID_X[1] + 0.005), (-0.05, 0.05), (1.73, 1.77), CHROME, 0.004),
                                K.box("hinge", (LID_X[0] - 0.01, LID_X[0] + 0.03), (-0.25, 0.25), (1.745, 1.756), CHROME)]), "engine_lid")
# lived in: the day's delivery notes on the screen ledge, a thermos wedged by the console, a first-aid box and an
# extinguisher on the back wall, a cloth thrown over the bench
PAPER = M("int_paper", (0.78, 0.76, 0.68), 0.8, mud=0, dirt=0.5)
REDP = M("int_red", (0.6, 0.03, 0.02), 0.4, mud=0)
cb = Vector((1.415, -0.55, 1.93))
lived = [K.box("clipboard", (cb.x - 0.05, cb.x + 0.05), (cb.y - 0.11, cb.y + 0.11), (cb.z, cb.z + 0.006), GREY, 0.003)]
lived += [K.transform(K.box("sheet", (cb.x - 0.045, cb.x + 0.045), (cb.y - 0.10, cb.y + 0.10), (cb.z + 0.006 + 0.0012 * k, cb.z + 0.0068 + 0.0012 * k), PAPER), K.rot_about(tuple(cb), (0, 0, 1), math.radians(3 * k - 4))) for k in range(3)]
lived += [K.lathe("thermos", [(0.0, 0.0), (0.0, 0.038), (0.26, 0.038), (0.27, 0.030), (0.30, 0.030), (0.30, 0.0)], M("int_thermos", (0.15, 0.28, 0.18), 0.4, metal=0.3, mud=0, dirt=0.5), origin=(1.20, 0.30, FLOOR_Z), axis=(0, 0, 1), seg=18)]
lived += [K.box("first_aid", (CAB_REAR + 0.04, CAB_REAR + 0.13), (0.50, 0.78), (2.05, 2.25), M("int_white", (0.65, 0.65, 0.6), 0.5, mud=0, dirt=0.4), 0.01),
          K.box("first_aid_cross", (CAB_REAR + 0.13, CAB_REAR + 0.132), (0.61, 0.67), (2.12, 2.18), REDP),
          K.lathe("extinguisher", [(0.0, 0.0), (0.0, 0.055), (0.30, 0.055), (0.34, 0.03), (0.37, 0.02), (0.37, 0.0)], REDP, origin=(CAB_REAR + 0.10, -0.70, WELL_TOP + 0.02), axis=(0, 0, 1), seg=18)]
lived += [K.transform(K.box("cloth", (-0.80, -1.10), (-0.20, 0.55), (WELL_TOP + 0.13, WELL_TOP + 0.15), M("int_blanket", (0.12, 0.16, 0.13), 0.95, mud=0, bump=0.7, bump_scale=900), 0.01), K.rot_about((-0.95, 0.2, 1.6), (0, 0, 1), math.radians(5)))]
add(K.join("int_lived_in", lived), pb(floor))
seats = []
for y in (0.76, -0.76):                                    # two front seats, low backs [photo]
    seats += [K.box("cushion", (0.54, 0.04), (y - 0.25, y + 0.25), (WELL_TOP + 0.02, WELL_TOP + 0.14), SEAT_GREEN, 0.045),
              K.box("back", (0.07, -0.05), (y - 0.25, y + 0.25), (WELL_TOP + 0.10, WELL_TOP + 0.62), SEAT_GREEN, 0.045),
              K.box("frame", (0.50, 0.00), (y - 0.22, y + 0.22), (WELL_TOP - 0.005, WELL_TOP + 0.03), DARK, 0.006)]
seats += [K.box("bench", (-0.74, -1.12), (-0.98, 0.98), (WELL_TOP - 0.005, WELL_TOP + 0.13), SEAT_GREEN, 0.045),
          K.box("bench_back", (-1.10, -1.20), (-0.98, 0.98), (WELL_TOP + 0.10, WELL_TOP + 0.60), SEAT_GREEN, 0.045)]
add(K.join("seats", seats), pb(floor))

# instrument console [photo]: driver's side only, y 0.40..1.03
CON_Y = (0.40, IN_W - 0.005)
console = K.prism("dashboard", [(1.47, 1.56), (1.47, 2.02), (1.30, 2.02), (1.18, 1.92), (1.10, 1.74), (1.20, 1.56)], CON_Y[0], CON_Y[1], GREY, axis="y", bev=0.008)
sill = K.box("screen_sill", (1.36, 1.47), (-IN_W, CON_Y[0]), (1.88, 1.93), GREY, 0.01)           # bare ledge under the screen on the passenger's side
vent = [K.box("slat", (1.452, 1.47), (-0.98, -0.50), (1.34 + 0.05 * k, 1.365 + 0.05 * k), BLACK, 0.003) for k in range(9)]
dash = K.join("dashboard", [console, sill] + vent)
add(dash, pb(floor))
F_O, F_N, F_U = Vector((1.14, 0.0, 1.83)), Vector((-0.18, 0, 0.08)).normalized(), Vector((0.08, 0, 0.18)).normalized()     # main face: middle, normal, up
S_O, S_N = Vector((1.24, 0.0, 1.97)), Vector((-0.10, 0, 0.12)).normalized()                                               # lamp strip along the top
F_R = F_U.cross(F_N).normalized()                                                                                          # the driver's right (-Y)


def on_face(y, b, off=0.0):
    return F_O + Vector((0, y, 0)) + F_U * b + F_N * off


TEXDIR = os.path.join(OUT, "textures")
os.makedirs(TEXDIR, exist_ok=True)
faces, bezels = [], []
for bone, y, b, rad, light, label, lo, hi, step, minor, red, unit, sweep in (
        ("needle_speed", 0.585, 0.005, 0.078, False, "", 0, 90, 10, 2, None, "km/h", 270.0),      # the big chrome-rimmed speedometer right of the column
        ("needle_tacho", 0.925, 0.010, 0.050, False, "x100", 0, 30, 10, 5, 22, "", 270.0),         # behind the wheel rim
        ("needle_air", 0.715, -0.050, 0.030, True, "AIR", 0, 10, 5, 5, None, "", 180.0),           # small ivory-faced gauges low on the panel
        ("needle_oil", 0.800, -0.050, 0.030, True, "OIL", 0, 10, 5, 5, None, "", 180.0)):
    pc = on_face(y, b)
    path = K.dial_texture(os.path.join(TEXDIR, f"dial_{bone[7:]}.png"), label, lo, hi, step, minor, red, unit, size=256, numbers=True, sweep=sweep, light=light)
    faces.append(K.image_disc(f"dial_{bone[7:]}", tuple(pc + F_N * 0.003), F_R, F_U, rad, path, glow=0.12 if light else 0.3))
    bezels.append(K.lathe("bezel", [(0.0, rad * 1.00), (0.010, rad * 1.00), (0.014, rad * 1.07), (0.010, rad * 1.15), (0.0, rad * 1.17)], CHROME, origin=tuple(pc + F_N * 0.001), axis=tuple(F_N), seg=36, close_ends=False))
    a0 = math.radians(90.0 + sweep / 2.0)
    d_ = F_R * math.cos(a0) + F_U * math.sin(a0)
    w_ = F_N.cross(d_).normalized()
    p0 = pc + F_N * 0.008
    vs = [p0 - d_ * (rad * 0.18) + w_ * 0.003, p0 - d_ * (rad * 0.18) - w_ * 0.003, p0 + d_ * rad * 0.84 - w_ * 0.001, p0 + d_ * rad * 0.84 + w_ * 0.001]
    vs += [q + F_N * 0.0025 for q in vs]
    rig.bone(bone, tuple(p0), "cab", axis=tuple(F_N), limits=dict(sweep_deg=(-sweep, 0)), note=f"gauge needle: 0 = minimum ({lo:g}), -{sweep:g} deg = maximum ({hi:g})")
    add(K.join(bone + "_pointer", [K.mesh_obj(bone, [tuple(q) for q in vs], [(0, 1, 2, 3), (7, 6, 5, 4), (0, 4, 5, 1), (1, 5, 6, 2), (2, 6, 7, 3), (3, 7, 4, 0)], IVORY if not light else BLACK),
                                   K.cyl("cap", tuple(pc + F_N * 0.002), tuple(pc + F_N * 0.013), rad * 0.13, BLACK, 12)]), bone)
add(K.join("instrument_faces", faces), pb(dash), sub=True)
add(K.join("instrument_bezels", bezels), pb(dash), sub=True)
# eight jewel lamps along the top of the console [photo]: green, yellow, yellow, three orange, two yellow
TELLS = (("turn_left", (0.05, 0.55, 0.12)), ("lights", (0.75, 0.60, 0.05)), ("high_beam", (0.75, 0.60, 0.05)), ("oil", (0.95, 0.30, 0.03)), ("charge", (0.95, 0.30, 0.03)),
         ("park_brake", (0.95, 0.30, 0.03)), ("air_front", (0.75, 0.60, 0.05)), ("diff_lock", (0.75, 0.60, 0.05)))
for k, (name, colour) in enumerate(TELLS):
    c = S_O + Vector((0, 0.96 - 0.062 * k, 0))
    S_U = (Vector((0, 0, 1)) - S_N * S_N.z).normalized()
    add(K.cyl(f"jewel_well_{name}", tuple(c + S_N * 0.004), tuple(c + S_N * 0.014), 0.0135, BLACK, 16), pb(dash), sub=True)
    add(K.tell_face(f"tell_{name}", name, tuple(c + S_N * 0.0145), S_U.cross(S_N), S_U, 0.026, 0.026, TEXDIR, round_=True), pb(dash), sub=True)     # the jewel shows its symbol
    add(K.cyl(f"tell_ring_{name}", tuple(c - S_N * 0.004), tuple(c + S_N * 0.008), 0.018, BLACK, 16), pb(dash), sub=True)
# controls along the bottom of the panel [photo]: pull knobs, a toggle with an amber tip, the key, a red starter lever; two black cover plates
for name, y, kind in (("lights", 0.56, "pull"), ("fog", 0.63, "pull"), ("wiper", 0.87, "toggle"), ("hazard", 0.95, "toggle")):
    base = on_face(y, -0.085)
    if kind == "pull":
        ob = K.join(f"switch_{name}", [K.cyl("shaft", tuple(base - F_N * 0.004), tuple(base + F_N * 0.028), 0.005, STEEL, 8), K.cyl("knob", tuple(base + F_N * 0.026), tuple(base + F_N * 0.042), 0.013, BLACK, 12)])
    else:
        ob = K.join(f"switch_{name}", [K.cyl("nut", tuple(base - F_N * 0.004), tuple(base + F_N * 0.006), 0.011, STEEL, 8), K.cyl("lever", tuple(base + F_N * 0.004), tuple(base + F_N * 0.034 + F_U * 0.012), 0.004, STEEL, 8),
                                       K.cyl("tip", tuple(base + F_N * 0.030 + F_U * 0.010), tuple(base + F_N * 0.046 + F_U * 0.016), 0.006, NEEDLE, 8)])
    add(ob, pb(dash), sub=True)
key = on_face(0.70, -0.090)
add(K.join("switch_ignition", [K.cyl("barrel", tuple(key - F_N * 0.004), tuple(key + F_N * 0.012), 0.014, CHROME, 12), K.box("key", (key.x - 0.03, key.x - 0.008), (key.y - 0.002, key.y + 0.002), (key.z - 0.004, key.z + 0.02), STEEL)]), pb(dash), sub=True)
st = on_face(0.765, -0.092)
add(K.join("switch_starter", [K.cyl("nut", tuple(st - F_N * 0.004), tuple(st + F_N * 0.006), 0.010, STEEL, 8), K.cyl("lever", tuple(st + F_N * 0.004), tuple(st + F_N * 0.03 + F_U * 0.012), 0.005, M("int_red", (0.6, 0.03, 0.02), 0.4, mud=0), 8)]), pb(dash), sub=True)
add(K.join("fuse_covers", [K.box("c", tuple(sorted((on_face(0.455, b0).x, on_face(0.455, b1, 0.006).x))), (0.415, 0.495), tuple(sorted((on_face(0.455, b0).z, on_face(0.455, b1, 0.006).z))), BLACK, 0.003)
                           for b0, b1 in ((0.005, 0.085), (-0.085, -0.010))]), pb(dash), sub=True)

# steering [photo]: a very large thin black rim, lying fairly flat, one broad ribbed bar across it
SW_C, SW_TILT = Vector((0.83, 0.76, 2.03)), math.radians(34)
ax = Vector((-math.sin(SW_TILT), 0, math.cos(SW_TILT)))
add(K.join("steering_column", [K.cyl("col", tuple(SW_C - ax * 0.02), (1.30, 0.76, 1.33), 0.026, BLACK, 12), K.box("foot", (1.24, 1.36), (0.70, 0.82), (FLOOR_Z, 1.36), BLACK, 0.006),
                               K.cyl("switch_housing", tuple(SW_C - ax * 0.185), tuple(SW_C - ax * 0.115), 0.040, BLACK, 16)]), pb(floor))
rig.bone("steering_wheel", tuple(SW_C), "cab", axis=tuple(ax), limits=dict(turns=5.5), note="steering wheel: rotate about `axis`")
u = ax.cross(Vector((0, 1, 0))).normalized()
RIM = 0.265
rim_pts = [tuple(SW_C + (u * math.cos(2 * math.pi * k / 40) + Vector((0, 1, 0)) * math.sin(2 * math.pi * k / 40)) * RIM) for k in range(40)]
bar = K.box("bar", (-0.045, 0.045), (-RIM + 0.012, RIM - 0.012), (-0.012, 0.010), BLACK, 0.006)
ribs = [K.box("rib", (-0.036 + 0.008 * k, -0.033 + 0.008 * k), (-0.10, 0.10), (0.010, 0.0125), BLACK) for k in range(10)]
pad = K.join("pad", [bar] + ribs)
K.transform(pad, Matrix.Translation(SW_C - ax * 0.03) @ Matrix(((u.x, 0, ax.x, 0), (u.y, 1, ax.y, 0), (u.z, 0, ax.z, 0), (0, 0, 0, 1))))
add(K.join("steering_wheel_rim", [K.tube("rim", rim_pts, 0.013, BLACK, 10, closed=True), K.cyl("hub", tuple(SW_C - ax * 0.05), tuple(SW_C - ax * 0.015), 0.045, BLACK, 14), pad]), "steering_wheel")

# column stalks, under the wheel on the switch housing: indicators on the driver's left, wipers on the right
for nm, sgn in (("stalk_turn", 1), ("stalk_wiper", -1)):
    base = SW_C - ax * 0.15                                # far enough down the column to show under the wheel's bar from the driver's seat
    rig.bone(nm, tuple(base), "cab", axis=tuple(ax), limits=dict(flick_deg=(-12, 12)), note="column stalk: flicks about the column axis")
    stalk_tip = base + Vector((0, sgn * 0.19, 0)) + u * 0.045 + ax * 0.03
    add(K.join(nm + "_lever", [K.tube("s", [tuple(base + Vector((0, sgn * 0.03, 0))), tuple(stalk_tip)], 0.006, STEEL, 8),
                               K.cyl("k", tuple(stalk_tip - Vector((0, sgn * 0.035, 0))), tuple(stalk_tip + Vector((0, sgn * 0.012, 0))), 0.011, BLACK, 10)]), nm)

# gear lever [photo]: from the front corner of the engine cover, rubber boot, tall stick, ivory ball
GL = Vector((0.98, 0.36, 1.74))
rig.bone("gear_lever", tuple(GL), "cab", axis=(0, 1, 0), limits=dict(fore_deg=(-9, 9), side_deg=(-7, 7)), note="gear lever: pivots in its boot on the engine cover")
tip = Vector((0.80, 0.33, 2.10))
add(K.join("gear_lever_stick", [K.lathe("boot", [(-0.02, 0.075), (0.02, 0.07), (0.05, 0.05), (0.07, 0.055), (0.10, 0.035), (0.12, 0.04), (0.15, 0.022), (0.17, 0.018)], RUBBER, origin=tuple(GL), axis=tuple((tip - GL).normalized()), seg=18, close_ends=False),
                                K.tube("stick", [tuple(GL), tuple(tip)], 0.011, BLACK, 8),
                                K.lathe("knob", [(-0.03, 0.0), (-0.028, 0.02), (-0.012, 0.034), (0.006, 0.037), (0.022, 0.03), (0.032, 0.0)], IVORY, origin=tuple(tip), axis=tuple((tip - GL).normalized()), seg=18)]), "gear_lever")
# auxiliary (transfer) gearbox lever: a shorter stick on the engine cover behind the gear lever, at the driver's right hand
TL, tl_tip = Vector((0.72, 0.20, 1.75)), Vector((0.62, 0.19, 1.97))
rig.bone("transfer_lever", tuple(TL), "cab", axis=(0, 1, 0), limits=dict(fore_deg=(-12, 12)), note="auxiliary gearbox (range) lever on the engine cover")
add(K.join("transfer_lever_stick", [K.lathe("boot", [(-0.02, 0.055), (0.02, 0.05), (0.05, 0.032), (0.08, 0.022), (0.10, 0.016)], RUBBER, origin=tuple(TL), axis=tuple((tl_tip - TL).normalized()), seg=16, close_ends=False),
                                    K.tube("stick", [tuple(TL), tuple(tl_tip)], 0.009, BLACK, 8),
                                    K.lathe("knob", [(-0.024, 0.0), (-0.022, 0.016), (-0.008, 0.026), (0.008, 0.026), (0.020, 0.018), (0.026, 0.0)], BLACK, origin=tuple(tl_tip), axis=tuple((tl_tip - TL).normalized()), seg=16)]), "transfer_lever")
# tyre-inflation valve on the upper cover plate at the inboard end of the console
CT = on_face(0.455, 0.045, 0.006)
add(K.join("ctis_valve", [K.cyl("body", tuple(CT - F_N * 0.002), tuple(CT + F_N * 0.014), 0.017, CHROME, 14),
                          K.cyl("tee", tuple(CT + F_N * 0.020 - F_R * 0.024), tuple(CT + F_N * 0.020 + F_R * 0.024), 0.006, BLACK, 8),
                          K.cyl("stem", tuple(CT + F_N * 0.012), tuple(CT + F_N * 0.022), 0.007, STEEL, 8)]), pb(dash), sub=True)
HB = on_face(1.005, -0.02)
rig.bone("handbrake", tuple(HB), "cab", axis=(0, 1, 0), limits=dict(pull_deg=(0, 40)), note="parking-brake valve lever on the console")
add(K.join("handbrake_lever", [K.cyl("valve", tuple(HB - F_N * 0.004), tuple(HB + F_N * 0.012), 0.016, STEEL, 12), K.tube("h", [tuple(HB + F_N * 0.01), tuple(HB + F_N * 0.07 + F_U * 0.03)], 0.006, STEEL, 8),
                               K.cyl("k", tuple(HB + F_N * 0.062 + F_U * 0.026), tuple(HB + F_N * 0.085 + F_U * 0.036), 0.011, M("int_red", (0.6, 0.03, 0.02), 0.4, mud=0), 10)]), "handbrake")
for name, y in (("pedal_clutch", 0.92), ("pedal_brake", 0.66), ("pedal_throttle", 0.54)):
    rig.bone(name, (1.46, y, 1.52), "cab", axis=(0, 1, 0), limits=dict(press_deg=(0, 22)), note="pedal: hinged at the top")
    add(K.join(name + "_arm", [K.box("arm", (1.445, 1.475), (y - 0.012, y + 0.012), (1.32, 1.52), DARK), K.box("pad", (1.40, 1.45), (y - 0.05, y + 0.05), (1.27, 1.36), DARK, 0.005)]), name)

# overhead [photo]: bare ribbed roof, a radio box in the middle, a dome lamp over the driver, the hatch rings
RZ = ROOF_Z - 0.035
over = [K.box("rib", (x - 0.025, x + 0.025), (-IN_W, IN_W), (RZ - 0.04, RZ + 0.004), PAINT_IN, 0.006) for x in (1.05, 0.30, -0.25, -0.95)]
over += [K.box("rail", (1.10, CAB_REAR + 0.08), (s * 0.20 - 0.02, s * 0.20 + 0.02), (RZ - 0.03, RZ + 0.004), PAINT_IN, 0.006) for s in (1, -1)]
over.append(K.box("radio_box", (1.02, 0.74), (-0.26, 0.26), (RZ - 0.16, RZ + 0.004), BLACK, 0.008))
add(K.join("cab_overhead", over), pb(shell))
round_lamp("dome", (0.85, 0.62, RZ - 0.012), (0, 0, -1), 0.16, pb(shell), depth=0.012)

# spare wheel upright across the frame behind the cab [side] x -1.30..-1.62
spare_c = Vector((-1.46, 0.0, 1.82))
srim, stire = W.build_rim("spare_rim", (RIM_PAINT, DARK, RUBBER), with_ctis=False), W.build_tire("spare_tire", RUBBER)
spare = K.join("spare", [srim, stire])
K.transform(spare, Matrix.Translation(spare_c) @ Matrix.Rotation(math.radians(90), 4, "Z"))
carrier = K.join("spare_carrier", [K.box("post", (-1.50, -1.42), (s * RAIL_Y - 0.04, s * RAIL_Y + 0.04), (RAIL_Z[1] - 0.01, 1.90), FRAME_BLACK, 0.008) for s in (1, -1)] +
                 [K.box("cradle", (-1.66, -1.26), (-0.50, 0.50), (1.215, 1.245), FRAME_BLACK, 0.006), K.cyl("axle", (-1.36, 0, 1.82), (-1.56, 0, 1.82), 0.05, STEEL, 12),
                  K.box("bar", (-1.50, -1.42), (-RAIL_Y, RAIL_Y), (1.78, 1.86), FRAME_BLACK, 0.008)])
add(carrier, "frame")
add(spare, pb(carrier))

# =============================================================================================== BODY
rig.bone("bed", ((BODY_X0 + BODY_X1) / 2, 0, BODY_FLOOR), "frame", note="cargo body (fixed)")
bed = [K.box("floor", (BODY_X0, BODY_X1), (-BODY_HALF_W + 0.03, BODY_HALF_W - 0.03), (BODY_FLOOR - 0.04, BODY_FLOOR), WOOD)]
for s in (1, -1):
    bed.append(K.box("bearer", (BODY_X0 + 0.05, BODY_X1 - 0.05), (s * RAIL_Y - 0.05, s * RAIL_Y + 0.05), (RAIL_Z[1] - 0.005, BODY_FLOOR - 0.12), FRAME_BLACK, 0.008))
    bed.append(K.box("sill", (BODY_X0, BODY_X1), (s * (BODY_HALF_W - 0.06), s * BODY_HALF_W), (BODY_FLOOR - 0.13, BODY_FLOOR + 0.02), PAINT_BED, 0.006))
for x in [BODY_X0 + 0.10 + k * (BODY_X1 - BODY_X0 - 0.20) / 9 for k in range(10)]:
    bed.append(K.box("cross", (x - 0.03, x + 0.03), (-BODY_HALF_W + 0.02, BODY_HALF_W - 0.02), (BODY_FLOOR - 0.125, BODY_FLOOR - 0.04), PAINT_BED, 0.005))
bed_ob = add(K.join("bed_floor", bed), "bed")
STAKES = (-1.86, -2.86, -3.72, -4.36, -5.42, -6.46)                    # [side]
boards = []
for s in (1, -1):
    for k in range(7):                                                  # seven planks a side with daylight between them [side]
        z0 = BODY_FLOOR + 0.03 + k * 0.150
        boards.append(K.box("plank", (BODY_X0 + 0.02, BODY_X1 - 0.02), (s * (BODY_HALF_W - 0.045), s * (BODY_HALF_W - 0.015)), (z0, z0 + 0.148), PAINT_BED, 0.004))
    for x in STAKES:
        boards.append(K.box("stake", (x - 0.035, x + 0.035), (s * (BODY_HALF_W - 0.02), s * (BODY_HALF_W + 0.012)), (BODY_FLOOR - 0.10, BOARD_TOP), PAINT_BED, 0.006))
    boards.append(K.box("cap", (BODY_X0, BODY_X1), (s * (BODY_HALF_W - 0.05), s * (BODY_HALF_W + 0.012)), (BOARD_TOP - 0.035, BOARD_TOP), PAINT_BED, 0.006))
for k in range(7):
    z0 = BODY_FLOOR + 0.03 + k * 0.150
    boards.append(K.box("front", (BODY_X0, BODY_X0 - 0.03), (-BODY_HALF_W + 0.02, BODY_HALF_W - 0.02), (z0, z0 + 0.148), PAINT_BED, 0.004))
boards += [K.box("fpost", (BODY_X0 - 0.045, BODY_X0 + 0.02), (y - 0.035, y + 0.035), (BODY_FLOOR - 0.10, BOARD_TOP + 0.04), PAINT_BED, 0.006) for y in (-BODY_HALF_W + 0.05, 0.0, BODY_HALF_W - 0.05)]
add(K.join("bed_boards", boards), pb(bed_ob))
rig.bone("tailgate", (BODY_X1, 0, BODY_FLOOR), "bed", axis=(0, 1, 0), limits=dict(open_deg=(0, 180)), note="tailgate: hinged along its bottom edge")
gate = [K.box("plank", (BODY_X1 - 0.07, BODY_X1 - 0.03), (-BODY_HALF_W + 0.02, BODY_HALF_W - 0.02), (BODY_FLOOR + 0.03 + k * 0.150, BODY_FLOOR + 0.178 + k * 0.150), PAINT_BED, 0.004) for k in range(7)]
gate += [K.box("post", (BODY_X1 - 0.11, BODY_X1 - 0.02), (y - 0.035, y + 0.035), (BODY_FLOOR - 0.02, BOARD_TOP), PAINT_BED, 0.006) for y in (-BODY_HALF_W + 0.05, -0.40, 0.40, BODY_HALF_W - 0.05)]
gate += [K.cyl("hinge", (BODY_X1, y - 0.06, BODY_FLOOR - 0.01), (BODY_X1, y + 0.06, BODY_FLOOR - 0.01), 0.02, DARK, 10) for y in (-0.80, 0.0, 0.80)]
add(K.join("tailgate_boards", gate), "tailgate")
add(lettering("brand_letters_rear", BRAND, (BODY_X1 - 0.074, 0.0, BODY_FLOOR + 0.03 + 3 * 0.150 + 0.074), 0.11, 0.56, -1, DARK), "tailgate")


def bow_profile(inset=0.0):
    """Tilt bow outline in the (y, z) plane [front]/[rear]: straight sides, round shoulders, slightly crowned top."""
    hw, top, r = BODY_HALF_W + 0.015 - inset, TILT_TOP - inset, 0.26
    pts = [(hw, BOARD_TOP - 0.25), (hw, TILT_EAVE - 0.02)]
    pts += [(hw - r + r * math.cos(math.radians(a)), top - 0.025 - r + r * math.sin(math.radians(a))) for a in range(10, 91, 16)]
    pts += [(hw * 0.45, top - 0.008), (0.0, top)]
    return pts + [(-y, z) for y, z in pts[-2::-1]]


BOWS = (-1.87, -2.87, -3.90, -4.37, -5.40, -6.47)                    # [side]
tilt_bows = K.join("tilt_bows", [K.tube("bow", [(x, y, z) for y, z in bow_profile()], 0.022, PAINT_BED, 8) for x in BOWS] +
                   [K.tube("ridge", [(BOWS[0], y, z), (BOWS[-1], y, z)], 0.016, PAINT_BED, 6) for y, z in ((0.0, TILT_TOP), (0.80, TILT_TOP - 0.035), (-0.80, TILT_TOP - 0.035))])
add(tilt_bows, pb(bed_ob))
prof = bow_profile(-0.03)
canvas_sections = []
for x, squeeze in ((BODY_X0 - 0.01, 0.10), (BOWS[0], 1.0), (BOWS[2], 1.0), (BOWS[-1], 1.0), (BODY_X1 - 0.03, 0.10)):
    zc = BOARD_TOP
    canvas_sections.append([(x, y, zc + (z - zc) * squeeze) for y, z in prof])
tilt_canvas = K.loft("tilt_canvas", canvas_sections, CANVAS, closed_sections=False, caps=False, smooth=60.0)
add(tilt_canvas, pb(bed_ob))

# =============================================================================================== IMPERFECTION
for k, name in enumerate(("cab_shell", "front_bumper", "bed_boards", "tailgate_boards", "battery_box", "fuel_tank", "fender_1L", "fender_1R", "fender_2L", "fender_2R", "tilt_canvas", "door_L", "door_R")):
    ob = bpy.data.objects.get(name)
    if ob is not None and os.environ.get("ROUGH", "1") != "0":
        # the waviness is one field for every part, so a door stays flush with the shell; a dent is the part's own
        K.roughen(ob, seed=k + 1, wave=0.0035 if name == "tilt_canvas" else 0.0018, dents=0 if name in ("tilt_canvas", "door_L", "door_R") else 3)

# =============================================================================================== RIG, DATA, SAVE
arm = rig.build()
arm["tilt_objects"] = ["tilt_bows", "tilt_canvas"]
tilt_col = bpy.data.collections.new("tilt")
bpy.context.scene.collection.children.link(tilt_col)
for n in arm["tilt_objects"]:
    o = bpy.data.objects[n]
    tilt_col.objects.link(o)
    bpy.context.scene.collection.objects.unlink(o)

meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
lo, hi = Vector((1e9,) * 3), Vector((-1e9,) * 3)
for o in meshes:
    for c in o.bound_box:
        p = o.matrix_world @ Vector(c)
        lo, hi = Vector(map(min, lo, p)), Vector(map(max, hi, p))
tris = sum(len(p.vertices) - 2 for o in meshes for p in o.data.polygons)
summary = dict(subject="Tatra 813 8x8 with cargo body and tilt", length_m=round(hi.x - lo.x, 3), width_over_mirrors_m=round(hi.y - lo.y, 3), height_m=round(hi.z - lo.z, 3),
               front_x=round(hi.x, 3), rear_x=round(lo.x, 3), axle_x_m=list(AXLE_X), track_m=list(TRACK),
               tyre=dict(size="15.00-21 (shared 425/85 R21 mesh)", free_radius_m=W.R_FREE, static_radius_m=W.R_STATIC, section_width_m=W.SECTION_W, ring_bones=W.SECTORS),
               objects=len(meshes), bones=len(rig.order), triangles=tris)
print(json.dumps(summary, indent=1))
json.dump(dict(frame="+X forward, +Y left, +Z up, metres; origin on the ground under the front axle centre; every bone's rest axes equal the vehicle axes",
               unity="exported FBX is rotated so vehicle +X -> Unity +Z, +Y -> -X, +Z -> +Y", suspension="swing half-axles (halfaxle_<wheel>), no solid axles",
               wheels={k: dict(bone=v["bone"], centre=v["centre"], side=v["side"], axle=v["axle"], knuckle=v["knuckle"], ring_prefix=v["prefix"], ring_bones=W.SECTORS,
                               steer_ratio=v["steer_ratio"]) for k, v in WHEELS.items()},
               tyre=summary["tyre"], bones=rig.hierarchy()), open(os.path.join(OUT, "rig_hierarchy.json"), "w"), indent=1)
json.dump(summary, open(os.path.join(OUT, "build_summary.json"), "w"), indent=1)
json.dump(dict(frame="+X forward, +Y left, +Z up, metres", note="lens_<id> is the glass, bulb_<id> the filament", lamps=LAMPS), open(os.path.join(OUT, "lamps.json"), "w"), indent=1)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "tatra_813.blend"))
print("saved", os.path.join(OUT, "tatra_813.blend"))
