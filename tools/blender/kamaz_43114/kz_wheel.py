"""Wheel + soft tyre builder: 425/85 R21 on a 310-533 disc wheel with central tyre inflation (KamAZ-43114).

Everything is built in the wheel frame (origin = wheel centre, axle = Y, +Y = outboard for a left wheel).
Dimensions measured from the reference sheet: free radius 0.630 (the drawing draws the unloaded tyre circle and
puts the hub at the 590 static radius), rim outer ring r 0.308, stud circle r 0.14 with 10 studs, hub r 0.085.
"""
import math

import bmesh
from mathutils import Vector

import kz_common as K

R_FREE = 0.630          # unloaded tyre radius (drawing: d 1260)
R_STATIC = 0.590        # drawing "Rct = 590"
SECTION_W = 0.425       # 425/85 R21
R_CARCASS = 0.607       # tread base (between lugs)
LUG_H = R_FREE - R_CARCASS
R_BEAD = 0.268          # 21 in bead seat
R_FLANGE = 0.295
RIM_HALF_W = 0.155      # 310 mm rim
SECTORS = 32
N_LUGS = 22             # chevron pitches per side

# Half cross-section (y from the centre plane, radius), crown -> bead.
_HALF = [(0.000, R_CARCASS), (0.080, R_CARCASS), (0.150, R_CARCASS - 0.003), (0.182, R_CARCASS - 0.014),
         (0.202, R_CARCASS - 0.040), (0.2115, 0.530), (0.2125, 0.470), (0.208, 0.410), (0.194, 0.355),
         (0.176, 0.318), (0.163, 0.300), (0.157, R_BEAD + 0.012)]


def carcass_profile(sub=4):
    half = K.smooth_path(_HALF, sub)
    return [(-y, r) for y, r in reversed(half)][:-1] + half


def carcass_radius(y):
    """Tread-base radius at lateral position y (for seating the lugs)."""
    ay = abs(y)
    pts = _HALF
    for (y0, r0), (y1, r1) in zip(pts, pts[1:]):
        if y0 <= ay <= y1 and y1 > y0:
            t = (ay - y0) / (y1 - y0)
            return r0 + (r1 - r0) * t
    return pts[-1][1]


def lug_top(y):
    ay = abs(y)
    if ay < 0.125:
        return R_FREE
    if ay < 0.185:
        t = (ay - 0.125) / 0.06
        return R_FREE - 0.011 * t * t
    t = min(1.0, (ay - 0.185) / 0.022)
    return R_FREE - 0.011 - 0.034 * t


def _tread_rows():
    """Lateral stations of the tread band (y >= 0), dense enough for clean lug ends."""
    return [0.0, 0.006, 0.014, 0.030, 0.050, 0.072, 0.094, 0.112, 0.124, 0.132, 0.146, 0.160, 0.172, 0.182, 0.190, 0.197, 0.2035, 0.2085]


SWEEP = 1.10           # chevron sweep-back across one half of the tread, in pitches
SEG_PER_PITCH = 20
LUG_DUTY = 8           # of 20 segments: main lug length along the circumference
SHOULDER_DUTY = 5      # short intermediate shoulder lug
SHOULDER_FROM = 0.128  # the short lugs start here (m from the centre plane)


