"""Builds the player character: a clothed haulage driver, skinned to the skeleton PlayerBody.cs expects.

Usage:  blender -b -P build_driver.py -- [out_dir] [--no-install]

Writes  out/driver.blend, out/driver.fbx, out/driver_facts.json
and copies the FBX to Assets/Resources/Characters/driver.fbx (unless --no-install).

Frame while building (Blender): Z up, the figure faces -Y, its own left is +X. The FBX export (same settings as
the vehicles) turns that into Unity's Y up, facing +Z, left = -X.

The figure is a set of closed shells that pass through each other where clothes overlap (sleeve into jacket body,
hand into cuff, boot into trouser leg, finger into palm). Skin weights are a smooth function of the rest position,
so the shells move together. Proportions: 1.80 m athletic male, after the front/side sheet at
drawingdatabase.com/athletic-male (crotch 0.485 H, knee 0.285 H, arm span = height), then dressed.
"""
import json
import math
import os
import shutil
import sys

import bpy
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import dr_mesh  # noqa: E402
from dr_mesh import Buf, TAU, fbm, gauss, interp, se, smoothstep, stations  # noqa: E402

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
args = [a for a in argv if not a.startswith("--")]
OUT = os.path.abspath(args[0]) if args else os.path.join(HERE, "out")
REPO = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
INSTALL = os.path.join(REPO, "Assets", "Resources", "Characters", "driver.fbx")

# --------------------------------------------------------------------------- skeleton (metres, Blender frame)
HEIGHT = 1.800
HIPS_Z, SPINE_Z, CHEST_Z, NECK_Z, HEAD_Z = 0.990, 1.080, 1.240, 1.500, 1.585
LEG_X, HIP_Z, KNEE_Z, ANKLE_Z = 0.105, 0.950, 0.520, 0.100
TOE_Y, TOE_Z, TOE_END = -0.130, 0.030, -0.212
ARM_Y, ARM_Z = 0.005, 1.455
CLAV_X, SHOULDER_X, ELBOW_X, WRIST_X = 0.030, 0.185, 0.475, 0.735
HEAD_CY = -0.012
NECK_HEAD_Z = 1.583          # neck vertices from here up belong to the head alone

# fingers of the left hand: knuckle (x, y, z offset from ARM_Z), yaw in degrees (+ = toward +Y, the little-finger side),
# three segment lengths, base radius, tip radius
FINGERS = {
    "index":  ((0.826, ARM_Y - 0.0310, 0.0010), -2.0, (0.043, 0.026, 0.023), 0.0098, 0.0080),
    "middle": ((0.831, ARM_Y - 0.0105, 0.0015), 0.0, (0.047, 0.030, 0.024), 0.0102, 0.0083),
    "ring":   ((0.825, ARM_Y + 0.0100, 0.0010), 2.0, (0.043, 0.028, 0.023), 0.0096, 0.0078),
    "pinky":  ((0.813, ARM_Y + 0.0295, 0.0000), 4.5, (0.033, 0.020, 0.021), 0.0085, 0.0069),
}
THUMB = dict(base=(0.750, ARM_Y - 0.0260, -0.0060), dir=(0.86, -0.50, -0.12), lens=(0.042, 0.032, 0.028), r0=0.0150, r1=0.0095)

MATS = {                       # base colour (linear RGB), roughness
    "skin":     ((0.500, 0.310, 0.230), 0.55),
    "nail":     ((0.610, 0.440, 0.380), 0.35),
    "jacket":   ((0.110, 0.098, 0.060), 0.78),      # waxed canvas, faded olive-brown
    "collar":   ((0.082, 0.050, 0.030), 0.92),      # corduroy
    "jumper":   ((0.300, 0.270, 0.220), 0.95),      # undyed wool
    "trousers": ((0.072, 0.066, 0.060), 0.88),      # dark moleskin
    "boots":    ((0.070, 0.040, 0.024), 0.60),      # oiled leather
    "sole":     ((0.018, 0.018, 0.018), 0.90),
    "cap":      ((0.150, 0.075, 0.055), 0.96),      # rust wool
    "hair":     ((0.050, 0.040, 0.032), 0.80),
    "dark":     ((0.016, 0.015, 0.014), 0.50),      # buttons, laces, eyes
}

# --------------------------------------------------------------------------- surfaces
# jacket body: z, half width, front depth, back depth
TORSO = [
    (0.875, 0.200, 0.128, 0.140), (0.930, 0.199, 0.130, 0.142), (0.990, 0.192, 0.130, 0.132), (1.060, 0.182, 0.127, 0.116),
    (1.130, 0.182, 0.128, 0.114), (1.210, 0.188, 0.132, 0.122), (1.290, 0.195, 0.138, 0.134), (1.350, 0.198, 0.137, 0.140),
    (1.400, 0.196, 0.128, 0.138), (1.440, 0.188, 0.116, 0.130), (1.465, 0.172, 0.104, 0.118), (1.488, 0.145, 0.092, 0.104),
    (1.506, 0.112, 0.081, 0.089), (1.520, 0.084, 0.072, 0.076),
]
TORSO_N = 44
HEM_Z = 0.875


def torso_base(phi, z):
    a, bf, bb = interp(TORSO, z)
    c, s = se(phi, 2.45)
    return Vector((a * c, (bb if s > 0 else bf) * s, z))


