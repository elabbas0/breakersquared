"""BANZ scout: a compact early-90s four-door wagon on a ladder frame, rebuilt from a dimensioned four-view sheet.

Reference    : a 1992 compact four-door SUV four-view (drawingdatabase.com), printed dimensions: length 4470, wheelbase
               2625, overhangs 735 / 1110, width 1690, height 1745, track 1430 / 1425, ground clearance 200. Scaled
               131.4 px/m (side, top) and 136.4 px/m (front, rear) from those figures. Kept outside the repository
               (reference_banz.example.json says where); no badges, lettering or maker's shapes from it are modelled:
               the vehicle wears the game's own make.
Chassis      : ladder frame, rigid axles front and rear (the game's suspension model), coil front, leaf rear.
Frame        : +X forward, +Y left, +Z up, metres, origin on the ground under the front axle centre.
Rig          : the same bone names as the earlier BANZ (frame, axle_1/2, knuckle_L/R, wheel_*, ts_*, body, hood, door_L/R,
               rear_door_L/R = the rear side doors, steering_wheel, needle_*, gear_lever, transfer_lever, handbrake,
               pedal_*), plus `tailgate` (hinged at its foot, drops open) and `engine` (on its mounts, for the shake).

Run: blender -b -P ../common/blender_run.py -- build_banz.py [out_dir]     (default ./out, git-ignored)
"""
import json
import math
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "kamaz_43114"))

import bpy
import numpy as np
from mathutils import Matrix, Vector

import kz_common as K
import kz_wheel as W

OUT = os.path.abspath(sys.argv[1] if len(sys.argv) > 1 and not sys.argv[1].startswith("-") else os.path.join(HERE, "out"))
os.makedirs(OUT, exist_ok=True)

# ----------------------------------------------------------------------------------------------- measured constants
# [dim] = printed on the sheet; [side]/[front]/[rear]/[top] = scaled off that view.
WHEELBASE = 2.625                 # [dim]
AXLE_X = (0.0, -WHEELBASE)
TRACK = (1.430, 1.425)            # [dim]
R_FREE, R_STATIC, TYRE_W = 0.372, 0.360, 0.255      # [side] tyre circle 95 px across, hub 0.34-0.36 off the ground; a 31x10.5 R15
HUB_Z = R_STATIC
WS = R_FREE / W.R_FREE
WY = TYRE_W / W.SECTION_W
NOSE_X = 0.665                    # [side] grille and lamp faces
BUMPER_X = 0.735                  # [dim] front overhang
REAR_BUMPER_X = -3.735            # [dim] rear overhang
COWL = (-0.430, 1.215)            # [side] windscreen base
SCREEN_TOP = (-1.020, 1.640)      # [side]
ROOF_Z = 1.705                    # [side] roof skin at the centre (1745 [dim] is over the drip rails and aerial base)
BELT_Z = 1.190                    # [side] window sills
REAR_X = -3.610                   # [side] tailgate face at the waist
BODY_HALF_W = 0.805               # [front]/[top] body sides below the waist
FLARE_HALF_W = 0.845              # [dim] 1690 over the wheel-arch flares
BELT_HALF_W, ROOF_HALF_W = 0.785, 0.630     # [front]/[rear] the cabin leans in hard: 0.785 at the sills, 0.63 at the roof
SILL_Z = 0.530                    # [side] body bottom between the arches
ARCH_R = (0.475, 0.475)           # [side] arch openings (the flares overhang them)
FRONT_DOOR_X = (-0.556, -1.585)   # [side]
REAR_DOOR_X = (-1.605, -2.240)    # [side] its lower rear corner is the arch
BRAND = "BANZ"

rig = K.Rig("banz_rig")
K.reset_scene()
M = K.material
PAINT = M("paint_body", (0.70, 0.68, 0.62), 0.38, dirt=0.9, wear=0.7, coat=0.6, streaks=0.7, mud=1.0, mud_top=1.1, mud_pow=1.8, bump=0.015, bump_scale=220)   # warm off-white
PAINT_IN = M("paint_body_inside", (0.62, 0.60, 0.55), 0.5, dirt=0.5, wear=0.4, mud=0)
PLASTIC = M("plastic_dark", (0.035, 0.035, 0.038), 0.55, dirt=0.5, mud=1.1, mud_top=1.0, mud_pow=1.5, bump=0.04, bump_scale=300)
FRAME_BLACK = M("paint_frame", (0.022, 0.022, 0.022), 0.55, dirt=0.7, rust=0.6, wear=0.6, bump=0.1, bump_scale=90, mud=1.6, mud_top=1.0, mud_pow=1.15)
STEEL = M("steel", (0.30, 0.29, 0.28), 0.42, metal=0.85, dirt=0.8, rust=0.45, mud=1.3, mud_top=1.0, mud_pow=1.3)
CHROME = M("chrome", (0.80, 0.80, 0.80), 0.12, metal=1.0, dirt=0.4, mud=0.6)
RIM_PAINT = M("paint_rim", (0.55, 0.55, 0.53), 0.40, dirt=0.9, rust=0.3, mud=1.0, mud_all_round=True)
DARK = M("dark_metal", (0.028, 0.028, 0.03), 0.5, metal=0.6, dirt=0.6, rust=0.3, mud=1.2, mud_top=1.0, mud_pow=1.4)
RUBBER = M("rubber", (0.012, 0.012, 0.013), 0.80, dirt=1.0, bump=0.12, bump_scale=260, mud=1.0, mud_all_round=True)
GLASS = M("glass", (0.80, 0.90, 0.87), 0.02, transmission=1.0, ior=1.5, mud=0)
MIRROR = M("mirror", (0.9, 0.9, 0.9), 0.03, metal=1.0, mud=0)
REFLECTOR = M("reflector", (0.9, 0.9, 0.9), 0.06, metal=1.0, mud=0)
GLASS_LAMP = M("lamp_glass_clear", (0.96, 0.96, 0.94), 0.03, transmission=1.0, ior=1.5, mud=0)
GLASS_AMBER = M("lamp_glass_amber", (0.95, 0.40, 0.03), 0.05, transmission=1.0, ior=1.5, mud=0)
GLASS_RED = M("lamp_glass_red", (0.70, 0.03, 0.02), 0.05, transmission=1.0, ior=1.5, mud=0)
FILAMENT = M("lamp_filament", (0.85, 0.80, 0.70), 0.35, mud=0, emission=((1.0, 0.70, 0.38), 0.0))
ENGINE = M("engine_cast", (0.14, 0.15, 0.145), 0.6, metal=0.4, dirt=0.9, rust=0.2, mud=1.4, mud_top=1.0, mud_pow=1.2)
ALU = M("int_metal", (0.55, 0.55, 0.56), 0.35, metal=0.9, dirt=0.7, mud=0)                       # cast aluminium: intake, covers
HOSE = M("rubber_flap", (0.02, 0.02, 0.022), 0.7, dirt=0.6, mud=0)
# interior, by the names the weathering classes know
DASH = M("int_dash", (0.10, 0.075, 0.055), 0.62, mud=0, bump=0.08, bump_scale=380, dirt=0.4)
DASH_TOP = M("int_dash_crinkle", (0.075, 0.058, 0.045), 0.75, mud=0, bump=0.2, bump_scale=600, dirt=0.4)
DASH_INSERT = M("int_dash_insert", (0.17, 0.135, 0.10), 0.55, mud=0, dirt=0.3)
TRIM = M("int_trim_grey", (0.36, 0.28, 0.18), 0.6, mud=0, dirt=0.4)
BLACK = M("int_black", (0.02, 0.02, 0.022), 0.5, mud=0)
VINYL = M("seat_vinyl", (0.20, 0.12, 0.06), 0.55, mud=0, bump=0.2, bump_scale=250, dirt=0.4)
CLOTH = M("int_seat_cloth", (0.30, 0.19, 0.10), 0.9, mud=0, bump=0.3, bump_scale=900, dirt=0.3)
HEADLINER = M("int_headliner", (0.58, 0.50, 0.38), 0.9, mud=0, dirt=0.3)
GRIP = M("int_vinyl_black", (0.035, 0.033, 0.032), 0.5, mud=0, dirt=0.3)          # the steering wheel rim and the knobs: black, worn shiny where held
FLOORMAT = M("int_floor_rubber", (0.03, 0.03, 0.03), 0.85, mud=0, bump=0.3, bump_scale=200, dirt=0.6)
NEEDLE = M("needle_paint", (0.93, 0.27, 0.05), 0.4, mud=0)
SWITCH = M("switch_black", (0.01, 0.01, 0.012), 0.35, mud=0)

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
    add(K.cyl(f"bulb_{lamp_id}", tuple(c - f * 0.03), tuple(c + f * 0.004), 0.006, FILAMENT, 8), mount, sub=True)
    lamp_register(lamp_id, c, f)


def arc(cx, cz, r, a0, a1, step=10):
    return [(cx + r * math.cos(math.radians(a)), cz + r * math.sin(math.radians(a))) for a in range(a0, a1 + 1, step)]


# Wheel wells: the space over each wheel, up into the arch and in to a wall clear of the springs, kept empty of cabin and
# bay parts (well_cut) and lined (wheel_tub_*), so the arch shows the wheel, the spring and the axle, not a panel.
TUB_IN = 0.33                     # the wells' inner walls, just inboard of the coil and leaf springs (0.34-0.53)
TUB_OUT = BODY_HALF_W - 0.02      # out to the body side, behind the flares
TUB_A = (18, 162)                 # the liner's arc, down to the body bottom (SILL_Z) either side of the wheel
WELLS = [(AXLE_X[ai], ARCH_R[ai] + 0.015, s) for ai in (0, 1) for s in (1, -1)]


def _bounds(ob):
    ps = [ob.matrix_world @ Vector(c) for c in ob.bound_box]
    return Vector(map(min, *ps)), Vector(map(max, *ps))


def well_cut(ob):
    """Cut every wheel well's space out of `ob` (a closed primitive), where it reaches into one."""
    for x, r_liner, s in WELLS:
        r = r_liner + 0.021            # to the liner's far side, so the cut faces sit behind it
        y0, y1 = sorted((s * (TUB_IN + 0.006), s * 1.2))     # from inside the inner wall, so its cut faces are hidden too
        lo, hi = _bounds(ob)
        if hi.x < x - r or lo.x > x + r or hi.y < y0 or lo.y > y1 or lo.z > HUB_Z + r:
            continue
        boolean(ob, K.prism("well", [(x + r, HUB_Z - 0.4)] + arc(x, HUB_Z, r, 0, 180, 6) + [(x - r, HUB_Z - 0.4)], y0, y1, PAINT, axis="y"))
    return ob


def wheel_tub(name, x, r, s, inner_mat):
    """A well's liner: the arch roof and the inner wall, chassis black toward the wheel and `inner_mat` on the far side."""
    a0, a1 = TUB_A
    ring = lambda r0, r1: arc(x, HUB_Z, r1, a0, a1, 4) + arc(x, HUB_Z, r0, a0, a1, 4)[::-1]
    span = sorted((s * TUB_IN, s * TUB_OUT))
    wall = lambda d0, d1: sorted((s * (TUB_IN + d0), s * (TUB_IN + d1)))
    return K.join(name, [K.prism("roof", ring(r, r + 0.008), *span, FRAME_BLACK, axis="y"),
                         K.prism("roof_in", ring(r + 0.008, r + 0.02), *span, inner_mat, axis="y"),
                         K.prism("wall", arc(x, HUB_Z, r + 0.02, a0, a1, 4), *wall(0.006, 0.012), FRAME_BLACK, axis="y"),
                         K.prism("wall_in", arc(x, HUB_Z, r + 0.02, a0, a1, 4), *wall(0.0, 0.006), inner_mat, axis="y")])


