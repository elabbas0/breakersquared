"""Land Cruiser 78 "Troop Carrier" (70 series, 2007-on face): two doors, high roof, barn doors with the spare wheel.

Subject      : the long-wheelbase 70-series wagon with the wide 2007 front, as on the four-view sheet.
Look-alikes  : 76 (four-door wagon), 79 (pick-up), 71/73 (short and medium wheelbase), pre-2007 78 with the narrow
               bonnet and separate front wings, the 200-series (a different, rounded car). None is modelled.
Reference    : drawingdatabase.com/toyota-land-cruiser-2010 -> Toyota_Land_Cruiser_2010.gif. No printed dimensions:
               every view is scaled from the 2980 mm wheelbase (246.3 px/m), which puts the height at 2.10 m against
               the catalogue's 2.115. Kept in ~/refs/landcruiser/, never committed. reference_lc78.example.json.
Chassis      : ladder frame, rigid axles front (coils) and rear (leaves).
Frame        : +X forward, +Y left, +Z up, metres, origin on the ground under the front axle centre.

Run: python build_lc78.py [out_dir]     (needs `bpy`, Blender 5.x; default ./out, git-ignored)
"""
import json
import math
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "kamaz_43114"))

import bpy
from mathutils import Matrix, Vector

import kz_common as K
import kz_wheel as W

OUT = os.path.abspath(sys.argv[1] if len(sys.argv) > 1 and not sys.argv[1].startswith("-") else os.path.join(HERE, "out"))
os.makedirs(OUT, exist_ok=True)

# ----------------------------------------------------------------------------------------------- measured constants
# [cal] = scaled from the wheelbase, [side]/[front]/[rear]/[top] = that view (4.06 mm/px).
WHEELBASE = 2.980                 # [cal] catalogue figure the sheet is scaled by
AXLE_X = (0.0, -WHEELBASE)
TRACK = (1.575, 1.590)            # [front]/[rear] tyre centres (catalogue 1.555 / 1.460: the sheet draws the rear as wide as the front)
R_FREE, R_STATIC, TYRE_W = 0.403, 0.380, 0.215      # [side] 7.50 R16: tyre top at 0.79, hub at 0.385-0.39
HUB_Z = R_STATIC
WS = R_FREE / W.R_FREE            # the shared truck wheel, scaled to this tyre
WY = TYRE_W / W.SECTION_W
NOSE_X = 0.695                    # [side] grille face
BUMPER_X = 0.915                  # [side] bumper face
COWL = (-0.580, 1.375)            # [side] windscreen base
SCREEN_TOP = (-1.130, 1.925)      # [side]
BELT_Z = 1.330                    # [side] door window sill = top of the lower body
REAR_X = -4.100                   # [side] rear face at the waist
ROOF_Z, HIGH_ROOF_Z = 1.945, 2.085   # [side] gutter line and the raised roof
BODY_HALF_W = 0.860               # [front]/[rear] below the belt
BELT_HALF_W, ROOF_HALF_W, CAP_HALF_W = 0.810, 0.752, 0.725   # [front] the cabin leans in
SILL_Z = 0.580                    # [side] bottom of the body between the wheels
ARCH_R = (0.485, 0.500)           # [side] wheel-arch openings
FLARE_HALF_W = 0.900              # [front] over the arch flares
DOOR_X = (-0.720, -1.780)         # [side] front door edges
SPARE_C = (-4.300, -0.290, 1.150)  # [side]/[rear] spare wheel on the right-hand barn door
BRAND = "BANZ"                    # the game's own make: raised capitals across the bonnet lip, on the rear door and the wheel boss

rig = K.Rig("lc78_rig")
K.reset_scene()
M = K.material
PAINT = M("paint_body", (0.62, 0.60, 0.52), 0.42, dirt=0.9, wear=0.8, coat=0.3, streaks=0.8, mud=1.0, mud_top=1.2, mud_pow=1.8, bump=0.02, bump_scale=220)   # the usual beige
PAINT_IN = M("paint_body_inside", (0.55, 0.54, 0.47), 0.5, dirt=0.5, wear=0.4, mud=0)
PLASTIC = M("plastic_dark", (0.03, 0.03, 0.032), 0.55, dirt=0.5, mud=1.1, mud_top=1.0, mud_pow=1.5, bump=0.04, bump_scale=300)
FRAME_BLACK = M("paint_frame", (0.022, 0.022, 0.022), 0.55, dirt=0.7, rust=0.6, wear=0.6, bump=0.1, bump_scale=90, mud=1.6, mud_top=1.0, mud_pow=1.15)
STEEL = M("steel", (0.30, 0.29, 0.28), 0.42, metal=0.85, dirt=0.8, rust=0.45, mud=1.3, mud_top=1.0, mud_pow=1.3)
RIM_PAINT = M("paint_rim", (0.45, 0.45, 0.43), 0.45, dirt=0.9, rust=0.4, mud=1.0, mud_all_round=True)
DARK = M("dark_metal", (0.028, 0.028, 0.03), 0.5, metal=0.6, dirt=0.6, rust=0.3, mud=1.2, mud_top=1.0, mud_pow=1.4)
RUBBER = M("rubber", (0.012, 0.012, 0.013), 0.80, dirt=1.0, bump=0.12, bump_scale=260, mud=1.0, mud_all_round=True)
GLASS = M("glass", (0.80, 0.90, 0.87), 0.02, transmission=1.0, ior=1.5, mud=0)
MIRROR = M("mirror", (0.9, 0.9, 0.9), 0.03, metal=1.0, mud=0)
REFLECTOR = M("reflector", (0.9, 0.9, 0.9), 0.06, metal=1.0, mud=0)
GLASS_LAMP = M("lamp_glass_clear", (0.96, 0.96, 0.94), 0.03, transmission=1.0, ior=1.5, mud=0)
GLASS_AMBER = M("lamp_glass_amber", (0.95, 0.40, 0.03), 0.05, transmission=1.0, ior=1.5, mud=0)
GLASS_RED = M("lamp_glass_red", (0.70, 0.03, 0.02), 0.05, transmission=1.0, ior=1.5, mud=0)
BULB_GLASS = M("lamp_bulb_glass", (0.95, 0.95, 0.95), 0.02, transmission=1.0, ior=1.5, mud=0)
FILAMENT = M("lamp_filament", (0.85, 0.80, 0.70), 0.35, mud=0, emission=((1.0, 0.70, 0.38), 0.0))
SEAT = M("seat_vinyl", (0.20, 0.20, 0.21), 0.6, mud=0, bump=0.2, bump_scale=250, dirt=0.4)
INTERIOR = M("interior_paint", (0.42, 0.41, 0.38), 0.62, mud=0, dirt=0.5, bump=0.15, bump_scale=300)
DASH = M("int_dash", (0.10, 0.10, 0.105), 0.6, mud=0, bump=0.08, bump_scale=380, dirt=0.4)
NEEDLE = M("needle_paint", (0.93, 0.27, 0.05), 0.4, mud=0)
ENGINE = M("engine_cast", (0.14, 0.15, 0.145), 0.6, metal=0.4, dirt=0.9, rust=0.2, mud=1.4, mud_top=1.0, mud_pow=1.2)

LAMPS, WHEELS = [], {}


def add(ob, mount, sub=False, pivot=None):
    return rig.add(ob, mount, sub, pivot)