def torso_pt(phi, z):
    p = torso_base(phi, z)
    d = 0.012 * fbm(p.x * 7, p.y * 7, z * 9) + 0.010 * gauss(z, 1.07, 0.06) * fbm(p.x * 6, p.y * 6 + 3, z * 38)
    p.x *= 1 + d
    p.y *= 1 + d
    return p


def surf_of(fn, eps_u=0.01, eps_v=0.004):
    def surf(u, v):
        p = fn(u, v)
        n = (fn(u + eps_u, v) - fn(u - eps_u, v)).cross(fn(u, v + eps_v) - fn(u, v - eps_v))
        if n.length < 1e-12:
            n = Vector((p.x, p.y, 0))
        n.normalize()
        return p, n
    return surf


torso_surf = surf_of(torso_pt)
FRONT = 1.5 * math.pi


def torso_phi(x, z):
    a = interp(TORSO, z)[0]
    return FRONT + math.asin(max(-1.0, min(1.0, math.copysign(abs(x / a) ** (2.45 / 2), x))))


# sleeve: x, radius front-back, radius vertical
SLEEVE = [
    (0.110, 0.045, 0.045), (0.160, 0.063, 0.065), (0.205, 0.066, 0.068), (0.260, 0.061, 0.061), (0.340, 0.056, 0.055),
    (0.420, 0.053, 0.051), (0.475, 0.052, 0.050), (0.540, 0.051, 0.049), (0.620, 0.047, 0.045), (0.686, 0.043, 0.041),
]
# trouser leg: z, centre x, centre y, radius x, radius y
LEG = [
    (0.165, 0.105, -0.004, 0.068, 0.080), (0.200, 0.105, -0.002, 0.066, 0.076), (0.300, 0.105, 0.008, 0.066, 0.074),
    (0.380, 0.105, 0.010, 0.068, 0.076), (0.460, 0.105, 0.002, 0.064, 0.069), (0.520, 0.105, -0.006, 0.065, 0.071),
    (0.600, 0.105, -0.008, 0.073, 0.080), (0.720, 0.104, -0.008, 0.086, 0.094), (0.820, 0.103, -0.002, 0.095, 0.104),
    (0.880, 0.101, 0.005, 0.097, 0.106), (0.930, 0.096, 0.007, 0.092, 0.106), (0.980, 0.090, 0.005, 0.086, 0.102),
    (1.020, 0.086, 0.002, 0.080, 0.100),
]
LEG_N = 22


def leg_pt(phi, z, wrinkle=True):
    cx, cy, rx, ry = interp(LEG, z)
    c, s = se(phi, 2.2)
    d = 0.0
    if wrinkle:
        back = 0.5 + 0.5 * math.sin(phi)
        d = 0.012 * fbm(c * 1.6, s * 1.6 + 7, z * 9)
        d += 0.055 * gauss(z, KNEE_Z, 0.06) * (0.35 + 0.65 * back) * fbm(c * 1.3, s * 1.3, z * 36)
        d += 0.060 * gauss(z, 0.215, 0.045) * fbm(c * 1.3 + 3, s * 1.3, z * 42)
        d += 0.035 * gauss(z, 0.87, 0.05) * fbm(c * 1.3 + 9, s * 1.3, z * 30)
    return Vector((cx + rx * (1 + d) * c, cy + ry * (1 + d) * s, z))


leg_surf = surf_of(leg_pt)

# boot upper: z, length ahead of the ankle, length behind it, half width
BOOT = [
    (0.030, 0.212, 0.066, 0.050), (0.048, 0.214, 0.068, 0.051), (0.064, 0.208, 0.068, 0.050), (0.076, 0.192, 0.066, 0.048),
    (0.086, 0.165, 0.064, 0.047), (0.097, 0.135, 0.062, 0.046), (0.110, 0.108, 0.060, 0.045), (0.128, 0.086, 0.058, 0.044),
    (0.155, 0.070, 0.056, 0.044), (0.200, 0.060, 0.055, 0.045), (0.260, 0.058, 0.058, 0.050),
]


def boot_pt(phi, z):
    lf, lb, w = interp(BOOT, z)
    c, s = math.cos(phi), math.sin(phi)
    e = 2.35 if s < 0 else 2.2
    x = w * math.copysign(abs(c) ** (2 / e), c)
    y = (lb if s > 0 else lf) * math.copysign(abs(s) ** (2 / e), s)
    d = 0.02 * gauss(z, 0.115, 0.03) * fbm(c * 2, s * 2, z * 60)
    return Vector((LEG_X + x * (1 + d), y * (1 + d), z))


# head: z, half width, depth to the face, depth to the back (from HEAD_CY)
HEAD = [
    (1.555, 0.046, 0.046, 0.054), (1.568, 0.051, 0.074, 0.057), (1.580, 0.057, 0.090, 0.061), (1.595, 0.063, 0.097, 0.066),
    (1.612, 0.067, 0.099, 0.074), (1.630, 0.071, 0.100, 0.083), (1.650, 0.074, 0.100, 0.091), (1.675, 0.077, 0.098, 0.097),
    (1.697, 0.078, 0.102, 0.100), (1.725, 0.078, 0.101, 0.099), (1.750, 0.074, 0.094, 0.092), (1.770, 0.062, 0.077, 0.075),
    (1.783, 0.044, 0.052, 0.052), (1.790, 0.012, 0.014, 0.014),
]
HEAD_E = 2.25
HEAD_TOP = 1.790