def scaled_wheel(name):
    rim = W.build_rim(name.replace("tire", "rim"), (RIM_PAINT, DARK, RUBBER), with_ctis=False)
    tire = W.build_tire(name, RUBBER)
    S = Matrix.Diagonal((WS, WY, WS, 1.0))
    for o in (rim, tire):
        K.transform(o, S)
    return rim, tire


def _ss(t):
    t = max(0.0, min(1.0, t))
    return t * t * (3 - 2 * t)


# =============================================================================================== CHASSIS
rig.bone("frame", (-1.3, 0, 0.48), None, note="root; the Rigidbody/chassis (ladder frame and body)")
RAIL_Y, RAIL_Z = 0.380, (0.430, 0.530)
rails = [K.box("rail", (0.62, -3.62), (s * RAIL_Y - 0.03, s * RAIL_Y + 0.03), RAIL_Z, FRAME_BLACK, 0.006) for s in (1, -1)]
rails += [K.box("cross", (x - 0.035, x + 0.035), (-RAIL_Y, RAIL_Y), (RAIL_Z[0] + 0.01, RAIL_Z[1] - 0.01), FRAME_BLACK, 0.006) for x in (0.56, -0.62, -1.45, -2.25, -3.05, -3.58)]
rails += [K.box("body_mount", (x - 0.05, x + 0.05), (s * RAIL_Y - 0.03, s * (RAIL_Y + 0.15)), (RAIL_Z[1] - 0.02, SILL_Z + 0.03), FRAME_BLACK, 0.005) for x in (-0.70, -1.60, -2.05, -3.35) for s in (1, -1)]
add(K.join("frame_rails", rails), "frame")
add(K.join("gearbox", [K.box("box", (-0.42, -1.05), (-0.15, 0.15), (0.46, 0.70), ENGINE, 0.04), K.box("transfer", (-1.05, -1.32), (-0.20, 0.15), (0.44, 0.66), ENGINE, 0.04),
                       K.box("mount", (-0.66, -0.58), (-RAIL_Y, RAIL_Y), (0.44, 0.50), FRAME_BLACK, 0.005)]), "frame")
add(K.join("fuel_tank", [K.box("t", (-3.13, -3.55), (-0.05, 0.60), (0.44, 0.60), DARK, 0.03), K.box("strap", (-3.22, -3.18), (-0.05, 0.62), (0.43, 0.61), STEEL, 0.003)]), "frame")
add(K.join("exhaust", [K.tube("pipe", [(0.05, -0.28, 0.52), (-0.90, -0.30, 0.42), (-1.80, -0.30, 0.42)], 0.028, STEEL, 8), K.cyl("cat", (-1.00, -0.30, 0.42), (-1.40, -0.30, 0.42), 0.06, STEEL, 14),
                       K.cyl("silencer", (-2.20, -0.32, 0.44), (-2.85, -0.32, 0.44), 0.085, STEEL, 16),
                       K.tube("mid", [(-1.80, -0.30, 0.42), (-2.20, -0.32, 0.44)], 0.028, STEEL, 8),
                       K.tube("tail", [(-2.85, -0.32, 0.44), (-3.40, -0.45, 0.42), (-3.70, -0.55, 0.40)], 0.026, STEEL, 8),
                       K.box("hang", (-1.52, -1.48), (-RAIL_Y, -0.28), (0.42, 0.47), FRAME_BLACK, 0.004)]), "frame")
# the spare hangs under the rear, behind the axle [side]
srim, stire = scaled_wheel("spare_tire")
spare = K.join("spare_under", [srim, stire])
K.transform(spare, Matrix.Translation((-3.22, 0.0, 0.37)) @ Matrix.Rotation(math.radians(90), 4, "X"))
add(spare, "frame")
add(K.box("spare_cradle", (-3.50, -2.95), (-0.04, 0.04), (0.20, 0.47), FRAME_BLACK, 0.004), "frame")

for ai, x in enumerate(AXLE_X):
    an = f"axle_{ai + 1}"
    rig.bone(an, (x, 0, HUB_Z), "frame", axis=(1, 0, 0), limits=dict(heave=(-0.10, 0.12), roll_deg=(-10, 10)), note="solid axle: heave by the mean of its wheels' travel, roll about X by their difference")
    half = TRACK[ai] / 2
    dy = 0.10 if ai == 0 else 0.0
    housing = [K.cyl("tube", (x, -(half - 0.16), HUB_Z), (x, half - 0.16, HUB_Z), 0.042, FRAME_BLACK, 14),
               K.lathe("diff", [(-0.15, 0.0), (-0.13, 0.08), (-0.06, 0.135), (0.0, 0.145), (0.06, 0.135), (0.13, 0.08), (0.15, 0.0)], FRAME_BLACK, origin=(x, dy, HUB_Z), axis=(0, 1, 0), seg=18),
               K.cyl("pinion", (x, dy, HUB_Z), (x + (0.20 if ai else -0.20), dy, HUB_Z + 0.02), 0.045, FRAME_BLACK, 12)]
    add(K.join(an + "_housing", housing), an)
    for s, sn in ((1, "L"), (-1, "R")):
        wn = ("F", "R")[ai] + sn
        c = (x, s * half, HUB_Z)
        parent = an
        if ai == 0:
            kp = (x, s * (half - 0.10), HUB_Z)
            kn = f"knuckle_{sn}"
            rig.bone(kn, kp, an, axis=(0.0, -s * math.sin(math.radians(9)), math.cos(math.radians(9))), limits=dict(steer_deg=(-32, 32)), note="steer about `axis` (kingpin); + = left turn")
            add(K.join(f"knuckle_{sn}_body", [K.lathe("ball", [(-0.075, 0.0), (-0.06, 0.055), (0.0, 0.085), (0.06, 0.055), (0.075, 0.0)], FRAME_BLACK, origin=kp, axis=(0, 1, 0), seg=16),
                                              K.cyl("hub", (x, s * (half - 0.15), HUB_Z), (x, s * (half - 0.06), HUB_Z), 0.065, FRAME_BLACK, 14),
                                              K.box("arm", (x - 0.18, x - 0.02), (s * (half - 0.20), s * (half - 0.16)), (HUB_Z - 0.10, HUB_Z - 0.07), FRAME_BLACK, 0.005)]), kn)
            parent = kn
        wb = f"wheel_{wn}"
        rig.bone(wb, c, parent, axis=(0, 1, 0), note="spin about +Y (rolling forward = positive)")
        rim, tire = scaled_wheel(f"tire_{wn}")
        if s < 0:
            for o in (rim, tire):
                for v in o.data.vertices:
                    v.co.y = -v.co.y
                o.data.flip_normals()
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
    for s in (1, -1):
        if ai == 0:
            turns = [(x + 0.05 * math.cos(t), s * 0.46 + 0.05 * math.sin(t), HUB_Z + 0.07 + 0.26 * t / (2 * math.pi * 5.5)) for t in [k * math.pi / 6 for k in range(67)]]
            add(K.join(f"spring_front_{'L' if s > 0 else 'R'}", [K.tube("coil", turns, 0.010, STEEL, 6), K.box("seat", (x - 0.06, x + 0.06), (s * 0.40, s * 0.52), (HUB_Z + 0.32, HUB_Z + 0.35), FRAME_BLACK, 0.004),
                                                              K.box("tower", (x - 0.05, x + 0.05), (s * (RAIL_Y - 0.03), s * 0.52), (RAIL_Z[1] - 0.03, HUB_Z + 0.33), FRAME_BLACK, 0.004),
                                                              K.cyl("shock", (x + 0.11, s * 0.44, HUB_Z + 0.03), (x + 0.11, s * 0.41, HUB_Z + 0.38), 0.02, DARK, 10),
                                                              K.box("arm", (x - 0.02, x - 0.85), (s * 0.36, s * 0.40), (HUB_Z - 0.03, HUB_Z + 0.03), FRAME_BLACK, 0.005),
                                                              K.box("arm_bracket", (x - 0.89, x - 0.81), (s * (RAIL_Y - 0.02), s * 0.41), (HUB_Z - 0.02, RAIL_Z[0] + 0.02), FRAME_BLACK, 0.004)]), "frame")
        else:
            leaves = []
            for k in range(5):
                hl = 0.62 - 0.08 * k
                pts = [(x + 0.03 + hl * t, HUB_Z + 0.08 - 0.011 * k + 0.06 * t * t) for t in (-1, -0.6, -0.25, 0, 0.25, 0.6, 1)]
                leaves.append(K.prism("leaf", pts + [(px, pz + 0.010) for px, pz in pts[::-1]], s * 0.46, s * 0.52, STEEL, axis="y"))
            leaves += [K.box("hanger", (x + 0.56, x + 0.70), (s * (RAIL_Y - 0.02), s * 0.53), (HUB_Z - 0.01, RAIL_Z[1]), FRAME_BLACK, 0.004), K.box("shackle", (x - 0.64, x - 0.56), (s * (RAIL_Y - 0.02), s * 0.53), (HUB_Z + 0.09, RAIL_Z[1]), FRAME_BLACK, 0.004),
                       K.cyl("shock", (x - 0.10, s * 0.42, HUB_Z + 0.02), (x - 0.20, s * 0.36, RAIL_Z[1] + 0.02), 0.02, DARK, 10)]
            add(K.join(f"spring_rear_{'L' if s > 0 else 'R'}", leaves), "frame")
add(K.join("propshafts", [K.cyl("front", (-1.05, 0.10, 0.48), (-0.20, 0.10, HUB_Z + 0.02), 0.024, STEEL, 10), K.cyl("rear", (-1.32, 0.0, 0.50), (-2.42, 0.0, HUB_Z + 0.02), 0.03, STEEL, 10)]), "frame")

# =============================================================================================== BODY
rig.bone("body", (-1.6, 0, 1.0), "frame", note="body shell on the frame")


def top_raw(x):
    if x >= COWL[0]:
        z = float(np.interp(x, [COWL[0], 0.05, 0.56, NOSE_X], [COWL[1], 1.160, 1.065, 1.030]))       # [side] the bonnet falls to the nose
        u = (x - (NOSE_X - 0.045)) / 0.045
        return z - (0.045 * (1 - math.sqrt(max(0.0, 1 - u * u))) if u > 0 else 0.0)                     # rounded nose
    if x >= SCREEN_TOP[0]:
        return COWL[1] + (SCREEN_TOP[1] - COWL[1]) * (x - COWL[0]) / (SCREEN_TOP[0] - COWL[0])        # the raked screen
    return float(np.interp(x, [REAR_X, REAR_X + 0.03, REAR_X + 0.10, REAR_X + 0.25, -2.0, -1.28, SCREEN_TOP[0]], [1.600, 1.650, 1.690, 1.705, ROOF_Z, 1.695, SCREEN_TOP[1]]))


