"""Mesh buffer and shape helpers for the driver figure. Pure Python + mathutils: nothing here touches bpy data.

Everything is built in Blender's frame: Z up, the figure faces -Y, its own left is +X. Sided parts are built
once on the left (+X) and mirrored. Each vertex carries a tag (part, side, extra) that the skinning rule in
build_driver.py reads: weights are a smooth function of the rest position, so shells that pass through each other
(a sleeve into the jacket body, a finger into the palm) move together and never tear.
"""
import math

from mathutils import Vector, noise

TAU = math.tau


def smoothstep(x, a, b):
    if a == b:
        return 1.0 if x >= a else 0.0
    t = min(1.0, max(0.0, (x - a) / (b - a)))
    return t * t * (3.0 - 2.0 * t)


def gauss(x, c, s):
    return math.exp(-((x - c) / s) ** 2)


def interp(table, t, smooth=True):
    """table: rows (key, v1, v2, ...) sorted by key. Hermite through the rows (linear if smooth is False), clamped."""
    if t <= table[0][0]:
        return list(table[0][1:])
    if t >= table[-1][0]:
        return list(table[-1][1:])
    i = 0
    while table[i + 1][0] < t:
        i += 1
    k0, k1 = table[i][0], table[i + 1][0]
    u = (t - k0) / (k1 - k0)
    out = []
    for c in range(1, len(table[0])):
        v0, v1 = table[i][c], table[i + 1][c]
        if not smooth:
            out.append(v0 + (v1 - v0) * u)
            continue
        d = (v1 - v0) / (k1 - k0)
        dm = (v0 - table[i - 1][c]) / (k0 - table[i - 1][0]) if i > 0 else d
        dp = (table[i + 2][c] - v1) / (table[i + 2][0] - k1) if i + 2 < len(table) else d
        m0 = 0.0 if dm * d <= 0 else (dm + d) * 0.5      # flat at local extremes: no overshoot
        m1 = 0.0 if dp * d <= 0 else (dp + d) * 0.5
        lim = 3.0 * abs(d)
        m0 = max(-lim, min(lim, m0))
        m1 = max(-lim, min(lim, m1))
        h = k1 - k0
        u2, u3 = u * u, u * u * u
        out.append((2 * u3 - 3 * u2 + 1) * v0 + (u3 - 2 * u2 + u) * h * m0 + (-2 * u3 + 3 * u2) * v1 + (u3 - u2) * h * m1)
    return out


def stations(a, b, step, dense=(), must=()):
    """Positions from a to b about `step` apart, closer inside each (centre, half_width, step) zone."""
    pts = set()
    n = max(1, round((b - a) / step))
    for i in range(n + 1):
        pts.add(a + (b - a) * i / n)
    for c, hw, st in dense:
        m = max(1, round(hw / st))
        for i in range(-m, m + 1):
            p = c + i * st
            if a <= p <= b:
                pts.add(p)
    pts = sorted(pts)
    out = [pts[0]]
    zones = list(dense)
    for p in pts[1:]:
        local = step
        for c, hw, st in zones:
            if abs(p - c) <= hw + 1e-9 or abs(out[-1] - c) <= hw + 1e-9:
                local = min(local, st)
        if p - out[-1] >= 0.6 * local or p in must:
            out.append(p)
    if out[-1] != b:
        out[-1] = b
    for m in must:
        if all(abs(m - o) > 1e-6 for o in out):
            out.append(m)
    return sorted(out)


def se(phi, e=2.0):
    """Unit superellipse point for parameter phi."""
    c, s = math.cos(phi), math.sin(phi)
    p = 2.0 / e
    return math.copysign(abs(c) ** p, c), math.copysign(abs(s) ** p, s)


def fbm(x, y, z):
    return noise.noise(Vector((x, y, z)))