def pb(ob):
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
    assert op == "INTERSECT" or len(ob.data.polygons) >= max(6, before // 3), f"boolean destroyed {ob.name}: {before} -> {len(ob.data.polygons)} faces"
    return ob


def lamp_register(lamp_id, c, f):
    LAMPS.append(dict(id=lamp_id, function=lamp_id.rsplit("_", 1)[0], lens="lens_" + lamp_id, bulb="bulb_" + lamp_id, position=[round(v, 4) for v in c], facing=[round(v, 3) for v in f]))


def box_lamp(lamp_id, xr, yr, zr, glass, mount, facing):
    (x0, x1), (y0, y1), (z0, z1) = sorted(xr), sorted(yr), sorted(zr)
    add(K.box(f"lens_{lamp_id}", (x0, x1), (y0, y1), (z0, z1), glass, 0.004), mount, sub=True)
    c, f = Vector(((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2)), Vector(facing).normalized()
    add(K.cyl(f"bulb_{lamp_id}", tuple(c - f * 0.03), tuple(c + f * 0.004), 0.006, FILAMENT, 8), mount, sub=True)     # its holder passes through the lamp back
    lamp_register(lamp_id, c, f)


def round_lamp(lamp_id, centre, fwd, dia, mount, depth=0.06):
    c, f, r = Vector(centre), Vector(fwd).normalized(), dia / 2
    bowl = K.lathe("bowl", [(-0.006 - depth * t, r * math.sqrt(max(0.05, 1 - 0.95 * t))) for t in (0, 0.25, 0.5, 0.75, 1.0)], REFLECTOR, origin=tuple(c), axis=tuple(f), seg=24, close_ends=False)
    back = c - f * (0.006 + depth)
    add(K.join(f"reflector_{lamp_id}", [bowl, K.cyl("stem", tuple(back - f * 0.02), tuple(back + f * 0.02), 0.008, DARK, 8)]), mount, sub=True)
    add(K.cyl(f"bulb_{lamp_id}", tuple(back + f * 0.016), tuple(back + f * 0.04), 0.0065, FILAMENT, 8), mount, sub=True)
    add(K.lathe(f"lens_{lamp_id}", [(-0.006, 0.0), (-0.006, r), (0.0, r), (0.004, r * 0.7), (0.006, 0.0)], GLASS_LAMP, origin=tuple(c), axis=tuple(f), seg=24, smooth=50.0), mount, sub=True)
    lamp_register(lamp_id, c, f)


def arc(cx, cz, r, a0, a1, step=10):
    return [(cx + r * math.cos(math.radians(a)), cz + r * math.sin(math.radians(a))) for a in range(a0, a1 + 1, step)]


def scaled_wheel(name, with_tire=True):
    """The shared wheel and tyre at this vehicle's size. Returns (rim, tire, skin weights or None)."""
    rim = W.build_rim(name.replace("tire", "rim"), (RIM_PAINT, DARK, RUBBER), with_ctis=False)
    tire = W.build_tire(name, RUBBER)
    S = Matrix.Diagonal((WS, WY, WS, 1.0))
    for o in (rim, tire):
        K.transform(o, S)
    return rim, tire


# =============================================================================================== CHASSIS
rig.bone("frame", (-1.5, 0, 0.48), None, note="root; the Rigidbody/chassis (ladder frame and body)")
RAIL_Y, RAIL_Z = 0.385, (0.435, 0.545)
rails = [K.box("rail", (0.72, -4.05), (s * RAIL_Y - 0.03, s * RAIL_Y + 0.03), RAIL_Z, FRAME_BLACK, 0.006) for s in (1, -1)]
rails += [K.box("cross", (x - 0.035, x + 0.035), (-RAIL_Y, RAIL_Y), (RAIL_Z[0] + 0.01, RAIL_Z[1] - 0.01), FRAME_BLACK, 0.006) for x in (0.66, -0.55, -1.50, -2.40, -3.30, -4.00)]
rails += [K.box("body_mount", (x - 0.05, x + 0.05), (s * RAIL_Y - 0.03, s * (RAIL_Y + 0.16)), (RAIL_Z[1] - 0.02, SILL_Z + 0.03), FRAME_BLACK, 0.005) for x in (-0.75, -1.70, -2.20, -3.75) for s in (1, -1)]
frame_rails = add(K.join("frame_rails", rails), "frame")
add(K.join("gearbox", [K.box("engine", (0.45, -0.35), (-0.22, 0.22), (0.47, 0.95), ENGINE, 0.04), K.box("box", (-0.35, -1.05), (-0.16, 0.16), (0.44, 0.70), ENGINE, 0.04),
                       K.box("transfer", (-1.05, -1.40), (-0.22, 0.16), (0.42, 0.68), ENGINE, 0.04), K.box("mount", (-0.60, -0.50), (-RAIL_Y, RAIL_Y), (0.46, 0.52), FRAME_BLACK, 0.005)]), "frame")
add(K.join("fuel_tank", [K.box("t", (-3.25, -3.95), (-0.33, 0.33), (0.455, 0.62), DARK, 0.03), K.box("strap", (-3.62, -3.58), (-RAIL_Y, RAIL_Y), (0.445, 0.63), STEEL, 0.003)]), "frame")
add(K.join("exhaust", [K.tube("pipe", [(0.10, -0.30, 0.50), (-1.00, -0.33, 0.40), (-2.00, -0.33, 0.40)], 0.03, STEEL, 8), K.cyl("silencer", (-1.20, -0.33, 0.40), (-1.90, -0.33, 0.40), 0.075, STEEL, 14),
                       K.tube("tail", [(-2.00, -0.33, 0.40), (-2.40, -0.36, 0.62), (-3.45, -0.50, 0.62), (-3.70, -0.80, 0.50)], 0.028, STEEL, 8),
                       K.box("hang", (-1.52, -1.48), (-RAIL_Y, -0.30), (0.40, 0.46), FRAME_BLACK, 0.004), K.box("hang2", (-3.32, -3.28), (-0.52, -RAIL_Y), (0.50, 0.64), FRAME_BLACK, 0.004)]), "frame")

for ai, x in enumerate(AXLE_X):
    an = f"axle_{ai + 1}"
    rig.bone(an, (x, 0, HUB_Z), "frame", axis=(1, 0, 0), limits=dict(heave=(-0.10, 0.12), roll_deg=(-10, 10)), note="solid axle: heave by the mean of its wheels' travel, roll about X by their difference")
    half = TRACK[ai] / 2
    dy = -0.24 if ai == 0 else 0.0                           # [front] front differential offset to the right
    housing = [K.cyl("tube", (x, -(half - 0.16), HUB_Z), (x, half - 0.16, HUB_Z), 0.045, FRAME_BLACK, 14),
               K.lathe("diff", [(-0.17, 0.0), (-0.15, 0.09), (-0.07, 0.15), (0.0, 0.165), (0.07, 0.15), (0.15, 0.09), (0.17, 0.0)], FRAME_BLACK, origin=(x, dy, HUB_Z), axis=(0, 1, 0), seg=18),
               K.cyl("pinion", (x, dy, HUB_Z), (x + (0.22 if ai else -0.22), dy, HUB_Z + 0.02), 0.05, FRAME_BLACK, 12)]
    add(K.join(an + "_housing", housing), an)
    for s, sn in ((1, "L"), (-1, "R")):
        wn = ("F", "R")[ai] + sn
        c = (x, s * half, HUB_Z)
        parent = an
        if ai == 0:
            kp = (x, s * (half - 0.09), HUB_Z)
            kn = f"knuckle_{sn}"
            rig.bone(kn, kp, an, axis=(0.0, -s * math.sin(math.radians(9)), math.cos(math.radians(9))), limits=dict(steer_deg=(-32, 32)), note="steer about `axis` (kingpin); + = left turn")
            add(K.join(f"knuckle_{sn}_body", [K.lathe("ball", [(-0.085, 0.0), (-0.07, 0.06), (0.0, 0.095), (0.07, 0.06), (0.085, 0.0)], FRAME_BLACK, origin=kp, axis=(0, 1, 0), seg=16),
                                              K.cyl("hub", (x, s * (half - 0.14), HUB_Z), (x, s * (half - 0.05), HUB_Z), 0.07, FRAME_BLACK, 14),
                                              K.box("arm", (x - 0.20, x - 0.02), (s * (half - 0.20), s * (half - 0.16)), (HUB_Z - 0.10, HUB_Z - 0.07), FRAME_BLACK, 0.005)]), kn)
            parent = kn
        wb = f"wheel_{wn}"
        rig.bone(wb, c, parent, axis=(0, 1, 0), note="spin about +Y (rolling forward = positive)")
        rim, tire = scaled_wheel(f"tire_{wn}")
        weights = W.tire_weights(tire, (0, 0, 0), s, wb, f"ts_{wn}") if False else None
        if s < 0:
            for o in (rim, tire):
                for v in o.data.vertices:
                    v.co.y = -v.co.y
                o.data.flip_normals()
        # weights are computed on the full-size tyre's proportions: undo the scale for the lookup, then restore
        for v in tire.data.vertices:
            v.co = Vector((v.co.x / WS, v.co.y / WY, v.co.z / WS))
        weights = W.tire_weights(tire, (0, 0, 0), s, wb, f"ts_{wn}")
        for v in tire.data.vertices:
            v.co = Vector((v.co.x * WS, v.co.y * WY, v.co.z * WS))
        for o in (rim, tire):
            K.transform(o, Matrix.Translation(c))
        add(rim, wb)
        for i in range(W.SECTORS):
            a = 2 * math.pi * i / W.SECTORS
            rig.bone(f"ts_{wn}_{i:02d}", (c[0] + W.R_CARCASS * WS * math.sin(a), c[1], c[2] - W.R_CARCASS * WS * math.cos(a)), wb, kind="tire_sector")
        rig.skin(tire, weights)
        WHEELS[wn] = dict(centre=c, side=s, axle=an, bone=wb, knuckle=parent if ai == 0 else None, prefix=f"ts_{wn}")
    # springs and dampers (rigid stand-ins on the frame) [side]
    for s in (1, -1):
        if ai == 0:
            turns = [(x + 0.055 * math.cos(t), s * 0.52 + 0.055 * math.sin(t), HUB_Z + 0.07 + 0.30 * t / (2 * math.pi * 5.5)) for t in [k * math.pi / 6 for k in range(67)]]
            add(K.join(f"spring_front_{'L' if s > 0 else 'R'}", [K.tube("coil", turns, 0.011, STEEL, 6), K.box("seat", (x - 0.07, x + 0.07), (s * 0.45, s * 0.59), (HUB_Z + 0.36, HUB_Z + 0.39), FRAME_BLACK, 0.004),
                                                              K.box("tower", (x - 0.05, x + 0.05), (s * (RAIL_Y - 0.03), s * 0.59), (RAIL_Z[1] - 0.03, HUB_Z + 0.37), FRAME_BLACK, 0.004),
                                                              K.cyl("shock", (x + 0.12, s * 0.50, HUB_Z + 0.03), (x + 0.12, s * 0.46, HUB_Z + 0.42), 0.022, DARK, 10),
                                                              K.box("arm", (x - 0.02, x - 0.95), (s * 0.40, s * 0.44), (HUB_Z - 0.03, HUB_Z + 0.03), FRAME_BLACK, 0.005),      # leading arm back to the frame
                                                              K.box("arm_bracket", (x - 0.99, x - 0.91), (s * (RAIL_Y - 0.02), s * 0.45), (HUB_Z - 0.02, RAIL_Z[0] + 0.02), FRAME_BLACK, 0.004)]), "frame")
        else:
            leaves = []
            for k in range(6):
                hl = 0.72 - 0.08 * k
                pts = [(x + 0.03 + hl * t, HUB_Z + 0.085 - 0.012 * k + 0.07 * t * t) for t in (-1, -0.6, -0.25, 0, 0.25, 0.6, 1)]
                leaves.append(K.prism("leaf", pts + [(px, pz + 0.011) for px, pz in pts[::-1]], s * 0.52, s * 0.59, STEEL, axis="y"))
            leaves += [K.box("hanger", (x + 0.66, x + 0.82), (s * (RAIL_Y - 0.02), s * 0.60), (HUB_Z - 0.01, RAIL_Z[1]), FRAME_BLACK, 0.004), K.box("shackle", (x - 0.74, x - 0.66), (s * (RAIL_Y - 0.02), s * 0.60), (HUB_Z + 0.10, RAIL_Z[1]), FRAME_BLACK, 0.004),
                       K.cyl("shock", (x - 0.10, s * 0.46, HUB_Z + 0.02), (x - 0.22, s * 0.40, RAIL_Z[1] + 0.02), 0.022, DARK, 10)]
            add(K.join(f"spring_rear_{'L' if s > 0 else 'R'}", leaves), "frame")
add(K.join("propshafts", [K.cyl("front", (-1.08, -0.20, 0.50), (-0.22, -0.24, HUB_Z + 0.02), 0.025, STEEL, 10), K.cyl("rear", (-1.40, 0.0, 0.52), (-2.76, 0.0, HUB_Z + 0.02), 0.03, STEEL, 10)]), "frame")

# =============================================================================================== BODY
rig.bone("body", (-1.9, 0, 1.0), "frame", note="body shell on the frame")
# One lofted skin from nose to tail [side]/[front]/[top]: every station is a cross-section with the same seven runs of
# points (floor, sill corner, side, shoulder, wing top or greenhouse, bonnet step or roof corner, bonnet or roof), so
# the wings, the raked screen, the leaning cabin sides and the rounded roof are one continuous, smooth-shaded surface.
import numpy as np


def _ss(t):
    t = max(0.0, min(1.0, t))
    return t * t * (3 - 2 * t)


def top_raw(x):
    if x >= COWL[0]:
        z = float(np.interp(x, [COWL[0], 0.62, NOSE_X], [COWL[1], 1.215, 1.150]))
        u = (x - (NOSE_X - 0.04)) / 0.04
        return z - (0.03 * (1 - math.sqrt(max(0.0, 1 - u * u))) if u > 0 else 0.0)                     # rounded bonnet lip
    if x >= SCREEN_TOP[0]:
        return COWL[1] + (SCREEN_TOP[1] - COWL[1]) * (x - COWL[0]) / (SCREEN_TOP[0] - COWL[0])        # the raked screen
    return float(np.interp(x, [REAR_X, REAR_X + 0.10, -3.90, -1.95, -1.22, SCREEN_TOP[0]], [2.050, 2.068, 2.075, 2.075, 1.975, SCREEN_TOP[1]]))


def top_z(x):
    """The profile with its breaks rounded: the screen runs into the roof through a radius, as pressed steel does."""
    h = 0.085 * _ss((COWL[0] - 0.12 - x) / 0.25) * _ss((x - REAR_X - 0.02) / 0.15)
    if h < 1e-4:
        return top_raw(x)
    ws = [1, 4, 9, 14, 16, 14, 9, 4, 1]
    return sum(w * top_raw(x + h * (k - 4) / 4) for k, w in enumerate(ws)) / sum(ws)


def half_w(x):
    w = BODY_HALF_W - (0.03 * ((x - 0.30) / (NOSE_X - 0.30)) ** 2 if x > 0.30 else 0.0)              # the nose narrows in plan [top]
    for edge, r in ((NOSE_X, 0.045), (REAR_X, 0.07)):                                                 # rounded corners in plan
        d = abs(x - edge)
        if d < r:
            w -= r - math.sqrt(r * r - (r - d) ** 2)
    return w


def bottom_z(x):
    return SILL_Z + (0.88 - SILL_Z) * _ss((x - 0.55) / (NOSE_X - 0.55)) + (0.745 - SILL_Z) * _ss((-3.58 - x) / 0.06)


GREEN = lambda z: float(np.interp(z, [BELT_Z, ROOF_Z], [BODY_HALF_W - 0.012, ROOF_HALF_W]))          # cabin side leans in [front]
rear_lean = lambda z: 0.075 * max(0.0, z - 0.745) / (ROOF_Z - 0.745)                                  # the rear face is one plane, leaning forward from the bumper up


def section(x, inset=0.0, floor=None):
    """Closed cross-section at station x, 2 * 44 points."""
    W, T = half_w(x) - inset, top_z(x) - inset
    zb = bottom_z(x) if floor is None else max(floor, bottom_z(x) + inset)
    c = _ss((COWL[0] - x) / 0.04)                              # 0 = bonnet, 1 = cabin
    zw = (T - 0.035) * (1 - c) + BELT_Z * c                     # wing top / waist
    rs = 0.07 * (1 - c) + 0.012 * c
    pts = [(W * k / 5 * (1 - 0.04 / W), zb) for k in range(5)]
    pts += [(W - 0.04 - 0.015 + 0.04 * math.sin(a), zb + 0.04 - 0.04 * math.cos(a)) for a in (math.radians(22.5 * k) for k in range(5))]
    for k in range(1, 11):
        z = zb + 0.04 + (zw - rs - zb - 0.04) * k / 10
        pts.append((W - 0.015 * (1 - _ss((z - zb) / 0.35)), z))
    pts += [(W - rs + rs * math.cos(a), zw - rs + rs * math.sin(a)) for a in (math.radians(18 * k) for k in range(1, 6))]
    rc = min(0.125, max(0.004, (T - zw) * 0.6))
    zg = T - rc
    wg1 = min(GREEN(zg) - inset, W - rs)
    ye_b, ye_c = 0.54, wg1 - rc
    for k in range(1, 9):
        t = k / 8
        b = (W - rs + (0.58 - (W - rs)) * t, zw + 0.008 * t)
        z = zw + (zg - zw) * t
        g = (min(GREEN(z) - inset, W - rs) if t < 1 else wg1, z)
        pts.append((b[0] * (1 - c) + g[0] * c, b[1] * (1 - c) + g[1] * c))
    for k in range(1, 7):
        t = k / 6
        b = (0.58 - 0.04 * t, zw + 0.008 + (T - 0.004 - zw - 0.008) * _ss(t))
        a = math.radians(90 * t)
        g = (wg1 - rc + rc * math.cos(a), zg + rc * math.sin(a))
        pts.append((b[0] * (1 - c) + g[0] * c, b[1] * (1 - c) + g[1] * c))
    crown = 0.010 * _ss((SCREEN_TOP[0] - x) / 0.10)             # the roof is crowned, the screen is flat
    for k in range(1, 8):
        t = k / 7
        yb, yc = ye_b * (1 - t), ye_c * (1 - t)
        b = (yb, T - 0.004 + 0.004 * (1 - (yb / ye_b) ** 2))
        g = (yc, T + crown * (1 - (yc / max(ye_c, 1e-3)) ** 2))
        pts.append((b[0] * (1 - c) + g[0] * c, b[1] * (1 - c) + g[1] * c))
    w = _ss((REAR_X + 0.25 - x) / 0.25)
    ring = [(x + rear_lean(z) * w, y, z) for y, z in pts] + [(x + rear_lean(z) * w, -y, z) for y, z in pts[-2:0:-1]]
    return ring


def stations(x0, x1, keys=()):
    xs = set(round(v, 4) for v in keys if x1 <= v <= x0)
    n = int(math.ceil((x0 - x1) / 0.06))
    xs |= {round(x0 + (x1 - x0) * k / n, 4) for k in range(n + 1)}
    return sorted(xs, reverse=True)


KEYS = [NOSE_X - d for d in (0.006, 0.014, 0.026, 0.045)] + [COWL[0] + 0.03, COWL[0] + 0.004, COWL[0] - 0.04] + [SCREEN_TOP[0] + 0.14 - 0.02 * k for k in range(18)] + [-1.83 - 0.03 * k for k in range(9)] + [REAR_X + d for d in (0.25, 0.12, 0.07, 0.04, 0.02, 0.008)]
tub = K.loft("body_shell", [section(x) for x in stations(NOSE_X, REAR_X, KEYS)], PAINT, closed_sections=True, caps=True, smooth=38.0)
boolean(tub, K.loft("hollow", [section(x, 0.03, 0.66) for x in stations(COWL[0] - 0.035, REAR_X + 0.035, KEYS)], PAINT_IN, closed_sections=True, caps=True))   # the cabin and load space; the engine bay stays solid
for ai, x in enumerate(AXLE_X):       # wheel arches [side]: the opening in the shell is a little larger than the flare that trims it
    boolean(tub, K.prism("arch", [(x + ARCH_R[ai] + 0.02, 0.3)] + arc(x, HUB_Z, ARCH_R[ai] + 0.02, 0, 180, 6) + [(x - ARCH_R[ai] - 0.02, 0.3)], -1.2, 1.2, PAINT, axis="y"))
sx = lambda z: COWL[0] + (SCREEN_TOP[0] - COWL[0]) * (z - COWL[1]) / (SCREEN_TOP[1] - COWL[1])
rx = lambda z: REAR_X + rear_lean(z)
SIDE_WINDOWS = [(-1.98, -2.87, 1.47, 1.90), (-2.97, -3.82, 1.47, 1.90)]                                # [side] the two sliding windows
DOOR_GLASS = [(-1.73, 1.36), (-0.86, 1.36), (-1.08, 1.84), (-1.73, 1.84)]                              # [side] one pane, its front edge along the pillar
REAR_WINDOWS = ((0.20, 0.64), (-0.62, 0.10))                                                           # [rear] narrow left door, wide right door
boolean(tub, K.prism("screen_cut", [(sx(1.42) + 0.15, 1.42), (sx(1.42) - 0.15, 1.42), (sx(1.87) - 0.15, 1.87), (sx(1.87) + 0.15, 1.87)], -0.645, 0.645, PAINT, axis="y", bev=0.07))
for x0, x1, z0, z1 in SIDE_WINDOWS:
    boolean(tub, K.box("cut", (x1, x0), (-1.2, 1.2), (z0, z1), PAINT, 0.07))
boolean(tub, K.prism("door_cut", DOOR_GLASS, -1.2, 1.2, PAINT, axis="y", bev=0.06))
for y0, y1 in REAR_WINDOWS:
    boolean(tub, K.box("rear_cut", (REAR_X - 0.2, REAR_X + 0.25), (y0, y1), (1.42, 1.90), PAINT, 0.06))
assert len(tub.data.polygons) > 3000, "shell lost its openings"


def take(name, make_cutter):
    """Cut a hinged part out of the shell: the part is what the cutter contains, the shell keeps the rest."""
    part = tub.copy()
    part.data = tub.data.copy()
    part.name = part.data.name = name
    bpy.context.scene.collection.objects.link(part)
    boolean(part, make_cutter(), "INTERSECT")
    boolean(tub, make_cutter())
    assert len(part.data.polygons) > 20, name + " came out empty"
    return part


# doors [side]: front edge along the pillar; bonnet [top]: the raised centre panel back to the scuttle;
# barn doors [rear]: the split is left of centre
DOOR_OUTLINE = [(DOOR_X[0], SILL_Z + 0.035), (DOOR_X[0], BELT_Z + 0.01), (sx(1.40) - 0.20, 1.40), (sx(1.90) - 0.20, 1.90), (DOOR_X[1], 1.90), (DOOR_X[1], SILL_Z + 0.035)]
HOOD_X = (COWL[0] + 0.075, NOSE_X + 0.05)
HOOD_LINE = [(HOOD_X[0], 1.315), (0.62, 1.165), (HOOD_X[1], 1.125), (HOOD_X[1], 1.60), (HOOD_X[0], 1.60)]
REAR_DOORS = {"L": (0.150, 0.680), "R": (-0.680, 0.150)}
doors = {}
for s, sn in ((1, "L"), (-1, "R")):
    doors[sn] = take(f"door_{sn}_skin", lambda: K.prism("c", DOOR_OUTLINE, s * 0.55, s * 1.05, PAINT, axis="y"))
    doors["rear_" + sn] = take(f"rear_door_{sn}_skin", lambda: K.box("c", (REAR_X - 0.12, REAR_X + 0.14), REAR_DOORS[sn], (0.80, 1.935), PAINT))
hood = take("hood_skin", lambda: K.prism("c", HOOD_LINE, -0.572, 0.572, PAINT, axis="y"))
boolean(hood, K.loft("under", [section(x, 0.03, 0.90) for x in stations(NOSE_X - 0.03, COWL[0] - 0.02, KEYS)], PAINT_IN, closed_sections=True, caps=True))      # a pressed panel, not a slab
boolean(tub, K.loft("bay", [section(x, 0.035, 0.62) for x in stations(NOSE_X - 0.05, COWL[0] + 0.10, KEYS)], PAINT_IN, closed_sections=True, caps=True))        # the engine bay under it
add(tub, "body")
rig.bone("hood", (HOOD_X[0], 0, 1.325), "body", axis=(0, 1, 0), limits=dict(open_deg=(-55, 0)), note="bonnet: hinged at the scuttle, the front lifts")
add(hood, "hood")
for s, sn in ((1, "L"), (-1, "R")):
    rig.bone(f"door_{sn}", (DOOR_X[0], s * BODY_HALF_W, 1.0), "body", axis=(0, 0, 1), limits=dict(open_deg=(-68, 0) if s > 0 else (0, 68)), note="front door: hinged at its front edge")
    add(doors[sn], f"door_{sn}")
    rig.bone(f"rear_door_{sn}", (REAR_X + 0.02, REAR_DOORS[sn][1] if s > 0 else REAR_DOORS[sn][0], 1.30), "body", axis=(0, 0, 1), limits=dict(open_deg=(-100, 0) if s > 0 else (0, 100)), note="barn door: hinged at its outer edge")
    add(doors["rear_" + sn], f"rear_door_{sn}")
add(K.join("bonnet_trim", [K.box("vent", (COWL[0] + 0.01, COWL[0] + 0.06), (-0.52, 0.52), (COWL[1] - 0.012, COWL[1] + 0.003), PLASTIC, 0.003)] +
           [K.box("catch", (NOSE_X - 0.012, NOSE_X + 0.008), (y - 0.03, y + 0.03), (1.105, 1.135), DARK, 0.004) for y in (-0.40, 0.40)]), pb(tub))
lean = lambda z: GREEN(z)
glass = [K.prism("ws", [(sx(1.40) - 0.012, 1.40), (sx(1.40) - 0.018, 1.40), (sx(1.89) - 0.018, 1.89), (sx(1.89) - 0.012, 1.89)], -0.665, 0.665, GLASS, axis="y")]
for s in (1, -1):
    dg = K.prism("dg", [(x + (0.025 if x > -1.5 else -0.025), z + (0.025 if z > 1.6 else -0.025)) for x, z in DOOR_GLASS], s * (lean(1.6) - 0.018), s * (lean(1.6) - 0.012), GLASS, axis="y")
    K.transform(dg, K.rot_about((0, s * (lean(1.6) - 0.015), 1.6), (1, 0, 0), s * math.atan2(lean(1.36) - lean(1.84), 0.48)))
    add(dg, f"door_{'L' if s > 0 else 'R'}", sub=True)
    dg.name = f"door_glass_{'L' if s > 0 else 'R'}"
    for x0, x1, z0, z1 in SIDE_WINDOWS:
        glass.append(K.prism("g", [(s * (lean(z0 - 0.025) - 0.012), z0 - 0.025), (s * (lean(z0 - 0.025) - 0.018), z0 - 0.025), (s * (lean(z1 + 0.025) - 0.018), z1 + 0.025), (s * (lean(z1 + 0.025) - 0.012), z1 + 0.025)], x1 - 0.025, x0 + 0.025, GLASS, axis="x"))
        glass.append(K.box("slider_bar", ((x0 + x1) / 2 - 0.012, (x0 + x1) / 2 + 0.012), (s * (lean(1.68) - 0.03), s * (lean(1.68) - 0.004)), (z0 - 0.01, z1 + 0.01), DARK))
for sn, (y0, y1) in zip("LR", REAR_WINDOWS):
    rw = K.prism(f"rear_door_glass_{sn}", [(rx(1.40) + 0.012, 1.40), (rx(1.40) + 0.018, 1.40), (rx(1.92) + 0.018, 1.92), (rx(1.92) + 0.012, 1.92)], y0 - 0.02, y1 + 0.02, GLASS, axis="y")
    add(rw, f"rear_door_{sn}", sub=True)
add(K.join("body_glass", glass), pb(tub), sub=True)
# window rubbers: a dark bead round every opening
def round_loop(pts, r, n=5):
    """A closed 2D polygon with every corner replaced by an n-step curve of radius about r."""
    out = []
    for k, p in enumerate(pts):
        a, b = Vector(pts[k - 1]), Vector(pts[(k + 1) % len(pts)])
        p = Vector(p)
        p0, p1 = p + (a - p).normalized() * r, p + (b - p).normalized() * r
        out += [tuple(p0 * (1 - t) ** 2 + p * 2 * t * (1 - t) + p1 * t * t) for t in (i / n for i in range(n + 1))]
    return out


seals = [K.tube("seal", [(sx(z) + 0.004, y, z) for y, z in round_loop([(-0.645, 1.42), (0.645, 1.42), (0.645, 1.87), (-0.645, 1.87)], 0.09)], 0.011, RUBBER, 6, closed=True)]
for s in (1, -1):
    add(K.tube(f"door_seal_{'L' if s > 0 else 'R'}", [(x, s * (lean(z) + 0.002), z) for x, z in round_loop(DOOR_GLASS, 0.08)], 0.010, RUBBER, 6, closed=True), f"door_{'L' if s > 0 else 'R'}")
    seals += [K.tube("seal", [(x, s * (lean(z) + 0.002), z) for x, z in round_loop([(x0, z0), (x1, z0), (x1, z1), (x0, z1)], 0.09)], 0.010, RUBBER, 6, closed=True) for x0, x1, z0, z1 in SIDE_WINDOWS]
for sn, (y0, y1) in zip("LR", REAR_WINDOWS):
    add(K.tube(f"rear_door_seal_{sn}", [(rx(z) - 0.002, y, z) for y, z in round_loop([(y0, 1.42), (y1, 1.42), (y1, 1.90), (y0, 1.90)], 0.08)], 0.010, RUBBER, 6, closed=True), f"rear_door_{sn}")
add(K.join("window_seals", seals), pb(tub))
add(K.join("roof_gutter", [K.tube("g", [(x, s * (GREEN(ROOF_Z - 0.02) + 0.012), ROOF_Z - 0.03 + 0.02 * _ss((SCREEN_TOP[0] - x) / 0.25) - 0.02) for x in (SCREEN_TOP[0] + 0.10, SCREEN_TOP[0] - 0.05, -1.6, -2.6, -3.6, REAR_X + 0.10)], 0.013, PAINT, 8) for s in (1, -1)]), pb(tub))


# arch flares, sills, bumpers [side]/[front]
for ai, x in enumerate(AXLE_X):
    for s, sn in ((1, "L"), (-1, "R")):
        add(K.prism(f"flare_{'FR'[ai]}{sn}", arc(x, HUB_Z, ARCH_R[ai] + 0.085, 4, 176, 4) + arc(x, HUB_Z, ARCH_R[ai], 4, 176, 4)[::-1], s * (BODY_HALF_W - 0.04), s * FLARE_HALF_W, PLASTIC, axis="y", bev=0.012), pb(tub))
        add(K.box(f"mudflap_{'FR'[ai]}{sn}", (x - ARCH_R[ai] - 0.035, x - ARCH_R[ai] - 0.02), (s * 0.66, s * 0.90), (0.22, HUB_Z + 0.12), RUBBER, 0.003), pb(tub))
        add(K.box(f"mudflap_hanger_{'FR'[ai]}{sn}", (x - ARCH_R[ai] - 0.06, x - ARCH_R[ai] - 0.015), (s * 0.66, s * 0.90), (HUB_Z + 0.10, SILL_Z + 0.16 if ai == 0 else 0.76), FRAME_BLACK, 0.003), pb(tub))
bumper = K.join("front_bumper", [K.box("beam", (0.62, BUMPER_X), (-0.92, 0.92), (0.55, 0.85), PLASTIC, 0.045), K.box("mountL", (0.55, 0.66), (RAIL_Y - 0.04, RAIL_Y + 0.04), (0.44, 0.70), FRAME_BLACK, 0.005),
                                 K.box("mountR", (0.55, 0.66), (-RAIL_Y - 0.04, -RAIL_Y + 0.04), (0.44, 0.70), FRAME_BLACK, 0.005), K.box("apron", (0.56, 0.64), (-0.84, 0.84), (0.84, 0.90), PAINT, 0.01)])
boolean(bumper, K.box("intake", (BUMPER_X - 0.03, BUMPER_X + 0.05), (-0.47, 0.47), (0.67, 0.81), PLASTIC, 0.01))
for s in (1, -1):
    boolean(bumper, K.cyl("fog_pocket", (BUMPER_X + 0.05, s * 0.75, 0.73), (BUMPER_X - 0.08, s * 0.75, 0.73), 0.064, PLASTIC, 20))
add(bumper, "frame")
add(K.join("bumper_grille", [K.box("slat", (BUMPER_X - 0.03, BUMPER_X - 0.02), (-0.47, 0.47), (0.69 + 0.03 * k, 0.70 + 0.03 * k), DARK) for k in range(4)] + [K.box("back", (BUMPER_X - 0.035, BUMPER_X - 0.03), (-0.475, 0.475), (0.665, 0.815), DARK)]), pb(bumper))
add(K.join("tow_hook", [K.box("plate", (0.60, 0.72), (0.34, 0.43), (0.47, 0.60), FRAME_BLACK, 0.005), K.tube("hook", [(0.70, 0.385, 0.52), (0.80, 0.385, 0.50), (0.83, 0.385, 0.45), (0.78, 0.385, 0.42)], 0.014, STEEL, 8)]), pb(bumper))
rear_bumper = K.join("rear_bumper", [K.box("step", (-3.86, -4.26), (-0.89, 0.89), (0.55, 0.72), PLASTIC, 0.02), K.box("mountL", (-3.90, -4.10), (RAIL_Y - 0.04, RAIL_Y + 0.04), (0.50, 0.60), FRAME_BLACK, 0.005),
                                     K.box("mountR", (-3.90, -4.10), (-RAIL_Y - 0.04, -RAIL_Y + 0.04), (0.50, 0.60), FRAME_BLACK, 0.005), K.box("plate", (-4.265, -4.255), (-0.26, 0.26), (0.58, 0.70), DARK)])
add(rear_bumper, "frame")
add(K.join("sills", [K.box("sill", (-0.52, -2.44), (s * (BODY_HALF_W - 0.04), s * (BODY_HALF_W + 0.01)), (SILL_Z - 0.03, SILL_Z + 0.04), PLASTIC, 0.008) for s in (1, -1)]), pb(tub))

# face [front]: grille between two rectangular lamps, round fog lamps in the bumper, indicators beside the intake
grille = [K.box("frame", (NOSE_X - 0.01, NOSE_X + 0.02), (-0.50, 0.50), (0.925, 1.185), PLASTIC, 0.012)] + [K.box("bar", (NOSE_X + 0.015, NOSE_X + 0.03), (-0.47, 0.47), (0.95 + 0.028 * k, 0.962 + 0.028 * k), DARK, 0.002) for k in range(8)]
add(K.join("grille", grille), pb(tub))
for s, sn in ((1, "L"), (-1, "R")):
    add(K.box(f"headlamp_housing_{sn}", (NOSE_X - 0.02, NOSE_X + 0.012), (s * 0.52, s * 0.815), (0.94, 1.17), DARK, 0.01), pb(tub))
    add(K.box(f"headlamp_reflector_{sn}", (NOSE_X + 0.006, NOSE_X + 0.014), (s * 0.535, s * 0.805), (0.955, 1.155), REFLECTOR), pb(tub), sub=True)
    box_lamp(f"low_{sn}", (NOSE_X + 0.016, NOSE_X + 0.034), (s * 0.54, s * 0.70), (0.96, 1.15), GLASS_LAMP, pb(tub), (1, 0, 0))
    box_lamp(f"turn_F{sn}", (NOSE_X + 0.016, NOSE_X + 0.034), (s * 0.712, s * 0.80), (0.96, 1.15), GLASS_AMBER, pb(tub), (1, 0, 0))
    round_lamp(f"fog_{sn}", (BUMPER_X + 0.008, s * 0.75, 0.73), (1, 0, 0), 0.115, pb(bumper))
    box_lamp(f"park_{sn}", (BUMPER_X - 0.005, BUMPER_X + 0.012), (s * 0.50, s * 0.60), (0.74, 0.80), GLASS_LAMP, pb(bumper), (1, 0, 0))
    # rear: tall lamp clusters on the corners, a second pair in the bumper [rear]
    box_lamp(f"stop_{sn}", (REAR_X - 0.012, REAR_X + 0.030), (s * 0.69, s * 0.775), (1.00, 1.17), GLASS_RED, pb(tub), (-1, 0, 0))
    box_lamp(f"turn_R{sn}", (REAR_X - 0.018, REAR_X + 0.020), (s * 0.69, s * 0.775), (0.87, 0.99), GLASS_AMBER, pb(tub), (-1, 0, 0))
    box_lamp(f"reverse_{sn}", (-4.275, -4.255), (s * 0.50, s * 0.72), (0.61, 0.70), GLASS_RED if s > 0 else GLASS_LAMP, pb(rear_bumper), (-1, 0, 0))
    # door furniture and mirrors [side]: the mirror's foot is on the door skin
    foot = Vector((-0.98, s * (BELT_HALF_W + 0.075), 1.30))
    head = Vector((-0.96, s * 0.985, 1.46))
    add(K.join(f"mirror_{sn}", [K.box("foot", (foot.x - 0.05, foot.x + 0.05), (s * (BODY_HALF_W - 0.01), s * (BODY_HALF_W + 0.03)), (1.24, 1.31), PLASTIC, 0.006),
                                K.tube("arm", [(foot.x, s * (BODY_HALF_W + 0.02), 1.29), tuple(head - Vector((0, s * 0.05, 0.08)))], 0.012, PLASTIC, 8),
                                K.box("shell", (head.x - 0.035, head.x + 0.035), (head.y - 0.075, head.y + 0.075), (head.z - 0.10, head.z + 0.10), PLASTIC, 0.02),
                                K.box("glass", (head.x - 0.040, head.x - 0.034), (head.y - 0.062, head.y + 0.062), (head.z - 0.086, head.z + 0.086), MIRROR)]), f"door_{sn}")
    bits = [K.box("handle", (-1.60, -1.48), (s * BODY_HALF_W, s * (BODY_HALF_W + 0.025)), (1.14, 1.17), PLASTIC, 0.006)]
    bits += [K.box("seam", (xx - 0.004, xx + 0.004), (s * (BODY_HALF_W - 0.002), s * (BODY_HALF_W + 0.004)), (SILL_Z + 0.03, BELT_Z - 0.01), DARK) for xx in DOOR_X]
    bits += [K.box("seam_h", (DOOR_X[1], DOOR_X[0]), (s * (BODY_HALF_W - 0.002), s * (BODY_HALF_W + 0.004)), (SILL_Z + 0.03, SILL_Z + 0.038), DARK)]
    bits += [K.box("crease", (DOOR_X[1] + 0.006, DOOR_X[0] - 0.006), (s * (BODY_HALF_W - 0.002), s * (BODY_HALF_W + 0.006)), (1.195, 1.205), PAINT, 0.002)]
    add(K.join(f"door_furniture_{sn}", bits), f"door_{sn}")
    bits = [K.box("crease", (x0, x1), (s * (BODY_HALF_W - 0.002), s * (BODY_HALF_W + 0.006)), (1.195, 1.205), PAINT, 0.002) for x0, x1 in ((0.60, DOOR_X[0] + 0.006), (DOOR_X[1] - 0.006, REAR_X + 0.09))]   # the body-side crease line
    bits += [K.box("filler", (-3.35, -3.19), (s * (BODY_HALF_W - 0.002), s * (BODY_HALF_W + 0.006)), (0.90, 1.05), PAINT, 0.01)] if s > 0 else []
    bits += [K.box("vent", (-3.62, -3.38), (s * (BODY_HALF_W - 0.002), s * (BODY_HALF_W + 0.008)), (1.11, 1.18), PLASTIC, 0.004)]
    add(K.join(f"side_trim_{sn}", bits), pb(tub))
add(K.join("wipers", [K.tube("w", [(sx(1.37) + 0.03, y, 1.37), (sx(1.40) + 0.02, y - 0.30, 1.43)], 0.006, DARK, 6) for y in (0.45, -0.10)] +
           [K.cyl("pivot", (sx(1.37) - 0.01, y, 1.355), (sx(1.37) + 0.035, y, 1.375), 0.012, DARK, 8) for y in (0.45, -0.10)]), pb(tub))
add(K.join("antenna", [K.cyl("base", (-0.50, 0.70, 1.29), (-0.50, 0.70, 1.345), 0.012, DARK, 8), K.cyl("mast", (-0.50, 0.70, 1.34), (-0.50, 0.70, 2.15), 0.003, STEEL, 6)]), pb(tub))

def lettering(name, text, centre, size, spread, facing, mat, depth=0.006, up=(0, 0, 1)):
    """Raised capitals. facing = +1 reads from the front of the vehicle, -1 from behind; `up` tilts the line (bonnet lip)."""
    out = []
    u = Vector(up).normalized()
    n = Vector((facing, 0, 0))
    n = (n - u * n.dot(u)).normalized()
    r = u.cross(n) * 1.0
    for k, ch in enumerate(text):
        off = -spread / 2 + spread * k / (len(text) - 1)
        cu = bpy.data.curves.new("txt", "FONT")
        cu.body, cu.size, cu.extrude, cu.offset, cu.align_x, cu.align_y = ch, size, depth, 0.002, "CENTER", "CENTER"
        to = bpy.data.objects.new("txt", cu)
        bpy.context.scene.collection.objects.link(to)
        c = Vector(centre) + r * off
        to.matrix_world = Matrix(((r.x, u.x, n.x, c.x), (r.y, u.y, n.y, c.y), (r.z, u.z, n.z, c.z), (0, 0, 0, 1)))
        bpy.context.view_layer.update()
        me = bpy.data.meshes.new_from_object(to.evaluated_get(bpy.context.evaluated_depsgraph_get()))
        me.transform(to.matrix_world)
        lo_ = bpy.data.objects.new("letter", me)
        bpy.context.scene.collection.objects.link(lo_)
        me.materials.append(mat)
        bpy.data.objects.remove(to, do_unlink=True)
        out.append(lo_)
    return K.join(name, out)


# the maker's name: spaced capitals on the grille's top bar, a plate on the rear door, the steering-wheel boss
add(K.box("brand_bar", (NOSE_X + 0.012, NOSE_X + 0.034), (-0.30, 0.30), (1.035, 1.095), PLASTIC, 0.006), pb(tub))
add(lettering("brand_letters", BRAND, (NOSE_X + 0.036, 0.0, 1.065), 0.052, 0.40, 1, STEEL, 0.004), pb(tub))
add(lettering("brand_letters_rear", BRAND, (REAR_X + 0.013, 0.42, 1.165), 0.05, 0.24, -1, DARK, 0.004), "rear_door_L")
for s in (1, -1):      # and on the front wings, where the model name sits [side]
    lt = lettering(f"brand_letters_side_{'L' if s > 0 else 'R'}", BRAND, (0, 0, 0), 0.042, 0.19, 1, STEEL, 0.003)
    K.transform(lt, Matrix.Translation((-0.24, s * (BODY_HALF_W + 0.001), 1.105)) @ Matrix.Rotation(math.radians(90 * s), 4, "Z"))
    add(lt, pb(tub))

# barn doors [rear]: split left of centre, the spare on the wide right-hand door
add(K.join("rear_door_furniture_R", [K.prism("split", [(REAR_X - 0.004, 0.81), (REAR_X + 0.006, 0.81), (REAR_X + 0.080, 1.93), (REAR_X + 0.070, 1.93)], 0.140, 0.148, DARK, axis="y"), K.box("handle", (REAR_X + 0.035 - 0.04, REAR_X + 0.040), (-0.02, 0.10), (1.33, 1.37), PLASTIC, 0.006)]), "rear_door_R")
add(K.box("rear_door_plate", (REAR_X + 0.014, REAR_X + 0.030), (0.26, 0.58), (1.13, 1.20), STEEL, 0.004), "rear_door_L")          # name plate, lettered above
rear_bits = [K.box("sill", (REAR_X - 0.03, REAR_X + 0.02), (-0.78, 0.78), (0.74, 0.79), PLASTIC, 0.008)]
rear_bits += [K.cyl("hinge", (REAR_X + 0.075 * (z - 0.745) / 1.2 - 0.012, s * 0.70, z - 0.04), (REAR_X + 0.075 * (z - 0.745) / 1.2 - 0.012, s * 0.70, z + 0.04), 0.014, DARK, 8) for s in (1, -1) for z in (0.95, 1.30, 1.75)]
rear_bits += [K.box("hinge_leaf", (REAR_X + 0.075 * (z - 0.745) / 1.2 - 0.014, REAR_X + 0.075 * (z - 0.745) / 1.2 + 0.012), (s * 0.70 - 0.03, s * 0.70 + 0.03), (z - 0.04, z + 0.04), DARK, 0.003) for s in (1, -1) for z in (0.95, 1.30, 1.75)]
add(K.join("rear_door_furniture", rear_bits), pb(tub))
carrier = K.join("spare_carrier", [K.box("bracket", (REAR_X - 0.10, REAR_X + 0.04), (SPARE_C[1] - 0.10, SPARE_C[1] + 0.10), (SPARE_C[2] - 0.10, SPARE_C[2] + 0.10), FRAME_BLACK, 0.01),
                                   K.cyl("stud", (REAR_X - 0.08, SPARE_C[1], SPARE_C[2]), (SPARE_C[0] - 0.02, SPARE_C[1], SPARE_C[2]), 0.03, STEEL, 10)])
add(carrier, "rear_door_R")
srim, stire = scaled_wheel("spare_tire")
spare = K.join("spare", [srim, stire])
K.transform(spare, Matrix.Diagonal((1, 1.18, 1, 1)))
K.transform(spare, Matrix.Translation(SPARE_C) @ Matrix.Rotation(math.radians(90), 4, "Z"))        # outboard face to the rear
add(spare, pb(carrier))

# ----------------------------------------------------------------------------------------------- interior (first person)
FLOOR_Z = 0.69
floor = K.join("cab_floor", [K.box("floor", (-0.62, REAR_X + 0.06), (-BODY_HALF_W + 0.03, BODY_HALF_W - 0.03), (FLOOR_Z - 0.03, FLOOR_Z), INTERIOR, 0.004),
                             K.box("tunnel", (-0.62, -1.70), (-0.14, 0.14), (FLOOR_Z, FLOOR_Z + 0.16), INTERIOR, 0.03),
                             K.box("firewall", (-0.62, -0.59), (-BODY_HALF_W + 0.03, BODY_HALF_W - 0.03), (FLOOR_Z, BELT_Z + 0.05), INTERIOR, 0.004)] +
               [K.box("arch_box", (AXLE_X[1] + 0.56, AXLE_X[1] - 0.56), (s * 0.60, s * (BODY_HALF_W - 0.03)), (FLOOR_Z, HUB_Z + 0.56), INTERIOR, 0.02) for s in (1, -1)])
add(floor, "body")
seats = []
for y in (0.42, -0.42):
    seats += [K.box("cushion", (-1.02, -1.50), (y - 0.24, y + 0.24), (0.98, 1.08), SEAT, 0.04), K.box("back", (-1.46, -1.58), (y - 0.24, y + 0.24), (1.05, 1.62), SEAT, 0.04),
              K.box("head", (-1.50, -1.58), (y - 0.12, y + 0.12), (1.64, 1.80), SEAT, 0.03), K.box("base", (-1.06, -1.48), (y - 0.20, y + 0.20), (FLOOR_Z, 0.99), DARK, 0.01),
              K.box("post", (-1.53, -1.55), (y - 0.03, y + 0.03), (1.60, 1.66), DARK)]
for s in (1, -1):                         # troop benches along the sides, facing in
    seats += [K.box("bench", (-2.05, -3.95), (s * 0.44, s * 0.80), (1.00, 1.08), SEAT, 0.03), K.box("bench_back", (-2.05, -3.95), (s * 0.74, s * 0.82), (1.06, 1.42), SEAT, 0.03),
              K.box("bench_frame", (-2.10, -3.90), (s * 0.48, s * 0.78), (FLOOR_Z, 1.005), DARK, 0.01)]
add(K.join("seats", seats), pb(floor))
dash = K.join("dashboard", [K.prism("d", [(-0.60, 1.02), (-0.60, 1.36), (-0.80, 1.36), (-0.93, 1.28), (-0.90, 1.08), (-0.78, 1.00)], -BODY_HALF_W + 0.04, BODY_HALF_W - 0.04, DASH, axis="y", bev=0.012),
                            K.box("binnacle", (-0.80, -0.96), (0.22, 0.62), (1.27, 1.40), DASH, 0.025), K.box("centre", (-0.80, -0.95), (-0.14, 0.14), (0.86, 1.08), DASH, 0.02)])
add(dash, pb(floor))
TEXDIR = os.path.join(OUT, "textures")
os.makedirs(TEXDIR, exist_ok=True)
F_N, F_U = Vector((-1, 0, 0.18)).normalized(), Vector((0.18, 0, 1)).normalized()
F_R = F_U.cross(F_N).normalized()
faces = []
for bone, y, rad, label, lo, hi, step, minor, red, unit, sweep in (("needle_speed", 0.50, 0.050, "", 0, 180, 20, 2, None, "km/h", 270.0), ("needle_tacho", 0.35, 0.050, "x1000", 0, 6, 1, 5, 4.4, "r/min", 270.0),
                                                                    ("needle_fuel", 0.585, 0.024, "F", 0, 1, 0.5, 2, None, "", 180.0), ("needle_coolant", 0.265, 0.024, "H", 40, 120, 40, 4, 105, "", 180.0)):
    pc = Vector((-0.962, y, 1.335))
    path = K.dial_texture(os.path.join(TEXDIR, f"dial_{bone[7:]}.png"), label, lo, hi, step, minor, red, unit, size=256, numbers=rad > 0.03, sweep=sweep)
    faces.append(K.image_disc(f"dial_{bone[7:]}", tuple(pc + F_N * 0.002), F_R, F_U, rad, path, glow=0.3))
    a0 = math.radians(90.0 + sweep / 2.0)
    d_ = F_R * math.cos(a0) + F_U * math.sin(a0)
    w_ = F_N.cross(d_).normalized()
    p0 = pc + F_N * 0.006
    vs = [p0 - d_ * (rad * 0.18) + w_ * 0.0025, p0 - d_ * (rad * 0.18) - w_ * 0.0025, p0 + d_ * rad * 0.84 - w_ * 0.001, p0 + d_ * rad * 0.84 + w_ * 0.001]
    vs += [q + F_N * 0.002 for q in vs]
    rig.bone(bone, tuple(p0), "body", axis=tuple(F_N), limits=dict(sweep_deg=(-sweep, 0)), note=f"gauge needle: 0 = minimum ({lo:g}), -{sweep:g} deg = maximum ({hi:g})")
    add(K.join(bone + "_pointer", [K.mesh_obj(bone, [tuple(q) for q in vs], [(0, 1, 2, 3), (7, 6, 5, 4), (0, 4, 5, 1), (1, 5, 6, 2), (2, 6, 7, 3), (3, 7, 4, 0)], NEEDLE),
                                   K.cyl("cap", tuple(pc + F_N * 0.002), tuple(pc + F_N * 0.010), rad * 0.14, DARK, 10)]), bone)
add(K.join("instrument_faces", faces), pb(dash), sub=True)
SW_C, SW_TILT = Vector((-1.06, 0.42, 1.32)), math.radians(62)        # a car's wheel: close to upright
ax = Vector((-math.sin(SW_TILT), 0, math.cos(SW_TILT)))
add(K.cyl("steering_column", tuple(SW_C - ax * 0.02), (-0.72, 0.42, 1.12), 0.022, DASH, 10), pb(dash))
rig.bone("steering_wheel", tuple(SW_C), "body", axis=tuple(ax), limits=dict(turns=3.6), note="steering wheel: rotate about `axis`")
u = ax.cross(Vector((0, 1, 0))).normalized()
rim_pts = [tuple(SW_C + (u * math.cos(2 * math.pi * k / 32) + Vector((0, 1, 0)) * math.sin(2 * math.pi * k / 32)) * 0.19) for k in range(32)]
add(K.join("steering_wheel_rim", [K.tube("rim", rim_pts, 0.015, DASH, 10, closed=True), K.cyl("hub", tuple(SW_C - ax * 0.04), tuple(SW_C + ax * 0.01), 0.07, DASH, 16), lettering("boss", BRAND, tuple(SW_C + ax * 0.014), 0.022, 0.075, -1, STEEL, 0.002, up=tuple(-u))] +
           [K.tube("spoke", [tuple(SW_C - ax * 0.015), tuple(SW_C + (u * math.cos(a) + Vector((0, 1, 0)) * math.sin(a)) * 0.19)], 0.012, DASH, 6) for a in (math.radians(0), math.radians(180), math.radians(270))]), "steering_wheel")
for name, pos, top, knob in (("gear_lever", (-1.05, 0.02, FLOOR_Z + 0.16), (-1.10, 0.03, 1.18), 0.026), ("transfer_lever", (-1.22, -0.06, FLOOR_Z + 0.16), (-1.24, -0.07, 1.05), 0.02)):
    rig.bone(name, pos, "body", axis=(0, 1, 0), limits=dict(fore_deg=(-10, 10), side_deg=(-8, 8)), note=name.replace("_", " ") + " on the tunnel")
    add(K.join(name + "_stick", [K.lathe("boot", [(-0.01, 0.045), (0.03, 0.03), (0.06, 0.018)], RUBBER, origin=pos, axis=(0, 0, 1), seg=12, close_ends=False), K.tube("stick", [pos, top], 0.008, STEEL, 8),
                                 K.lathe("knob", [(-0.02, 0.0), (-0.015, knob * 0.8), (0.0, knob), (0.015, knob * 0.8), (0.02, 0.0)], DASH, origin=top, axis=(0, 0, 1), seg=12)]), name)
rig.bone("handbrake", (-1.42, 0.0, FLOOR_Z + 0.16), "body", axis=(0, 1, 0), limits=dict(pull_deg=(0, 30)), note="handbrake lever between the seats")
add(K.join("handbrake_lever", [K.tube("h", [(-1.42, 0.0, FLOOR_Z + 0.15), (-1.20, 0.0, FLOOR_Z + 0.22)], 0.012, DASH, 8), K.cyl("button", (-1.20, 0.0, FLOOR_Z + 0.22), (-1.18, 0.0, FLOOR_Z + 0.226), 0.008, STEEL, 8)]), "handbrake")
for name, y in (("pedal_clutch", 0.60), ("pedal_brake", 0.42), ("pedal_throttle", 0.26)):
    rig.bone(name, (-0.605, y, 1.05), "body", axis=(0, 1, 0), limits=dict(press_deg=(0, 20)), note="pedal: hinged at the top")
    add(K.join(name + "_arm", [K.box("arm", (-0.63, -0.60), (y - 0.008, y + 0.008), (0.84, 1.05), DARK), K.box("pad", (-0.67, -0.625), (y - 0.035, y + 0.035), (0.79, 0.86), DARK, 0.004)]), name)

# =============================================================================================== IMPERFECTION
if os.environ.get("ROUGH", "1") != "0":
    for k, name in enumerate(("body_shell", "front_bumper", "rear_bumper")):
        K.roughen(bpy.data.objects[name], seed=k + 11, wave=0.0012, dents=2, dent_depth=0.006)

# =============================================================================================== RIG, DATA, SAVE
arm = rig.build()
meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
lo, hi = Vector((1e9,) * 3), Vector((-1e9,) * 3)
for o in meshes:
    for c in o.bound_box:
        p = o.matrix_world @ Vector(c)
        lo, hi = Vector(map(min, lo, p)), Vector(map(max, hi, p))
tris = sum(len(p.vertices) - 2 for o in meshes for p in o.data.polygons)
tyre = dict(size="7.50 R16 (shared tyre mesh, scaled)", free_radius_m=R_FREE, static_radius_m=R_STATIC, section_width_m=TYRE_W, ring_bones=W.SECTORS)
summary = dict(subject="Land Cruiser 78 Troop Carrier", length_m=round(hi.x - lo.x, 3), width_over_mirrors_m=round(hi.y - lo.y, 3), height_m=round(hi.z - lo.z, 3), front_x=round(hi.x, 3), rear_x=round(lo.x, 3),
               wheelbase_m=WHEELBASE, track_m=list(TRACK), tyre=tyre, objects=len(meshes), bones=len(rig.order), triangles=tris)
print(json.dumps(summary, indent=1))
json.dump(dict(frame="+X forward, +Y left, +Z up, metres; origin on the ground under the front axle centre; every bone's rest axes equal the vehicle axes",
               unity="exported FBX is rotated so vehicle +X -> Unity +Z, +Y -> -X, +Z -> +Y",
               wheels={k: dict(bone=v["bone"], centre=v["centre"], side=v["side"], axle=v["axle"], knuckle=v["knuckle"], ring_prefix=v["prefix"], ring_bones=W.SECTORS) for k, v in WHEELS.items()},
               tyre=tyre, bones=rig.hierarchy()), open(os.path.join(OUT, "rig_hierarchy.json"), "w"), indent=1)
json.dump(summary, open(os.path.join(OUT, "build_summary.json"), "w"), indent=1)
json.dump(dict(frame="+X forward, +Y left, +Z up, metres", note="lens_<id> is the glass, bulb_<id> the filament", lamps=LAMPS), open(os.path.join(OUT, "lamps.json"), "w"), indent=1)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "lc78.blend"))
print("saved", os.path.join(OUT, "lc78.blend"))