def top_z(x):
    """The profile with its breaks rounded: the screen header rolls into the roof as pressed steel does."""
    h = 0.07 * _ss((COWL[0] - 0.10 - x) / 0.25) * _ss((x - REAR_X - 0.02) / 0.12)
    if h < 1e-4:
        return top_raw(x)
    ws = [1, 4, 9, 14, 16, 14, 9, 4, 1]
    return sum(w * top_raw(x + h * (k - 4) / 4) for k, w in enumerate(ws)) / sum(ws)


def half_w(x):
    w = BODY_HALF_W - (0.025 * ((x - 0.25) / (NOSE_X - 0.25)) ** 2 if x > 0.25 else 0.0)              # [top] the nose narrows a little
    for edge, r in ((NOSE_X, 0.09), (REAR_X, 0.06)):                                                 # [top] rounded corners
        d = abs(x - edge)
        if d < r:
            w -= r - math.sqrt(r * r - (r - d) ** 2)
    return w


def bottom_z(x):
    return SILL_Z + (0.80 - SILL_Z) * _ss((x - 0.42) / (NOSE_X - 0.42)) + (0.70 - SILL_Z) * _ss((-3.20 - x) / 0.10)


GREEN = lambda z: float(np.interp(z, [BELT_Z, ROOF_Z], [BELT_HALF_W, ROOF_HALF_W]))                    # [front] the cabin leans in
rear_lean = lambda z: 0.06 * max(0.0, z - 0.70) / (ROOF_Z - 0.70)                                     # [side] the tailgate leans forward a touch


def section(x, inset=0.0, floor=None):
    """Closed cross-section at station x, 2 * 44 points; the same runs at every station so the skin lofts cleanly."""
    W_, T = half_w(x) - inset, top_z(x) - inset
    zb = bottom_z(x) if floor is None else max(floor, bottom_z(x) + inset)
    c = _ss((COWL[0] - x) / 0.04)                              # 0 = bonnet, 1 = cabin
    zw = (T - 0.025) * (1 - c) + BELT_Z * c                     # wing top / waist
    rs = 0.06 * (1 - c) + 0.015 * c
    pts = [(W_ * k / 5 * (1 - 0.04 / W_), zb) for k in range(5)]
    pts += [(W_ - 0.04 - 0.02 + 0.04 * math.sin(a), zb + 0.04 - 0.04 * math.cos(a)) for a in (math.radians(22.5 * k) for k in range(5))]
    for k in range(1, 11):
        z = zb + 0.04 + (zw - rs - zb - 0.04) * k / 10
        pts.append((W_ - 0.02 * (1 - _ss((z - zb) / 0.30)), z))     # the sides tuck under at the sills
    pts += [(W_ - rs + rs * math.cos(a), zw - rs + rs * math.sin(a)) for a in (math.radians(18 * k) for k in range(1, 6))]
    rc = min(0.11, max(0.004, (T - zw) * 0.5))
    zg = T - rc
    wg1 = min(GREEN(zg) - inset, W_ - rs)
    ye_b, ye_c = 0.60, wg1 - rc
    for k in range(1, 9):
        t = k / 8
        b = (W_ - rs + (0.66 - (W_ - rs)) * t, zw + 0.004 * t)
        z = zw + (zg - zw) * t
        g = (min(GREEN(z) - inset, W_ - rs) if t < 1 else wg1, z)
        pts.append((b[0] * (1 - c) + g[0] * c, b[1] * (1 - c) + g[1] * c))
    for k in range(1, 7):
        t = k / 6
        b = (0.66 - 0.06 * t, zw + 0.004 + (T - 0.003 - zw - 0.004) * _ss(t))
        a = math.radians(90 * t)
        g = (wg1 - rc + rc * math.cos(a), zg + rc * math.sin(a))
        pts.append((b[0] * (1 - c) + g[0] * c, b[1] * (1 - c) + g[1] * c))
    crown = 0.012 * _ss((SCREEN_TOP[0] - x) / 0.10)
    for k in range(1, 8):
        t = k / 7
        yb, yc = ye_b * (1 - t), ye_c * (1 - t)
        b = (yb, T - 0.003 + 0.003 * (1 - (yb / ye_b) ** 2))
        g = (yc, T + crown * (1 - (yc / max(ye_c, 1e-3)) ** 2))
        pts.append((b[0] * (1 - c) + g[0] * c, b[1] * (1 - c) + g[1] * c))
    w = _ss((REAR_X + 0.25 - x) / 0.25)
    return [(x + rear_lean(z) * w, y, z) for y, z in pts] + [(x + rear_lean(z) * w, -y, z) for y, z in pts[-2:0:-1]]


def stations(x0, x1, keys=()):
    xs = set(round(v, 4) for v in keys if x1 <= v <= x0)
    n = int(math.ceil((x0 - x1) / 0.06))
    xs |= {round(x0 + (x1 - x0) * k / n, 4) for k in range(n + 1)}
    return sorted(xs, reverse=True)


KEYS = [NOSE_X - d for d in (0.006, 0.014, 0.026, 0.045, 0.07)] + [COWL[0] + 0.03, COWL[0] + 0.004, COWL[0] - 0.04] + [SCREEN_TOP[0] + 0.12 - 0.02 * k for k in range(16)] + [REAR_X + d for d in (0.25, 0.12, 0.07, 0.04, 0.02, 0.008)]
tub = K.loft("body_shell", [section(x) for x in stations(NOSE_X, REAR_X, KEYS)], PAINT, closed_sections=True, caps=True, smooth=38.0)
boolean(tub, K.loft("hollow", [section(x, 0.03, 0.60) for x in stations(COWL[0] - 0.035, REAR_X + 0.035, KEYS)], PAINT_IN, closed_sections=True, caps=True))
for ai, x in enumerate(AXLE_X):
    boolean(tub, K.prism("arch", [(x + ARCH_R[ai] + 0.02, 0.2)] + arc(x, HUB_Z, ARCH_R[ai] + 0.02, 0, 180, 6) + [(x - ARCH_R[ai] - 0.02, 0.2)], -1.2, 1.2, PAINT, axis="y"))
sx = lambda z: COWL[0] + (SCREEN_TOP[0] - COWL[0]) * (z - COWL[1]) / (SCREEN_TOP[1] - COWL[1])
rx = lambda z: REAR_X + rear_lean(z)
WIN_LO, WIN_HI = 1.235, 1.615
FRONT_GLASS = [(FRONT_DOOR_X[1] + 0.05, WIN_LO), (sx(WIN_LO) - 0.13, WIN_LO), (sx(WIN_HI) - 0.10, WIN_HI), (FRONT_DOOR_X[1] + 0.05, WIN_HI)]
REAR_GLASS = [(REAR_DOOR_X[0] - 0.05, WIN_LO), (REAR_DOOR_X[1] + 0.05, WIN_LO), (REAR_DOOR_X[1] + 0.05, WIN_HI), (REAR_DOOR_X[0] - 0.05, WIN_HI)]
QUARTER_GLASS = [(-2.40, WIN_LO), (-3.40, WIN_LO), (-3.46, 1.45), (-3.40, 1.57), (-3.30, WIN_HI), (-2.58, WIN_HI)]     # [side] its front edge slants with the C-pillar
TAIL_GLASS = (-0.50, 0.50, 1.20, 1.585)                                                                             # [rear] 1000 wide [dim]
boolean(tub, K.prism("screen_cut", [(sx(1.25) + 0.15, 1.25), (sx(1.25) - 0.15, 1.25), (sx(1.61) - 0.15, 1.61), (sx(1.61) + 0.15, 1.61)], -0.62, 0.62, PAINT, axis="y", bev=0.06))
for poly in (FRONT_GLASS, REAR_GLASS, QUARTER_GLASS):
    boolean(tub, K.prism("side_cut", poly, -1.2, 1.2, PAINT, axis="y", bev=0.04))
boolean(tub, K.box("tail_cut", (REAR_X - 0.2, REAR_X + 0.25), TAIL_GLASS[:2], TAIL_GLASS[2:], PAINT, 0.05))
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


DOOR_TOP = 1.655
FRONT_DOOR = [(FRONT_DOOR_X[0], SILL_Z + 0.035), (FRONT_DOOR_X[0], BELT_Z + 0.005), (sx(BELT_Z + 0.03) - 0.05, BELT_Z + 0.03), (sx(DOOR_TOP) - 0.05, DOOR_TOP), (FRONT_DOOR_X[1], DOOR_TOP), (FRONT_DOOR_X[1], SILL_Z + 0.035)]
REAR_DOOR = [(REAR_DOOR_X[0], SILL_Z + 0.035), (REAR_DOOR_X[0], DOOR_TOP), (REAR_DOOR_X[1], DOOR_TOP), (REAR_DOOR_X[1], SILL_Z + 0.035)]
HOOD_X = (COWL[0] + 0.07, NOSE_X + 0.05)
HOOD_LINE = [(HOOD_X[0], 1.17), (0.56, 1.02), (HOOD_X[1], 0.985), (HOOD_X[1], 1.40), (HOOD_X[0], 1.40)]
TAILGATE_Z = (0.745, 1.625)
doors = {}
for s, sn in ((1, "L"), (-1, "R")):
    doors[sn] = take(f"door_{sn}_skin", lambda: K.prism("c", FRONT_DOOR, s * 0.50, s * 1.05, PAINT, axis="y"))
    doors["rear_" + sn] = take(f"rear_door_{sn}_skin", lambda: K.prism("c", REAR_DOOR, s * 0.50, s * 1.05, PAINT, axis="y"))
tailgate = take("tailgate_skin", lambda: K.box("c", (REAR_X - 0.12, REAR_X + 0.13), (-0.735, 0.735), TAILGATE_Z, PAINT))
hood = take("hood_skin", lambda: K.prism("c", HOOD_LINE, -0.735, 0.735, PAINT, axis="y"))
boolean(hood, K.loft("under", [section(x, 0.03, 0.85) for x in stations(NOSE_X - 0.03, COWL[0] - 0.02, KEYS)], PAINT_IN, closed_sections=True, caps=True))
boolean(tub, K.loft("bay", [section(x, 0.035, 0.62) for x in stations(NOSE_X - 0.05, COWL[0] + 0.06, KEYS)], PAINT_IN, closed_sections=True, caps=True))       # the engine bay under it
add(tub, "body")
rig.bone("hood", (HOOD_X[0], 0, 1.20), "body", axis=(0, 1, 0), limits=dict(open_deg=(-55, 0)), note="bonnet: hinged at the scuttle, the front lifts")
add(hood, "hood")
for s, sn in ((1, "L"), (-1, "R")):
    rig.bone(f"door_{sn}", (FRONT_DOOR_X[0], s * BODY_HALF_W, 1.0), "body", axis=(0, 0, 1), limits=dict(open_deg=(-68, 0) if s > 0 else (0, 68)), note="front door: hinged at its front edge")
    add(doors[sn], f"door_{sn}")
    rig.bone(f"rear_door_{sn}", (REAR_DOOR_X[0], s * BODY_HALF_W, 1.0), "body", axis=(0, 0, 1), limits=dict(open_deg=(-70, 0) if s > 0 else (0, 70)), note="rear side door: hinged at its front edge (on the B-pillar)")
    add(doors["rear_" + sn], f"rear_door_{sn}")