def skull(phi, z):
    hw, df, db = interp(HEAD, z)
    c, s = se(phi, HEAD_E)
    return Vector((hw * c, HEAD_CY + (db if s > 0 else df) * s, z))


def beardness(x, yr, z):
    """1 where the beard, moustache and the hair under the cap grow."""
    ax = abs(x)
    if yr > 0.012 and z > 1.600:
        return 1.0                                           # back and sides of the head
    if ax > 0.058 and yr > -0.035 and z < 1.705:
        return 1.0                                           # in front of the ear
    if ax < 0.021 and 1.611 < z < 1.627 and yr < 0:
        return 0.0                                           # lips
    if z < 1.616 + 0.052 * min(1.0, ax / 0.068) ** 1.3 and z > 1.558 and yr < 0.03:
        return 1.0
    if ax < 0.034 and 1.626 < z < 1.640 and yr < 0:
        return 1.0                                           # moustache
    return 0.0


def head_pt(phi, z):
    p = skull(phi, z)
    df = interp(HEAD, z)[1]
    yr = p.y - HEAD_CY
    fr = smoothstep(-yr / df, 0.35, 0.85)
    x = p.x
    nose = 0.025 * math.exp(-(x / 0.0125) ** 2) * smoothstep(z, 1.631, 1.646) * (1 - 0.78 * smoothstep(z, 1.648, 1.692)) * (1 - smoothstep(z, 1.700, 1.716))
    socket = 0.0075 * math.exp(-((abs(x) - 0.031) / 0.015) ** 2) * gauss(z, 1.677, 0.010)
    brow = 0.0035 * gauss(z, 1.698, 0.008) * smoothstep(abs(x), 0.0, 0.02)
    lips = 0.003 * math.exp(-(x / 0.02) ** 2) * gauss(z, 1.620, 0.006)
    p.y += fr * (socket - nose - brow - lips)
    b = beardness(x, yr, z)
    if b > 0:
        k = 1 + 0.045 * b
        p.x *= k
        p.y = HEAD_CY + (p.y - HEAD_CY) * k
    return p


head_surf = surf_of(head_pt, 0.02, 0.004)
skull_surf = surf_of(skull, 0.02, 0.004)


def head_phi(x, z):
    hw = interp(HEAD, z)[0]
    return FRONT + math.asin(max(-1.0, min(1.0, math.copysign(abs(x / hw) ** (HEAD_E / 2), x))))


# --------------------------------------------------------------------------- parts
def build_torso(b):
    n = TORSO_N
    phis = [TAU * i / n + FRONT for i in range(n)]
    zs = stations(HEM_Z, 1.520, 0.024, must=(1.488, 1.506))
    rings = []
    # hem: turned under, then a band inside that reaches the trousers
    for z, k in ((HEM_Z + 0.050, 0.50), (HEM_Z + 0.014, 0.80), (HEM_Z + 0.004, 0.90), (HEM_Z - 0.0025, 0.965)):
        rings.append([Vector((p.x * k, p.y * k, z)) for p in (torso_pt(ph, HEM_Z) for ph in phis)])
    for z in zs:
        rings.append([torso_pt(ph, z) for ph in phis])
    b.loft(rings, "jacket", "torso")

    # front placket and buttons
    def pl(u, v):
        return torso_surf(torso_phi(u, v), v)
    b.patch(pl, -0.024, 0.024, HEM_Z + 0.005, 1.500, 2, 26, 0.0032, "jacket", "torso")
    for z in (0.940, 1.060, 1.180, 1.300, 1.415):
        p, nrm = pl(0.004, z)
        b.disc(p + nrm * 0.0032, nrm, 0.0085, 0.0035, "dark", "torso")
    # pockets on the character's left; mirrored to the right
    for (x0, x1, z0, z1, t) in ((0.058, 0.136, 1.215, 1.300, 0.0030), (0.054, 0.140, 1.293, 1.336, 0.0065),
                                (0.060, 0.156, 0.925, 1.030, 0.0035), (0.056, 0.160, 1.020, 1.066, 0.0070)):
        b.patch(pl, x0, x1, z0, z1, 5, 4, t, "jacket", "torso", "L")
    for z, x in ((1.303, 0.097), (1.029, 0.108)):
        p, nrm = pl(x, z)
        b.disc(p + nrm * 0.0065, nrm, 0.0075, 0.003, "dark", "torso", "L")

    # collar: a stand that folds over into a leaf lying on the shoulders, notched at the throat
    def collar_ring(dr, z, leaf=0.0, drop=0.0):
        out = []
        for ph in phis:
            d = ph - FRONT
            d = min(d, TAU - d)                                   # 0 at the throat .. pi at the nape
            L = 0.12 + 0.88 * smoothstep(d, 0.05, 0.42) + 0.30 * gauss(d, 0.50, 0.22)
            a, bf, bb = 0.084, 0.072, 0.076
            c, s = se(ph, 2.3)
            r = dr + leaf * L
            out.append(Vector(((a + r) * c, ((bb if s > 0 else bf) + r) * s, z - drop * L)))
        return out
    rings = [collar_ring(-0.004, 1.508), collar_ring(-0.007, 1.552), collar_ring(0.004, 1.561), collar_ring(0.010, 1.558, 0.026, 0.050),
             collar_ring(0.008, 1.553, 0.023, 0.050), collar_ring(0.004, 1.536), collar_ring(0.003, 1.510)]
    b.loft(rings, "collar", "collar")