class Buf:
    def __init__(self):
        self.verts = []     # Vector
        self.tags = []      # (part, side, extra)
        self.faces = []     # tuple of vertex indices
        self.fmat = []      # material name

    def vert(self, p, part, side="C", extra=None):
        self.verts.append(Vector(p))
        self.tags.append((part, side, extra))
        return len(self.verts) - 1

    def _orient(self, f0, want):
        """Flip faces f0.. so their winding agrees with `want` (callable: face centre -> rough outward direction)."""
        total = 0.0
        for fi in range(f0, len(self.faces)):
            f = self.faces[fi]
            pts = [self.verts[i] for i in f]
            n = Vector((0, 0, 0))
            for i in range(len(pts)):
                a, b = pts[i], pts[(i + 1) % len(pts)]
                n += Vector(((a.y - b.y) * (a.z + b.z), (a.z - b.z) * (a.x + b.x), (a.x - b.x) * (a.y + b.y)))
            c = sum(pts, Vector((0, 0, 0))) / len(pts)
            total += n.dot(want(c))
        if total < 0:
            for fi in range(f0, len(self.faces)):
                self.faces[fi] = tuple(reversed(self.faces[fi]))

    def loft(self, rings, mat, part, side="C", extra=None, cap0=False, cap1=False, flip=False, matfn=None, closed=True, tri=False):
        """Skin a list of rings (each a list of n points). Winding: outward from the ring centres unless flip.
        extra: one value per ring, stored on its vertices. matfn(ring_index, seg_index, centre) -> material or None."""
        n = len(rings[0])
        f0 = len(self.faces)
        base = []
        cents = []
        for k, ring in enumerate(rings):
            assert len(ring) == n
            ex = extra[k] if extra is not None else None
            base.append([self.vert(p, part, side, ex) for p in ring])
            cents.append(sum((Vector(p) for p in ring), Vector((0, 0, 0))) / n)
        segs = n if closed else n - 1
        for k in range(len(rings) - 1):
            for i in range(segs):
                j = (i + 1) % n
                a, b_, c_, d = base[k][i], base[k][j], base[k + 1][j], base[k + 1][i]
                if not tri:
                    fs = [(a, b_, c_, d)]
                elif abs(self.verts[c_].x) > abs(self.verts[d].x):      # diagonals lean outward going up
                    fs = [(a, b_, c_), (a, c_, d)]
                else:
                    fs = [(a, b_, d), (b_, c_, d)]
                for f in fs:
                    self.faces.append(f)
                    m = mat
                    if matfn:
                        c = sum((self.verts[v] for v in f), Vector((0, 0, 0))) / len(f)
                        m = matfn(k, i, c) or mat
                    self.fmat.append(m)
        # orientation from the bulk of the tube: normals away from each face's nearest ring centre
        f1 = len(self.faces)

        def want(c, cents=cents):
            best = min(cents, key=lambda q: (q - c).length_squared)
            return c - best
        self._orient(f0, want)
        if flip:
            for fi in range(f0, f1):
                self.faces[fi] = tuple(reversed(self.faces[fi]))
        # caps (fans), wound to agree with the neighbouring quads
        for which, do in ((0, cap0), (-1, cap1)):
            if not do:
                continue
            ex = extra[which] if extra is not None else None
            cv = self.vert(cents[which] if not isinstance(do, Vector) else do, part, side, ex)
            ring = base[which]
            fc = len(self.faces)
            for i in range(segs):
                j = (i + 1) % n
                self.faces.append((ring[i], ring[j], cv))
                self.fmat.append(mat if not matfn else (matfn(0 if which == 0 else len(rings) - 2, i, cents[which]) or mat))
            inner = cents[1] if which == 0 else cents[-2]
            self._orient(fc, lambda c, q=cents[which], inner=inner: q - inner)
            if flip:
                for fi in range(fc, len(self.faces)):
                    self.faces[fi] = tuple(reversed(self.faces[fi]))
        return base

    def patch(self, surf, u0, u1, v0, v1, nu, nv, thick, mat, part, side="C", round_=0.0):
        """A raised panel lying on a parametric surface surf(u, v) -> (point, outward normal): pocket, flap, placket."""
        f0 = len(self.faces)
        grid = []
        for j in range(nv + 1):
            row = []
            for i in range(nu + 1):
                p, nrm = surf(u0 + (u1 - u0) * i / nu, v0 + (v1 - v0) * j / nv)
                edge = i in (0, nu) or j in (0, nv)
                row.append((self.vert(p + nrm * thick, part, side), self.vert(p - nrm * 0.004, part, side) if edge else None))
            grid.append(row)
        for j in range(nv):
            for i in range(nu):
                self.faces.append((grid[j][i][0], grid[j][i + 1][0], grid[j + 1][i + 1][0], grid[j + 1][i][0]))
                self.fmat.append(mat)
        rim = [(0, i) for i in range(nu)] + [(j, nu) for j in range(nv)] + [(nv, i) for i in range(nu, 0, -1)] + [(j, 0) for j in range(nv, 0, -1)]
        for k in range(len(rim)):
            a, b = rim[k], rim[(k + 1) % len(rim)]
            self.faces.append((grid[a[0]][a[1]][0], grid[a[0]][a[1]][1], grid[b[0]][b[1]][1], grid[b[0]][b[1]][0]))
            self.fmat.append(mat)
        pc, nc = surf((u0 + u1) / 2, (v0 + v1) / 2)

        def want(c):
            d = c - (pc - nc * 0.05)
            return d
        # the top faces decide: test them only
        tops = f0 + nu * nv
        total = 0.0
        for fi in range(f0, tops):
            f = self.faces[fi]
            a, b, c = self.verts[f[0]], self.verts[f[1]], self.verts[f[2]]
            total += (b - a).cross(c - a).dot(nc)
        if total < 0:
            for fi in range(f0, len(self.faces)):
                self.faces[fi] = tuple(reversed(self.faces[fi]))

    def ellipsoid(self, centre, radii, mat, part, side="C", n=10, m=6, axis=2):
        """Closed ellipsoid; `axis` is the pole axis."""
        cx, cy, cz = centre
        rings = []
        for k in range(1, m):
            a = math.pi * k / m
            ring = []
            for i in range(n):
                b = TAU * i / n
                q = [math.sin(a) * math.cos(b), math.sin(a) * math.sin(b), math.cos(a)]
                if axis == 0:
                    q = [q[2], q[0], q[1]]
                elif axis == 1:
                    q = [q[1], q[2], q[0]]
                ring.append((cx + radii[0] * q[0], cy + radii[1] * q[1], cz + radii[2] * q[2]))
            rings.append(ring)
        pole = [0, 0, 0]
        pole[axis] = radii[axis]
        top = Vector((cx + pole[0], cy + pole[1], cz + pole[2]))
        bot = Vector((cx - pole[0], cy - pole[1], cz - pole[2]))
        self.loft(rings, mat, part, side, cap0=top, cap1=bot)

    def box(self, centre, half, mat, part, side="C", rot=None):
        """Small box (laces, buttons' bases). rot: optional 3x3 Matrix."""
        f0 = len(self.faces)
        c = Vector(centre)
        idx = []
        for sx in (-1, 1):
            for sy in (-1, 1):
                for sz in (-1, 1):
                    d = Vector((sx * half[0], sy * half[1], sz * half[2]))
                    if rot is not None:
                        d = rot @ d
                    idx.append(self.vert(c + d, part, side))
        for f in ((0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)):
            self.faces.append(tuple(idx[i] for i in f))
            self.fmat.append(mat)
        self._orient(f0, lambda p: p - c)

    def disc(self, centre, normal, radius, height, mat, part, side="C", n=8):
        """Short capped cylinder standing on a surface (a button)."""
        nrm = Vector(normal).normalized()
        u = nrm.orthogonal().normalized()
        v = nrm.cross(u)
        c = Vector(centre)
        rings = []
        for h, r in ((-0.003, radius), (height * 0.7, radius), (height, radius * 0.75)):
            rings.append([c + nrm * h + (u * math.cos(TAU * i / n) + v * math.sin(TAU * i / n)) * r for i in range(n)])
        self.loft(rings, mat, part, side, cap1=True)

    def mirror_left(self):
        """Duplicate every vertex tagged 'L' to the right side; faces made only of those vertices are mirrored."""
        remap = {}
        for i in range(len(self.verts)):
            part, side, extra = self.tags[i]
            if side == "L":
                p = self.verts[i]
                remap[i] = len(self.verts)
                self.verts.append(Vector((-p.x, p.y, p.z)))
                self.tags.append((part, "R", extra))
        for fi in range(len(self.faces)):
            f = self.faces[fi]
            if all(i in remap for i in f):
                self.faces.append(tuple(remap[i] for i in reversed(f)))
                self.fmat.append(self.fmat[fi])

    def triangles(self):
        return sum(len(f) - 2 for f in self.faces)