rig.bone("tailgate", (REAR_X + 0.01, 0, TAILGATE_Z[0]), "body", axis=(0, 1, 0), limits=dict(open_deg=(0, 95)), note="tailgate: hinged at its foot, drops open to the rear")
add(tailgate, "tailgate")

# glass, seals, gutters ------------------------------------------------------------------------------------------
glass = [K.prism("ws", [(sx(1.235) - 0.012, 1.235), (sx(1.235) - 0.018, 1.235), (sx(1.62) - 0.018, 1.62), (sx(1.62) - 0.012, 1.62)], -0.655, 0.655, GLASS, axis="y")]
for s, sn in ((1, "L"), (-1, "R")):
    tilt = s * math.atan2(GREEN(WIN_LO) - GREEN(WIN_HI), WIN_HI - WIN_LO)
    for poly, mount, nm in ((FRONT_GLASS, f"door_{sn}", f"door_glass_{sn}"), (REAR_GLASS, f"rear_door_{sn}", f"rear_door_glass_{sn}"), (QUARTER_GLASS, None, None)):
        grow = [(x + (0.022 if x > sum(p[0] for p in poly) / len(poly) else -0.022), z + (0.022 if z > 1.42 else -0.022)) for x, z in poly]
        g = K.prism("g", grow, s * (GREEN(1.42) - 0.020), s * (GREEN(1.42) - 0.014), GLASS, axis="y")
        K.transform(g, K.rot_about((0, s * (GREEN(1.42) - 0.017), 1.42), (1, 0, 0), tilt))
        if mount:
            g.name = nm
            add(g, mount, sub=True)
        else:
            glass.append(g)
tg = K.prism("tailgate_glass", [(rx(1.18) + 0.012, 1.18), (rx(1.18) + 0.018, 1.18), (rx(1.605) + 0.018, 1.605), (rx(1.605) + 0.012, 1.605)], TAIL_GLASS[0] - 0.02, TAIL_GLASS[1] + 0.02, GLASS, axis="y")
add(tg, "tailgate", sub=True)
add(K.join("body_glass", glass), pb(tub), sub=True)


def round_loop(pts, r, n=5):
    out = []
    for k, p in enumerate(pts):
        a, b = Vector(pts[k - 1]), Vector(pts[(k + 1) % len(pts)])
        p = Vector(p)
        p0, p1 = p + (a - p).normalized() * min(r, (a - p).length / 2.1), p + (b - p).normalized() * min(r, (b - p).length / 2.1)
        out += [tuple(p0 * (1 - t) ** 2 + p * 2 * t * (1 - t) + p1 * t * t) for t in (i / n for i in range(n + 1))]
    return out


seals = [K.tube("seal", [(sx(z) + 0.004, y, z) for y, z in round_loop([(-0.62, 1.25), (0.62, 1.25), (0.62, 1.61), (-0.62, 1.61)], 0.07)], 0.010, RUBBER, 6, closed=True)]
for s, sn in ((1, "L"), (-1, "R")):
    add(K.tube(f"door_seal_{sn}", [(x, s * (GREEN(z) + 0.002), z) for x, z in round_loop(FRONT_GLASS, 0.05)], 0.009, RUBBER, 6, closed=True), f"door_{sn}")
    add(K.tube(f"rear_door_seal_{sn}", [(x, s * (GREEN(z) + 0.002), z) for x, z in round_loop(REAR_GLASS, 0.05)], 0.009, RUBBER, 6, closed=True), f"rear_door_{sn}")
    seals.append(K.tube("seal", [(x, s * (GREEN(z) + 0.002), z) for x, z in round_loop(QUARTER_GLASS, 0.06)], 0.009, RUBBER, 6, closed=True))
add(K.tube("tailgate_seal", [(rx(z) - 0.002, y, z) for y, z in round_loop([(TAIL_GLASS[0], 1.20), (TAIL_GLASS[1], 1.20), (TAIL_GLASS[1], 1.585), (TAIL_GLASS[0], 1.585)], 0.06)], 0.009, RUBBER, 6, closed=True), "tailgate")
add(K.join("window_seals", seals), pb(tub))
gut_z = lambda x: top_z(x) - 0.035
add(K.join("roof_gutter", [K.tube("g", [(x, s * (GREEN(ROOF_Z - 0.04) + 0.010), gut_z(x)) for x in (SCREEN_TOP[0] + 0.06, SCREEN_TOP[0] - 0.10, -1.6, -2.4, -3.2, REAR_X + 0.10)], 0.011, PAINT, 8) for s in (1, -1)]), pb(tub))
# roof rails: two long bars on low feet, as the sheet's 1745 overall height implies [front]
rails_ = []
for s in (1, -1):
    y = s * 0.56
    rails_ += [K.tube("rail", [(-1.30, y, ROOF_Z + 0.045), (-1.40, y, ROOF_Z + 0.055), (-3.15, y, ROOF_Z + 0.055), (-3.25, y, ROOF_Z + 0.04)], 0.012, DARK, 8)]
    rails_ += [K.box("foot", (x - 0.04, x + 0.04), (y - 0.02, y + 0.02), (ROOF_Z - 0.01, ROOF_Z + 0.05), PLASTIC, 0.006) for x in (-1.32, -2.25, -3.22)]
add(K.join("roof_rails", rails_), pb(tub))

# flares, sills, bumpers -----------------------------------------------------------------------------------------
for ai, x in enumerate(AXLE_X):
    for s, sn in ((1, "L"), (-1, "R")):
        add(K.prism(f"flare_{'FR'[ai]}{sn}", arc(x, HUB_Z, ARCH_R[ai] + 0.075, 2, 178, 4) + arc(x, HUB_Z, ARCH_R[ai] - 0.005, 2, 178, 4)[::-1], s * (BODY_HALF_W - 0.03), s * FLARE_HALF_W, PAINT, axis="y", bev=0.014), pb(tub))
        add(K.box(f"mudflap_{'FR'[ai]}{sn}", (x - ARCH_R[ai] - 0.03, x - ARCH_R[ai] - 0.015), (s * 0.60, s * 0.83), (0.20, HUB_Z + 0.10), RUBBER, 0.003), pb(tub))
bumper = K.join("front_bumper", [K.prism("beam", [(0.60, -0.80), (0.665, -0.80), (BUMPER_X, -0.62), (BUMPER_X, 0.62), (0.665, 0.80), (0.60, 0.80)], 0.48, 0.78, PLASTIC, axis="z", bev=0.02),
                                 K.box("bar", (BUMPER_X - 0.005, BUMPER_X + 0.012), (-0.70, 0.70), (0.66, 0.74), CHROME, 0.01),
                                 K.box("mountL", (0.52, 0.62), (RAIL_Y - 0.04, RAIL_Y + 0.04), (0.43, 0.66), FRAME_BLACK, 0.005),
                                 K.box("mountR", (0.52, 0.62), (-RAIL_Y - 0.04, -RAIL_Y + 0.04), (0.43, 0.66), FRAME_BLACK, 0.005)])
add(bumper, "frame")
add(K.join("bumper_grille", [K.box("slat", (BUMPER_X + 0.004, BUMPER_X + 0.014), (-0.42, 0.42), (0.535 + 0.03 * k, 0.545 + 0.03 * k), DARK) for k in range(4)] +
           [K.box("back", (BUMPER_X - 0.002, BUMPER_X + 0.004), (-0.425, 0.425), (0.515, 0.645), DARK)]), pb(bumper))
add(K.join("tow_hooks", [K.tube("hook", [(0.60, s * 0.42, 0.46), (0.70, s * 0.42, 0.44), (0.72, s * 0.42, 0.40), (0.67, s * 0.42, 0.38)], 0.013, STEEL, 8) for s in (1, -1)]), pb(bumper))
rear_bumper = K.join("rear_bumper", [K.box("step", (REAR_X + 0.06, REAR_BUMPER_X), (-0.82, 0.82), (0.46, 0.68), PLASTIC, 0.03),
                                     K.box("tread", (REAR_X - 0.02, REAR_BUMPER_X + 0.01), (-0.55, 0.55), (0.675, 0.69), DARK, 0.003),
                                     K.box("mountL", (REAR_X + 0.05, -3.62), (RAIL_Y - 0.04, RAIL_Y + 0.04), (0.45, 0.58), FRAME_BLACK, 0.005),
                                     K.box("mountR", (REAR_X + 0.05, -3.62), (-RAIL_Y - 0.04, -RAIL_Y + 0.04), (0.45, 0.58), FRAME_BLACK, 0.005)])
add(rear_bumper, "frame")
add(K.join("hitch", [K.box("receiver", (REAR_BUMPER_X + 0.10, REAR_BUMPER_X - 0.02), (-0.04, 0.04), (0.38, 0.46), FRAME_BLACK, 0.005), K.box("brace", (-3.30, REAR_BUMPER_X + 0.10), (-0.03, 0.03), (0.40, 0.45), FRAME_BLACK, 0.004)]), pb(rear_bumper))
add(K.join("sills", [K.box("sill", (-0.50, -2.13), (s * (BODY_HALF_W - 0.03), s * (BODY_HALF_W + 0.012)), (SILL_Z - 0.02, SILL_Z + 0.06), PLASTIC, 0.01) for s in (1, -1)]), pb(tub))