def build_neck(b):
    n = 16
    rings = []
    for z in (1.455, 1.500, 1.540, 1.570, NECK_HEAD_Z + 0.003, 1.600):
        cy = -0.001 - 0.006 * smoothstep(z, 1.46, 1.60)
        rings.append([Vector((0.056 * math.cos(TAU * i / n), cy + 0.061 * math.sin(TAU * i / n), z)) for i in range(n)])
    b.loft(rings, "skin", "neck", cap1=True)
    # roll neck of the jumper
    n = 24
    rings = []
    for z, rx, ry in ((1.480, 0.082, 0.084), (1.500, 0.071, 0.073), (1.535, 0.0665, 0.0695), (1.566, 0.0665, 0.0695),
                      (1.573, 0.0635, 0.0665), (1.570, 0.0595, 0.0635), (1.550, 0.0585, 0.0625)):
        rings.append([Vector((rx * math.cos(TAU * i / n), -0.004 + ry * math.sin(TAU * i / n), z)) for i in range(n)])
    b.loft(rings, "jumper", "rollneck")


def build_head(b):
    n = 36
    phis = [math.pi / 2 + TAU * i / n for i in range(n)]
    phis = [u - 0.42 * math.cos(u) for u in phis]            # denser across the face
    zs = [1.555, 1.566, 1.577, 1.588, 1.599, 1.610, 1.619, 1.628, 1.636, 1.644, 1.652, 1.661, 1.670, 1.678, 1.686, 1.694, 1.702, 1.714, 1.735, 1.760]

    def mat(k, i, c):
        return "hair" if beardness(c.x, c.y - HEAD_CY, c.z) > 0 else None
    b.loft([[head_pt(ph, z) for ph in phis] for z in zs], "skin", "head", cap0=True, cap1=True, matfn=mat, tri=True)
    # ears, eyes, brows on the left; mirrored
    b.ellipsoid((0.0805, HEAD_CY + 0.014, 1.668), (0.0075, 0.015, 0.029), "skin", "head", "L", n=8, m=6)
    p, nrm = head_surf(head_phi(0.031, 1.677), 1.677)
    b.ellipsoid((p.x, p.y + 0.0035, 1.677), (0.0125, 0.0070, 0.0062), "dark", "head", "L", n=8, m=4)
    b.patch(head_surf, head_phi(0.011, 1.695), head_phi(0.052, 1.695), 1.690, 1.699, 4, 1, 0.0035, "hair", "head", "L")

    # knitted cap: a turned-up band, then the crown
    n = 48
    phis = [TAU * i / n + FRONT for i in range(n)]
    z_top = 1.785
    prof = ((0.00, 0.0015, 0), (0.00, 0.0125, 1), (0.14, 0.0140, 1), (0.27, 0.0130, 1), (0.31, 0.0085, 0), (0.46, 0.0080, 0),
            (0.62, 0.0075, 0), (0.78, 0.0072, 0), (0.90, 0.0070, 0), (1.00, 0.0070, 0))
    rings = []
    for f, off, rib in prof:
        ring = []
        for i, ph in enumerate(phis):
            zb = 1.683 - 0.018 * math.sin(ph)
            p, nrm = skull_surf(ph, zb + f * (z_top - zb))
            o = off + (0.0013 if i % 2 else -0.0013) * rib
            ring.append(p + nrm * o)
        rings.append(ring)
    b.loft(rings, "cap", "head", cap1=Vector((0, HEAD_CY, HEIGHT)))


def arm_ring(x, ry, rz, n, wrinkle=0.0):
    out = []
    for i in range(n):
        phi = TAU * i / n
        c, s = math.cos(phi), math.sin(phi)
        d = 0.0
        if wrinkle:
            inner = 0.5 - 0.5 * c
            d = wrinkle * (0.012 * fbm(x * 9, c * 1.5 + 2, s * 1.5) + 0.060 * gauss(x, ELBOW_X, 0.055) * (0.35 + 0.65 * inner) * fbm(x * 40, c * 1.3, s * 1.3)
                           + 0.030 * gauss(x, 0.27, 0.05) * fbm(x * 30, c * 1.3 + 5, s * 1.3))
        out.append(Vector((x, ARM_Y + ry * (1 + d) * c, ARM_Z + rz * (1 + d) * s)))
    return out


def build_sleeve(b):
    n = 20
    xs = stations(0.110, 0.686, 0.024, dense=[(ELBOW_X, 0.050, 0.0125), (0.200, 0.035, 0.016)])
    rings = [arm_ring(x, *interp(SLEEVE, x), n, 1.0) for x in xs]
    ry, rz = SLEEVE[-1][1:]
    for x, d in ((0.6885, 0.0035), (0.7160, 0.0035), (0.7185, -0.0025), (0.7140, -0.0080), (0.6920, -0.0090)):
        rings.append(arm_ring(x, ry + d, rz + d, n))
    b.loft(rings, "jacket", "sleeve", "L", cap0=True)
    # the jumper's cuff showing past the jacket's
    rings = [arm_ring(x, 0.0345 + d, 0.0315 + d, n) for x, d in ((0.690, 0.0), (0.7265, 0.0), (0.7285, -0.0035), (0.7230, -0.0065), (0.7050, -0.0070))]
    b.loft(rings, "jumper", "sleeve", "L")