def build_tire(name, mat, seg=None):
    """One watertight skin: carcass lathe whose tread band is a sheared grid, so the chevron lug edges run along
    grid lines (no stair-stepping) and every lug wall has real draft. Directional "herringbone" pattern like the
    Kama-1260: long arms from the centre line to the shoulder, alternating sides by half a pitch, plus a short
    lug between them on each shoulder."""
    import bpy
    nseg = N_LUGS * SEG_PER_PITCH
    pitch = 2 * math.pi / N_LUGS
    rows_t = _tread_rows()
    # sidewall stations from the half profile, below the tread band
    side = [(y, r) for y, r in K.smooth_path(_HALF, 9) if r < carcass_radius(rows_t[-1]) - 0.004]
    # moulded sidewall detail: two decorative ribs and the rim-protector bead
    def _rib(r):
        return sum(h * max(0.0, 1.0 - abs(r - rc) / w) for rc, w, h in ((0.505, 0.012, 0.004), (0.455, 0.010, 0.0035), (0.345, 0.016, 0.006)))
    side = [(y + _rib(r), r) for y, r in side]
    bm = bmesh.new()

    def ring(y, r_of_k, shear):
        vs = []
        for k in range(nseg):
            a = 2 * math.pi * k / nseg - shear
            r = r_of_k(k)
            vs.append(bm.verts.new((r * math.sin(a), y, -r * math.cos(a))))
        return vs

    def tread_r(y_abs, sgn, k):
        base = carcass_radius(y_abs)
        top = lug_top(y_abs)
        kk = (k + (SEG_PER_PITCH // 2 if sgn < 0 else 0)) % SEG_PER_PITCH
        lug = 1 <= kk <= LUG_DUTY and y_abs <= 0.2035
        if not lug and y_abs >= SHOULDER_FROM and y_abs <= 0.2035:
            k2 = (kk - SEG_PER_PITCH // 2 - 1) % SEG_PER_PITCH
            lug = 1 <= k2 <= SHOULDER_DUTY
        return max(top, base + 0.004) if lug else base

    rings = []
    for sgn in (-1, 1):
        ys = rows_t[::-1] if sgn < 0 else rows_t[1:]
        for y in ys:
            shear = SWEEP * pitch * (y / 0.2085) ** 0.92
            if y == 0.0:      # centre row: belongs to both halves, raised if either arm reaches it
                rings.append(ring(0.0, lambda k: max(tread_r(0.0, 1, k), tread_r(0.0, -1, k)), 0.0))
            else:
                rings.append(ring(sgn * y, lambda k, y=y, sgn=sgn: tread_r(y, sgn, k), shear))
    sh = SWEEP * pitch
    left = [ring(-y, lambda k, r=r: r, sh) for y, r in reversed(side)]      # bead -> shoulder on the -y side
    right = [ring(y, lambda k, r=r: r, sh) for y, r in side]
    allr = left + rings + right
    for A, B in zip(allr, allr[1:]):
        for k in range(nseg):
            j = (k + 1) % nseg
            bm.faces.new((A[k], B[k], B[j], A[j]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    me.materials.append(mat)
    K.shade(ob, 38.0)
    return ob


def tire_weights(ob, centre, outward, wheel_bone, prefix, sectors=SECTORS):
    """Skin weights: the ring bones carry the tread fully and the sidewall progressively less towards the bead,
    which stays on the wheel bone. `outward` is +1/-1 (the mesh is already placed in the vehicle frame)."""
    c = Vector(centre)
    w = {wheel_bone: []}
    for i in range(sectors):
        w[f"{prefix}_{i:02d}"] = []
    r_fix, r_full = R_FLANGE + 0.012, R_CARCASS - 0.030
    for v in ob.data.vertices:
        d = v.co - c
        r = math.hypot(d.x, d.z)
        t = max(0.0, min(1.0, (r - r_fix) / (r_full - r_fix)))
        wr = t * t * (3 - 2 * t)
        if wr < 1.0:
            w[wheel_bone].append((v.index, 1.0 - wr))
        if wr > 0.0:
            f = (math.atan2(d.x, -d.z) / (2 * math.pi)) % 1.0 * sectors
            i = int(math.floor(f)) % sectors
            u = f - math.floor(f)
            w[f"{prefix}_{i:02d}"].append((v.index, wr * (1.0 - u)))
            w[f"{prefix}_{(i + 1) % sectors:02d}"].append((v.index, wr * u))
    return w


def build_rim(name, mats, with_ctis=True):
    """Disc wheel, brake drum, hub with studs and the tyre-inflation line. Outboard = +Y."""
    steel, dark, rubber = mats
    parts = []
    barrel = [(-RIM_HALF_W - 0.012, R_FLANGE), (-RIM_HALF_W - 0.012, R_FLANGE - 0.012), (-RIM_HALF_W, R_BEAD - 0.004),
              (-0.05, R_BEAD - 0.022), (0.06, R_BEAD - 0.022), (RIM_HALF_W, R_BEAD - 0.004),
              (RIM_HALF_W + 0.012, R_FLANGE - 0.012), (RIM_HALF_W + 0.012, R_FLANGE + 0.013),   # outer lock ring (r 0.308 on the drawing)
              (RIM_HALF_W + 0.002, R_FLANGE + 0.013), (RIM_HALF_W - 0.004, 0.262),
              (0.125, 0.248), (0.090, 0.225), (0.066, 0.190), (0.058, 0.150), (0.058, 0.086)]  # dished disc down to the hub
    parts.append(K.lathe(name + "_disc", barrel, steel, seg=64, close_ends=False))
    # back of the disc so the wheel is not see-through from inboard
    parts.append(K.lathe(name + "_back", [(0.052, 0.086), (0.052, 0.150), (0.060, 0.190), (0.084, 0.222), (0.118, 0.244),
                                          (0.140, 0.256), (0.150, R_BEAD - 0.012)], steel, seg=64, close_ends=False))
    parts.append(K.lathe(name + "_hub", [(0.058, 0.088), (0.110, 0.088), (0.128, 0.078), (0.146, 0.060), (0.150, 0.0)], steel, seg=32, close_ends=False))
    for k in range(8):    # hub-reduction cover bolts
        a_ = 2 * math.pi * k / 8
        parts.append(K.cyl(f"{name}_hubbolt{k}", (0.068 * math.sin(a_), 0.118, 0.068 * math.cos(a_)), (0.068 * math.sin(a_), 0.137, 0.068 * math.cos(a_)), 0.008, dark, seg=6))
    for k in range(10):
        a = 2 * math.pi * (k + 0.5) / 10
        x, z = 0.140 * math.sin(a), 0.140 * math.cos(a)
        parts.append(K.cyl(f"{name}_nut{k}", (x, 0.056, z), (x, 0.082, z), 0.016, dark, seg=6))
        parts.append(K.cyl(f"{name}_stud{k}", (x, 0.080, z), (x, 0.092, z), 0.009, dark, seg=8))
    for k in range(5):  # hand holes in the disc, as dark insets
        a = 2 * math.pi * k / 5
        x, z = 0.208 * math.sin(a), 0.208 * math.cos(a)
        parts.append(K.cyl(f"{name}_hole{k}", (x, 0.068, z), (x, 0.101, z), 0.024, dark, seg=14))
    parts.append(K.lathe(name + "_drum", [(-0.165, 0.0), (-0.165, 0.215), (-0.150, 0.228), (-0.020, 0.228), (0.050, 0.150)], dark, seg=40, close_ends=False))
    if with_ctis:   # drawing: diagonal air line from the hub centre to the rim on every wheel
        parts.append(K.cyl(name + "_ctis_hub", (0, 0.148, 0), (0, 0.172, 0), 0.024, dark, seg=12))
        a = math.radians(-52)
        d = Vector((math.sin(a), 0, math.cos(a)))
        parts.append(K.tube(name + "_ctis_line", [(0, 0.162, 0), tuple(d * 0.07 + Vector((0, 0.162, 0))),
                                                  tuple(d * 0.20 + Vector((0, 0.150, 0))), tuple(d * 0.262 + Vector((0, 0.128, 0)))], 0.008, rubber, seg=8))
        parts.append(K.cyl(name + "_ctis_valve", tuple(d * 0.262 + Vector((0, 0.150, 0))), tuple(d * 0.262 + Vector((0, 0.118, 0))), 0.012, dark, seg=8))
    return K.join(name, parts)