# face [front]: rectangular lamps either side of a slatted grille; indicators in the bumper corners
grille = [K.box("frame", (NOSE_X - 0.01, NOSE_X + 0.02), (-0.43, 0.43), (0.80, 0.955), PLASTIC, 0.012)]
grille += [K.box("bar", (NOSE_X + 0.012, NOSE_X + 0.028), (-0.40, 0.40), (0.82 + 0.024 * k, 0.832 + 0.024 * k), DARK, 0.002) for k in range(6)]
grille += [K.box("mid", (NOSE_X + 0.02, NOSE_X + 0.032), (-0.40, 0.40), (0.872, 0.888), CHROME, 0.003)]
add(K.join("grille", grille), pb(tub))
add(K.box("valance", (NOSE_X - 0.02, NOSE_X + 0.01), (-0.78, 0.78), (0.76, 0.81), PLASTIC, 0.006), pb(tub))
for s, sn in ((1, "L"), (-1, "R")):
    add(K.box(f"headlamp_housing_{sn}", (NOSE_X - 0.03, NOSE_X + 0.012), (s * 0.45, s * 0.70), (0.80, 0.96), DARK, 0.01), pb(tub))
    add(K.box(f"headlamp_reflector_{sn}", (NOSE_X + 0.004, NOSE_X + 0.012), (s * 0.465, s * 0.685), (0.815, 0.945), REFLECTOR), pb(tub), sub=True)
    box_lamp(f"low_{sn}", (NOSE_X + 0.014, NOSE_X + 0.032), (s * 0.47, s * 0.68), (0.82, 0.94), GLASS_LAMP, pb(tub), (1, 0, 0))
    box_lamp(f"turn_F{sn}", (NOSE_X - 0.15, NOSE_X + 0.01), (s * 0.70, s * 0.745), (0.83, 0.93), GLASS_AMBER, pb(tub), (0.3, s, 0))     # wraps the corner
    box_lamp(f"park_{sn}", (BUMPER_X - 0.004, BUMPER_X + 0.012), (s * 0.50, s * 0.70), (0.58, 0.635), GLASS_AMBER, pb(bumper), (1, 0, 0))
    # rear: tall clusters on the corners [rear], reversing lamps in the bumper
    box_lamp(f"stop_{sn}", (REAR_X - 0.012, REAR_X + 0.035), (s * 0.69, s * 0.79), (0.93, 1.08), GLASS_RED, pb(tub), (-1, 0, 0))
    box_lamp(f"turn_R{sn}", (REAR_X - 0.012, REAR_X + 0.035), (s * 0.69, s * 0.79), (0.80, 0.92), GLASS_AMBER, pb(tub), (-1, 0, 0))
    box_lamp(f"reverse_{sn}", (REAR_BUMPER_X - 0.01, REAR_BUMPER_X + 0.01), (s * 0.58, s * 0.72), (0.56, 0.61), GLASS_LAMP, pb(rear_bumper), (-1, 0, 0))
    # mirrors on the door skin [side]/[front]
    head = Vector((-0.78, s * 0.875, 1.27))
    add(K.join(f"mirror_{sn}", [K.prism("sail", [(-0.62, 1.20), (-0.80, 1.20), (-0.80, 1.30), (-0.70, 1.30)], s * (BELT_HALF_W - 0.01), s * (BELT_HALF_W + 0.03), PLASTIC, axis="y", bev=0.006),
                                K.box("arm", (-0.74, -0.80), (s * (BELT_HALF_W + 0.02), head.y - s * 0.06), (1.22, 1.25), PLASTIC, 0.008),
                                K.prism("shell", K.rounded_rect(0.175, 0.125, 0.045, 6, head.y, head.z), head.x - 0.035, head.x + 0.03, PLASTIC, axis="x", bev=0.008),     # rounded head, wider than tall
                                K.prism("glass", K.rounded_rect(0.155, 0.105, 0.036, 6, head.y, head.z), head.x - 0.040, head.x - 0.034, MIRROR, axis="x")]), f"door_{sn}")
    for door, (x0, x1) in ((f"door_{sn}", FRONT_DOOR_X), (f"rear_door_{sn}", REAR_DOOR_X)):
        bits = [K.box("handle", (x1 + 0.06, x1 + 0.19), (s * (BODY_HALF_W - 0.004), s * (BODY_HALF_W + 0.018)), (1.06, 1.09), PLASTIC, 0.006)]
        bits += [K.box("seam", (xx - 0.004, xx + 0.004), (s * (BODY_HALF_W - 0.002), s * (BODY_HALF_W + 0.004)), (SILL_Z + 0.04, BELT_Z - 0.01), DARK) for xx in (x0, x1)]
        bits += [K.box("rubstrip", (max(x1 + 0.01, AXLE_X[1] + ARCH_R[1] + 0.09), x0 - 0.01), (s * (BODY_HALF_W - 0.002), s * (BODY_HALF_W + 0.012)), (0.80, 0.83), PLASTIC, 0.004)]
        bits += [K.box("belt_trim", (x1 + 0.01, x0 - 0.01), (s * (BELT_HALF_W - 0.005), s * (BELT_HALF_W + 0.012)), (BELT_Z - 0.01, BELT_Z + 0.02), DARK, 0.004)]
        add(K.join(f"{door}_furniture", bits), door)
    bits = [K.box("rubstrip", (x0, x1), (s * (BODY_HALF_W - 0.002), s * (BODY_HALF_W + 0.012)), (0.80, 0.83), PLASTIC, 0.004) for x0, x1 in ((AXLE_X[1] - ARCH_R[1] - 0.09, REAR_X + 0.08),)]     # behind the rear arch; ahead of it the arches leave no room
    bits += [K.box("crease", (x0, x1), (s * (BODY_HALF_W - 0.002), s * (BODY_HALF_W + 0.005)), (1.005, 1.015), PAINT, 0.002) for x0, x1 in ((0.50, REAR_X + 0.08),)]
    bits += [K.box("filler", (-2.95, -2.80), (s * (BODY_HALF_W - 0.002), s * (BODY_HALF_W + 0.006)), (0.92, 1.05), PAINT, 0.01)] if s > 0 else []
    add(K.join(f"side_trim_{sn}", bits), pb(tub))
add(K.join("wipers", [K.tube("w", [(sx(1.25) + 0.02, y, 1.25), (sx(1.28) + 0.01, y - 0.34, 1.29)], 0.006, DARK, 6) for y in (0.45, -0.08)] +
           [K.cyl("pivot", (sx(1.24) - 0.01, y, 1.23), (sx(1.24) + 0.03, y, 1.25), 0.012, DARK, 8) for y in (0.45, -0.08)] +
           [K.box("cowl_vent", (COWL[0] + 0.01, COWL[0] + 0.07), (-0.60, 0.60), (COWL[1] - 0.012, COWL[1] + 0.004), PLASTIC, 0.003)]), pb(tub))
add(K.tube("tailgate_wiper", [(REAR_X - 0.016, 0.0, 1.15), (rx(1.40) - 0.016, -0.32, 1.40)], 0.006, DARK, 6), "tailgate")
add(K.join("antenna", [K.cyl("base", (sx(1.30) - 0.06, 0.76, 1.28), (sx(1.30) - 0.06, 0.76, 1.31), 0.012, DARK, 8), K.cyl("mast", (sx(1.30) - 0.06, 0.76, 1.30), (sx(1.30) - 0.30, 0.80, 2.05), 0.003, STEEL, 6)]), pb(tub))


def lettering(name, text, centre, size, spread, facing, mat, depth=0.006, up=(0, 0, 1)):
    """Raised capitals. facing = +1 reads from the front of the vehicle, -1 from behind."""
    out = []
    u = Vector(up).normalized()
    n = Vector((facing, 0, 0))
    n = (n - u * n.dot(u)).normalized()
    r = u.cross(n)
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


# the game's own make: across the tailgate, small on the grille's centre bar
add(K.join("tailgate_trim", [K.box("plate_recess", (REAR_X - 0.005, REAR_X + 0.01), (-0.26, 0.26), (0.84, 0.99), DARK, 0.006),
                             K.box("garnish", (REAR_X - 0.012, REAR_X + 0.006), (-0.66, 0.66), (1.10, 1.17), PLASTIC, 0.006),
                             K.box("handle", (REAR_X - 0.02, REAR_X + 0.004), (-0.09, 0.09), (1.02, 1.05), PLASTIC, 0.005),
                             K.cyl("lock", (REAR_X - 0.02, 0.15, 1.035), (REAR_X + 0.002, 0.15, 1.035), 0.012, CHROME, 12)]), "tailgate")
add(lettering("brand_letters_rear", BRAND, (REAR_X - 0.014, 0.0, 1.135), 0.05, 0.42, -1, CHROME, 0.004), "tailgate")
add(lettering("brand_letters", BRAND, (NOSE_X + 0.034, 0.0, 0.880), 0.022, 0.13, 1, PLASTIC, 0.003), pb(tub))

# =============================================================================================== ENGINE BAY
# A four-cylinder in line on rubber mounts, everything an open bonnet shows. On its own bone so the game can shake it.
rig.bone("engine", (0.05, 0, 0.78), "frame", note="engine and gearbox front on their mounts: the game rocks it with the revs and the starter")
eng = [K.box("block", (-0.35, 0.30), (-0.17, 0.13), (0.52, 0.86), ENGINE, 0.03),
       K.box("head", (-0.33, 0.28), (-0.16, 0.12), (0.86, 0.98), ALU, 0.02),
       K.box("cam_cover", (-0.30, 0.25), (-0.13, 0.09), (0.98, 1.04), PLASTIC, 0.025),
       K.box("sump", (-0.25, 0.25), (-0.15, 0.13), (0.44, 0.53), ENGINE, 0.02)]
eng += [K.cyl("plug", (x, -0.02, 1.03), (x, -0.02, 1.06), 0.012, HOSE, 8) for x in (-0.20, -0.07, 0.06, 0.19)]
eng += [K.tube("plug_lead", [(x, -0.02, 1.06), (x, 0.05, 1.08), (-0.30, 0.10, 1.05)], 0.004, HOSE, 6) for x in (-0.20, -0.07, 0.06, 0.19)]
eng += [K.box("intake_plenum", (-0.28, 0.24), (0.13, 0.27), (0.86, 1.00), ALU, 0.03)] + [K.tube("runner", [(x, 0.12, 0.90), (x, 0.20, 0.94), (x, 0.22, 0.99)], 0.022, ALU, 10) for x in (-0.20, -0.07, 0.06, 0.19)]
eng += [K.tube("exhaust_manifold", [(x, -0.17, 0.90), (x, -0.24, 0.85), (0.0, -0.27, 0.70), (0.05, -0.28, 0.55)], 0.022, STEEL, 8) for x in (-0.20, -0.07, 0.06, 0.19)]
eng += [K.box("heat_shield", (-0.27, 0.23), (-0.30, -0.28), (0.72, 0.95), ALU, 0.004)]
eng += [K.cyl("pulley_crank", (0.30, 0.0, 0.62), (0.33, 0.0, 0.62), 0.085, DARK, 20), K.cyl("pulley_water", (0.30, 0.0, 0.82), (0.33, 0.0, 0.82), 0.06, DARK, 18),
        K.cyl("alternator", (0.20, -0.20, 0.88), (0.32, -0.20, 0.88), 0.065, ALU, 16), K.cyl("pulley_alt", (0.31, -0.20, 0.88), (0.34, -0.20, 0.88), 0.03, DARK, 12),
        K.tube("belt", [(0.33, 0.0, 0.535), (0.33, -0.21, 0.85), (0.33, -0.17, 0.92), (0.33, 0.0, 0.88), (0.33, 0.07, 0.62)], 0.006, HOSE, 6, closed=True),
        K.cyl("fan", (0.34, 0.0, 0.82), (0.36, 0.0, 0.82), 0.19, PLASTIC, 7), K.cyl("fan_hub", (0.33, 0.0, 0.82), (0.38, 0.0, 0.82), 0.04, DARK, 12),
        K.cyl("dipstick", (-0.10, 0.17, 0.75), (-0.12, 0.20, 1.05), 0.005, STEEL, 6), K.lathe("dip_ring", [(-0.006, 0.0), (-0.004, 0.018), (0.004, 0.018), (0.006, 0.0)], NEEDLE, origin=(-0.12, 0.20, 1.06), axis=(0, 0, 1), seg=12),
        K.cyl("oil_cap", (0.05, -0.03, 1.04), (0.05, -0.03, 1.07), 0.025, NEEDLE, 14)]