def finger_frame(d, roll=0.0):
    d = Vector(d).normalized()
    side = Vector((0, 0, 1)).cross(d).normalized()
    up = d.cross(side).normalized()
    if roll:
        c, s = math.cos(roll), math.sin(roll)
        side, up = side * c + up * s, up * c - side * s
    return d, side, up


def build_finger(b, name, base, d, lens, r0, r1, roll=0.0, n=10, start=-0.004, thumb=False):
    d, side, up = finger_frame(d, roll)
    l1, l2, l3 = lens
    L = l1 + l2 + l3
    base = Vector(base)
    # radius along the finger, as a factor of the base radius: knuckle, shaft, joint, shaft, joint, pad
    k = r1 / r0
    if thumb:
        prof = [(start, 1.00, 0.0), (0.0, 1.00, 0.0), (0.008, 0.97, 0.0), (l1 * 0.5, 0.88, 0.0), (l1, 0.80, 0.0004), (l1 + l2 * 0.5, 0.73, 0.0),
                (l1 + l2, 0.75, 0.0003), (l1 + l2 + l3 * 0.55, k * 1.04, 0.0), (L - r1, k, 0.0)]
    else:
        prof = [(start, 0.90, 0.0), (0.0, 1.00, 0.0006), (0.008, 1.0, 0.0003), (l1 * 0.5, 0.95, 0.0), (l1, 1.00, 0.0004),
                (l1 + l2 * 0.5, 0.5 * (0.95 + k), 0.0), (l1 + l2, 0.5 * (0.97 + k) + 0.02, 0.0003), (l1 + l2 + l3 * 0.55, k * 1.04, 0.0), (L - r1, k, 0.0)]
    ss = [start, 0.0015, 0.009, l1 * 0.5] if not thumb else [start, -0.004, 0.0015, 0.009, l1 * 0.5]
    for j in (l1, l1 + l2):
        ss += [j - 0.0065, j - 0.0022, j + 0.0022, j + 0.0065]
    ss += [l1 + l2 * 0.5, l1 + l2 + l3 * 0.5, L - r1 * 1.05]
    ss = sorted(ss)
    rings, extra = [], []

    def ring(s, rad, lift=0.0):
        return [base + d * s + side * (rad * math.cos(TAU * i / n)) + up * (rad * 0.90 * math.sin(TAU * i / n) + lift) for i in range(n)]
    for s in ss:
        f, lift = interp(prof, s)
        rings.append(ring(s, r0 * f, lift))
        extra.append((name, s, l1, l2))
    for a in (35, 65):                                           # rounded tip
        s = L - r1 + r1 * math.sin(math.radians(a))
        rings.append(ring(s, r1 * math.cos(math.radians(a))))
        extra.append((name, s, l1, l2))
    nail_from = len(ss) - 3

    def mat(kk, i, c):
        ang = (i + 0.5) / n
        if kk >= nail_from and kk < len(ss) and 0.1 < ang < 0.4:
            return "nail"
        return None
    b.loft(rings, "skin", "finger", "L", extra=extra, cap0=True, cap1=base + d * L, matfn=mat)
    return [base, base + d * l1, base + d * (l1 + l2), base + d * L]


PALM_SLANT = 0.30


def build_hand(b):
    # palm: x, centre y offset, half width, half thickness
    palm = [(0.700, 0.000, 0.0265, 0.0190), (0.735, 0.000, 0.0275, 0.0188), (0.758, -0.002, 0.0350, 0.0192), (0.785, -0.002, 0.0415, 0.0178),
            (0.808, -0.001, 0.0425, 0.0152), (0.824, 0.000, 0.0418, 0.0130), (0.836, 0.000, 0.0414, 0.0110), (0.845, 0.000, 0.0402, 0.0088),
            (0.850, 0.000, 0.0380, 0.0050)]
    n = 20
    rings = []
    for x in (0.700, 0.720, 0.735, 0.747, 0.758, 0.771, 0.785, 0.797, 0.808, 0.817, 0.826, 0.834, 0.841, 0.846, 0.850):
        cy, hy, hz = interp(palm, x)
        ring = []
        for i in range(n):
            c, s = se(TAU * i / n, 3.0)
            y = ARM_Y + cy + hy * c
            # the knuckle line slants back toward the little finger
            xx = x - PALM_SLANT * max(0.0, y - (ARM_Y - 0.030)) * smoothstep(x, 0.765, 0.850)
            ring.append(Vector((xx, y, ARM_Z + hz * s - 0.002 * smoothstep(x, 0.74, 0.80) * (1 if s < 0 else 0))))
        rings.append(ring)
    b.loft(rings, "skin", "palm", "L", cap0=True, cap1=True)
    joints = {}
    for name, (base, yaw, lens, r0, r1) in FINGERS.items():
        a = math.radians(yaw)
        joints[name] = build_finger(b, name, (base[0], base[1], ARM_Z + base[2]), (math.cos(a), math.sin(a), 0), lens, r0, r1)
    t = THUMB
    joints["thumb"] = build_finger(b, "thumb", (t["base"][0], t["base"][1], ARM_Z + t["base"][2]), t["dir"], t["lens"], t["r0"], t["r1"],
                                   roll=math.radians(-35), start=-0.010, thumb=True)
    return joints


