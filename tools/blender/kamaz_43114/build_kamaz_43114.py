"""KamAZ-43114 6x6 flatbed truck (1996-on; the direct successor of the KamAZ-4310 / 43101 on the same chassis).

Subject      : KamAZ-43114 with drop-side platform and tilt, as on the manufacturer's overall-dimension sheets.
Look-alikes  : KamAZ-4310 (1981): same 3340+1320 wheelbase and 2010 track, but a low-roof cab without the sleeper
               and its high roof cap, 1220x400-533 tyres, a 210 hp engine, 5 t payload.
               KamAZ-43101: 4310 with a 220 hp engine and 6 t payload, cab with sleeper but low roof.
               KamAZ-43118: longer (3690+1320), 10 t payload. KamAZ-5320/53212: 6x4 road trucks, twin rear tyres.
               None of those is modelled here; nothing is carried over from them (guide rule 4).
References   : drawingdatabase.com/kamaz-43114 -> 43114.jpg (truck four-view) and kamaz-43114.gif (chassis sheet
               43114-0001029-02, 1:25). Kept in ~/refs/kamaz_4310/, never committed. Calibration and measured
               pixels are in reference_43114.example.json.
Frame        : +X forward, +Y left, +Z up, metres, origin on the ground under the front axle centre.
               The drawing shows the laden truck: hubs at the 590 mm static radius, tyres drawn at their free 630 mm.

Run: python build_kamaz_43114.py [out_dir]     (needs the `bpy` module, Blender 5.x; default out_dir is ./out, git-ignored)
"""
import json
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import bpy
from mathutils import Matrix, Vector

import kz_common as K
import kz_wheel as W

OUT = sys.argv[1] if len(sys.argv) > 1 and not sys.argv[1].startswith("-") else os.path.join(
    os.path.dirname(os.path.abspath(__file__)), "out")
OUT = os.path.abspath(OUT)
os.makedirs(OUT, exist_ok=True)

# ----------------------------------------------------------------------------------------------- measured constants
# [dim] = printed dimension on the sheets, [side]/[front]/[rear]/[top] = measured in that view (px -> m, ~6 mm/px).
AXLE_X = (0.0, -3.340, -4.660)        # [dim] 3340 + 1320
TRACK = 2.010                         # [dim]
HUB_Z = W.R_STATIC                    # [dim] Rct = 590; [side] wheel centre lines at z 0.59
FRONT_X = 1.620                       # [dim] front overhang to the bumper face
REAR_X = AXLE_X[2] - 1.570            # [dim] rear overhang -> -6.230
FRAME_TOP = 1.165                     # [dim] chassis sheet 1165 (laden)
FRAME_H = 0.250                       # [side] rail bottom ~0.915
FRAME_HALF_W = 0.4325                 # [dim] chassis sheet 865 over the rails
RAIL_W = 0.070                        # [top] flange 0.367..0.435
CAB_HALF_W = 1.130                    # [front] cab side at the belt line
CAB_FRONT = 1.245                     # [side]/[top] front panel
CAB_REAR = -0.665                     # [side] diff: reference solid to x -0.685 behind the seam line at -0.57
CAB_ROOF = 2.900                      # [side] roof cap top; [dim] 2945 incl. roof lamps at kerb height
FENDER_HALF_W = 1.250                 # [dim] 2500 overall
BED_X0, BED_X1 = -1.380, -6.200       # [side]/[top] platform, 4800 inside [dim]
BED_HALF_W = 1.2125                   # [dim] 2425 over the boards, 2320 inside
BED_FLOOR = 1.525                     # [side] 1570* at kerb height, drawn laden
BOARD_TOP = 1.870                     # [side]
TILT_X0, TILT_X1 = -1.320, -6.350     # [side]
TILT_EAVE, TILT_SHOULDER, TILT_RIDGE = 2.540, 3.035, 3.195   # ridge: 3.18 in the side view, 3.21 in the front view   # [rear]/[front]
SPARE_C = (-0.970, -0.600, 1.845)     # [top] x -0.76..-1.18, y -1.22..+0.02; [side] z 1.22..2.47
STACK_XY = (-0.752, 0.278)            # [side] pipe x -0.685..-0.82; [front]/[rear] y +0.28
STACK_TOP = 3.290                     # [dim] 3290*
BRAND = "FORILLA"                     # the game's own make: lettering on the front panel and the steering-wheel pad (the real truck reads КАМАЗ)
KPI = math.radians(8.0)               # kingpin inclination (KamAZ front drive axle, data sheet value; not on the drawing)

rig = K.Rig("kamaz_43114_rig")
K.reset_scene()

# ----------------------------------------------------------------------------------------------- materials
M = K.material
TEX = os.path.expanduser(os.environ.get("KZ_TEXTURES", "~/refs/polyhaven"))     # CC0 Poly Haven sets; optional


def texset(name, **kw):
    d = {k: os.path.join(TEX, f"{name}_{suffix}.jpg") for k, suffix in (("diffuse", "Diffuse"), ("rough", "Rough"), ("normal", "nor_gl"))}
    return dict(d, **kw) if all(os.path.exists(v) for v in d.values()) else None


PAINT = M("paint_cab", (0.56, 0.085, 0.012), 0.36, dirt=0.9, wear=1.0, coat=0.3, streaks=0.9, mud=1.0, mud_top=2.15, mud_pow=1.9, bump=0.02, bump_scale=220)   # KamAZ orange
PAINT_IN = M("paint_cab_inside", (0.50, 0.08, 0.012), 0.45, dirt=0.6, wear=0.5, mud=0)     # same colour, no road dirt
PAINT_BED = M("paint_bed", (0.105, 0.135, 0.12), 0.5, dirt=0.9, wear=1.0, streaks=0.6, rust=0.5, mud=0.9, mud_top=2.1, mud_pow=1.6)
FRAME_BLACK = M("paint_frame", (0.018, 0.018, 0.019), 0.55, dirt=0.7, rust=0.6, wear=0.6, bump=0.1, bump_scale=90, mud=1.6, mud_top=2.3, mud_pow=1.15)
STEEL = M("steel", (0.30, 0.29, 0.28), 0.42, metal=0.85, dirt=0.8, rust=0.45, mud=1.3, mud_top=2.2, mud_pow=1.3)
RIM_PAINT = M("paint_rim", (0.03, 0.03, 0.032), 0.5, dirt=0.9, rust=0.4, mud=1.0, mud_all_round=True)
DARK = M("dark_metal", (0.028, 0.028, 0.03), 0.5, metal=0.6, dirt=0.6, rust=0.3, mud=1.2, mud_top=2.0, mud_pow=1.4)
RUBBER = M("rubber", (0.012, 0.012, 0.013), 0.80, dirt=1.0, bump=0.12, bump_scale=260, mud=1.0, mud_all_round=True)
RUBBER_FLAP = M("rubber_flap", (0.014, 0.014, 0.015), 0.75, dirt=0.4, mud=1.5, mud_top=2.4, mud_pow=1.0)
GLASS = M("glass", (0.80, 0.90, 0.87), 0.02, transmission=1.0, ior=1.5, mud=0)
MIRROR = M("mirror", (0.9, 0.9, 0.9), 0.03, metal=1.0, mud=0)
LENS = M("lens_clear", (0.80, 0.80, 0.76), 0.16, metal=0.35, mud=0.5, dirt=0.4, bump=0.25, bump_scale=420)
AMBER = M("lens_amber", (0.80, 0.27, 0.012), 0.2, mud=0.5, dirt=0.4, bump=0.25, bump_scale=420)
RED = M("lens_red", (0.45, 0.012, 0.012), 0.2, mud=0.5, dirt=0.4, bump=0.25, bump_scale=420)
REFLECTOR = M("reflector", (0.9, 0.9, 0.9), 0.06, metal=1.0, mud=0)
GLASS_LAMP = M("lamp_glass_clear", (0.96, 0.96, 0.94), 0.03, transmission=1.0, ior=1.5, mud=0)
GLASS_AMBER = M("lamp_glass_amber", (0.95, 0.40, 0.03), 0.05, transmission=1.0, ior=1.5, mud=0)
GLASS_RED = M("lamp_glass_red", (0.70, 0.03, 0.02), 0.05, transmission=1.0, ior=1.5, mud=0)
BULB_GLASS = M("lamp_bulb_glass", (0.95, 0.95, 0.95), 0.02, transmission=1.0, ior=1.5, mud=0)
FILAMENT = M("lamp_filament", (0.85, 0.80, 0.70), 0.35, mud=0, emission=((1.0, 0.70, 0.38), 0.0))    # tungsten; the game drives its emission
CANVAS = M("canvas", (0.115, 0.135, 0.095), 0.9, dirt=0.6, bump=0.5, bump_scale=700, mud=0.5, streaks=0.5)
WOOD = M("wood_floor", (0.25, 0.17, 0.10), 0.8, dirt=0.6, mud=0.4, image=texset("weathered_planks", scale=0.55, normal_strength=1.2))
PLASTIC = M("plastic_dark", (0.03, 0.03, 0.032), 0.55, dirt=0.5, mud=1.1, mud_top=2.0, mud_pow=1.5, bump=0.04, bump_scale=300)
PLASTIC_IN = M("plastic_interior", (0.035, 0.035, 0.037), 0.6, mud=0, bump=0.05, bump_scale=350)
SEAT = M("seat_vinyl", (0.055, 0.045, 0.038), 0.55, mud=0, bump=0.2, bump_scale=250, dirt=0.4)
INTERIOR = M("interior_paint", (0.30, 0.30, 0.275), 0.62, mud=0, dirt=0.5, bump=0.15, bump_scale=300)
ENGINE = M("engine_cast", (0.14, 0.15, 0.145), 0.6, metal=0.4, dirt=0.9, rust=0.2, mud=1.4, mud_top=2.0, mud_pow=1.2)
WHITE = M("paint_white", (0.60, 0.60, 0.56), 0.45, dirt=0.9, wear=1.0, streaks=0.6, rust=0.3, mud=1.1, mud_top=2.0, mud_pow=1.3)
MUD = M("mud_caked", (0.085, 0.062, 0.042), 0.93, mud=0, bump=1.0, bump_scale=55)
DIAL = M("dial_face", (0.32, 0.32, 0.30), 0.45, mud=0)

# ----------------------------------------------------------------------------------------------- small helpers


def add(ob, mount, sub=False, pivot=None):
    return rig.add(ob, mount, sub, pivot)


LAMPS = []      # (id, function, lens centre, facing) for the game-side light rig


def _lamp_register(lamp_id, centre, facing):
    LAMPS.append(dict(id=lamp_id, function=lamp_id.rsplit("_", 1)[0] if lamp_id[-1:] in "LR0123456789" and "_" in lamp_id else lamp_id,
                      lens="lens_" + lamp_id, bulb="bulb_" + lamp_id, position=[round(float(c), 4) for c in centre], facing=[round(float(c), 3) for c in facing]))


def halogen_lamp(lamp_id, centre, fwd, w, h, mount, glass=None, round_=False, depth=0.07):
    """A real lamp unit instead of a glowing plate: chromed reflector bowl, tungsten-halogen capsule on its stem,
    and a fluted (rectangular) or ringed (round) glass lens. Three objects so the game can light them separately:
    `lens_<id>`, `bulb_<id>` (the filament) and the reflector with the capsule glass. centre = middle of the
    lens's outer face, fwd = the way it shines."""
    glass = glass or GLASS_LAMP
    c, f = Vector(centre), Vector(fwd).normalized()
    e1 = Vector((0, 0, 1)).cross(f).normalized()
    e2 = f.cross(e1)
    secs = []
    for k in range(6):
        t = k / 5.0
        sc = math.sqrt(max(0.06, 1.0 - 0.94 * t))          # parabolic bowl
        o = c - f * (0.008 + depth * t)
        if round_:
            loop = [(w / 2 * sc * math.cos(2 * math.pi * q / 28), w / 2 * sc * math.sin(2 * math.pi * q / 28)) for q in range(28)]
        else:
            loop = K.rounded_rect(w * sc, h * sc, min(w, h) * 0.22 * sc, 6)
        secs.append([tuple(o + e1 * a + e2 * b) for a, b in loop])
    bowl = K.loft("bowl", secs, REFLECTOR, caps=False, smooth=60.0)
    back = c - f * (0.008 + depth)
    stem = K.cyl("stem", tuple(back - f * 0.004), tuple(back + f * 0.022), 0.008, DARK, 10)
    capsule = K.cyl("capsule", tuple(back + f * 0.018), tuple(back + f * 0.050), 0.009, BULB_GLASS, 12)
    add(K.join(f"reflector_{lamp_id}", [bowl, stem, capsule]), mount, sub=True)
    add(K.cyl(f"bulb_{lamp_id}", tuple(back + f * 0.024), tuple(back + f * 0.044), 0.0042, FILAMENT, 8), mount, sub=True)
    if round_:
        r = w / 2
        prof = [(-0.008, 0.0), (-0.008, r), (0.0, r)]
        for q in range(6, 0, -1):          # concentric prism rings, slightly domed
            rr = r * q / 6.5
            prof += [(0.0015 + 0.004 * (1 - q / 6.5), rr + r * 0.03), (0.004 + 0.004 * (1 - q / 6.5), rr - r * 0.04)]
        prof += [(0.0075, 0.0)]
        lens = K.lathe(f"lens_{lamp_id}", prof, glass, origin=tuple(c), axis=tuple(f), seg=32, smooth=50.0)
    else:
        n, verts, faces = 44, [], []
        for i in range(n + 1):
            a = -w / 2 + w * i / n
            bump = 0.0028 * abs(math.sin(math.pi * i * 11 / n))          # vertical flutes
            for b in (-h / 2, h / 2):
                verts.append(tuple(c + e1 * a + e2 * b + f * bump))
                verts.append(tuple(c + e1 * a + e2 * b - f * 0.008))
        for i in range(n):
            k = i * 4
            faces += [(k, k + 4, k + 6, k + 2), (k + 1, k + 3, k + 7, k + 5), (k, k + 1, k + 5, k + 4), (k + 2, k + 6, k + 7, k + 3)]
        faces += [(0, 2, 3, 1), (n * 4, n * 4 + 1, n * 4 + 3, n * 4 + 2)]
        lens = K.mesh_obj(f"lens_{lamp_id}", verts, faces, glass, smooth=40.0)
    add(lens, mount, sub=True)
    _lamp_register(lamp_id, c, f)