add(K.join("engine_block", eng), "engine")
bay = [K.box("radiator", (0.50, 0.54), (-0.36, 0.36), (0.58, 1.00), ALU, 0.006), K.box("rad_core", (0.495, 0.505), (-0.33, 0.33), (0.61, 0.97), DARK),
       K.box("rad_tank_top", (0.49, 0.55), (-0.37, 0.37), (0.99, 1.02), PLASTIC, 0.008), K.box("shroud", (0.42, 0.50), (-0.30, 0.30), (0.62, 0.99), PLASTIC, 0.01),
       K.tube("hose_top", [(0.50, 0.18, 0.98), (0.42, 0.10, 0.96), (0.33, 0.0, 0.92)], 0.022, HOSE, 10), K.tube("hose_bottom", [(0.50, -0.25, 0.64), (0.40, -0.12, 0.60), (0.30, -0.05, 0.66)], 0.022, HOSE, 10),
       K.box("battery", (0.20, 0.42), (0.44, 0.62), (0.80, 1.00), BLACK, 0.012), K.cyl("terminal_pos", (0.38, 0.48, 1.00), (0.38, 0.48, 1.02), 0.009, NEEDLE, 8), K.cyl("terminal_neg", (0.24, 0.48, 1.00), (0.24, 0.48, 1.02), 0.009, DARK, 8),
       K.box("battery_tray", (0.18, 0.44), (0.42, 0.64), (0.77, 0.80), FRAME_BLACK, 0.004), K.box("battery_clamp", (0.30, 0.32), (0.43, 0.63), (1.00, 1.012), STEEL),
       K.box("air_box", (-0.05, 0.32), (-0.66, -0.36), (0.82, 1.00), PLASTIC, 0.02), K.tube("air_duct", [(-0.05, -0.50, 0.93), (-0.20, -0.40, 0.98), (-0.30, -0.10, 1.00), (-0.25, 0.15, 0.97)], 0.045, HOSE, 12),
       K.cyl("clip_a", (0.10, -0.66, 0.99), (0.10, -0.68, 0.99), 0.012, STEEL, 8), K.cyl("clip_b", (0.25, -0.66, 0.99), (0.25, -0.68, 0.99), 0.012, STEEL, 8),
       K.cyl("washer_bottle", (0.35, -0.60, 0.80), (0.35, -0.60, 0.98), 0.07, M("bottle_white", (0.85, 0.85, 0.80), 0.4, mud=0), 16),
       K.cyl("coolant_bottle", (0.40, 0.33, 0.88), (0.40, 0.33, 0.99), 0.05, M("bottle_white", (0.85, 0.85, 0.80), 0.4, mud=0), 14),
       K.cyl("brake_master", (-0.33, 0.42, 1.02), (-0.18, 0.42, 1.02), 0.04, ALU, 14), K.cyl("brake_booster", (-0.40, 0.42, 1.02), (-0.34, 0.42, 1.02), 0.12, DARK, 24),
       K.cyl("brake_fluid", (-0.25, 0.42, 1.06), (-0.25, 0.42, 1.10), 0.03, M("bottle_white", (0.85, 0.85, 0.80), 0.4, mud=0), 12),
       K.box("fuse_box", (-0.30, -0.10), (-0.70, -0.58), (0.92, 1.03), BLACK, 0.01),
       K.box("strut_brace", (-0.38, -0.34), (-0.70, 0.70), (1.04, 1.06), FRAME_BLACK, 0.004)]
bay += [K.tube("wiring", [(-0.38, -0.55, 0.98), (-0.20, -0.45, 1.00), (0.10, -0.30, 1.01), (0.20, 0.40, 0.98)], 0.008, HOSE, 6),
        K.tube("heater_hoses", [(-0.38, 0.05, 0.92), (-0.30, 0.0, 0.88), (-0.15, -0.05, 0.84)], 0.014, HOSE, 8)]
for s in (1, -1):        # inner wings and the shock towers
    bay += [K.box("inner_wing", (-0.40, 0.55), (s * 0.70, s * 0.74), (0.93, 1.04), PAINT_IN, 0.006), K.cyl("tower", (0.0, s * 0.64, 0.95), (0.0, s * 0.64, 1.03), 0.075, PAINT_IN, 16)]
add(K.join("engine_bay", bay), pb(tub))
add(K.join("engine_mounts", [K.box("mount", (x - 0.04, x + 0.04), (s * 0.15, s * (RAIL_Y - 0.02)), (0.53, 0.60), RUBBER, 0.006) for x in (0.05,) for s in (1, -1)]), "frame")

# =============================================================================================== INTERIOR (first person)
FLOOR_Z = 0.62
IN_W = BELT_HALF_W - 0.045            # inner half-width at the waist
floor = K.join("cab_floor", [well_cut(K.box("floor", (-0.45, REAR_X + 0.06), (-IN_W, IN_W), (FLOOR_Z - 0.03, FLOOR_Z), PAINT_IN, 0.004)),
                             K.prism("tunnel", [(-0.45, 0.15), (-1.95, 0.15), (-1.95, 0.0), (-0.45, 0.0)], 0, 1, PAINT_IN) if False else K.box("tunnel", (-0.45, -1.95), (-0.15, 0.15), (FLOOR_Z, FLOOR_Z + 0.17), PAINT_IN, 0.05),
                             K.box("firewall", (-0.45, -0.42), (-IN_W, IN_W), (FLOOR_Z, 1.22), PAINT_IN, 0.004),
                             K.box("toe_board", (-0.44, -0.58), (-IN_W, IN_W), (FLOOR_Z, FLOOR_Z + 0.12), PAINT_IN, 0.02)])
add(floor, "body")
for x, r, s in WELLS:     # the wells' liners: a trimmed hump in the cabin over the rear wheels, bay paint in front
    add(wheel_tub(f"wheel_tub_{'F' if x == AXLE_X[0] else 'R'}{'L' if s > 0 else 'R'}", x, r, s, PAINT_IN if x == AXLE_X[0] else TRIM), "body")
mats = [K.box("mat", (-0.60, -1.40), (s * 0.18, s * 0.66), (FLOOR_Z, FLOOR_Z + 0.008), FLOORMAT, 0.004) for s in (1, -1)]
mats += [K.box("mat_rear", (-1.75, -2.10), (s * 0.18, s * 0.66), (FLOOR_Z, FLOOR_Z + 0.008), FLOORMAT, 0.004) for s in (1, -1)]
mats += [well_cut(K.box("cargo_mat", (-2.80, REAR_X + 0.08), (-0.55, 0.55), (FLOOR_Z, FLOOR_Z + 0.01), FLOORMAT, 0.004))]
mats += [K.box("carpet_tunnel", (-0.45, -1.95), (-0.16, 0.16), (FLOOR_Z + 0.17, FLOOR_Z + 0.175), FLOORMAT, 0.02)]
add(K.join("floor_mats", mats), pb(floor))
add(K.join("tie_downs", [K.tube("loop", [(x - 0.03, s * y, FLOOR_Z + 0.01), (x, s * y, FLOOR_Z + 0.05), (x + 0.03, s * y, FLOOR_Z + 0.01)], 0.006, STEEL, 6) for x, y in ((-2.85, 0.28), (-3.45, 0.54)) for s in (1, -1)]), pb(floor))

# headliner, pillars, visors, mirror
lin = [K.box("headliner", (SCREEN_TOP[0] - 0.06, REAR_X + 0.10), (-(ROOF_HALF_W - 0.06), ROOF_HALF_W - 0.06), (ROOF_Z - 0.06, ROOF_Z - 0.045), HEADLINER, 0.02)]
for s in (1, -1):
    lin += [K.tube("a_pillar", [(sx(1.25) - 0.03, s * (GREEN(1.25) - 0.03), 1.25), (sx(1.62) - 0.03, s * (GREEN(1.62) - 0.03), 1.62)], 0.035, TRIM, 8),
            K.box("b_pillar", (FRONT_DOOR_X[1] - 0.01, REAR_DOOR_X[0] + 0.01), (s * (GREEN(1.4) - 0.05), s * (GREEN(1.4) - 0.02)), (FLOOR_Z + 0.05, ROOF_Z - 0.05), TRIM, 0.01),
            K.box("c_pillar", (REAR_DOOR_X[1] - 0.01, -2.40), (s * (GREEN(1.4) - 0.05), s * (GREEN(1.4) - 0.02)), (BELT_Z - 0.05, ROOF_Z - 0.05), TRIM, 0.01),
            well_cut(K.box("quarter_trim", (-2.30, REAR_X + 0.06), (s * (IN_W - 0.02), s * IN_W), (FLOOR_Z + 0.02, BELT_Z + 0.02), TRIM, 0.01)),
            K.box("visor", (sx(1.62) - 0.04, sx(1.62) - 0.14), (s * 0.16, s * 0.50), (ROOF_Z - 0.066, ROOF_Z - 0.056), HEADLINER, 0.004),
            K.tube("grab", [(-1.55, s * (GREEN(1.55) - 0.04), 1.58), (-1.55, s * (GREEN(1.6) - 0.07), 1.61), (-1.30, s * (GREEN(1.6) - 0.07), 1.61), (-1.30, s * (GREEN(1.55) - 0.04), 1.58)], 0.011, TRIM, 6),
            K.box("dome_lamp", (-1.75, -1.90), (-0.08, 0.08), (ROOF_Z - 0.07, ROOF_Z - 0.055), GLASS_LAMP, 0.01)]
lin += [K.box("mirror_mount", (sx(1.60) - 0.03, sx(1.60) - 0.06), (-0.02, 0.02), (1.55, 1.61), BLACK, 0.006),
        K.box("rear_mirror", (sx(1.56) - 0.06, sx(1.56) - 0.09), (-0.13, 0.13), (1.52, 1.58), BLACK, 0.012),
        K.box("rear_mirror_glass", (sx(1.56) - 0.091, sx(1.56) - 0.095), (-0.12, 0.12), (1.525, 1.575), MIRROR)]
add(K.join("cabin_trim", lin), pb(floor))

# door cards: armrest, pull, handle, window winder, lock knob, map pocket, speaker grille
for s, sn in ((1, "L"), (-1, "R")):
    for door, (x0, x1) in ((f"door_{sn}", FRONT_DOOR_X), (f"rear_door_{sn}", REAR_DOOR_X)):
        y_in = s * (BODY_HALF_W - 0.045)
        yy = lambda d: s * (BODY_HALF_W - 0.045 - d)
        card = [well_cut(K.box("card", (x0 - 0.03, x1 + 0.03), (y_in, yy(0.02)), (SILL_Z + 0.07, BELT_Z - 0.01), TRIM, 0.015)),
                K.box("card_insert", (x0 - 0.10, x1 + 0.10), (yy(0.02), yy(0.026)), (0.86, 1.08), CLOTH, 0.01),
                K.box("cap", (x0 - 0.03, x1 + 0.03), (y_in + s * 0.01, yy(0.05)), (BELT_Z - 0.03, BELT_Z + 0.005), DASH, 0.012),
                K.box("armrest", (x1 + 0.08, x1 + 0.42), (yy(0.02), yy(0.085)), (0.93, 0.98), VINYL, 0.018),
                K.box("pull_cup", (x1 + 0.12, x1 + 0.26), (yy(0.05), yy(0.07)), (0.985, 1.03), DASH, 0.01),
                K.box("handle_bezel", (x0 - 0.10, x0 - 0.20), (yy(0.02), yy(0.03)), (1.06, 1.10), CHROME, 0.006),
                K.cyl("lock_knob", (x0 - 0.22, yy(0.01), BELT_Z - 0.03), (x0 - 0.22, yy(0.01), BELT_Z + 0.02), 0.006, BLACK, 8),
                well_cut(K.box("pocket", (x0 - 0.06, x1 + 0.06), (yy(0.02), yy(0.06)), (0.68, 0.78), DASH, 0.01)),
                K.cyl("speaker", (x0 - 0.16, yy(0.02), 0.73), (x0 - 0.16, yy(0.028), 0.73), 0.065, BLACK, 20)]
        wc = Vector((x1 + 0.30 if door.startswith("door") else x1 + 0.25, yy(0.03), 1.04))
        card += [K.cyl("winder_hub", tuple(wc), tuple(wc + Vector((0, -s * 0.025, 0))), 0.018, CHROME, 12),
                 K.box("winder_arm", (wc.x - 0.008, wc.x + 0.008), (wc.y - s * 0.02, wc.y - s * 0.03), (wc.z - 0.085, wc.z), CHROME, 0.004),
                 K.cyl("winder_knob", (wc.x, wc.y - s * 0.03, wc.z - 0.08), (wc.x, wc.y - s * 0.06, wc.z - 0.08), 0.011, BLACK, 10)]
        add(K.join(f"{door}_card", card), door)