def build_leg(b):
    n = LEG_N
    phis = [TAU * i / n for i in range(n)]
    zs = stations(0.165, 1.020, 0.030, dense=[(KNEE_Z, 0.055, 0.0135), (HIP_Z - 0.02, 0.07, 0.018)])
    rings = []
    for z, k in ((0.205, 0.80), (0.170, 0.82), (0.1625, 0.93)):       # cuff turned under
        rings.append([Vector((LEG_X + (p.x - LEG_X) * k, p.y * k, z)) for p in (leg_pt(ph, 0.165) for ph in phis)])
    for z in zs:
        rings.append([leg_pt(ph, z) for ph in phis])
    b.loft(rings, "trousers", "leg", "L", cap1=True)
    # double front over the knee
    b.patch(leg_surf, math.pi * 1.5 - 0.80, math.pi * 1.5 + 0.80, 0.405, 0.640, 6, 8, 0.0028, "trousers", "leg", "L")


def build_boot(b):
    n = 28
    phis = [TAU * i / n for i in range(n)]
    zs = (0.030, 0.042, 0.054, 0.064, 0.071, 0.077, 0.083, 0.089, 0.097, 0.106, 0.117, 0.130, 0.145, 0.165, 0.195, 0.228, 0.260)
    b.loft([[boot_pt(ph, z) for ph in phis] for z in zs], "boots", "boot", "L", cap0=True, cap1=True)
    # sole with a heel, lofted from heel to toe
    W = 0.055
    rings = []
    for y in (0.0725, 0.069, 0.058, 0.035, 0.010, -0.012, -0.0135, -0.0585, -0.060, -0.090, -0.120, -0.150, -0.175, -0.195, -0.209, -0.2165):
        L, e = (0.074, 2.2) if y > 0 else (0.2185, 2.35)
        w = W * max(0.0, 1 - abs(y / L) ** e) ** (1 / e)
        zb = 0.014 if -0.0585 <= y <= -0.0135 else 0.0
        spring = 0.012 * max(0.0, (-y - 0.165) / 0.052) ** 2
        zb += spring
        top = 0.033 + spring * 0.6
        bv = min(0.004, w * 0.4)
        rings.append([Vector((LEG_X + px, y, pz)) for px, pz in ((-w + bv, top), (w - bv, top), (w, top - bv), (w, zb + bv), (w - bv, zb), (-w + bv, zb), (-w, zb + bv), (-w, top - bv))])
    b.loft(rings, "sole", "boot", "L", cap0=True, cap1=True)
    # laces
    for z in (0.091, 0.100, 0.111, 0.124, 0.139, 0.156):
        lf = interp(BOOT, z)[0]
        b.box((LEG_X, -lf + 0.003, z + 0.001), (0.017, 0.0045, 0.0028), "dark", "boot", "L")


def build_all():
    b = Buf()
    build_torso(b)
    build_neck(b)
    build_head(b)
    build_sleeve(b)
    joints = build_hand(b)
    build_leg(b)
    build_boot(b)
    b.ellipsoid((0.0, 0.006, 0.878), (0.034, 0.100, 0.062), "trousers", "crotch", n=10, m=6)
    b.mirror_left()
    return b, joints


# --------------------------------------------------------------------------- skeleton
def bone_table(fj):
    """name -> (head, tail, parent). Left side only for sided bones; the right is mirrored."""
    t = {
        "hips": ((0, 0, HIPS_Z), (0, 0, SPINE_Z), None),
        "spine": ((0, 0, SPINE_Z), (0, 0, CHEST_Z), "hips"),
        "chest": ((0, 0, CHEST_Z), (0, 0, NECK_Z), "spine"),
        "neck": ((0, 0, NECK_Z), (0, -0.005, HEAD_Z), "chest"),
        "head": ((0, -0.005, HEAD_Z), (0, -0.005, HEAD_Z + 0.17), "neck"),
    }
    sided = {
        "clavicle": ((CLAV_X, ARM_Y, ARM_Z), (SHOULDER_X, ARM_Y, ARM_Z), "chest"),
        "upper_arm": ((SHOULDER_X, ARM_Y, ARM_Z), (ELBOW_X, ARM_Y, ARM_Z), "clavicle"),
        "forearm": ((ELBOW_X, ARM_Y, ARM_Z), (WRIST_X, ARM_Y, ARM_Z), "upper_arm"),
        "hand": ((WRIST_X, ARM_Y, ARM_Z), (WRIST_X + 0.07, ARM_Y, ARM_Z), "forearm"),
        "thigh": ((LEG_X, 0, HIP_Z), (LEG_X, 0, KNEE_Z), "hips"),
        "shin": ((LEG_X, 0, KNEE_Z), (LEG_X, 0, ANKLE_Z), "thigh"),
        "foot": ((LEG_X, 0, ANKLE_Z), (LEG_X, TOE_Y, TOE_Z), "shin"),
        "toe": ((LEG_X, TOE_Y, TOE_Z), (LEG_X, TOE_END, TOE_Z), "foot"),
    }
    for name, pts in fj.items():
        for k in range(3):
            sided[f"finger_{name}_{k + 1}"] = (tuple(pts[k]), tuple(pts[k + 1]), "hand" if k == 0 else f"finger_{name}_{k}")
    for side, sx in (("L", 1), ("R", -1)):
        for name, (h, tl, par) in sided.items():
            p = par if par in t else f"{par}_{side}"
            t[f"{name}_{side}"] = ((h[0] * sx, h[1], h[2]), (tl[0] * sx, tl[1], tl[2]), p)
    return t