def box_lamp(lamp_id, xr, yr, zr, glass, mount, facing):
    """Signal/marker lamp: coloured moulded glass over a bright inner shell, bulb on a stem inside."""
    (x0, x1), (y0, y1), (z0, z1) = sorted(xr), sorted(yr), sorted(zr)
    lens = K.box(f"lens_{lamp_id}", (x0, x1), (y0, y1), (z0, z1), glass, 0.004)
    add(lens, mount, sub=True)
    c = Vector(((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2))
    f = Vector(facing).normalized()
    half = abs(f.x) * (x1 - x0) / 2 + abs(f.y) * (y1 - y0) / 2 + abs(f.z) * (z1 - z0) / 2
    i = 0.007
    plate_c = c - f * (half - i)
    ex = Vector((abs(f.x), abs(f.y), abs(f.z)))
    sx, sy, sz = (x1 - x0) / 2 - i, (y1 - y0) / 2 - i, (z1 - z0) / 2 - i
    px, py, pz = (0.002 if ex.x > 0.5 else sx), (0.002 if ex.y > 0.5 else sy), (0.002 if ex.z > 0.5 else sz)
    plate = K.box("plate", (plate_c.x - px, plate_c.x + px), (plate_c.y - py, plate_c.y + py), (plate_c.z - pz, plate_c.z + pz), REFLECTOR)
    stem = K.cyl("stem", tuple(plate_c), tuple(c - f * 0.004), 0.006, DARK, 8)
    capsule = K.cyl("capsule", tuple(c - f * 0.008), tuple(c + f * min(0.016, half * 0.4)), 0.008, BULB_GLASS, 10)
    add(K.join(f"reflector_{lamp_id}", [plate, stem, capsule]), mount, sub=True)
    add(K.cyl(f"bulb_{lamp_id}", tuple(c - f * 0.004), tuple(c + f * min(0.010, half * 0.25)), 0.004, FILAMENT, 8), mount, sub=True)
    _lamp_register(lamp_id, c + f * half, f)


def pb(ob):
    """Bone that carries `ob`."""
    for o, b in rig.parts:
        if o is ob:
            return b
    raise KeyError(ob.name)


def both(name, fn, mount, sub=False):
    """Build the left part with fn(name) and mirror it to the right."""
    left = fn(name + "_L")
    right = K.mirrored(left, name + "_R")
    add(left, mount, sub)
    add(right, mount, sub)
    return left, right


def boolean(ob, cutter, op="DIFFERENCE", keep=False):
    md = ob.modifiers.new("b", "BOOLEAN")
    md.object = cutter
    md.operation = op
    md.solver = "EXACT"
    K.apply_modifiers(ob)
    if not keep:
        bpy.data.objects.remove(cutter, do_unlink=True)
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
        m = n0 + n1
        k = 1.0 / max(0.5, 1.0 + n0.dot(n1))
        out.append(tuple(p1 + m * (d * k)))
    return out


def paint_inside(ob, centre=(0.25, 0.0, 2.15)):
    """Give the faces that look into the cab their own clean paint slot (the outside one carries mud and streaks)."""
    c = Vector(centre)
    ob.data.materials.append(PAINT_IN)
    slot = len(ob.data.materials) - 1
    for pl in ob.data.polygons:
        if pl.normal.dot(c - pl.center) > 0.02:
            pl.material_index = slot
    return ob


def tumble(ob):
    """Cab tumblehome [front]: half-width 1.13 at the belt (z 2.055), 1.01 at the roof seam, roof edges rounded in."""
    for v in ob.data.vertices:
        z = v.co.z
        if z > 2.055:
            f = 1.0 - 0.106 * min(1.0, (z - 2.055) / 0.605)
            if z > 2.70:
                f *= 1.0 - 0.045 * min(1.0, (z - 2.70) / 0.20) ** 2
            v.co.y *= f
    ob.data.update()
    return ob


# =============================================================================================== FRAME
rig.bone("frame", (-2.3, 0, FRAME_TOP - FRAME_H / 2), None, note="root; the Rigidbody/chassis")

rails = []
for s in (1, -1):
    y0, y1 = s * (FRAME_HALF_W - RAIL_W), s * FRAME_HALF_W
    web = K.box("r", (1.16, REAR_X), (s * (FRAME_HALF_W - 0.008), y1), (FRAME_TOP - FRAME_H, FRAME_TOP), FRAME_BLACK)
    top = K.box("r", (1.16, REAR_X), (y0, y1), (FRAME_TOP - 0.008, FRAME_TOP), FRAME_BLACK)
    bot = K.box("r", (1.16, REAR_X), (y0, y1), (FRAME_TOP - FRAME_H, FRAME_TOP - FRAME_H + 0.008), FRAME_BLACK)
    rails += [web, top, bot]
frame = K.join("frame_rails", rails)
add(frame, "frame")
for i, x in enumerate((1.10, 0.35, -1.45, -2.52, -4.00, -5.45)):   # [top] cross members
    cm = K.box(f"crossmember_{i}", (x - 0.05, x + 0.05), (-FRAME_HALF_W + 0.010, FRAME_HALF_W - 0.010),
               (FRAME_TOP - (0.22 if i != 4 else 0.25), FRAME_TOP - 0.02), FRAME_BLACK, 0.008)
    add(cm, "frame", sub=True)
rear_cm = K.box("rear_crossmember", (REAR_X, REAR_X + 0.13), (-0.535, 0.535), (0.895, 1.040), FRAME_BLACK, 0.012)   # [rear]/[side]
add(rear_cm, "frame")
hitch = K.join("tow_hitch", [K.box("h", (REAR_X - 0.03, REAR_X + 0.01), (-0.10, 0.10), (0.90, 1.035), STEEL, 0.006),
                             K.cyl("h", (REAR_X - 0.03, 0, 0.985), (REAR_X - 0.13, 0, 0.985), 0.035, STEEL, 16),
                             K.cyl("h", (REAR_X - 0.105, 0, 0.93), (REAR_X - 0.105, 0, 1.06), 0.022, STEEL, 12)])
add(hitch, pb(rear_cm))

# Front bumper [front]: y +-1.132, z 0.90..1.135; [top]/[side]: x 1.51..1.62, carried on two brackets at y +-0.5625 ([dim] 1125).
bump_prof = [(FRONT_X - 0.045, -1.132), (FRONT_X - 0.012, -0.80), (FRONT_X, -0.30), (FRONT_X, 0.30), (FRONT_X - 0.012, 0.80), (FRONT_X - 0.045, 1.132),
             (FRONT_X - 0.145, 1.132), (FRONT_X - 0.112, 0.80), (FRONT_X - 0.10, 0.30), (FRONT_X - 0.10, -0.30), (FRONT_X - 0.112, -0.80), (FRONT_X - 0.145, -1.132)]
bumper = K.prism("front_bumper", bump_prof, 0.885, 1.120, WHITE, axis="z", bev=0.012)
for _s in (1, -1):      # pockets for the lamp units: glass needs air behind it, not bumper steel
    boolean(bumper, K.box("c", (FRONT_X - 0.20, FRONT_X + 0.10), (_s * 0.405, _s * 0.715), (0.920, 1.090), None))
    boolean(bumper, K.cyl("c", (FRONT_X - 0.20, _s * 0.838, 1.005), (FRONT_X + 0.10, _s * 0.838, 1.005), 0.086, None, 32))
add(bumper, "frame")
for s, n in ((1, "L"), (-1, "R")):
    br = K.join(f"bumper_bracket_{n}", [
        K.box("b", (1.12, FRONT_X - 0.10), (s * 0.5625 - 0.05, s * 0.5625 + 0.05), (0.875, 1.04), STEEL, 0.008),
        K.box("horn", (1.02, 1.20), (s * (FRAME_HALF_W - 0.02), s * 0.62), (0.915, 1.035), STEEL, 0.008)])      # gusset from the rail end to the bracket
    add(br, "frame", sub=True)
    eye = K.join(f"tow_eye_{n}", [K.box("e", (FRONT_X - 0.10, FRONT_X - 0.02), (s * 0.5625 - 0.035, s * 0.5625 + 0.035), (1.12, 1.132), STEEL),
                                  K.cyl("e", (FRONT_X - 0.055, s * 0.5625, 1.12), (FRONT_X - 0.055, s * 0.5625, 1.16), 0.02, STEEL, 12)])
    add(eye, pb(bumper))
    # headlight unit [front]: y 0.40..0.72, z 0.93..1.11, twin rectangular lamps
    hx = FRONT_X - 0.016
    hl = K.box(f"headlight_{n}", (hx - 0.075, hx + 0.018), (s * 0.40, s * 0.72), (0.915, 1.095), DARK, 0.012)
    for cut_y in (0.490, 0.620):        # two rectangular openings: dipped beam outboard, main beam inboard
        boolean(hl, K.box("c", (hx - 0.068, hx + 0.05), (s * (cut_y - 0.058), s * (cut_y + 0.058)), (0.945, 1.065), None))
    add(hl, pb(bumper))
    halogen_lamp(f"low_{n}", (hx + 0.014, s * 0.620, 1.005), (1, 0, 0), 0.112, 0.116, pb(hl))
    halogen_lamp(f"high_{n}", (hx + 0.014, s * 0.490, 1.005), (1, 0, 0), 0.112, 0.116, pb(hl))
    fog = K.lathe(f"bumper_lamp_{n}", [(-0.075, 0.0), (-0.075, 0.05), (-0.03, 0.088), (0.012, 0.090), (0.012, 0.080), (-0.02, 0.079), (-0.062, 0.042), (-0.062, 0.0)],
                  DARK, origin=(FRONT_X - 0.022, s * 0.838, 1.005), axis=(1, 0, 0), seg=28)
    add(fog, pb(bumper))
    halogen_lamp(f"fog_{n}", (FRONT_X - 0.014, s * 0.838, 1.005), (1, 0, 0), 0.150, 0.150, pb(fog), round_=True, depth=0.040)
plate = K.box("number_plate", (FRONT_X - 0.004, FRONT_X + 0.004), (-0.26, 0.26), (0.95, 1.06), WHITE, 0.003)
add(plate, pb(bumper))

# Cab steps [side]: x 0.645..1.03, z 0.87..1.12
def _step(name):
    # rear face at x 0.71, inboard face at y 0.99: the outer wheel's leading shoulder reaches (0.68, 0.97) at full lock
    body = K.box("s", (0.71, 1.03), (0.99, 1.215), (0.87, 1.12), FRAME_BLACK, 0.02)
    cut = K.box("c", (0.75, 0.985), (1.04, 1.30), (0.93, 1.075), None)
    boolean(body, cut)
    tread = K.box("t", (0.75, 0.985), (1.05, 1.20), (0.918, 0.932), STEEL)
    arms = [K.box("arm", (xx - 0.03, xx + 0.03), (FRAME_HALF_W - 0.01, 1.0), (0.955, 1.005), FRAME_BLACK, 0.006) for xx in (0.78, 0.97)]
    return K.join(name, [body, tread] + arms)
both("cab_step", _step, "frame")

# Engine guard under the nose [side]: plate from (1.18, 0.93) down to (0.70, 0.72)
guard = K.prism("engine_guard", [(1.20, 0.93), (1.20, 0.90), (0.92, 0.70), (0.64, 0.66), (0.64, 0.69), (0.92, 0.73)], -0.42, 0.42, FRAME_BLACK, axis="y")
add(guard, "frame")

# Battery box, left [side]: x -0.845..-1.39, z 0.62..1.13; [top]: y 0.53..1.08
bat = K.join("battery_box", [K.box("b", (-1.39, -0.845), (0.53, 1.08), (0.62, 0.93), FRAME_BLACK, 0.015),
                             K.box("b", (-1.40, -0.835), (0.52, 1.09), (0.93, 1.13), FRAME_BLACK, 0.025),
                             K.box("b", (-1.30, -0.93), (1.088, 1.094), (0.97, 1.09), FRAME_BLACK, 0.004)] +
            [K.box("arm", (xx - 0.03, xx + 0.03), (FRAME_HALF_W - 0.01, 0.56), (0.93, 0.99), FRAME_BLACK, 0.006) for xx in (-0.95, -1.28)])
add(bat, "frame")


def tank(name, x0, x1, y0, y1, z0, z1, cap_y):
    sec = K.rounded_rect(abs(y1 - y0), z1 - z0, 0.075, 6, (y0 + y1) / 2, (z0 + z1) / 2)
    body = K.prism("t", sec, x0, x1, FRAME_BLACK, axis="x", bev=0.012)
    parts = [body]
    for xs in (x0 + 0.13 * (1 if x1 > x0 else -1), x1 - 0.13 * (1 if x1 > x0 else -1)):   # straps [side]
        sec2 = K.rounded_rect(abs(y1 - y0) + 0.012, z1 - z0 + 0.012, 0.08, 6, (y0 + y1) / 2, (z0 + z1) / 2)
        parts.append(K.prism("s", sec2, xs - 0.022, xs + 0.022, STEEL, axis="x"))
    yin = y0 if abs(y0) < abs(y1) else y1          # inboard face: carried on two arms from the frame rail
    sg = 1 if yin > 0 else -1
    for xs in (x0 + 0.13 * (1 if x1 > x0 else -1), x1 - 0.13 * (1 if x1 > x0 else -1)):
        parts.append(K.box("arm", (xs - 0.03, xs + 0.03), (sg * (FRAME_HALF_W - 0.01), yin + sg * 0.03), (0.93, 0.99), FRAME_BLACK, 0.006))
    xc = (x0 + x1) / 2
    parts.append(K.cyl("neck", (xc, cap_y, z1 - 0.03), (xc, cap_y, z1 + 0.035), 0.05, STEEL, 16))
    t = K.join(name, parts)
    cap = K.cyl(name + "_cap", (xc, cap_y, z1 + 0.03), (xc, cap_y, z1 + 0.06), 0.062, DARK, 16)
    return t, cap


# Fuel tanks [side]/[top]: left x -1.47..-2.20, y 0.46..0.97; right x -1.38..-2.33, y -1.02..-0.52; z 0.75..1.155
for nm, a in (("fuel_tank_L", (-1.47, -2.20, 0.46, 0.97, 0.75, 1.155, 0.80)), ("fuel_tank_R", (-1.38, -2.33, -1.02, -0.52, 0.75, 1.155, -0.85))):
    t, cap = tank(nm, *a)
    add(t, "frame")
    add(cap, pb(t))

# Air reservoirs, left [side]: three r 0.117 cylinders across the frame; [top]: y 0.50..1.13
for i, (x, z) in enumerate(((-2.36, 1.03), (-2.59, 1.03), (-2.475, 0.83))):
    r = K.lathe(f"air_reservoir_{i}", [(0.50, 0.0), (0.50, 0.07), (0.53, 0.112), (0.56, 0.117), (1.07, 0.117), (1.10, 0.112), (1.13, 0.07), (1.13, 0.0)],
                FRAME_BLACK, origin=(x, 0, z), axis=(0, 1, 0), seg=24)
    add(r, "frame")
strap = K.join("air_reservoir_bracket", [K.box("p", (-2.66, -2.29), (0.62, 0.66), (0.72, 1.165), STEEL, 0.004)] +
               [K.box("arm", (xx - 0.03, xx + 0.03), (FRAME_HALF_W - 0.01, 0.64), (1.10, 1.155), STEEL, 0.004) for xx in (-2.36, -2.59)])
add(strap, "frame", sub=True)

# Air/brake lines and the wiring loom clipped along the left rail (chassis sheet note 4: not drawn there; routed as on the vehicle)
for k, (z, r_) in enumerate(((1.085, 0.008), (1.060, 0.008), (1.030, 0.012))):
    add(K.tube(f"chassis_line_{k}", [(0.90, 0.445 + 0.004 * k, z), (-0.6, 0.447, z), (-2.2, 0.447, z - 0.01), (-4.0, 0.447, z), (-6.05, 0.447, z)], r_, RUBBER_FLAP if k == 2 else STEEL, 6), "frame", sub=True)
for k in range(11):
    xx = 0.6 - k * 0.65
    add(K.box(f"line_clip_{k}", (xx - 0.012, xx + 0.012), (0.433, 0.462), (1.015, 1.10), STEEL), "frame", sub=True)

# Tool box under the platform, left rear [side]: x -5.43..-6.00, z 1.19..1.40
tb = K.box("tool_box", (-6.00, -5.43), (0.70, 1.16), (1.19, 1.40), FRAME_BLACK, 0.02)
add(tb, "frame")

# Rear lamps [rear]: y 0.81..1.045, z 1.21..1.30 on brackets; mud flaps y 0.63..1.19, z 0.50..1.31 at x ~ -5.42
for s, n in ((1, "L"), (-1, "R")):
    lamp = K.join(f"tail_lamp_{n}", [K.box("b", (-6.02, -5.955), (s * 0.81, s * 1.045), (1.205, 1.305), DARK, 0.008),
                                     K.box("stay", (-6.075, -5.975), (s * 0.90, s * 0.96), (1.295, 1.335), FRAME_BLACK, 0.004)])
    add(lamp, "frame")
    box_lamp(f"turn_R{n}", (-6.040, -6.016), (s * 0.820, s * 0.888), (1.218, 1.292), GLASS_AMBER, pb(lamp), (-1, 0, 0))
    box_lamp(f"stop_{n}", (-6.040, -6.016), (s * 0.894, s * 0.970), (1.218, 1.292), GLASS_RED, pb(lamp), (-1, 0, 0))
    box_lamp(f"reverse_{n}", (-6.040, -6.016), (s * 0.976, s * 1.036), (1.218, 1.292), GLASS_LAMP, pb(lamp), (-1, 0, 0))
    brk = K.join(f"mudflap_bracket_{n}", [K.tube("t", [(-5.42, s * 0.44, 1.10), (-5.42, s * 0.70, 1.30), (-5.42, s * 1.19, 1.30)], 0.018, FRAME_BLACK, 8)])
    add(brk, "frame", sub=True)

# =============================================================================================== POWERTRAIN (under the cab)
# A water-cooled V8 diesel on its own bone (the game rocks it on its mounts), the gearbox bolted behind it; the
# radiator stays on the frame. Seen with the lid of the engine cover open, from the cab.
import kz_engine
ENGINE_ALU = M("engine_alu", (0.50, 0.50, 0.50), 0.38, metal=0.85, dirt=0.8, mud=0)
ENGINE_ACCENT = M("engine_accent", (0.75, 0.55, 0.04), 0.45, mud=0, dirt=0.6)
rig.bone("engine", (0.04, 0, 1.02), "frame", note="engine and gearbox on their mounts: the game rocks it with the firing pulses and the torque")
eng = K.join("engine_v8", kz_engine.v8_diesel(0.50, -0.42, 1.02, dict(cast=ENGINE, alu=ENGINE_ALU, steel=STEEL, dark=DARK, plastic=PLASTIC, hose=RUBBER_FLAP, accent=ENGINE_ACCENT)) +
             [K.box("gearbox", (-1.28, -0.58), (-0.19, 0.19), (0.88, 1.26), ENGINE, 0.04)])
add(eng, "engine")
add(K.join("radiator", [K.box("core", (0.98, 1.06), (-0.42, 0.42), (0.98, 1.72), DARK, 0.01), K.box("shroud", (0.80, 0.98), (-0.36, 0.36), (1.00, 1.50), PLASTIC, 0.02),
                        K.box("tank_top", (0.97, 1.07), (-0.44, 0.44), (1.70, 1.76), ENGINE, 0.01), K.tube("hose", [(0.72, 0, 1.50), (0.85, 0, 1.55), (0.98, 0, 1.60)], 0.028, RUBBER_FLAP, 12)]), "frame")
add(K.join("engine_mounts", [K.box("m", (x - 0.05, x + 0.05), (s * 0.24, s * 0.38), (0.98, 1.04), RUBBER, 0.008) for x in (0.40, -0.50) for s in (1, -1)]), "frame")
# Exhaust: front pipe, transverse silencer behind the bumper on the right, outlet to the right.
# The silencer is not legible on the sheets; position follows the two round ends in the front view (y -0.74, z 0.83).
exh = K.join("exhaust", [K.tube("p", [(0.30, -0.33, 1.05), (0.62, -0.36, 0.92), (0.80, -0.36, 0.80)], 0.045, STEEL, 10),
                         K.cyl("m", (0.80, -0.80, 0.79), (0.80, 0.10, 0.79), 0.095, STEEL, 20),
                         K.tube("t", [(0.80, -0.80, 0.79), (0.78, -0.92, 0.77), (0.76, -1.00, 0.72)], 0.04, STEEL, 10)])
add(exh, "frame")
tcase = K.join("transfer_case", [K.box("t", (-2.20, -1.73), (-0.20, 0.24), (0.515, 0.98), ENGINE, 0.05),
                                 K.cyl("t", (-2.24, 0.0, 0.70), (-1.70, 0.0, 0.70), 0.10, ENGINE, 16),
                                 K.cyl("t", (-1.70, 0.17, 0.62), (-1.60, 0.17, 0.62), 0.07, ENGINE, 16)])   # [side] x -1.73..-2.2, z 0.53..0.98
add(tcase, "frame")


def shaft(name, p0, p1, r=0.045):
    p0, p1 = Vector(p0), Vector(p1)
    d = (p1 - p0).normalized()
    parts = [K.cyl("s", tuple(p0 + d * 0.07), tuple(p1 - d * 0.07), r, STEEL, 14)]
    for p, sg in ((p0, 1), (p1, -1)):
        parts.append(K.cyl("y", tuple(p), tuple(p + d * sg * 0.09), r * 1.55, DARK, 10))
    return K.join(name, parts)


SHAFTS = {  # name: (frame-side joint, axle-side joint, axle bone or None)
    "propshaft_gearbox": ((-1.28, 0.0, 0.92), (-1.72, 0.0, 0.74), None),
    "propshaft_front": ((-1.60, 0.17, 0.62), (-0.30, 0.17, 0.56), "axle_1"),
    "propshaft_mid": ((-2.24, 0.0, 0.70), (-3.02, 0.0, 0.64), "axle_2"),
    "propshaft_rear": ((-3.62, 0.0, 0.66), (-4.36, 0.0, 0.64), "axle_3"),
}

# =============================================================================================== AXLES, SUSPENSION, WHEELS
WHEELS = {}     # name -> dict(centre, side, axle, steer)
SPRINGS = {}


def axle_housing(name, x, diff_y, steer):
    """Banjo axle [front]/[rear]: tube z ~0.52..0.62, differential bowl bottom at z 0.39 (front) / 0.36 (rear)."""
    half = TRACK / 2 - 0.19
    parts = [K.cyl("tube", (x, -half, HUB_Z), (x, half, HUB_Z), 0.062, FRAME_BLACK, 18),
             K.lathe("bowl", [(-0.19, 0.0), (-0.19, 0.10), (-0.14, 0.19), (-0.06, 0.225), (0.06, 0.225), (0.14, 0.19), (0.19, 0.10), (0.19, 0.0)],
                     FRAME_BLACK, origin=(x, diff_y, HUB_Z + 0.015), axis=(1, 0, 0), seg=28),
             K.cyl("pinion", (x + 0.19, diff_y, HUB_Z + 0.03), (x + 0.33, diff_y, HUB_Z + 0.05), 0.075, FRAME_BLACK, 14)]
    for s in (1, -1):
        parts.append(K.cyl("seat", (x, s * (half - 0.02), HUB_Z), (x, s * (half + 0.10), HUB_Z), 0.085 if not steer else 0.10, FRAME_BLACK, 16))
    return K.join(name, parts)


def leaf_pack(name, x0, x1, y, z_eye, z_mid, n, mat, invert=False, width=0.09, t=0.011):
    """Semi-elliptic leaf pack between x0 and x1; z_mid at the centre clamp, z_eye at the ends (main leaf)."""
    xc, half = (x0 + x1) / 2, abs(x1 - x0) / 2
    parts = []
    for i in range(n):
        f = 1.0 - 0.105 * i if n > 1 else 1.0
        L = half * max(0.22, f)
        pts_top, pts_bot = [], []
        zoff = (-i if not invert else i) * (t + 0.0015)
        for k in range(17):
            u = -1 + 2 * k / 16
            xx = xc + u * L
            cam = (z_eye - z_mid) * (u * L / half) ** 2
            z = z_mid + cam + zoff
            pts_top.append((xx, z + t / 2)); pts_bot.append((xx, z - t / 2))
        parts.append(K.prism("leaf", pts_top + pts_bot[::-1], y - width / 2, y + width / 2, mat, axis="y"))
    zc = z_mid + (-(n - 1) / 2 if not invert else (n - 1) / 2) * (t + 0.0015)
    parts.append(K.box("clamp", (xc - 0.075, xc + 0.075), (y - width / 2 - 0.012, y + width / 2 + 0.012), (zc - n * t / 2 - 0.02, zc + n * t / 2 + 0.02), DARK, 0.006))
    return K.join(name, parts)


def linear_weights(ob, bone_a, bone_b, pa, pb_):
    """Blend from bone_a at point pa to bone_b at point pb_ along the line between them."""
    a, b = Vector(pa), Vector(pb_)
    d = b - a
    L2 = d.length_squared
    w = {bone_a: [], bone_b: []}
    for v in ob.data.vertices:
        t = max(0.0, min(1.0, (v.co - a).dot(d) / L2))
        w[bone_a].append((v.index, 1 - t)); w[bone_b].append((v.index, t))
    return w


tire_mesh_cache = {}

for ai, x in enumerate(AXLE_X):
    steer = ai == 0
    an = f"axle_{ai + 1}"
    rig.bone(an, (x, 0, HUB_Z), "frame", axis=(1, 0, 0),
             limits=dict(heave=(-0.14, 0.16), roll_deg=(-9, 9)),
             note="solid axle: translate Z by the mean of its two wheels' suspension travel, roll about X by atan((zL-zR)/track)")
    diff_y = 0.17 if steer else -0.02       # [front] bowl offset to the left on the steered axle
    add(axle_housing(an + "_housing", x, diff_y, steer), an)
    for s, sn in ((1, "L"), (-1, "R")):
        wn = ("F", "M", "R")[ai] + sn
        c = (x, s * TRACK / 2, HUB_Z)
        parent = an
        if steer:
            kp = (x, s * (TRACK / 2 - 0.135), HUB_Z)
            kn = f"knuckle_{sn}"
            rig.bone(kn, kp, an, axis=(0.0, -s * math.sin(KPI), math.cos(KPI)), limits=dict(steer_deg=(-28, 28)),
                     note="steer about `axis` (kingpin); + = left turn. 28 deg inner-wheel lock: the 11.3 m turning radius, and where check_rig.py finds the tyre reaching the spring")
            knuckle = K.join(f"knuckle_{sn}_body", [
                K.cyl("k", (x, s * (TRACK / 2 - 0.165), HUB_Z - 0.13), (x, s * (TRACK / 2 - 0.105), HUB_Z + 0.13), 0.06, FRAME_BLACK, 14),
                K.lathe("ball", [(-0.11, 0.0), (-0.095, 0.07), (-0.05, 0.115), (0.0, 0.13), (0.05, 0.115), (0.095, 0.07), (0.11, 0.0)], FRAME_BLACK,
                        origin=kp, axis=(0, 1, 0), seg=20),
                K.box("arm", (x - 0.26, x - 0.02), (s * (TRACK / 2 - 0.305), s * (TRACK / 2 - 0.255)), (HUB_Z - 0.16, HUB_Z - 0.12), FRAME_BLACK, 0.008)])
            add(knuckle, kn)
            parent = kn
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
        WHEELS[wn] = dict(centre=c, side=s, axle=an, bone=wb, knuckle=parent if steer else None, prefix=prefix)
        # brake chamber on the axle [top]
        if steer:   # on the steered axle the chamber sits on the knuckle and turns with the wheel
            ch = K.join(f"brake_chamber_{wn}", [K.cyl("c", (x - 0.03, s * 0.80, HUB_Z + 0.10), (x - 0.03, s * 0.80, HUB_Z + 0.27), 0.07, FRAME_BLACK, 14)])
            add(ch, parent)
        else:
            ch = K.join(f"brake_chamber_{wn}", [K.cyl("c", (x - 0.17, s * 0.62, HUB_Z + 0.10), (x - 0.17, s * 0.78, HUB_Z + 0.10), 0.075, FRAME_BLACK, 14)])
            add(ch, an)

# steering linkage on the front axle: tie rod behind the axle, drag link to the frame (skinned frame<->knuckle)
tie = K.tube("tie_rod", [(-0.24, -0.725, HUB_Z - 0.14), (-0.24, 0.725, HUB_Z - 0.14)], 0.02, STEEL, 8)
add(tie, "axle_1")

# Front springs [front]: y +-0.44 under the rails; eyes on the frame, 10 leaves; shock absorbers behind them.
for s, sn in ((1, "L"), (-1, "R")):
    y = s * 0.44
    sp = leaf_pack(f"spring_front_{sn}", 0.78, -0.78, y, 0.845, 0.700, 10, FRAME_BLACK)
    w = {"frame": [], "axle_1": []}
    for v in sp.data.vertices:
        u = min(1.0, abs(v.co.x) / 0.78)
        wa = 1.0 - u * u
        w["axle_1"].append((v.index, wa)); w["frame"].append((v.index, 1.0 - wa))
    rig.skin(sp, w)
    for xx, nm in ((0.78, "front"), (-0.78, "rear")):
        hg = K.box(f"spring_hanger_{nm}_{sn}", (xx - 0.06, xx + 0.06), (y - 0.06, y + 0.06), (0.80, FRAME_TOP - FRAME_H + 0.01), FRAME_BLACK, 0.01)
        add(hg, "frame", sub=True)
    ub = K.join(f"ubolts_front_{sn}", [K.box("u", (-0.085, 0.085), (y - 0.07, y + 0.07), (HUB_Z + 0.055, HUB_Z + 0.085), DARK, 0.006)] +
                [K.cyl("u", (xx, yy, HUB_Z - 0.07), (xx, yy, HUB_Z + 0.17), 0.011, STEEL, 8) for xx in (-0.07, 0.07) for yy in (y - 0.06, y + 0.06)])
    add(ub, "axle_1")
    p_top, p_bot = (-0.22, s * 0.455, FRAME_TOP - 0.05), (-0.07, s * 0.56, HUB_Z + 0.02)
    sh = K.join(f"shock_front_{sn}", [K.cyl("a", p_top, tuple((Vector(p_top) + Vector(p_bot)) / 2), 0.036, DARK, 12),
                                      K.cyl("b", tuple((Vector(p_top) * 0.6 + Vector(p_bot) * 0.4)), p_bot, 0.026, STEEL, 12)])
    rig.skin(sh, linear_weights(sh, "frame", "axle_1", p_top, p_bot))

# Rear bogie [side]/[top]: inverted springs at y +-0.575 clamped on the trunnion (x -4.00), ends sliding on the axles.
TRUN_X, TRUN_Z = (AXLE_X[1] + AXLE_X[2]) / 2, 0.47   # [side] round trunnion end at z 0.47, leaf pack z 0.67..0.85, U-bolts to 0.93
trun = K.join("bogie_trunnion", [K.cyl("t", (TRUN_X, -0.66, TRUN_Z), (TRUN_X, 0.66, TRUN_Z), 0.055, FRAME_BLACK, 16)] +
              [K.prism("b", [(TRUN_X - 0.20, FRAME_TOP - FRAME_H + 0.05), (TRUN_X + 0.20, FRAME_TOP - FRAME_H + 0.05), (TRUN_X + 0.09, TRUN_Z - 0.06), (TRUN_X - 0.09, TRUN_Z - 0.06)],
                       s * 0.44 - 0.03, s * 0.44 + 0.03, FRAME_BLACK, axis="y", bev=0.01) for s in (1, -1)])
add(trun, "frame")
for s, sn in ((1, "L"), (-1, "R")):
    y = s * 0.575
    bn = f"bogie_{sn}"
    rig.bone(bn, (TRUN_X, y, TRUN_Z), "frame", axis=(0, 1, 0), limits=dict(pitch_deg=(-14, 14)),
             note="balancer: pitch about Y by atan((z_axle3_side - z_axle2_side)/1.32)")
    sp = leaf_pack(f"spring_bogie_{sn}", AXLE_X[1] + 0.02, AXLE_X[2] - 0.02, y, 0.715, 0.685, 12, FRAME_BLACK, invert=True, t=0.013)
    w = {bn: [], "axle_2": [], "axle_3": []}
    for v in sp.data.vertices:
        u = (v.co.x - TRUN_X) / 0.66
        e = min(1.0, abs(u)) ** 2
        w[bn].append((v.index, 1 - e)); w["axle_2" if u > 0 else "axle_3"].append((v.index, e))
    rig.skin(sp, w)
    cl = K.box(f"bogie_clamp_{sn}", (TRUN_X - 0.10, TRUN_X + 0.10), (y - 0.075, y + 0.075), (TRUN_Z - 0.07, 0.93), FRAME_BLACK, 0.012)
    add(cl, bn)
    for ax_i in (1, 2):
        pad = K.box(f"spring_pad_{ax_i + 1}_{sn}", (AXLE_X[ax_i] - 0.09, AXLE_X[ax_i] + 0.09), (y - 0.07, y + 0.07), (HUB_Z + 0.05, HUB_Z + 0.125), FRAME_BLACK, 0.01)
        add(pad, f"axle_{ax_i + 1}", sub=True)
        # lower torque rods (frame bracket at the trunnion -> axle), one per side per axle
        a = (TRUN_X + (0.10 if ax_i == 1 else -0.10), s * 0.42, TRUN_Z - 0.03)
        b = (AXLE_X[ax_i] + (-0.10 if ax_i == 1 else 0.10), s * 0.42, HUB_Z - 0.10)
        rod = K.join(f"torque_rod_{ax_i + 1}_{sn}", [K.cyl("r", a, b, 0.024, STEEL, 10), K.cyl("e", (a[0], a[1] - 0.04, a[2]), (a[0], a[1] + 0.04, a[2]), 0.04, DARK, 12),
                                                    K.cyl("e", (b[0], b[1] - 0.04, b[2]), (b[0], b[1] + 0.04, b[2]), 0.04, DARK, 12)])
        rig.skin(rod, linear_weights(rod, "frame", f"axle_{ax_i + 1}", a, b))
for ax_i in (1, 2):   # upper A-rod from the frame cross member to the top of each differential
    a = (TRUN_X + (0.06 if ax_i == 1 else -0.06), 0.0, FRAME_TOP - 0.22)
    b = (AXLE_X[ax_i] + (-0.04 if ax_i == 1 else 0.04), 0.0, HUB_Z + 0.24)
    rod = K.cyl(f"torque_rod_upper_{ax_i + 1}", a, b, 0.028, STEEL, 10)
    rig.skin(rod, linear_weights(rod, "frame", f"axle_{ax_i + 1}", a, b))

for nm, (p0, p1, axle) in SHAFTS.items():
    rig.bone(nm, p0, "frame", axis=tuple((Vector(p1) - Vector(p0)).normalized()),
             note="spin about `axis`; aim the shaft at `aim` (a point that moves with `aim_bone`)")
    rig.bones[nm]["aim"] = p1
    rig.bones[nm]["aim_bone"] = axle or "frame"
    add(shaft(nm + "_tube", p0, p1), nm)

# Mud flaps behind the rear wheels: rubber, skinned to a 2-bone chain so they can swing.
for s, sn in ((1, "L"), (-1, "R")):
    fb = f"mudflap_{sn}"
    rig.bone(fb, (-5.42, s * 0.91, 1.30), "frame", axis=(0, 1, 0), limits=dict(swing_deg=(-50, 50)))
    rig.bone(fb + "_tip", (-5.42, s * 0.91, 0.90), fb, axis=(0, 1, 0), limits=dict(swing_deg=(-50, 50)))
    flap = K.box(f"mudflap_{sn}_rubber", (-5.432, -5.408), (s * 0.63, s * 1.19), (0.50, 1.31), RUBBER_FLAP)
    md = flap.modifiers.new("s", "SUBSURF"); md.subdivision_type = "SIMPLE"; md.levels = 3
    K.apply_modifiers(flap)
    w = {fb: [], fb + "_tip": []}
    for v in flap.data.vertices:
        t = max(0.0, min(1.0, (1.20 - v.co.z) / 0.55))
        w[fb].append((v.index, 1 - t)); w[fb + "_tip"].append((v.index, t))
    rig.skin(flap, w)

# Spare wheel behind the cab on the right [top]/[side], axle along X, with its carrier.
rig.bone("spare_wheel", SPARE_C, "frame", note="removable spare (same wheel as the road wheels, rigid)")
srim = W.build_rim("spare_rim", (RIM_PAINT, DARK, RUBBER), with_ctis=False)
stire = W.build_tire("spare_tire", RUBBER)
spare = K.join("spare", [srim, stire])
K.transform(spare, Matrix.Translation(SPARE_C) @ Matrix.Rotation(math.radians(90), 4, "Z"))   # outboard face to the rear (chassis sheet, view A)
add(spare, "spare_wheel")
carrier = K.join("spare_carrier", [
    K.box("c", (-1.26, -1.20), (-1.05, -0.15), (FRAME_TOP, FRAME_TOP + 0.06), FRAME_BLACK, 0.006),
    K.box("c", (-1.26, -1.20), (-0.64, -0.56), (FRAME_TOP, 2.04), FRAME_BLACK, 0.008),          # [side] post x -1.20..-1.26, to z 2.04
    K.box("c", (-1.20, -0.74), (-1.00, -0.20), (FRAME_TOP, 1.225), FRAME_BLACK, 0.008),
    K.tube("c", [(-1.23, -0.60, 1.90), (-0.86, -0.60, 1.86)], 0.022, STEEL, 8)])
add(carrier, "frame")

# Air cleaner + intake stack [side]: drum r 0.18 at (x -0.80, z 1.50); pipe r 0.06 at (x -0.752, y +0.278) up to the cap at 3.29.
sx, sy = STACK_XY
intake = K.join("air_intake", [
    K.cyl("drum", (-0.80, 0.08, 1.50), (-0.80, 0.56, 1.50), 0.18, FRAME_BLACK, 28),
    K.cyl("lid", (-0.80, 0.56, 1.50), (-0.80, 0.585, 1.50), 0.165, DARK, 28),
    K.lathe("bellows", [(1.66, 0.15), (1.70, 0.13), (1.74, 0.105), (1.76, 0.115), (1.78, 0.085), (1.80, 0.095), (1.82, 0.066), (1.86, 0.066)], RUBBER, origin=(sx, sy, 0), axis=(0, 0, 1), seg=20),
    K.prism("pipe", [(sx - 0.0105 + 0.0775 * math.cos(2 * math.pi * k / 24), sy + 0.060 * math.sin(2 * math.pi * k / 24)) for k in range(24)], 1.84, STACK_TOP - 0.15, PAINT, axis="z", smooth=40.0),
    K.lathe("cap", [(STACK_TOP - 0.17, 0.062), (STACK_TOP - 0.15, 0.075), (STACK_TOP - 0.135, 0.165), (STACK_TOP - 0.045, 0.165), (STACK_TOP - 0.012, 0.135), (STACK_TOP, 0.07), (STACK_TOP, 0.0)],
            FRAME_BLACK, origin=(sx + 0.022, sy, 0), axis=(0, 0, 1), seg=28),
    K.box("clip", (sx - 0.02, CAB_REAR + 0.01), (sy - 0.02, sy + 0.02), (2.56, 2.60), FRAME_BLACK),
    K.cyl("fuel_filter", (-0.72, 0.50, 1.06), (-0.72, 0.50, 1.24), 0.05, STEEL, 14),
    K.box("mount", (-0.86, -0.74), (0.20, 0.44), (FRAME_TOP, 1.33), FRAME_BLACK, 0.006)])
add(intake, "frame")

# =============================================================================================== CAB
CAB_PIVOT = (1.12, 0.0, 1.17)
rig.bone("cab", CAB_PIVOT, "frame", axis=(0, 1, 0), limits=dict(tilt_deg=(0, 42)), note="tilts forward about +Y for engine access")

# Side profile [side] (x, z). Bottom edge follows the foot well (z 1.19) and the wheel-arch box.
CAB_PROFILE = [(1.240, 1.19), (CAB_FRONT + 0.010, 1.60), (CAB_FRONT, 1.95), (1.120, 2.055), (0.900, 2.660), (0.885, 2.750), (0.820, 2.830), (0.700, 2.875), (0.450, CAB_ROOF),
               (-0.520, CAB_ROOF), (-0.610, 2.870), (-0.655, 2.790), (CAB_REAR, 2.660), (CAB_REAR, 1.900), (-0.565, 1.530),
               (-0.260, 1.530), (0.000, 1.530), (0.280, 1.500), (0.480, 1.420), (0.620, 1.300), (0.690, 1.190)]
WALL = 0.035
# All boolean cuts are made on the straight-sided prism; the tumblehome is applied afterwards (bent n-gons break the exact solver).
shell = K.prism("cab_shell", CAB_PROFILE, -CAB_HALF_W, CAB_HALF_W, PAINT, axis="y")
inner = K.prism("cab_inner", offset_poly(CAB_PROFILE, WALL), -CAB_HALF_W + WALL, CAB_HALF_W - WALL, None, axis="y")
boolean(shell, inner)
# Door window [side]: sill z 2.03, top 2.56, front edge parallel to the A pillar, rear x 0.09; fixed quarter light ahead of x 0.645.
DOOR_WIN = [(1.020, 2.030), (0.870, 2.560), (0.090, 2.560), (0.090, 2.030)]
boolean(shell, K.prism("c", DOOR_WIN, -1.4, 1.4, None, axis="y"))
# Sleeper window [side]: x -0.555..-0.21, z 2.03..2.57, rounded corners
boolean(shell, K.prism("c", K.rounded_rect(0.345, 0.54, 0.06, 5, -0.3825, 2.30), -1.4, 1.4, None, axis="y"))
# Windscreen [front]: two panes, y 0.02..1.04 at the base, z 2.09..2.64
def ws_x(z):
    return 1.120 - (z - 2.055) * (0.220 / 0.605)
for s in (1, -1):
    c = K.prism("c", [(ws_x(2.095) + 0.07, 2.095), (ws_x(2.095) - 0.09, 2.095), (ws_x(2.640) - 0.09, 2.640), (ws_x(2.640) + 0.07, 2.640)],
                s * 0.022, s * 1.045, None, axis="y")
    boolean(shell, c)
# Doors [side]: x 0.04..1.077, z 1.56..2.62
doors = {}
for s, sn in ((1, "L"), (-1, "R")):
    d = shell.copy(); d.data = shell.data.copy(); d.name = f"door_{sn}"; d.data.name = d.name
    bpy.context.scene.collection.objects.link(d)
    boolean(d, K.box("c", (0.046, 1.071), (s * 0.80, s * 1.40), (1.566, 2.628), None), "INTERSECT")
    doors[sn] = d
for s in (1, -1):
    boolean(shell, K.box("c", (0.040, 1.077), (s * 0.80, s * 1.40), (1.560, 2.634), None))
boolean(shell, K.box("engine_hole", (-0.145, 0.52), (-0.30, 0.14), (1.20, 1.70), None))     # the floor is open under the engine-cover lid
tumble(shell)
paint_inside(shell)
K.bevel(shell, 0.028, 3, 50.0)     # the pressed-steel cab has soft ~3 cm corners
add(shell, "cab")
assert len(shell.data.polygons) > 60, "cab shell boolean failed"

for s, sn in ((1, "L"), (-1, "R")):
    hinge = (1.077, s * CAB_HALF_W, 2.05)
    db = f"door_{sn}"
    rig.bone(db, hinge, "cab", axis=(0, 0, 1), limits=dict(open_deg=(-72, 0) if s > 0 else (0, 72)), note="hinged at the front edge")
    d = paint_inside(tumble(doors[sn]))
    assert len(d.data.polygons) > 10, "door boolean failed"
    K.bevel(d, 0.010, 2, 50.0)
    add(d, db)
    y0 = s * (CAB_HALF_W - 0.022)
    glass = tumble(K.prism(f"door_glass_{sn}", [(1.030, 2.020), (0.875, 2.570), (0.080, 2.570), (0.080, 2.020)], y0 - 0.003, y0 + 0.003, GLASS, axis="y"))
    add(glass, db, sub=True)
    bar = tumble(K.prism(f"door_quarterlight_bar_{sn}", [(0.660, 2.03), (0.630, 2.03), (0.630, 2.56), (0.660, 2.56)], y0 - 0.012, y0 + 0.012, PLASTIC, axis="y"))
    add(bar, db, sub=True)
    for k, (pa, pb_) in enumerate(zip(DOOR_WIN, DOOR_WIN[1:] + DOOR_WIN[:1])):   # rubber frame round the door glass
        va, vb = Vector((pa[0], 0, pa[1])), Vector((pb_[0], 0, pb_[1]))
        dirv = (vb - va).normalized()
        nrm = Vector((dirv.z, 0, -dirv.x))
        if nrm.dot(Vector((0.55, 0, 2.30)) - va) > 0:
            nrm = -nrm
        q = [va - dirv * 0.02, vb + dirv * 0.02, vb + dirv * 0.02 + nrm * 0.024, va - dirv * 0.02 + nrm * 0.024]
        sl = tumble(K.prism(f"door_window_seal_{sn}{k}", [(v.x, v.z) for v in q], s * CAB_HALF_W - 0.006, s * CAB_HALF_W + 0.005, RUBBER_FLAP, axis="y"))
        add(sl, db, sub=True)
    hd = K.join(f"door_handle_{sn}", [K.box("h", (0.105, 0.245), (s * CAB_HALF_W, s * (CAB_HALF_W + 0.03)), (1.715, 1.765), PLASTIC, 0.008)])   # [side] px 760-850 -> x 0.06..0.25, z 1.74
    add(hd, db)
    trim = K.box(f"door_inner_panel_{sn}", (0.07, 1.04), (s * (CAB_HALF_W - WALL - 0.012), s * (CAB_HALF_W - WALL)), (1.60, 2.00), INTERIOR, 0.004)
    add(trim, db, sub=True)
    sg = tumble(K.prism(f"sleeper_glass_{sn}", K.rounded_rect(0.36, 0.555, 0.06, 5, -0.3825, 2.30), y0 - 0.003, y0 + 0.003, GLASS, axis="y"))
    add(sg, "cab", sub=True)
    wg = tumble(K.prism(f"windscreen_{sn}", [(ws_x(2.085) - 0.012, 2.085), (ws_x(2.085) - 0.018, 2.085), (ws_x(2.65) - 0.018, 2.65), (ws_x(2.65) - 0.012, 2.65)],
                        s * 0.012, s * 1.055, GLASS, axis="y"))
    add(wg, "cab", sub=True)
    wz0, wz1 = 2.095, 2.640
    for k, (za, zb, ya, yb) in enumerate(((wz0 - 0.02, wz0 + 0.004, 0.0, 1.07), (wz1 - 0.004, wz1 + 0.02, 0.0, 1.07), (wz0, wz1, 1.043, 1.07), (wz0, wz1, 0.0, 0.024))):
        fr = tumble(K.prism(f"windscreen_seal_{sn}{k}", [(ws_x(za) + 0.006, za), (ws_x(za) - 0.006, za), (ws_x(zb) - 0.006, zb), (ws_x(zb) + 0.006, zb)],
                            s * ya, s * yb, RUBBER_FLAP, axis="y"))
        add(fr, "cab", sub=True)
    for k, (za, zb, xa, xb) in enumerate(((2.02, 2.05, -0.57, -0.195), (2.55, 2.58, -0.57, -0.195), (2.02, 2.58, -0.57, -0.545), (2.02, 2.58, -0.22, -0.195))):
        fr = tumble(K.box(f"sleeper_seal_{sn}{k}", (xa, xb), (s * CAB_HALF_W - 0.004, s * CAB_HALF_W + 0.005), (za, zb), RUBBER_FLAP))
        add(fr, "cab", sub=True)
    # wipers [front]: both lie towards -Y; pivots at y +0.72 / -0.28 on the cowl, blade z ~2.145
    wpv = (1.135, 0.72 if s > 0 else -0.28, 2.075)
    wn = f"wiper_{sn}"
    rig.bone(wn, wpv, "cab", axis=(0.940, 0.0, 0.342), limits=dict(sweep_deg=(0, 90)), note="rotate about the windscreen normal (pointing out of the glass)")
    bx = ws_x(2.145) + 0.012
    wp = K.join(f"wiper_arm_{sn}", [K.cyl("boss", (1.095, wpv[1], 2.045), (1.142, wpv[1], 2.082), 0.018, PLASTIC, 10), K.tube("a", [wpv, (bx + 0.006, wpv[1] - 0.47, 2.145)], 0.006, PLASTIC, 6),
                                    K.box("b", (bx - 0.004, bx + 0.008), (wpv[1] - 0.69, wpv[1] - 0.29), (2.137, 2.153), PLASTIC)])
    add(wp, wn)
    # corner lamp cluster [front]: y 1.03..1.16, z 1.30..1.59; [top]: wraps the corner, x 1.08..1.29
    cl = K.box(f"corner_lamp_{sn}", (1.10, 1.325), (s * 1.02, s * 1.165), (1.275, 1.615), PLASTIC, 0.02)
    for _z0, _z1 in ((1.505, 1.600), (1.400, 1.495), (1.290, 1.390)):      # three open cells, front and outer side
        boolean(cl, K.box("c", (1.165, 1.40), (s * 1.030, s * 1.25), (_z0, _z1), None))
    add(cl, "cab")
    box_lamp(f"turn_F{sn}", (1.17, 1.336), (s * 1.035, s * 1.172), (1.510, 1.595), GLASS_AMBER, pb(cl), (1, 0, 0))
    box_lamp(f"park_{sn}", (1.17, 1.336), (s * 1.035, s * 1.172), (1.405, 1.490), GLASS_LAMP, pb(cl), (1, 0, 0))
    box_lamp(f"side_F{sn}", (1.17, 1.336), (s * 1.035, s * 1.172), (1.295, 1.385), GLASS_AMBER, pb(cl), (0, s, 0))
    dfl = K.box(f"corner_deflector_{sn}", (1.13, 1.275), (s * 1.135, s * 1.160), (1.62, 2.12), PAINT, 0.01)     # [side] diff: x 1.13..1.275, z 1.62..2.12
    add(dfl, "cab")
    # round lamps in the front panel [front]: (y 0.84, z 1.36), r 0.105
    rl = K.lathe(f"panel_lamp_{sn}", [(-0.06, 0.0), (-0.06, 0.06), (-0.01, 0.104), (0.024, 0.107), (0.024, 0.092), (-0.008, 0.091), (-0.048, 0.052), (-0.048, 0.0)],
                 PLASTIC, origin=(CAB_FRONT, s * 0.84, 1.36), axis=(1, 0, 0), seg=28)
    add(rl, "cab")
    halogen_lamp(f"drive_{sn}", (CAB_FRONT + 0.020, s * 0.84, 1.36), (1, 0, 0), 0.176, 0.176, pb(rl), round_=True, depth=0.040)
    # roof marker lamps [front]: y 0.865, z 2.89
    ml = K.box(f"roof_marker_{sn}", (0.555, 0.625), (s * 0.825, s * 0.905), (2.862, 2.874), PLASTIC, 0.003)
    add(ml, "cab")
    box_lamp(f"marker_roof_{sn}", (0.56, 0.62), (s * 0.83, s * 0.90), (2.870, 2.908), GLASS_AMBER, pb(ml), (0, 0, 1))

# Wheel-arch flares [side]/[dim]: 2500 wide, outer edge through the points below; rear part drops behind the wheel.
ARCH = [(0.700, 0.800), (0.700, 1.020), (0.640, 1.220), (0.500, 1.390), (0.300, 1.490), (0.050, 1.530), (-0.240, 1.530), (-0.300, 1.470),
        (-0.520, 1.220), (-0.700, 0.950), (-0.770, 0.740)]
arch_o = K.smooth_path(ARCH, 4)
arch_i = []
for i, p in enumerate(arch_o):
    a, b = Vector(arch_o[max(0, i - 1)]), Vector(arch_o[min(len(arch_o) - 1, i + 1)])
    t = (b - a).normalized()
    nrm = Vector((t.y, -t.x))
    if nrm.dot(Vector((0.0, 0.62)) - Vector(p)) < 0:
        nrm = -nrm
    arch_i.append(tuple(Vector(p) + nrm * 0.014))      # pressed sheet with a rolled edge, not a thick band


def _fender(name):
    # Full-depth guard only over the top of the tyre; the front and rear drops are outer lips, so the steered
    # tyre can swing under them (check_rig.py: the outer wheel's leading shoulder reaches x 0.68 at y 0.97).
    lip = K.prism("lip", arch_o + arch_i[::-1], 1.10, FENDER_HALF_W, PLASTIC, axis="y", bev=0.008)
    top = [k for k, q in enumerate(arch_o) if q[1] >= 1.30]
    k0, k1 = top[0], top[-1]
    roof = K.prism("roof", arch_o[k0:k1 + 1] + arch_i[k0:k1 + 1][::-1], 0.84, 1.10, PLASTIC, axis="y", bev=0.008)
    return K.join(name, [lip, roof])
both("fender", _fender, "cab")
for s, sn in ((1, "L"), (-1, "R")):   # side marker lamp on the arch [side]: x -0.02..0.11, z 1.49..1.56
    sm = K.box(f"side_marker_{sn}", (-0.025, 0.115), (s * 1.215, s * 1.232), (1.480, 1.550), PLASTIC, 0.003)
    add(sm, "cab")
    box_lamp(f"marker_side_{sn}", (-0.02, 0.11), (s * 1.228, s * 1.264), (1.485, 1.545), GLASS_AMBER, pb(sm), (0, s, 0))
    skirt = K.box(f"lower_cab_panel_{sn}", (0.70, 1.20), (s * (CAB_HALF_W - 0.0), s * (CAB_HALF_W + 0.012)), (1.20, 1.54), PAINT, 0.004)
    add(skirt, "cab", sub=True)

# Front panel [front]: plain upper panel z 1.59..1.95, grille panel z 1.19..1.59 with 3x3 slots and the name.
seam = K.box("front_panel_seam", (CAB_FRONT + 0.006, CAB_FRONT + 0.014), (-1.005, 1.005), (1.585, 1.595), PLASTIC)
add(seam, "cab", sub=True)
slots = []
for zc in (1.44, 1.36, 1.28):
    for y0, y1 in ((-0.65, -0.225), (-0.205, 0.20), (0.23, 0.65)):
        slots.append(K.prism("s", [(p[0], p[1]) for p in K.rounded_rect(abs(y1 - y0), 0.036, 0.017, 4, (y0 + y1) / 2, zc)], CAB_FRONT - 0.03, CAB_FRONT + 0.0125, DARK, axis="x"))
grille = K.join("grille_slots", slots)
add(grille, "cab", sub=True)
letters = []
for _k, ch in enumerate(BRAND):      # spaced block capitals across the panel, as the original lettering [front]: y -0.61..+0.62
    y = -0.615 + 1.235 * _k / (len(BRAND) - 1)
    cu = bpy.data.curves.new("txt", "FONT")
    cu.body = ch; cu.size = 0.080; cu.extrude = 0.005; cu.offset = 0.0025; cu.align_x = "CENTER"; cu.align_y = "CENTER"
    to = bpy.data.objects.new("txt", cu)
    bpy.context.scene.collection.objects.link(to)
    to.matrix_world = Matrix(((0, 0, 1, CAB_FRONT + 0.008), (1, 0, 0, y), (0, 1, 0, 1.54), (0, 0, 0, 1)))
    bpy.context.view_layer.update()
    me = bpy.data.meshes.new_from_object(to.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    me.transform(to.matrix_world)
    lo = bpy.data.objects.new("letter", me)
    bpy.context.scene.collection.objects.link(lo)
    me.materials.append(DARK)
    bpy.data.objects.remove(to, do_unlink=True)
    letters.append(lo)
badge = K.join("brand_letters", letters)
add(badge, "cab", sub=True)
cowl = K.box("cowl_panel", (1.13, CAB_FRONT + 0.004), (-1.0, 1.0), (1.955, 1.965), PLASTIC)
add(cowl, "cab", sub=True)

# Roof [top]/[side]: hatch x 0.25..0.67, y +-0.26; three identification lamps at x 0.76; searchlight at (0.93, +1.10, 2.72).
rig.bone("roof_hatch", (0.25, 0, CAB_ROOF), "cab", axis=(0, 1, 0), limits=dict(open_deg=(-60, 0)))
hatch = K.prism("roof_hatch_lid", K.rounded_rect(0.42, 0.52, 0.06, 5, 0.46, 0.0), CAB_ROOF - 0.005, CAB_ROOF + 0.03, PAINT, axis="z", bev=0.008)
add(hatch, "roof_hatch")
for i, y in enumerate((-0.19, 0.0, 0.17)):
    il = K.cyl(f"roof_id_lamp_{i}", (0.705, y, 2.84), (0.705, y, 2.872), 0.048, PLASTIC, 16)
    add(il, "cab")
    box_lamp(f"marker_id_{i}", (0.672, 0.738), (y - 0.033, y + 0.033), (2.868, 2.914), GLASS_AMBER, pb(il), (0, 0, 1))
rig.bone("searchlight", (0.93, 1.06, 2.72), "cab", axis=(0, 0, 1), limits=dict(pan_deg=(-120, 120), tilt_deg=(-30, 45)))
sl = K.join("searchlight_head", [K.lathe("b", [(-0.07, 0.0), (-0.06, 0.04), (-0.02, 0.062), (0.035, 0.066), (0.04, 0.060)], PLASTIC, origin=(0.93, 1.10, 2.72), axis=(1, 0, 0), seg=20),
                                 K.tube("a", [(0.93, 1.10, 2.655), (0.93, 1.06, 2.62), (0.90, 1.00, 2.62)], 0.008, PLASTIC, 6)])
add(sl, "searchlight")
halogen_lamp("search", (0.972, 1.10, 2.72), (1, 0, 0), 0.112, 0.112, "searchlight", round_=True, depth=0.05)

# Mirrors [front]: left head y 1.19..1.36, z 2.12..2.48; right: main y -1.43..-1.26, z 2.06..2.40 plus a small one above. [side] x ~1.06..1.10
def cab_half_width(z):
    """Half-width of the cab skin at height z (same law as tumble())."""
    if z <= 2.055:
        return CAB_HALF_W
    f = 1.0 - 0.106 * min(1.0, (z - 2.055) / 0.605)
    if z > 2.70:
        f *= 1.0 - 0.045 * min(1.0, (z - 2.70) / 0.20) ** 2
    return CAB_HALF_W * f


MIRROR_MOUNTS = []      # (name, point) checked against the cab skin after the build


def mirror_set(sn, s, y_in, y_out, heads):
    """C-shaped tubular bracket with the mirror heads clamped on its vertical post. Mounts: on the cab side just
    below the belt line, and on the windscreen pillar near the top of the door. The pillar leans back, so the upper
    mount sits at x = ws_x(z) - 0.03, not above the lower one."""
    mb = f"mirror_{sn}"
    ya = (y_in + y_out) / 2
    z_up = 2.50
    lo = Vector((1.095, s * cab_half_width(1.99), 1.99))
    hi = Vector((ws_x(z_up) - 0.030, s * cab_half_width(z_up), z_up))
    MIRROR_MOUNTS.extend(((f"mirror_{sn}_lower", lo.copy()), (f"mirror_{sn}_upper", hi.copy())))
    rig.bone(mb, (1.07, s * 1.13, 2.30), "cab", axis=(0, 0, 1), limits=dict(fold_deg=(-80, 80)))
    post_x = 1.115
    z_lo, z_hi = min(h[0] for h in heads) - 0.06, max(h[1] for h in heads) + 0.05
    out = Vector((0, s, 0))
    arm = K.join(f"mirror_arm_{sn}", [
        K.tube("a", [tuple(lo - out * 0.004), (1.10, s * (ya - 0.10), z_lo + 0.01), (post_x, s * (ya - 0.02), z_lo), (post_x, s * ya, z_lo + 0.03),
                     (post_x, s * ya, z_hi - 0.03), (post_x, s * (ya - 0.02), z_hi), (1.07, s * (ya - 0.10), z_hi - 0.005), tuple(hi - out * 0.004)], 0.013, PLASTIC, 10),
        K.tube("stay", [tuple(lo + Vector((0.0, -s * 0.004, 0.02))), (post_x, s * ya, (z_lo + z_hi) / 2)], 0.009, PLASTIC, 8),       # diagonal stay
        K.box("plate", (lo.x - 0.04, lo.x + 0.04), (lo.y - s * 0.006, lo.y + s * 0.012), (lo.z - 0.045, lo.z + 0.045), PLASTIC, 0.004),
        K.box("plate", (hi.x - 0.03, hi.x + 0.03), (hi.y - s * 0.012, hi.y + s * 0.014), (hi.z - 0.04, hi.z + 0.04), PLASTIC, 0.004)])
    add(arm, mb)
    for k, (z0, z1, w) in enumerate(heads):
        zc = (z0 + z1) / 2
        head = K.join(f"mirror_head_{sn}{k}", [K.prism("h", K.rounded_rect(w, z1 - z0, 0.045, 6, s * ya, zc), 1.058, 1.100, PLASTIC, axis="x", bev=0.008),     # rounded truck head
                                               K.prism("g", K.rounded_rect(w - 0.024, z1 - z0 - 0.024, 0.036, 6, s * ya, zc), 1.054, 1.060, MIRROR, axis="x"),
                                               K.box("clamp", (1.095, post_x + 0.018), (s * (ya - 0.03), s * (ya + 0.03)), (zc - 0.035, zc + 0.035), PLASTIC, 0.006)])
        add(head, mb)


mirror_set("L", 1, 1.19, 1.36, [(2.12, 2.48, 0.17)])
mirror_set("R", -1, 1.26, 1.43, [(2.06, 2.40, 0.17), (2.42, 2.58, 0.15)])
_bm = _b = None
import bmesh as _bmesh_m
from mathutils.bvhtree import BVHTree as _BVH
_bm = _bmesh_m.new()
for _o in (shell, doors["L"], doors["R"]):
    _bm.from_mesh(_o.data)
_skin = _BVH.FromBMesh(_bm)
_bm.free()
for _n, _p in MIRROR_MOUNTS:
    _d = _skin.find_nearest(_p)[3]
    assert _d < 0.015, f"{_n} mount is {_d * 1000:.0f} mm off the cab skin"

# ---------------------------------------------------------------------------------------------- cab surface detail
# Pressings, rails and hinges that the outline cannot show; positions follow the line work of the side/top/front views.
for s, sn in ((1, "L"), (-1, "R")):
    yb = s * CAB_HALF_W
    db = f"door_{sn}"
    for k, z in enumerate((1.615, 1.90)):      # door swage lines
        add(K.box(f"door_swage_{sn}{k}", (0.075, 1.045), (yb - 0.002, yb + 0.006), (z - 0.009, z + 0.009), PAINT, 0.004), db, sub=True)
    for k, z in enumerate((1.72, 2.00)):       # door hinges on the front edge (below the belt: above it the pillar leans back)
        add(K.cyl(f"door_hinge_{sn}{k}", (1.086, yb * (1.0 if z < 2.05 else 0.93) + s * 0.012, z - 0.04), (1.086, yb * (1.0 if z < 2.05 else 0.93) + s * 0.012, z + 0.04), 0.013, DARK, 10), "cab", sub=True)
    for k, z in enumerate((1.62, 1.72, 1.82)):  # ribs on the sleeper side panel
        add(K.box(f"sleeper_rib_{sn}{k}", (-0.62, 0.005), (yb - 0.002, yb + 0.006), (z - 0.008, z + 0.008), PAINT, 0.004), "cab", sub=True)
    drip = tumble(K.tube(f"drip_rail_{sn}", [(1.00, yb, 2.50), (0.905, yb, 2.648), (0.40, yb, 2.652), (-0.63, yb, 2.652)], 0.011, PAINT, 6))
    add(drip, "cab", sub=True)
    grab = K.tube(f"grab_handle_{sn}", [(-0.02, yb + s * 0.004, 1.70), (-0.02, yb + s * 0.045, 1.74), (-0.02, yb + s * 0.045, 2.00), (-0.02, yb + s * 0.004, 2.04)], 0.011, PLASTIC, 8)
    add(grab, "cab")
    lid = K.box(f"front_lid_gap_{sn}", (CAB_FRONT + 0.004, CAB_FRONT + 0.0125), (s * 0.995, s * 1.005), (1.60, 1.95), PLASTIC)
    add(lid, "cab", sub=True)
    latch = K.box(f"front_lid_latch_{sn}", (CAB_FRONT + 0.004, CAB_FRONT + 0.022), (s * 0.50, s * 0.58), (1.615, 1.64), DARK, 0.004)
    add(latch, "cab", sub=True)
for k, y in enumerate((-0.78, -0.47, -0.16, 0.16, 0.47, 0.78)):       # rear wall corrugations ([side] wavy rear edge)
    add(K.box(f"rear_wall_rib_{k}", (CAB_REAR - 0.014, CAB_REAR + 0.004), (y - 0.055, y + 0.055), (1.95, 2.58), PAINT, 0.012), "cab", sub=True)
for k, y in enumerate((-0.80, -0.55, 0.55, 0.80)):                    # roof stiffening ribs [top]
    add(K.tube(f"roof_rib_{k}", [(0.42, y, CAB_ROOF - 0.006), (-0.50, y, CAB_ROOF - 0.006)], 0.014, PAINT, 8), "cab", sub=True)
for k, x in enumerate((0.18, -0.30)):
    add(K.tube(f"roof_rib_x{k}", [(x, -0.82, CAB_ROOF - 0.006), (x, 0.82, CAB_ROOF - 0.006)], 0.012, PAINT, 8), "cab", sub=True)
# bumper pressings: rolled top/bottom lips and end caps
for k, (z0, z1) in enumerate(((0.885, 0.905), (1.100, 1.120))):
    lip = K.prism(f"bumper_lip_{k}", [(x + 0.010, y) for x, y in bump_prof[:6]] + [(x + 0.0, y) for x, y in bump_prof[:6]][::-1], z0, z1, WHITE, axis="z", bev=0.004)
    add(lip, pb(bumper), sub=True)

# ---------------------------------------------------------------------------------------------- interior (first-person view)
import types
import kz_interior
kz_interior.build(types.SimpleNamespace(**{k: v for k, v in globals().items() if not k.startswith("__")}))

# =============================================================================================== PLATFORM
rig.bone("bed", ((BED_X0 + BED_X1) / 2, 0, BED_FLOOR), "frame", note="drop-side platform")
bed_parts = []
for s in (1, -1):   # runners on the rails, outer sills
    bed_parts.append(K.box("runner", (BED_X0 + 0.03, BED_X1 + 0.05), (s * (FRAME_HALF_W - 0.08), s * FRAME_HALF_W), (FRAME_TOP, 1.40), PAINT_BED, 0.006))
    bed_parts.append(K.box("sill", (BED_X0, BED_X1), (s * (BED_HALF_W - 0.07), s * BED_HALF_W), (1.40, 1.50), PAINT_BED, 0.006))
for i in range(8):  # cross bearers [side]: brackets at x -1.48, -2.25, -3.0 ...
    xx = BED_X0 - 0.10 - i * (abs(BED_X1 - BED_X0) - 0.2) / 7
    bed_parts.append(K.box("bearer", (xx - 0.04, xx + 0.04), (-BED_HALF_W + 0.02, BED_HALF_W - 0.02), (1.305, 1.40), PAINT_BED, 0.006))
bed_parts += [K.box("sill_f", (BED_X0, BED_X0 + 0.06), (-BED_HALF_W, BED_HALF_W), (1.40, 1.50), PAINT_BED, 0.006),
              K.box("sill_r", (BED_X1, BED_X1 + 0.07), (-BED_HALF_W, BED_HALF_W), (1.40, 1.50), PAINT_BED, 0.006)]
bed = K.join("bed_frame", bed_parts)
add(bed, "bed")
planks = []
NPL = 12
pw = (2 * BED_HALF_W - 0.02) / NPL
for i in range(NPL):
    y0 = -BED_HALF_W + 0.01 + i * pw
    planks.append(K.box("p", (BED_X0, BED_X1), (y0 + 0.003, y0 + pw - 0.003), (1.495, BED_FLOOR), WOOD, 0.003, 1))
floor = K.join("bed_floor", planks)
add(floor, "bed")


def board(name, a0, a1, z0, z1, mat, along="x", at=0.0, out=1):
    """Corrugated steel drop side between a0 and a1 on the `along` axis, standing at `at`, facing `out`."""
    ribs = 7
    prof = []
    t = 0.030
    h = z1 - z0
    # outer face with trapezoidal ribs, then back along the inner face
    for k in range(ribs):
        zc0 = z0 + 0.03 + k * (h - 0.06) / ribs
        zc1 = z0 + 0.03 + (k + 1) * (h - 0.06) / ribs
        p = (zc1 - zc0)
        prof += [(t * 0.45, zc0 + p * 0.08), (t, zc0 + p * 0.28), (t, zc0 + p * 0.72), (t * 0.45, zc0 + p * 0.92)]
    prof = [(t * 0.45, z0 + 0.03)] + prof + [(t * 0.45, z1 - 0.03), (0.0, z1 - 0.03), (0.0, z0 + 0.03)]
    frame_parts = []
    if along == "x":
        panel = K.prism("panel", [(at + out * p[0], p[1]) for p in prof], a0, a1, mat, axis="x")
        frame_parts += [K.box("rt", (a0, a1), (at - out * 0.004, at + out * 0.042), (z1 - 0.035, z1), mat, 0.006),
                        K.box("rb", (a0, a1), (at - out * 0.004, at + out * 0.042), (z0, z0 + 0.035), mat, 0.006)]
        for a in (a0, a1):
            sg = 1 if a == min(a0, a1) else -1
            frame_parts.append(K.box("end", (a, a + sg * 0.035), (at - out * 0.004, at + out * 0.042), (z0, z1), mat, 0.006))
        n = max(2, int(abs(a1 - a0) / 0.40))
        for k in range(n):   # stake pockets / tie hooks on the boards [side]
            xx = a0 + (k + 0.5) * (a1 - a0) / n
            frame_parts.append(K.prism("hook", [(xx - 0.016, z0 + 0.20), (xx + 0.016, z0 + 0.20), (xx + 0.016, z0 + 0.12), (xx, z0 + 0.085), (xx - 0.016, z0 + 0.12)],
                                       at + out * 0.030, at + out * 0.046, STEEL, axis="y"))
    else:
        panel = K.prism("panel", [(at + out * p[0], p[1]) for p in prof], a0, a1, mat, axis="y")
        frame_parts += [K.box("rt", (at - out * 0.004, at + out * 0.042), (a0, a1), (z1 - 0.035, z1), mat, 0.006),
                        K.box("rb", (at - out * 0.004, at + out * 0.042), (a0, a1), (z0, z0 + 0.035), mat, 0.006)]
        for a in (a0, a1):
            sg = 1 if a == min(a0, a1) else -1
            frame_parts.append(K.box("end", (at - out * 0.004, at + out * 0.042), (a, a + sg * 0.035), (z0, z1), mat, 0.006))
        n = max(2, int(abs(a1 - a0) / 0.40))
        for k in range(n):
            yy = a0 + (k + 0.5) * (a1 - a0) / n
            frame_parts.append(K.prism("hook", [(yy - 0.016, z0 + 0.20), (yy + 0.016, z0 + 0.20), (yy + 0.016, z0 + 0.12), (yy, z0 + 0.085), (yy - 0.016, z0 + 0.12)],
                                       at + out * 0.030, at + out * 0.046, STEEL, axis="x"))
    return K.join(name, [panel] + frame_parts)


# Side boards [side]: two per side, split by the centre post at x -3.82..-4.03; thin intermediate posts at -2.60 and -5.13.
POST_MID = (-4.03, -3.82)
SIDE_SPANS = ((BED_X0 - 0.002, POST_MID[1]), (POST_MID[0], BED_X1 + 0.045))
Z_B0 = BED_FLOOR + 0.005
for s, sn in ((1, "L"), (-1, "R")):
    yb = s * (BED_HALF_W - 0.045)
    for k, (xa, xb) in enumerate(SIDE_SPANS):
        bn = f"sideboard_{sn}{k + 1}"
        rig.bone(bn, ((xa + xb) / 2, s * BED_HALF_W, Z_B0), "bed", axis=(1, 0, 0),
                 limits=dict(drop_deg=(0, 180) if s < 0 else (-180, 0)), note="hinged along its bottom edge; drops outwards")
        b = board(bn + "_panel", xa, xb, Z_B0, BOARD_TOP, PAINT_BED, "x", yb, s)
        add(b, bn)
        xm = -2.60 if k == 0 else -5.13
        stiff = K.box(f"sideboard_{sn}{k + 1}_stiffener", (xm - 0.02, xm + 0.02), (yb + s * 0.03, yb + s * 0.048), (Z_B0, BOARD_TOP), PAINT_BED, 0.004)
        add(stiff, bn, sub=True)
    post = K.box(f"bed_post_mid_{sn}", (POST_MID[0] + 0.005, POST_MID[1] - 0.005), (s * (BED_HALF_W - 0.06), s * BED_HALF_W), (1.235, BOARD_TOP + 0.01), PAINT_BED, 0.008)
    add(post, "bed")
    for xx, nm in ((BED_X0 + 0.0, "front"), (BED_X1 + 0.005, "rear")):
        cp = K.box(f"bed_post_{nm}_{sn}", (xx, xx + 0.04), (s * (BED_HALF_W - 0.05), s * BED_HALF_W), (1.40, 1.98), PAINT_BED, 0.006)
        add(cp, "bed")
for s, sn in ((1, "L"), (-1, "R")):       # board hinges on the sill and over-centre latches at the posts [side]
    for k, (xa, xb) in enumerate(SIDE_SPANS):
        n = 3
        hs = []
        for q in range(n):
            xx = xa + (q + 0.5) * (xb - xa) / n
            hs.append(K.cyl("hg", (xx - 0.05, s * (BED_HALF_W + 0.004), Z_B0 - 0.012), (xx + 0.05, s * (BED_HALF_W + 0.004), Z_B0 - 0.012), 0.014, STEEL, 8))
            hs.append(K.box("hp", (xx - 0.035, xx + 0.035), (s * (BED_HALF_W - 0.004), s * (BED_HALF_W + 0.008)), (1.43, Z_B0 - 0.01), STEEL))
        add(K.join(f"sideboard_hinges_{sn}{k + 1}", hs), "bed", sub=True)
    for k, xx in enumerate((BED_X0 + 0.02, POST_MID[1] - 0.012, POST_MID[0] + 0.012, BED_X1 + 0.025)):
        lt = K.join(f"board_latch_{sn}{k}", [K.box("l", (xx - 0.022, xx + 0.022), (s * (BED_HALF_W - 0.012), s * (BED_HALF_W + 0.014)), (BOARD_TOP - 0.13, BOARD_TOP - 0.03), STEEL, 0.004),
                                              K.tube("h", [(xx, s * (BED_HALF_W + 0.014), BOARD_TOP - 0.05), (xx, s * (BED_HALF_W + 0.035), BOARD_TOP - 0.07), (xx, s * (BED_HALF_W + 0.03), BOARD_TOP - 0.16)], 0.006, STEEL, 6)])
        add(lt, "bed")
head = board("headboard", -BED_HALF_W + 0.05, BED_HALF_W - 0.05, Z_B0, 1.98, PAINT_BED, "y", BED_X0 + 0.004, 1)
add(head, "bed")
rig.bone("tailgate", (BED_X1, 0, Z_B0), "bed", axis=(0, 1, 0), limits=dict(drop_deg=(0, 180)), note="hinged along its bottom edge; drops rearwards")
tg = board("tailgate_panel", -BED_HALF_W + 0.05, BED_HALF_W - 0.05, Z_B0, 1.925, PAINT_BED, "y", BED_X1 + 0.045, -1)   # [rear] top 1.925
add(tg, "tailgate")
tgs = K.box("tailgate_stiffener", (BED_X1 - 0.005, BED_X1 + 0.013), (-0.025, 0.025), (Z_B0, 1.925), PAINT_BED, 0.004)
add(tgs, "tailgate", sub=True)
for s, sn in ((1, "L"), (-1, "R")):   # grab rails on the rear corners [rear]: y 0.82..1.04, z 2.0..2.13
    gr = K.tube(f"grab_rail_{sn}", [(BED_X1 + 0.02, s * 0.82, 1.92), (BED_X1 + 0.02, s * 0.82, 2.11), (BED_X1 + 0.02, s * 0.84, 2.13), (BED_X1 + 0.02, s * 1.02, 2.13), (BED_X1 + 0.02, s * 1.04, 2.11), (BED_X1 + 0.02, s * 1.04, 1.92)], 0.009, PAINT_BED, 6)
    add(gr, "tailgate")

# Tilt [side]/[rear]: bows and canvas. Removable as one unit (bone `tilt`); hide the "tilt" collection for an open platform.
rig.bone("tilt", ((TILT_X0 + TILT_X1) / 2, 0, 2.6), "bed", note="canvas tilt with its bows; hide or detach for an open platform")
SEC = [(BED_HALF_W, 1.885), (BED_HALF_W, TILT_EAVE - 0.06), (BED_HALF_W - 0.02, TILT_EAVE), (0.86, TILT_SHOULDER - 0.03), (0.80, TILT_SHOULDER), (0.0, TILT_RIDGE)]
SEC_FULL = SEC + [(-y, z) for y, z in reversed(SEC[:-1])]
bows = []
for i in range(6):
    xx = TILT_X0 - 0.03 - i * (abs(TILT_X1 - TILT_X0) - 0.06) / 5
    bows.append(K.tube("bow", [(xx, y * 0.985, z - 0.015 if z > 2 else 1.55) for y, z in SEC_FULL], 0.017, PAINT_BED, 8))
bows_o = K.join("tilt_bows", bows)
add(bows_o, "tilt")
secs = []
NX = 31
for i in range(NX):
    t = i / (NX - 1)
    xx = TILT_X0 + (TILT_X1 - TILT_X0) * t
    sag = 0.012 * math.sin(math.pi * ((t * 5) % 1.0)) ** 2        # canvas sags a little between the bows
    secs.append([(xx, y, z - (sag if z > 2.2 else 0.0) * (1.0 if abs(y) < 0.9 else 0.3)) for y, z in SEC_FULL])
canvas = K.loft("tilt_canvas", secs, CANVAS, closed_sections=False, caps=False, smooth=50.0)
ends = [K.mesh_obj("end", [(xx, y, z) for y, z in SEC_FULL], [list(range(len(SEC_FULL)))], CANVAS) for xx in (TILT_X0, TILT_X1)]
canvas = K.join("tilt_canvas", [canvas] + ends)
md = canvas.modifiers.new("s", "SOLIDIFY"); md.thickness = 0.004; md.offset = -1
K.apply_modifiers(canvas)
add(canvas, "tilt")

# =============================================================================================== IMPERFECTION + MUD
# Nothing on a working truck is straight or clean. (1) every pressed/fabricated part gets waviness and dents,
# (2) the wheels throw mud at the underbody: rays from each tyre leave caked clumps where they land.
import random
from mathutils import noise as _noise
from mathutils.bvhtree import BVHTree
import bmesh as _bmesh

ROUGH = [  # (name prefixes, waviness m, dents, dent depth m)
    (("cab_shell", "door_L", "door_R"), 0.0016, 3, 0.005),
    (("sideboard_", "tailgate_panel", "headboard"), 0.0030, 5, 0.016),
    (("front_bumper",), 0.0030, 4, 0.018),
    (("fender_",), 0.0035, 4, 0.016),
    (("fuel_tank_", "battery_box", "tool_box", "cab_step", "engine_guard", "air_reservoir_"), 0.0022, 3, 0.012),
    (("bed_frame", "bed_post", "corner_deflector", "rear_crossmember", "spare_carrier", "exhaust", "frame_rails", "mudflap_bracket",
      "crossmember_", "bumper_bracket", "lower_cab_panel", "roof_hatch_lid", "tail_lamp", "grab_rail", "tilt_bows"), 0.0020, 2, 0.008),
]
rigid_objs = [o for o, _ in rig.parts]
for k, ob in enumerate(rigid_objs):
    for prefixes, wave, dents, depth in ROUGH:
        if ob.name.startswith(prefixes):
            K.roughen(ob, seed=k * 17 + 3, wave=wave, dents=dents, dent_depth=depth)
            break

# --- mud thrown by the wheels
SKIP_MUD = ("engine_v8", "radiator", "engine_mounts", "lens_", "bulb_", "reflector_", "tell_", "switch_", "int_", "needle_", "stalk_", "window_crank", "rim_", "tire_", "spare", "door_glass", "windscreen", "sleeper_glass", "mirror", "tilt_", "seat_", "cab_interior", "dashboard",
            "steering", "instrument", "pedal", "gear_lever", "handbrake", "brand_letters", "headlight", "bumper_lamp", "panel_lamp", "number_plate")
targets = [o for o in rigid_objs if not o.name.startswith(SKIP_MUD)]
allv, allf, owner = [], [], []
for ob in targets:
    base = len(allv)
    allv += [v.co.copy() for v in ob.data.vertices]
    for pl in ob.data.polygons:
        vs = [base + i for i in pl.vertices]
        for q in range(1, len(vs) - 1):
            allf.append((vs[0], vs[q], vs[q + 1])); owner.append(ob)
tree = BVHTree.FromPolygons(allv, allf)
rnd = random.Random(4310)
clumps = {}     # bone -> list of (verts, faces)
ico = _bmesh.new()
_bmesh.ops.create_icosphere(ico, subdivisions=2, radius=1.0)
ico_v = [v.co.copy() for v in ico.verts]
ico_f = [[v.index for v in f.verts] for f in ico.faces]
ico.free()
n_hits = 0
for wn, w in WHEELS.items():
    c = Vector(w["centre"]); s_ = w["side"]
    for _ in range(520):
        d = Vector((rnd.uniform(-1.0, 0.55), -s_ * rnd.uniform(-0.25, 1.0), rnd.uniform(0.05, 1.0))).normalized()
        o = c + d * 0.66 + Vector((0, rnd.uniform(-0.18, 0.18), 0))
        hit, nrm, idx, dist = tree.ray_cast(o, d, 2.4)
        if hit is None or hit.z > 1.75 or (1.26 < hit.z and -0.63 < hit.x < 1.21 and abs(hit.y) < 1.08):     # none inside the cab (it is open to the engine below)
            continue
        ob = owner[idx]
        r = rnd.uniform(0.007, 0.030) * (1.3 if dist < 0.8 else 0.8)
        if nrm.dot(d) > 0:
            nrm = -nrm
        t1 = nrm.orthogonal().normalized(); t2 = nrm.cross(t1)
        flat_k = rnd.uniform(0.12, 0.30)
        sx, sy = rnd.uniform(0.8, 2.4), rnd.uniform(0.8, 1.6)
        ph = Vector((rnd.uniform(0, 50), rnd.uniform(0, 50), rnd.uniform(0, 50)))
        vs = []
        for v in ico_v:
            k_ = 1.0 + 0.35 * _noise.noise(v * 1.7 + ph)
            vs.append(hit + nrm * (r * flat_k * (v.z * k_ + 0.25)) + t1 * (r * sx * v.x * k_) + t2 * (r * sy * v.y * k_) - Vector((0, 0, max(0.0, -v.z) * r * 0.5 * abs(nrm.z < 0.3))))
        clumps.setdefault(pb(ob), []).append(vs)
        n_hits += 1
mud_objs = []
for bone, lst in clumps.items():
    verts, faces = [], []
    for vs in lst:
        b0 = len(verts)
        verts += [tuple(v) for v in vs]
        faces += [[b0 + i for i in f] for f in ico_f]
    mo = K.mesh_obj(f"mud_{bone}", verts, faces, MUD, smooth=70.0)
    rig.add(mo, bone, sub=True)
    mud_objs.append(mo.name)
print(f"mud: {n_hits} clumps on {len(clumps)} bones")

# =============================================================================================== RIG, CHECKS, EXPORT
arm = rig.build()
arm["tilt_objects"] = ["tilt_bows", "tilt_canvas"]
tilt_col = bpy.data.collections.new("tilt")
bpy.context.scene.collection.children.link(tilt_col)
for n in arm["tilt_objects"]:
    o = bpy.data.objects[n]
    tilt_col.objects.link(o)
    bpy.context.scene.collection.objects.unlink(o)
mud_col = bpy.data.collections.new("mud")      # dirt geometry: hide for a clean truck, leave out of the game export
bpy.context.scene.collection.children.link(mud_col)
for n in mud_objs:
    o = bpy.data.objects[n]
    mud_col.objects.link(o)
    bpy.context.scene.collection.objects.unlink(o)

meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
lo = Vector((1e9,) * 3); hi = Vector((-1e9,) * 3)
for o in meshes:
    for c in o.bound_box:
        p = o.matrix_world @ Vector(c)
        lo = Vector(map(min, lo, p)); hi = Vector(map(max, hi, p))
tris = sum(len(p.vertices) - 2 for o in meshes for p in o.data.polygons)
summary = dict(
    subject="KamAZ-43114 6x6 flatbed",
    length_m=round(hi.x - lo.x, 3), width_over_mirrors_m=round(hi.y - lo.y, 3), height_m=round(hi.z - lo.z, 3),
    front_x=round(hi.x, 3), rear_x=round(lo.x, 3), wheelbase_m=[-AXLE_X[1], AXLE_X[1] - AXLE_X[2]], track_m=TRACK,
    tyre=dict(size="425/85 R21", free_radius_m=W.R_FREE, static_radius_m=W.R_STATIC, section_width_m=W.SECTION_W, ring_bones=W.SECTORS),
    objects=len(meshes), bones=len(rig.order), triangles=tris)
print(json.dumps(summary, indent=1))

hier = rig.hierarchy()
json.dump(dict(frame="+X forward, +Y left, +Z up, metres; origin on the ground under the front axle centre; every bone's rest axes equal the vehicle axes",
               unity="exported FBX is rotated so vehicle +X -> Unity +Z, +Y -> -X, +Z -> +Y",
               wheels={k: dict(bone=v["bone"], centre=v["centre"], side=v["side"], axle=v["axle"], knuckle=v["knuckle"],
                               ring_prefix=v["prefix"], ring_bones=W.SECTORS) for k, v in WHEELS.items()},
               tyre=summary["tyre"], bones=hier), open(os.path.join(OUT, "rig_hierarchy.json"), "w"), indent=1)
json.dump(summary, open(os.path.join(OUT, "build_summary.json"), "w"), indent=1)
json.dump(dict(frame="+X forward, +Y left, +Z up, metres", note="lens_<id> is the glass, bulb_<id> the filament; `function` groups lamps that switch together",
               lamps=LAMPS), open(os.path.join(OUT, "lamps.json"), "w"), indent=1)

bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "kamaz_43114.blend"))
print("saved", os.path.join(OUT, "kamaz_43114.blend"))