# seats: shaped cushions with side bolsters, reclined backs, headrests on posts; cloth centres, vinyl sides
SEAT_Y = 0.37
SEAT_H = 0.905                        # cushion top
SEAT_BACK_X = -1.50


def seat(name, y, xf, xb, top, recline_deg=16.0, width=0.50, headrest=True):
    hw = width / 2
    parts = [K.box("cushion", (xf, xb), (y - hw + 0.06, y + hw - 0.06), (top - 0.10, top - 0.02), CLOTH, 0.03)]
    parts += [K.box("bolster", (xf + 0.02, xb), (y + side * (hw - 0.07), y + side * hw), (top - 0.10, top + 0.01), VINYL, 0.03) for side in (1, -1)]
    parts += [K.box("front_roll", (xf, xf - 0.07), (y - hw + 0.02, y + hw - 0.02), (top - 0.12, top - 0.005), VINYL, 0.03)]
    parts += [K.box("pleat", (xf - 0.03, xb - 0.01), (y + d - 0.004, y + d + 0.004), (top - 0.02, top - 0.014), VINYL, 0.002) for d in (-0.09, 0.0, 0.09) if abs(d) < hw - 0.10]     # piped pleats, front to back
    back = [K.box("back", (xb + 0.02, xb - 0.10), (y - hw + 0.06, y + hw - 0.06), (top, top + 0.55), CLOTH, 0.03)]
    back += [K.box("back_bolster", (xb + 0.03, xb - 0.11), (y + side * (hw - 0.08), y + side * hw), (top, top + 0.50), VINYL, 0.03) for side in (1, -1)]
    back += [K.box("pleat", (xb + 0.02, xb + 0.026), (y - hw + 0.07, y + hw - 0.07), (top + z - 0.004, top + z + 0.004), VINYL, 0.002) for z in (0.14, 0.27, 0.40)]     # and across the back
    back += [K.box("back_shell", (xb - 0.10, xb - 0.12), (y - hw + 0.01, y + hw - 0.01), (top, top + 0.55), DASH, 0.01)]
    if headrest:
        back += [K.box("headrest", (xb - 0.02, xb - 0.12), (y - 0.13, y + 0.13), (top + 0.56, top + 0.72), VINYL, 0.035)]     # clear of the headliner
        back += [K.cyl("post", (xb - 0.07, y + side * 0.07, top + 0.50), (xb - 0.07, y + side * 0.07, top + 0.58), 0.006, CHROME, 8) for side in (1, -1)]
    b = K.join(name + "_back", back)
    K.transform(b, K.rot_about((xb, y, top), (0, 1, 0), math.radians(-recline_deg)))
    base = [well_cut(K.box("riser", (xf - 0.04, xb + 0.02), (y - hw + 0.08, y + hw - 0.08), (FLOOR_Z, top - 0.10), DARK, 0.01))]
    base += [K.box("rail", (xf + 0.05, xb - 0.05), (y + side * 0.17 - 0.015, y + side * 0.17 + 0.015), (FLOOR_Z, FLOOR_Z + 0.03), STEEL, 0.003) for side in (1, -1)]
    return K.join(name, parts + [b] + base)


seats = [seat("seat_driver", SEAT_Y, -1.02, SEAT_BACK_X, SEAT_H), seat("seat_passenger", -SEAT_Y, -1.02, SEAT_BACK_X, SEAT_H)]
seats += [seat("bench_rear", 0.0, -2.00, -2.42, SEAT_H - 0.02, recline_deg=20.0, width=1.30, headrest=False)]
seats += [K.box("bench_headrest", (-2.55, -2.62), (y - 0.12, y + 0.12), (1.42, 1.56), VINYL, 0.03) for y in (0.42, 0.0, -0.42)]     # on posts, clear of the headliner
seats += [K.cyl("bench_post", (-2.585, y + d, 1.33), (-2.585, y + d, 1.43), 0.006, CHROME, 8) for y in (0.42, 0.0, -0.42) for d in (-0.07, 0.07)]
for s in (1, -1):     # belts down the B-pillars, buckles by the cushions
    seats += [K.tube("belt", [(FRONT_DOOR_X[1] + 0.01, s * (GREEN(1.5) - 0.06), 1.52), (SEAT_BACK_X + 0.08, s * (SEAT_Y + 0.10), 1.25), (SEAT_BACK_X + 0.12, s * (SEAT_Y - 0.20), SEAT_H - 0.02)], 0.004, BLACK, 4),
              K.box("buckle", (SEAT_BACK_X + 0.10, SEAT_BACK_X + 0.16), (s * 0.13, s * 0.15), (SEAT_H - 0.04, SEAT_H + 0.06), BLACK, 0.006)]
add(K.join("seats", seats), pb(floor))

# dashboard: a padded top over a full-width face, the instruments under their own hood in front of the driver,
# the centre stack with vents, radio, heater and switches, the glovebox in front of the passenger
DASH_W = IN_W - 0.02
dash_body = K.prism("dash_body", [(-0.44, 0.92), (-0.44, 1.215), (-0.56, 1.245), (-0.74, 1.27), (-0.80, 1.262), (-0.835, 1.235), (-0.845, 1.12), (-0.80, 1.00), (-0.70, 0.93)], -DASH_W, DASH_W, DASH, axis="y", bev=0.012)
boolean(dash_body, K.box("cluster_recess", (-0.70, -0.95), (SEAT_Y - 0.225, SEAT_Y + 0.225), (1.125, 1.30), DASH, 0.02))     # the instruments sit back in the dash
dash = [dash_body,
        K.prism("dash_top", [(-0.45, 1.217), (-0.56, 1.247), (-0.74, 1.272), (-0.80, 1.264), (-0.79, 1.26), (-0.74, 1.266), (-0.56, 1.241), (-0.45, 1.211)], -DASH_W + 0.01, DASH_W - 0.01, DASH_TOP, axis="y"),
        K.box("defrost_vent", (-0.50, -0.60), (-0.55, 0.55), (1.247, 1.252), BLACK, 0.004)]
# instrument hood (binnacle) and its recessed face
dash += [K.prism("hood", [(-0.66, 1.25), (-0.66, 1.335), (-0.80, 1.352), (-0.88, 1.335), (-0.88, 1.315), (-0.80, 1.325), (-0.72, 1.30), (-0.72, 1.23)], SEAT_Y - 0.24, SEAT_Y + 0.24, DASH, axis="y", bev=0.01),
         K.box("cluster_face", (-0.72, -0.748), (SEAT_Y - 0.22, SEAT_Y + 0.22), (1.13, 1.295), BLACK, 0.006)]     # behind the dials (they lean back toward the eyes, so the face sits clear of their upper edge). No lens: in the game a pane over the dials reads as a grey board
# centre stack: two square vents, radio, heater panel with three knobs and sliders, a row of switches, ashtray
dash += [K.box("stack", (-0.83, -0.86), (-0.17, 0.17), (0.88, 1.20), DASH_INSERT, 0.01)]
for y in (-0.09, 0.09):
    dash += [K.box("vent", (-0.855, -0.87), (y - 0.07, y + 0.07), (1.10, 1.18), BLACK, 0.006)] + [K.box("vane", (-0.865, -0.875), (y - 0.065, y + 0.065), (1.11 + 0.017 * k, 1.115 + 0.017 * k), DASH_INSERT) for k in range(4)]
for s in (1, -1):    # side vents at the ends of the dash
    yv = s * (DASH_W - 0.09)
    dash += [K.cyl("side_vent", (-0.83, yv, 1.17), (-0.855, yv, 1.17), 0.045, BLACK, 18), K.box("side_vane", (-0.852, -0.858), (yv - 0.04, yv + 0.04), (1.165, 1.175), DASH_INSERT)]
dash += [K.box("radio", (-0.855, -0.875), (-0.12, 0.12), (1.03, 1.08), BLACK, 0.004), K.box("radio_window", (-0.874, -0.877), (-0.05, 0.05), (1.045, 1.065), M("radio_display", (0.05, 0.2, 0.15), 0.3, mud=0, emission=((0.3, 1.0, 0.7), 0.4)))]
dash += [K.cyl("radio_knob", (-0.875, y, 1.055), (-0.895, y, 1.055), 0.012, SWITCH, 12) for y in (-0.095, 0.095)]
dash += [K.box("heater_panel", (-0.855, -0.87), (-0.13, 0.13), (0.93, 1.01), BLACK, 0.004)] + [K.cyl("heater_knob", (-0.87, y, 0.97), (-0.895, y, 0.97), 0.02, SWITCH, 16) for y in (-0.08, 0.0, 0.08)]
dash += [K.box("switch", (-0.86, -0.88), (y - 0.012, y + 0.012), (0.90, 0.92), SWITCH, 0.003) for y in (-0.10, -0.065, -0.03, 0.03, 0.065, 0.10)]
dash += [K.box("ashtray", (-0.85, -0.865), (-0.10, 0.10), (0.885, 0.90), DASH_INSERT, 0.004)]
# glovebox and the passenger's grab handle, knee bolsters, the column shroud
dash += [K.box("glovebox", (-0.845, -0.86), (-DASH_W + 0.10, -0.25), (0.98, 1.13), DASH_INSERT, 0.01), K.box("glove_latch", (-0.86, -0.87), (-0.50, -0.42), (1.10, 1.12), CHROME, 0.003),
         K.box("knee_bolster", (-0.79, -0.82), (0.17, DASH_W - 0.05), (0.92, 1.03), DASH, 0.02)]
dash += [K.box("hazard_switch", (-0.876, -0.886), (0.135, 0.165), (1.21, 1.235), M("hazard_red", (0.6, 0.02, 0.02), 0.4, mud=0), 0.004)]
dash += [K.box("speaker_grille", (-0.52, -0.60), (s * (DASH_W - 0.20), s * (DASH_W - 0.05)), (1.235, 1.24), BLACK, 0.004) for s in (1, -1)]
add(K.join("dashboard", dash), pb(floor))
# centre console on the tunnel: cup holders, coin tray, the levers come up through its boots
console = [K.box("console", (-0.88, -1.55), (-0.13, 0.13), (FLOOR_Z + 0.17, FLOOR_Z + 0.30), DASH, 0.03),
           K.box("cupholder", (-1.30, -1.45), (-0.08, 0.08), (FLOOR_Z + 0.295, FLOOR_Z + 0.30), BLACK, 0.005),
           K.box("tray", (-1.46, -1.54), (-0.10, 0.10), (FLOOR_Z + 0.30, FLOOR_Z + 0.36), DASH, 0.02)]
add(K.join("console", console), pb(floor))