# --------------------------------------------------------------------------- skinning
def weights(p, part, side, extra):
    x, y, z = p
    ax = abs(x)
    S = side if side in "LR" else ("L" if x >= 0 else "R")
    if part == "head":
        return {"head": 1.0}
    if part == "neck":
        if z >= NECK_HEAD_Z:
            return {"head": 1.0}
        n = smoothstep(z, 1.465, 1.535)
        return {"neck": n, "chest": 1 - n}
    if part == "rollneck":
        n = smoothstep(z, 1.485, 1.535)
        return {"neck": n, "chest": 1 - n}
    if part in ("torso", "collar", "sleeve", "palm", "finger"):
        w = {}
        if part == "finger":
            name, s, l1, l2 = extra
            h = smoothstep(s, -0.010, 0.012) if name == "thumb" else 1.0
            j1 = smoothstep(s, l1 - 0.0065, l1 + 0.0065)
            j2 = smoothstep(s, l1 + l2 - 0.0060, l1 + l2 + 0.0060)
            w["hand_" + S] = 1 - h
            w[f"finger_{name}_1_{S}"] = h * (1 - j1)
            w[f"finger_{name}_2_{S}"] = h * j1 * (1 - j2)
            w[f"finger_{name}_3_{S}"] = h * j1 * j2
            return w
        if part == "palm" and ax > 0.79:
            # the web past the knuckles goes with the first bone of the nearest fingers
            order = sorted(FINGERS.items(), key=lambda kv: kv[1][0][1])
            ys = [kv[1][0][1] for kv in order]
            i = max(0, min(len(ys) - 2, sum(1 for q in ys if q <= y) - 1))
            u = smoothstep(y, ys[i] + 0.004, ys[i + 1] - 0.004)
            mx = order[i][1][0][0] * (1 - u) + order[i + 1][1][0][0] * u
            fw = smoothstep(ax - mx, -0.010, 0.006)
            return {"hand_" + S: 1 - fw, f"finger_{order[i][0]}_1_{S}": fw * (1 - u), f"finger_{order[i + 1][0]}_1_{S}": fw * u}
        a = smoothstep(ax, 0.120, 0.212)
        if part == "torso":
            a *= smoothstep(z, 1.385, 1.455)
        elif part == "collar":
            a = 0.0
        e = smoothstep(ax, ELBOW_X - 0.050, ELBOW_X + 0.050)
        wr = smoothstep(ax, WRIST_X - 0.032, WRIST_X + 0.012)
        w["upper_arm_" + S] = a * (1 - e)
        w["forearm_" + S] = a * e * (1 - wr)
        w["hand_" + S] = a * e * wr
        rest = 1 - a
        cl = 0.5 * smoothstep(ax, 0.04, 0.13) * smoothstep(z, 1.385, 1.450)
        w["clavicle_" + S] = rest * cl
        rest *= 1 - cl
        c1 = smoothstep(z, 1.010, 1.150)
        c2 = smoothstep(z, 1.170, 1.310)
        nk = 0.35 * smoothstep(z, 1.515, 1.555) if part == "collar" else 0.0
        hips = (1 - c1)
        # the jacket's skirt gives a little to the thighs so the lap does not swallow it
        tj = 0.30 * (1 - smoothstep(z, HEM_Z, 1.010)) * smoothstep(ax, 0.02, 0.07)
        w["thigh_" + S] = rest * hips * tj
        w["hips"] = rest * hips * (1 - tj)
        w["spine"] = rest * c1 * (1 - c2)
        w["chest"] = rest * c2 * (1 - nk)
        w["neck"] = rest * c2 * nk
        return w
    # legs, crotch, boots
    boot = part == "boot"
    shift = 0.06 * min(1.0, max(0.0, y / 0.10))
    t = 1 - smoothstep(z + shift, HIP_Z - 0.085, HIP_Z + 0.060)
    k = 1 - smoothstep(z, KNEE_Z - 0.050, KNEE_Z + 0.050)
    f = 1 - smoothstep(z, 0.080, 0.150)
    toe = 0.0
    if boot:
        f = max(f, smoothstep(-y, 0.060, 0.100))
        toe = smoothstep(-y, 0.100, 0.160)
    w = {}
    sides = {S: 1.0}
    if part == "crotch":
        sl = smoothstep(x, -0.03, 0.03)
        sides = {"L": sl, "R": 1 - sl}
    for sd, m in sides.items():
        w["thigh_" + sd] = m * t * (1 - k)
        w["shin_" + sd] = m * t * k * (1 - f)
        w["foot_" + sd] = m * t * k * f * (1 - toe)
        w["toe_" + sd] = m * t * k * f * toe
    w["hips"] = 1 - t
    return w


def top4(w):
    items = sorted(((v, k) for k, v in w.items() if v > 0.012), reverse=True)[:4]
    total = sum(v for v, _ in items)
    return {k: v / total for v, k in items}