# instruments: four dials behind the lens, in a row under the hood, facing the driver's eyes
TEXDIR = os.path.join(OUT, "textures")
os.makedirs(TEXDIR, exist_ok=True)
EYE = Vector((-1.43, SEAT_Y, 1.47))
faces = []
for bone, y, z, rad, label, lo, hi, step, minor, red, unit, sweep in (
        ("needle_speed", SEAT_Y - 0.085, 1.212, 0.062, "", 0, 180, 20, 2, None, "km/h", 270.0),
        ("needle_tacho", SEAT_Y + 0.085, 1.212, 0.062, "x1000", 0, 6, 1, 5, 4.6, "r/min", 270.0),
        ("needle_fuel", SEAT_Y - 0.185, 1.20, 0.030, "F", 0, 1, 0.5, 2, None, "", 180.0),
        ("needle_coolant", SEAT_Y + 0.185, 1.20, 0.030, "H", 40, 120, 40, 4, 105, "", 180.0)):
    pc = Vector((-0.772, y, z))
    F_N = (EYE - Vector((-0.772, SEAT_Y, 1.21))).normalized()   # the cluster faces the eyes as one (the game turns every needle about one axis)
    F_U = (Vector((0, 0, 1)) - F_N * F_N.z).normalized()
    F_R = F_U.cross(F_N).normalized()
    path = K.dial_texture(os.path.join(TEXDIR, f"dial_{bone[7:]}.png"), label, lo, hi, step, minor, red, unit, size=256, numbers=rad > 0.04, sweep=sweep)
    faces.append(K.image_disc(f"dial_{bone[7:]}", tuple(pc + F_N * 0.002), F_R, F_U, rad, path, glow=0.3))
    a0 = math.radians(90.0 + sweep / 2.0)
    d_ = F_R * math.cos(a0) + F_U * math.sin(a0)
    w_ = F_N.cross(d_).normalized()
    p0 = pc + F_N * 0.006
    vs = [p0 - d_ * (rad * 0.18) + w_ * 0.0025, p0 - d_ * (rad * 0.18) - w_ * 0.0025, p0 + d_ * rad * 0.84 - w_ * 0.001, p0 + d_ * rad * 0.84 + w_ * 0.001]
    vs += [q + F_N * 0.002 for q in vs]
    rig.bone(bone, tuple(p0), "body", axis=tuple(F_N), limits=dict(sweep_deg=(-sweep, 0)), note=f"gauge needle: 0 = minimum ({lo:g}), -{sweep:g} deg = maximum ({hi:g})")
    add(K.join(bone + "_pointer", [K.mesh_obj(bone, [tuple(q) for q in vs], [(0, 1, 2, 3), (7, 6, 5, 4), (0, 4, 5, 1), (1, 5, 6, 2), (2, 6, 7, 3), (3, 7, 4, 0)], NEEDLE),
                                   K.cyl("cap", tuple(pc + F_N * 0.002), tuple(pc + F_N * 0.010), rad * 0.12, DARK, 10)]), bone)
# warning lamps in a row under the dials, each with its symbol (the game lights them by name: tell_<function>)
TELL_ROW = ("turn_left", "high_beam", "oil", "charge", "park_brake", "coolant", "turn_right")
for k, nm in enumerate(TELL_ROW):
    pc = Vector((-0.773, SEAT_Y, 1.139)) + F_R * (-0.135 + 0.045 * k)
    add(K.tell_face(f"tell_{nm}", nm, tuple(pc + F_N * 0.002), F_R, F_U, 0.017, 0.017, TEXDIR), "body", sub=True)
    faces.append(K.box("tell_well", (-0.746, pc.x + 0.004), (pc.y - 0.0115, pc.y + 0.0115), (pc.z - 0.0115, pc.z + 0.0115), BLACK, 0.002))     # its little well back to the face
add(K.join("instrument_faces", faces), "body", sub=True)

# steering: a column under a shroud, a three-spoke wheel with a padded boss; stalks either side
SW_C, SW_TILT = Vector((-1.02, SEAT_Y, 1.125)), math.radians(64)
ax = Vector((-math.sin(SW_TILT), 0, math.cos(SW_TILT)))          # points at the driver's chest
add(K.join("steering_column", [K.cyl("column", tuple(SW_C - ax * 0.03), (-0.62, SEAT_Y, 0.98), 0.022, DASH, 10),
                               K.cyl("shroud", tuple(SW_C - ax * 0.07), tuple(SW_C - ax * 0.20), 0.055, DASH, 14, r1=0.065)]), "body")
rig.bone("steering_wheel", tuple(SW_C), "body", axis=tuple(ax), limits=dict(turns=3.6), note="steering wheel: rotate about `axis`")
u = ax.cross(Vector((0, 1, 0))).normalized()
v = Vector((0, 1, 0))
R_SW = 0.19
rim_pts = [tuple(SW_C + (u * math.cos(2 * math.pi * k / 40) + v * math.sin(2 * math.pi * k / 40)) * R_SW) for k in range(40)]
sw = [K.tube("rim", rim_pts, 0.0145, GRIP, 12, closed=True)]
sw += [K.lathe("boss", [(-0.05, 0.0), (-0.05, 0.055), (-0.02, 0.075), (0.012, 0.07), (0.025, 0.05), (0.03, 0.0)], DASH, origin=tuple(SW_C), axis=tuple(ax), seg=20)]
sw += [K.tube("spoke", [tuple(SW_C - ax * 0.02 + (u * math.cos(a) + v * math.sin(a)) * 0.06), tuple(SW_C - ax * 0.008 + (u * math.cos(a) + v * math.sin(a)) * R_SW)], 0.011, DASH, 8) for a in (math.radians(0), math.radians(90), math.radians(270))]
sw += [lettering("boss_letters", BRAND, tuple(SW_C + ax * 0.031), 0.014, 0.05, -1, CHROME, 0.0015, up=tuple(-u))]
add(K.join("steering_wheel_rim", sw), "steering_wheel")
for name, side in (("stalk_turn", 1), ("stalk_wiper", -1)):
    p0 = SW_C - ax * 0.12 + v * side * 0.05
    rig.bone(name, tuple(p0), "body", axis=(0, 0, 1), limits=dict(flick_deg=(-10, 10)), note="column stalk")
    add(K.tube(name + "_arm", [tuple(p0), tuple(p0 + v * side * 0.13 + u * 0.01)], 0.006, DASH, 8), name)
for name, pos, top, knob in (("gear_lever", (-1.12, 0.0, FLOOR_Z + 0.30), (-1.18, 0.0, 1.10), 0.024), ("transfer_lever", (-1.25, -0.06, FLOOR_Z + 0.30), (-1.29, -0.07, 1.02), 0.019)):
    rig.bone(name, pos, "body", axis=(0, 1, 0), limits=dict(fore_deg=(-10, 10), side_deg=(-8, 8)), note=name.replace("_", " ") + " on the console")
    add(K.join(name + "_stick", [K.lathe("boot", [(-0.01, 0.045), (0.03, 0.03), (0.06, 0.016)], RUBBER, origin=pos, axis=(0, 0, 1), seg=12, close_ends=False), K.tube("stick", [pos, top], 0.008, STEEL, 8),
                                 K.lathe("knob", [(-0.02, 0.0), (-0.015, knob * 0.8), (0.0, knob), (0.015, knob * 0.8), (0.02, 0.0)], BLACK, origin=top, axis=(0, 0, 1), seg=12)]), name)
rig.bone("handbrake", (-1.50, 0.0, FLOOR_Z + 0.31), "body", axis=(0, 1, 0), limits=dict(pull_deg=(0, 30)), note="handbrake lever on the console")
add(K.join("handbrake_lever", [K.tube("h", [(-1.50, 0.0, FLOOR_Z + 0.31), (-1.30, 0.0, FLOOR_Z + 0.37)], 0.012, DASH, 8), K.cyl("button", (-1.30, 0.0, FLOOR_Z + 0.37), (-1.28, 0.0, FLOOR_Z + 0.376), 0.008, STEEL, 8)]), "handbrake")
for name, y in (("pedal_clutch", SEAT_Y + 0.17), ("pedal_brake", SEAT_Y + 0.02), ("pedal_throttle", SEAT_Y - 0.14)):
    rig.bone(name, (-0.62, y, 1.00), "body", axis=(0, 1, 0), limits=dict(press_deg=(0, 20)), note="pedal: hinged at the top")
    add(K.join(name + "_arm", [K.box("arm", (-0.64, -0.61), (y - 0.008, y + 0.008), (0.75, 1.00), DARK), K.box("pad", (-0.68, -0.64), (y - 0.035, y + 0.035), (0.70, 0.78), RUBBER, 0.004)]), name)

# =============================================================================================== IMPERFECTION
if os.environ.get("ROUGH", "1") != "0":
    for k, name in enumerate(("body_shell", "front_bumper", "rear_bumper")):
        K.roughen(bpy.data.objects[name], seed=k + 11, wave=0.001, dents=2, dent_depth=0.005)

# =============================================================================================== RIG, DATA, SAVE
arm = rig.build()
meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
lo, hi = Vector((1e9,) * 3), Vector((-1e9,) * 3)
for o in meshes:
    for c in o.bound_box:
        p = o.matrix_world @ Vector(c)
        lo, hi = Vector(map(min, lo, p)), Vector(map(max, hi, p))
tris = sum(len(p.vertices) - 2 for o in meshes for p in o.data.polygons)
tyre = dict(size="31x10.5 R15 (shared tyre mesh, scaled)", free_radius_m=R_FREE, static_radius_m=R_STATIC, section_width_m=TYRE_W, ring_bones=W.SECTORS)
summary = dict(subject="BANZ scout, compact four-door wagon", length_m=round(hi.x - lo.x, 3), width_over_mirrors_m=round(hi.y - lo.y, 3), height_m=round(hi.z - lo.z, 3), front_x=round(hi.x, 3), rear_x=round(lo.x, 3),
               wheelbase_m=WHEELBASE, track_m=list(TRACK), tyre=tyre, objects=len(meshes), bones=len(rig.order), triangles=tris,
               driver_eye=list(EYE), seats=dict(driver=[-1.25, SEAT_Y, SEAT_H], passenger=[-1.25, -SEAT_Y, SEAT_H]))
print(json.dumps(summary, indent=1))
json.dump(dict(frame="+X forward, +Y left, +Z up, metres; origin on the ground under the front axle centre; every bone's rest axes equal the vehicle axes",
               unity="exported FBX is rotated so vehicle +X -> Unity +Z, +Y -> -X, +Z -> +Y",
               wheels={k: dict(bone=v_["bone"], centre=v_["centre"], side=v_["side"], axle=v_["axle"], knuckle=v_["knuckle"], ring_prefix=v_["prefix"], ring_bones=W.SECTORS) for k, v_ in WHEELS.items()},
               tyre=tyre, bones=rig.hierarchy()), open(os.path.join(OUT, "rig_hierarchy.json"), "w"), indent=1)
json.dump(summary, open(os.path.join(OUT, "build_summary.json"), "w"), indent=1)
json.dump(dict(frame="+X forward, +Y left, +Z up, metres", note="lens_<id> is the glass, bulb_<id> the filament", lamps=LAMPS), open(os.path.join(OUT, "lamps.json"), "w"), indent=1)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "banz.blend"))
print("saved", os.path.join(OUT, "banz.blend"))