# --------------------------------------------------------------------------- scene
def make_scene(b, bones):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.unit_settings.system = "METRIC"
    sc.unit_settings.scale_length = 1.0

    mats = {}
    for name, (col, rough) in MATS.items():
        m = bpy.data.materials.new(name)
        m.use_nodes = True
        bsdf = next(nd for nd in m.node_tree.nodes if nd.type == "BSDF_PRINCIPLED")
        bsdf.inputs["Base Color"].default_value = (*col, 1.0)
        bsdf.inputs["Roughness"].default_value = rough
        bsdf.inputs["Metallic"].default_value = 0.0
        m.diffuse_color = (*col, 1.0)
        m.roughness = rough
        mats[name] = m

    me = bpy.data.meshes.new("driver_body")
    me.from_pydata([tuple(v) for v in b.verts], [], b.faces)
    order = list(MATS)
    for name in order:
        me.materials.append(mats[name])
    for poly, mname in zip(me.polygons, b.fmat):
        poly.material_index = order.index(mname)
        poly.use_smooth = True
    me.validate()
    me.update()
    me.set_sharp_from_angle(angle=math.radians(48))
    ob = bpy.data.objects.new("driver_body", me)
    sc.collection.objects.link(ob)

    ad = bpy.data.armatures.new("driver_rig")
    arm = bpy.data.objects.new("driver_rig", ad)
    sc.collection.objects.link(arm)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode="EDIT")
    for name, (h, tl, par) in bones.items():
        eb = ad.edit_bones.new(name)
        eb.head, eb.tail = h, tl
        eb.roll = 0.0
    for name, (h, tl, par) in bones.items():
        if par:
            ad.edit_bones[name].parent = ad.edit_bones[par]
            ad.edit_bones[name].use_connect = False
    bpy.ops.object.mode_set(mode="OBJECT")

    groups = {name: ob.vertex_groups.new(name=name) for name in bones}
    worst = 0
    for i, (p, (part, side, extra)) in enumerate(zip(b.verts, b.tags)):
        w = top4(weights(p, part, side, extra))
        worst = max(worst, len(w))
        for k, v in w.items():
            groups[k].add([i], v, "REPLACE")
    assert worst <= 4
    md = ob.modifiers.new("skin", "ARMATURE")
    md.object = arm
    return ob, arm


def main():
    os.makedirs(OUT, exist_ok=True)
    b, fj = build_all()
    bones = bone_table(fj)
    zmin = min(v.z for v in b.verts)
    zmax = max(v.z for v in b.verts)
    assert abs(zmin) < 1e-6 and abs(zmax - HEIGHT) < 1e-6, (zmin, zmax)
    tris = b.triangles()
    assert tris <= 25000, tris
    ob, arm = make_scene(b, bones)
    blend = os.path.join(OUT, "driver.blend")
    bpy.ops.wm.save_as_mainfile(filepath=blend)

    bpy.ops.object.select_all(action="DESELECT")
    ob.select_set(True)
    arm.select_set(True)
    bpy.context.view_layer.objects.active = arm
    fbx = os.path.join(OUT, "driver.fbx")
    # same settings as tools/blender/kamaz_43114/export_unity.py; mesh and rig stay two top-level nodes so that
    # Unity puts its own identity root above them
    bpy.ops.export_scene.fbx(filepath=fbx, use_selection=True, object_types={"ARMATURE", "MESH"}, add_leaf_bones=False,
                             bake_anim=False, mesh_smooth_type="FACE", use_armature_deform_only=False,
                             apply_scale_options="FBX_SCALE_UNITS", axis_forward="-Z", axis_up="Y", use_mesh_modifiers=False)
    if "--no-install" not in argv:
        os.makedirs(os.path.dirname(INSTALL), exist_ok=True)
        shutil.copyfile(fbx, INSTALL)

    def dist(a, c):
        return (Vector(bones[a][0]) - Vector(bones[c][0])).length
    mid = bones["finger_middle_3_L"]
    facts = dict(
        triangles=tris, vertices=len(b.verts), height=zmax - zmin, materials=list(MATS),
        hips_height=HIPS_Z, hip_joint_height=HIP_Z, hip_joint_half_spacing=LEG_X, knee_height=KNEE_Z, ankle_height=ANKLE_Z,
        thigh_length=dist("thigh_L", "shin_L"), shin_length=dist("shin_L", "foot_L"), foot_to_toe_joint=dist("foot_L", "toe_L"),
        boot_length=max(v.y for v, t in zip(b.verts, b.tags) if t[0] == "boot") - min(v.y for v, t in zip(b.verts, b.tags) if t[0] == "boot"),
        shoulder_height=ARM_Z, shoulder_joint_width=2 * SHOULDER_X, shoulder_outer_width=2 * max(v.x for v, t in zip(b.verts, b.tags) if t[0] == "sleeve" and v.x < 0.30 and v.z > ARM_Z + 0.03),
        upper_arm_length=dist("upper_arm_L", "forearm_L"), forearm_length=dist("forearm_L", "hand_L"),
        hand_length=mid[1][0] - WRIST_X, arm_span=2 * max(v.x for v in b.verts),
        neck_height=NECK_Z, head_joint_height=HEAD_Z, eye_height=1.677, eye_forward_of_head_joint=0.095,
        chest_front_depth=0.133, bones=len(bones),
    )
    json.dump(facts, open(os.path.join(OUT, "driver_facts.json"), "w"), indent=1)
    print("DRIVER", json.dumps(facts))


main()
