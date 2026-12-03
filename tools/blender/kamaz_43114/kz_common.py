"""Shared mesh, material and rig helpers for the vehicle build scripts (Blender 5.x `bpy` module).

Vehicle frame everywhere: +X forward, +Y left, +Z up, metres.
"""
import math
import os

import bmesh
import bpy
from mathutils import Matrix, Vector

# --------------------------------------------------------------------------------------- scene


def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    return scene


# --------------------------------------------------------------------------------------- materials


def _socket(node, name, kind=None):
    for s in node.inputs:
        if s.name == name and (kind is None or s.type == kind):
            return s
    raise KeyError(name)


def material(name, color, rough=0.5, metal=0.0, *, dirt=0.0, bump=0.0, bump_scale=40.0, transmission=0.0,
             emission=None, alpha=1.0, wear=0.0, ior=1.45, mud=0.6, coat=0.0, streaks=0.0, rust=0.0, image=None, mud_all_round=False, mud_top=1.75, mud_pow=2.2):
    """Layered Principled material. Base values export to FBX/glTF; the procedural layers are Cycles-only and
    must be baked before the asset goes into the engine:
      base colour with slow value drift -> rust blotches -> paint chips -> crevice grime (ambient occlusion) ->
      rain streaks -> dust on up-facing faces -> mud splatter that thins out with height.
    `mud` 0 disables the dust/mud layers (interior, glass, lamps). `image` = dict(diffuse, rough, normal, scale)
    replaces the flat base colour with a tiled box-projected texture set."""
    if bpy.data.materials.get(name) is not None:      # survives re-opening a file, unlike a Python-side cache
        return bpy.data.materials[name]
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    bsdf = nt.nodes["Principled BSDF"]
    bsdf.inputs["Base Color"].default_value = (*color, 1.0)
    bsdf.inputs["Roughness"].default_value = rough
    bsdf.inputs["Metallic"].default_value = metal
    bsdf.inputs["IOR"].default_value = ior
    if transmission:
        bsdf.inputs["Transmission Weight"].default_value = transmission
    if emission:
        bsdf.inputs["Emission Color"].default_value = (*emission[0], 1.0)
        bsdf.inputs["Emission Strength"].default_value = emission[1]
    if alpha < 1.0:
        bsdf.inputs["Alpha"].default_value = alpha
    if coat:
        bsdf.inputs["Coat Weight"].default_value = coat
        bsdf.inputs["Coat Roughness"].default_value = 0.12
    m.diffuse_color = (*color, alpha)
    m.roughness = rough
    m.metallic = metal
    if transmission or not (dirt or wear or mud or bump or streaks or rust or image):
        return m

    N, L = nt.nodes.new, nt.links.new
    geo = N("ShaderNodeNewGeometry")
    tex = N("ShaderNodeTexCoord")

    def noise_tex(scale, detail=4.0, rough_=0.6, vec=None, stretch=None):
        n = N("ShaderNodeTexNoise")
        n.inputs["Scale"].default_value = scale; n.inputs["Detail"].default_value = detail; n.inputs["Roughness"].default_value = rough_
        src = vec or tex.outputs["Object"]
        if stretch:
            mp = N("ShaderNodeMapping"); mp.inputs["Scale"].default_value = stretch
            L(src, mp.inputs["Vector"]); src = mp.outputs["Vector"]
        L(src, n.inputs["Vector"])
        return n.outputs["Fac"]

    def ramp(src, lo, hi):
        n = N("ShaderNodeMapRange"); n.inputs["From Min"].default_value = lo; n.inputs["From Max"].default_value = hi
        n.clamp = True
        L(src, n.inputs["Value"])
        return n.outputs["Result"]

    def math_(op, a, b=None, c=None):
        n = N("ShaderNodeMath"); n.operation = op
        for i, v in enumerate((a, b, c)):
            if v is None:
                continue
            if isinstance(v, (int, float)):
                n.inputs[i].default_value = v
            else:
                L(v, n.inputs[i])
        return n.outputs[0]

    def mix_col(fac, a, b):
        n = N("ShaderNodeMix"); n.data_type = "RGBA"
        L(fac, _socket(n, "Factor", "VALUE"))
        for nm, v in (("A", a), ("B", b)):
            if isinstance(v, tuple):
                _socket(n, nm, "RGBA").default_value = (*v, 1.0)
            else:
                L(v, _socket(n, nm, "RGBA"))
        return [o for o in n.outputs if o.type == "RGBA"][0]

    def mix_val(fac, a, b):
        n = N("ShaderNodeMix"); n.data_type = "FLOAT"
        L(fac, _socket(n, "Factor", "VALUE"))
        for nm, v in (("A", a), ("B", b)):
            if isinstance(v, (int, float)):
                _socket(n, nm, "VALUE").default_value = v
            else:
                L(v, _socket(n, nm, "VALUE"))
        return [o for o in n.outputs if o.type == "VALUE"][0]

    normal_in = None
    if image:
        def img(path, non_color):
            t = N("ShaderNodeTexImage")
            t.image = bpy.data.images.load(path, check_existing=True)
            if non_color:
                t.image.colorspace_settings.name = "Non-Color"
            t.projection = "BOX"; t.projection_blend = 0.25
            mp = N("ShaderNodeMapping"); mp.inputs["Scale"].default_value = (image.get("scale", 1.0),) * 3
            L(tex.outputs["Object"], mp.inputs["Vector"]); L(mp.outputs["Vector"], t.inputs["Vector"])
            return t.outputs["Color"]
        col = img(image["diffuse"], False)
        if image.get("tint"):
            col = mix_col(math_("ADD", 0.0, image.get("tint_amount", 0.5)), col, image["tint"])
        r = img(image["rough"], True) if image.get("rough") else math_("ADD", rough, 0.0)
        if image.get("normal"):
            nm = N("ShaderNodeNormalMap"); nm.inputs["Strength"].default_value = image.get("normal_strength", 1.0)
            L(img(image["normal"], True), nm.inputs["Color"])
            normal_in = nm.outputs["Normal"]
    else:
        drift = ramp(noise_tex(1.3, 3.0), 0.3, 0.7)                     # slow fading/patchiness of the paint
        col = mix_col(math_("MULTIPLY", drift, 0.22), color, tuple(min(1.0, c * 1.25 + 0.03) for c in color))
        r = math_("ADD", rough, math_("MULTIPLY", math_("SUBTRACT", noise_tex(9.0, 5.0), 0.5), 0.14))
    if rust > 0:
        mask = math_("MULTIPLY", ramp(noise_tex(4.0, 8.0, 0.75), 0.56, 0.66), rust)
        col = mix_col(mask, col, mix_col(noise_tex(60.0, 2.0), (0.10, 0.035, 0.012), (0.23, 0.09, 0.03)))
        r = mix_val(mask, r, 0.9)
    if wear > 0:
        chips = math_("MULTIPLY", ramp(noise_tex(70.0, 3.0), 0.68, 0.71), ramp(noise_tex(2.2, 2.0), 0.45, 0.7))
        chips = math_("MULTIPLY", chips, wear)
        col = mix_col(chips, col, (0.13, 0.075, 0.045))
        r = mix_val(chips, r, 0.8)
        # paint rubbed through along convex edges (inside-AO = edge detector), broken up by noise
        aoe = N("ShaderNodeAmbientOcclusion"); aoe.samples = 4; aoe.inside = True; aoe.inputs["Distance"].default_value = 0.014
        edge = ramp(math_("SUBTRACT", 1.0, aoe.outputs["AO"]), 0.04, 0.40)
        ew = math_("MULTIPLY", math_("MULTIPLY", edge, ramp(noise_tex(38.0, 4.0, 0.7), 0.30, 0.55)), min(1.0, wear))
        col = mix_col(ew, col, mix_col(noise_tex(90.0, 2.0), (0.10, 0.065, 0.045), (0.30, 0.28, 0.26)))
        r = mix_val(ew, r, 0.6)
    if dirt > 0:
        ao = N("ShaderNodeAmbientOcclusion"); ao.samples = 6; ao.inputs["Distance"].default_value = 0.16
        occ = math_("POWER", math_("SUBTRACT", 1.0, ao.outputs["AO"]), 0.8)
        g = math_("MULTIPLY", occ, math_("MULTIPLY", ramp(noise_tex(7.0, 5.0), 0.2, 0.7), 1.5 * dirt))
        g = ramp(g, 0.0, 1.0)
        col = mix_col(g, col, (0.045, 0.036, 0.028))
        r = mix_val(g, r, 0.92)
    if streaks > 0:
        st = ramp(noise_tex(1.0, 3.0, 0.5, stretch=(26.0, 26.0, 0.9)), 0.58, 0.80)
        st = math_("MULTIPLY", st, math_("MULTIPLY", ramp(noise_tex(1.6, 2.0), 0.35, 0.65), streaks))
        col = mix_col(st, col, (0.07, 0.055, 0.04))
        r = mix_val(st, r, 0.85)
    bump_h = None
    if mud > 0:
        nsep = N("ShaderNodeSeparateXYZ"); L(geo.outputs["Normal"], nsep.inputs[0])
        dust = math_("MULTIPLY", ramp(nsep.outputs["Z"], 0.5, 1.0), ramp(noise_tex(5.0, 6.0, vec=geo.outputs["Position"]), 0.3, 0.75))
        dust = math_("MULTIPLY", dust, 0.5 * mud)
        col = mix_col(dust, col, (0.21, 0.175, 0.13))
        r = mix_val(dust, r, 0.92)
        sep = N("ShaderNodeSeparateXYZ"); L(geo.outputs["Position"], sep.inputs[0])
        hf = math_("POWER", ramp(sep.outputs["Z"], mud_top, 0.15), mud_pow)          # 1 at wheel-hub height, ~0 above the fenders
        if mud_all_round:      # wheels turn: no height gradient on tyres and rims
            hf = math_("ADD", 0.0, 0.5)
        fs, cs = (34.0, 7.5) if mud_all_round else (16.0, 2.6)     # finer, spray-like on the wheels
        src = tex.outputs["Object"] if mud_all_round else geo.outputs["Position"]   # sticks to the tyre as it turns
        spl = math_("ADD", math_("MULTIPLY", noise_tex(fs, 6.0, 0.7, vec=src), 0.55),
                    math_("MULTIPLY", noise_tex(cs, 4.0, vec=src), 0.45))
        thr = math_("SUBTRACT", 0.74, math_("MULTIPLY", hf, 0.34 * mud + 0.08))
        mudm = ramp(math_("SUBTRACT", spl, thr), 0.0, 0.035)                    # crisp-edged splats, denser low down
        veil = math_("MULTIPLY", math_("MULTIPLY", hf, ramp(noise_tex(3.3, 5.0, 0.7, vec=geo.outputs["Position"]), 0.25, 0.8)), min(0.55, 0.30 * mud))   # thin, patchy dried film
        mcol = mix_col(noise_tex(30.0, 3.0, vec=geo.outputs["Position"]), (0.050, 0.035, 0.023), (0.125, 0.095, 0.066))
        col = mix_col(veil, col, (0.115, 0.09, 0.066))
        col = mix_col(mudm, col, mcol)
        r = mix_val(mudm, mix_val(veil, r, 0.85), 0.95)
        bump_h = math_("MULTIPLY", mudm, noise_tex(45.0, 4.0, vec=geo.outputs["Position"]))
    L(col, bsdf.inputs["Base Color"])
    L(r, bsdf.inputs["Roughness"])
    if bump > 0 or bump_h is not None:
        h = None
        if bump > 0:
            h = math_("MULTIPLY", noise_tex(bump_scale, 4.0), bump)
        if bump_h is not None:
            h = bump_h if h is None else math_("ADD", h, bump_h)
        bp = N("ShaderNodeBump"); bp.inputs["Strength"].default_value = 0.6; bp.inputs["Distance"].default_value = 0.006
        L(h, bp.inputs["Height"])
        if normal_in is not None:
            L(normal_in, bp.inputs["Normal"])
        L(bp.outputs["Normal"], bsdf.inputs["Normal"])
    elif normal_in is not None:
        L(normal_in, bsdf.inputs["Normal"])
    return m


# --------------------------------------------------------------------------------------- mesh primitives

def _finish(name, bm, mat, smooth=None):
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    if mat is not None:
        me.materials.append(mat)
    if smooth is not None:
        shade(ob, smooth)
    return ob


def shade(ob, angle_deg=35.0):
    me = ob.data
    for p in me.polygons:
        p.use_smooth = True
    me.set_sharp_from_angle(angle=math.radians(angle_deg))
    return ob


def mesh_obj(name, verts, faces, mat, smooth=None):
    bm = bmesh.new()
    vs = [bm.verts.new(v) for v in verts]
    for f in faces:
        try:
            bm.faces.new([vs[i] for i in f])
        except ValueError:
            pass
    return _finish(name, bm, mat, smooth)


def bevel(ob, width=0.01, segments=2, angle_deg=40.0):
    """Bake a bevel into the mesh so edges catch light (and survive export)."""
    md = ob.modifiers.new("bevel", "BEVEL")
    md.width = width
    md.segments = segments
    md.limit_method = "ANGLE"
    md.angle_limit = math.radians(angle_deg)
    md.harden_normals = False
    apply_modifiers(ob)
    shade(ob, 40.0)
    return ob


def apply_modifiers(ob):
    dg = bpy.context.evaluated_depsgraph_get()
    ev = ob.evaluated_get(dg)
    me = bpy.data.meshes.new_from_object(ev)
    old = ob.data
    ob.modifiers.clear()
    ob.data = me
    bpy.data.meshes.remove(old)


def box(name, xr, yr, zr, mat, bev=0.0, seg=2):
    (x0, x1), (y0, y1), (z0, z1) = sorted(xr), sorted(yr), sorted(zr)
    v = [(x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0), (x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)]
    f = [(0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]
    ob = mesh_obj(name, v, f, mat)
    if bev > 0:
        bevel(ob, bev, seg)
    return ob


def _frame(p0, p1):
    """Orthonormal frame with Z along p0->p1."""
    z = (Vector(p1) - Vector(p0)).normalized()
    ref = Vector((0, 0, 1)) if abs(z.z) < 0.95 else Vector((1, 0, 0))
    x = ref.cross(z).normalized()
    y = z.cross(x)
    return x, y, z


def cyl(name, p0, p1, r, mat, seg=24, r1=None, caps=True, smooth=40.0):
    """Cylinder (or cone frustum if r1 given) from p0 to p1."""
    p0, p1 = Vector(p0), Vector(p1)
    r1 = r if r1 is None else r1
    x, y, _ = _frame(p0, p1)
    bm = bmesh.new()
    a, b = [], []
    for i in range(seg):
        t = 2 * math.pi * i / seg
        d = x * math.cos(t) + y * math.sin(t)
        a.append(bm.verts.new(p0 + d * r)); b.append(bm.verts.new(p1 + d * r1))
    for i in range(seg):
        j = (i + 1) % seg
        bm.faces.new((a[i], a[j], b[j], b[i]))
    if caps:
        bm.faces.new(a[::-1]); bm.faces.new(b)
    return _finish(name, bm, mat, smooth)


def tube(name, pts, r, mat, seg=10, closed=False, smooth=60.0):
    """Round tube swept along a polyline (pipes, handrails, hoses)."""
    pts = [Vector(p) for p in pts]
    n = len(pts)
    bm = bmesh.new()
    rings = []
    prev_x = None
    for i, p in enumerate(pts):
        if closed:
            d = (pts[(i + 1) % n] - pts[i - 1]).normalized()
        elif i == 0:
            d = (pts[1] - p).normalized()
        elif i == n - 1:
            d = (p - pts[i - 1]).normalized()
        else:
            d = ((pts[i + 1] - p).normalized() + (p - pts[i - 1]).normalized()).normalized()
        if prev_x is None:
            ref = Vector((0, 0, 1)) if abs(d.z) < 0.9 else Vector((1, 0, 0))
            x = ref.cross(d).normalized()
        else:
            x = (prev_x - d * prev_x.dot(d)).normalized()
        prev_x = x
        y = d.cross(x)
        rings.append([bm.verts.new(p + (x * math.cos(2 * math.pi * k / seg) + y * math.sin(2 * math.pi * k / seg)) * r)
                      for k in range(seg)])
    m = n if closed else n - 1
    for i in range(m):
        a, b = rings[i], rings[(i + 1) % n]
        for k in range(seg):
            j = (k + 1) % seg
            bm.faces.new((a[k], a[j], b[j], b[k]))
    if not closed:
        bm.faces.new(rings[0][::-1]); bm.faces.new(rings[-1])
    return _finish(name, bm, mat, smooth)


def prism(name, profile, lo, hi, mat, axis="y", bev=0.0, seg=2, smooth=None):
    """Extrude a 2D polygon. axis='y': profile is (x, z); axis='x': profile is (y, z); axis='z': profile is (x, y)."""
    def to3(p, w):
        if axis == "y":
            return (p[0], w, p[1])
        if axis == "x":
            return (w, p[0], p[1])
        return (p[0], p[1], w)
    bm = bmesh.new()
    a = [bm.verts.new(to3(p, lo)) for p in profile]
    b = [bm.verts.new(to3(p, hi)) for p in profile]
    n = len(profile)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((a[i], a[j], b[j], b[i]))
    bm.faces.new(a[::-1]); bm.faces.new(b)
    ob = _finish(name, bm, mat, smooth)
    if bev > 0:
        bevel(ob, bev, seg)
    return ob


def lathe(name, profile, mat, origin=(0, 0, 0), axis=(0, 1, 0), seg=48, smooth=40.0, close_ends=True):
    """Revolve (a, r) pairs (a = position along the axis, r = radius) round an axis through origin."""
    o = Vector(origin)
    z = Vector(axis).normalized()
    x, y, _ = _frame(o, o + z)
    bm = bmesh.new()
    rings = []
    for a, r in profile:
        if r <= 1e-6:
            rings.append([bm.verts.new(o + z * a)])
        else:
            rings.append([bm.verts.new(o + z * a + (x * math.cos(2 * math.pi * k / seg) + y * math.sin(2 * math.pi * k / seg)) * r)
                          for k in range(seg)])
    for i in range(len(rings) - 1):
        A, B = rings[i], rings[i + 1]
        for k in range(seg):
            j = (k + 1) % seg
            if len(A) == 1 and len(B) == 1:
                continue
            if len(A) == 1:
                bm.faces.new((A[0], B[j], B[k]))
            elif len(B) == 1:
                bm.faces.new((A[k], A[j], B[0]))
            else:
                bm.faces.new((A[k], A[j], B[j], B[k]))
    if close_ends:
        for R, rev in ((rings[0], True), (rings[-1], False)):
            if len(R) > 2:
                bm.faces.new(R[::-1] if rev else R)
    return _finish(name, bm, mat, smooth)


def loft(name, sections, mat, closed_sections=True, caps=True, smooth=40.0):
    """Skin a list of equal-length 3D point loops."""
    bm = bmesh.new()
    rings = [[bm.verts.new(p) for p in s] for s in sections]
    n = len(sections[0])
    for i in range(len(rings) - 1):
        A, B = rings[i], rings[i + 1]
        for k in range(n if closed_sections else n - 1):
            j = (k + 1) % n
            bm.faces.new((A[k], A[j], B[j], B[k]))
    if caps and closed_sections:
        bm.faces.new(rings[0][::-1]); bm.faces.new(rings[-1])
    return _finish(name, bm, mat, smooth)


def rounded_rect(w, h, r, seg=5, cx=0.0, cy=0.0):
    """2D rounded rectangle loop, counter-clockwise."""
    r = min(r, w / 2 - 1e-4, h / 2 - 1e-4)
    pts = []
    for qx, qy, a0 in ((1, 1, 0), (-1, 1, 90), (-1, -1, 180), (1, -1, 270)):
        ox, oy = cx + qx * (w / 2 - r), cy + qy * (h / 2 - r)
        for k in range(seg + 1):
            a = math.radians(a0 + 90 * k / seg)
            pts.append((ox + r * math.cos(a), oy + r * math.sin(a)))
    return pts


def smooth_path(pts, sub=6):
    """Catmull-Rom subdivision of an open polyline (2D or 3D tuples)."""
    P = [Vector(p) for p in pts]
    out = []
    for i in range(len(P) - 1):
        p0 = P[max(i - 1, 0)]; p1 = P[i]; p2 = P[i + 1]; p3 = P[min(i + 2, len(P) - 1)]
        for k in range(sub):
            t = k / sub
            out.append(0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t + (-p0 + 3 * p1 - 3 * p2 + p3) * t ** 3))
    out.append(P[-1])
    return [tuple(v) for v in out]


def roughen(ob, seed=0, wave=0.002, dents=2, dent_depth=0.010, max_edge=0.09, passes=5, bevel_small=0.004):
    """Take the CAD-perfection off a part: bevel razor edges, subdivide, then displace by a smooth vector field
    (sheet-metal waviness; the same field for every part, so neighbours stay aligned) and a few real dents.
    Displacement is a vector per position, not along normals, so thin plates bend instead of pinching."""
    import random
    from mathutils import noise
    if bevel_small and len(ob.data.vertices) <= 64:
        bevel(ob, bevel_small, 2, 50.0)
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    bmesh.ops.triangulate(bm, faces=bm.faces)
    for _ in range(passes):
        long_edges = [e for e in bm.edges if e.calc_length() > max_edge]
        if not long_edges or len(bm.verts) > 60000:
            break
        bmesh.ops.subdivide_edges(bm, edges=long_edges, cuts=1)
        bmesh.ops.triangulate(bm, faces=bm.faces)
    bm.normal_update()
    bm.verts.ensure_lookup_table()
    rnd = random.Random(seed)
    spots = []
    for _ in range(dents):
        v = bm.verts[rnd.randrange(len(bm.verts))]
        spots.append((v.co.copy(), v.normal.copy(), rnd.uniform(0.07, 0.20), rnd.uniform(0.35, 1.0) * dent_depth))
    for v in bm.verts:
        off = noise.noise_vector(v.co * 2.3 + Vector((11.0, 3.0, 7.0))) * wave + noise.noise_vector(v.co * 7.0) * (wave * 0.35)
        for c, nrm, rad, dep in spots:
            q = (v.co - c).length / rad
            if q < 1.0:
                off -= nrm * (dep * (1.0 - q * q) ** 2)
        v.co += off
    bm.to_mesh(ob.data)
    bm.free()
    shade(ob, 42.0)
    return ob


def join(name, objs, mat=None):
    """Join objects into one mesh object (keeps material slots)."""
    objs = [o for o in objs if o is not None]
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    if len(objs) > 1:
        bpy.ops.object.join()
    ob = bpy.context.view_layer.objects.active
    ob.name = name
    ob.data.name = name
    return ob


def mirrored(ob, name):
    """Copy mirrored across the XZ plane (y -> -y), normals fixed."""
    me = ob.data.copy()
    me.name = name
    for v in me.vertices:
        v.co.y = -v.co.y
    me.flip_normals()
    cp = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(cp)
    return cp


def transform(ob, M):
    ob.data.transform(M)
    ob.data.update()
    return ob


def rot_about(point, axis, angle_rad):
    p = Vector(point)
    return Matrix.Translation(p) @ Matrix.Rotation(angle_rad, 4, Vector(axis)) @ Matrix.Translation(-p)


# --------------------------------------------------------------------------------------- rig

class Rig:
    """Collects bones and part->bone assignments while the model is built, then creates the armature.

    Every bone points along +Y with zero roll, so a bone's rest axes equal the vehicle axes: game code can
    rotate `wheel_*` about local Y, steer `knuckle_*` about the kingpin axis given in rig_hierarchy.json, etc.
    """

    def __init__(self, name):
        self.name = name
        self.bones = {}      # name -> dict(head, parent, kind, axis, limits, note)
        self.order = []
        self.parts = []      # (object, bone, sub)
        self.skinned = []    # (object, {bone: weight fn or vertex list})

    def bone(self, name, head, parent=None, kind="mechanism", axis=None, limits=None, note=None):
        assert name not in self.bones, f"duplicate bone {name}"
        assert parent is None or parent in self.bones, f"bone {name}: unknown parent {parent}"
        self.bones[name] = dict(head=tuple(head), parent=parent, kind=kind, axis=axis, limits=limits, note=note, meshes=[])
        self.order.append(name)
        return name

    def add(self, ob, mount, sub=False, pivot=None):
        """Register a rigid part. sub=False gives it its own `p_<name>` bone under `mount` (unless `mount` is a
        mechanism bone nobody owns yet, which the first object registered on it then owns)."""
        b = self.bones[mount]
        if sub or (b["kind"] != "part" and not b.get("owned")):
            if not sub:
                b["owned"] = True
            bone = mount
        else:
            bone = "p_" + ob.name
            if pivot is None:
                bb = [ob.matrix_world @ Vector(c) for c in ob.bound_box]
                pivot = sum(bb, Vector()) / 8.0
            self.bone(bone, pivot, mount, kind="part")
        self.bones[bone]["meshes"].append(ob.name)
        self.parts.append((ob, bone))
        return ob

    def skin(self, ob, weights):
        """Register a deforming part. weights: {bone: [(vertex index, weight), ...]}."""
        for b in weights:
            assert b in self.bones, b
            self.bones[b]["meshes"].append(ob.name)
        self.skinned.append((ob, weights))
        return ob

    def build(self):
        arm = bpy.data.armatures.new(self.name)
        ao = bpy.data.objects.new(self.name, arm)
        bpy.context.scene.collection.objects.link(ao)
        bpy.context.view_layer.objects.active = ao
        bpy.ops.object.mode_set(mode="EDIT")
        for n in self.order:
            b = self.bones[n]
            eb = arm.edit_bones.new(n)
            eb.head = b["head"]
            ln = 0.03 if n.startswith(("ts_",)) else (0.06 if b["kind"] == "part" else 0.15)
            eb.tail = Vector(b["head"]) + Vector((0, ln, 0))
            eb.roll = 0.0
            if b["parent"]:
                eb.parent = arm.edit_bones[b["parent"]]
            eb.use_deform = True
        bpy.ops.object.mode_set(mode="OBJECT")
        arm.display_type = "STICK"
        for ob, bone in self.parts:
            mw = ob.matrix_world.copy()
            ob.parent = ao
            ob.parent_type = "BONE"
            ob.parent_bone = bone
            ob.matrix_world = mw
        for ob, weights in self.skinned:
            for bone, vw in weights.items():
                vg = ob.vertex_groups.new(name=bone)
                for idx, w in vw:
                    if w > 1e-4:
                        vg.add([idx], w, "REPLACE")
            ob.parent = ao
            md = ob.modifiers.new("Armature", "ARMATURE")
            md.object = ao
        unrigged = [o.name for o in bpy.context.scene.objects if o.type == "MESH" and o.parent is not ao]
        assert not unrigged, f"meshes without a bone: {unrigged}"
        bpy.context.view_layer.update()
        return ao

    def hierarchy(self):
        return {n: {k: v for k, v in self.bones[n].items() if k != "owned" and v is not None} for n in self.order}


# --------------------------------------------------------------------------------------- tell-tale symbols

TELL_ICONS = ("turn_left", "turn_right", "high_beam", "lights", "diff_lock", "low_range", "oil", "charge", "coolant",
              "air_front", "air_rear", "park_brake", "stop")


def icon_texture(path, kind, size=128):
    """A tell-tale's symbol, white on black, in the usual pictograms (arrow, beam, oil can, battery, thermometer,
    P in a circle ...). The game uses the picture as the lamp's emissive map: lit, only the symbol shines, in the
    lamp's own colour; unlit it shows faintly through the dark lens."""
    from PIL import Image, ImageDraw, ImageFont
    S = size * 4
    im = Image.new("RGB", (S, S), (0, 0, 0))
    d = ImageDraw.Draw(im)
    W_ = (255, 255, 255)
    lw = int(S * 0.06)
    c = S / 2

    def font(px):
        for f in ("/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf", "DejaVuSans-Bold.ttf", "arialbd.ttf"):
            try:
                return ImageFont.truetype(f, px)
            except OSError:
                continue
        return ImageFont.load_default()

    def text(t, cx, cy, px):
        f = font(int(px))
        box = d.textbbox((0, 0), t, font=f)
        d.text((cx - (box[2] - box[0]) / 2 - box[0], cy - (box[3] - box[1]) / 2 - box[1]), t, fill=W_, font=f)

    def lamp(rays_down):
        """Headlamp: a D facing left, rays out of its flat side."""
        d.chord([S * 0.42, S * 0.24, S * 0.86, S * 0.76], 90, 270, fill=None, outline=W_, width=lw) if False else None
        d.pieslice([S * 0.40, S * 0.24, S * 0.84, S * 0.76], 270, 90, fill=W_)
        d.pieslice([S * 0.40 + lw, S * 0.24 + lw, S * 0.84 - lw, S * 0.76 - lw], 270, 90, fill=(0, 0, 0))
        d.line([(S * 0.62, S * 0.25), (S * 0.62, S * 0.75)], fill=W_, width=lw)
        for k in range(5):
            y = S * (0.30 + 0.10 * k)
            d.line([(S * 0.14, y + (S * 0.08 if rays_down else 0)), (S * 0.52, y)], fill=W_, width=int(lw * 0.8))

    if kind in ("turn_left", "turn_right"):
        pts = [(0.12, 0.5), (0.48, 0.18), (0.48, 0.36), (0.88, 0.36), (0.88, 0.64), (0.48, 0.64), (0.48, 0.82)]
        if kind == "turn_right":
            pts = [(1 - x, y) for x, y in pts]
        d.polygon([(x * S, y * S) for x, y in pts], fill=W_)
    elif kind == "high_beam":
        lamp(False)
    elif kind == "lights":
        lamp(True)
    elif kind == "diff_lock":
        d.line([(S * 0.18, c), (S * 0.82, c)], fill=W_, width=lw)
        for x in (0.14, 0.86):
            d.rectangle([S * (x - 0.05), S * 0.28, S * (x + 0.05), S * 0.72], fill=W_)
        d.ellipse([c - S * 0.16, c - S * 0.16, c + S * 0.16, c + S * 0.16], fill=(0, 0, 0), outline=W_, width=lw)
        d.line([(c - S * 0.09, c - S * 0.09), (c + S * 0.09, c + S * 0.09)], fill=W_, width=int(lw * 0.8))
        d.line([(c - S * 0.09, c + S * 0.09), (c + S * 0.09, c - S * 0.09)], fill=W_, width=int(lw * 0.8))
    elif kind == "low_range":
        d.rounded_rectangle([S * 0.10, S * 0.22, S * 0.90, S * 0.78], radius=S * 0.08, outline=W_, width=lw)
        text("4L", c, c, S * 0.40)
    elif kind == "oil":
        d.polygon([(S * 0.18, S * 0.48), (S * 0.30, S * 0.42), (S * 0.62, S * 0.42), (S * 0.86, S * 0.32), (S * 0.90, S * 0.36), (S * 0.66, S * 0.70), (S * 0.18, S * 0.70)], fill=W_)
        d.rectangle([S * 0.36, S * 0.34, S * 0.46, S * 0.42], fill=W_)
        d.line([(S * 0.30, S * 0.32), (S * 0.52, S * 0.32)], fill=W_, width=int(lw * 0.8))
        d.line([(S * 0.18, S * 0.48), (S * 0.06, S * 0.42)], fill=W_, width=int(lw * 0.8))
        d.ellipse([S * 0.84, S * 0.48, S * 0.92, S * 0.60], fill=W_)       # the drip
    elif kind == "charge":
        d.rectangle([S * 0.12, S * 0.32, S * 0.88, S * 0.78], outline=W_, width=lw)
        for x in (0.24, 0.66):
            d.rectangle([S * x, S * 0.22, S * (x + 0.10), S * 0.32], fill=W_)
        d.line([(S * 0.22, S * 0.54), (S * 0.38, S * 0.54)], fill=W_, width=lw)
        d.line([(S * 0.62, S * 0.54), (S * 0.78, S * 0.54)], fill=W_, width=lw)
        d.line([(S * 0.70, S * 0.46), (S * 0.70, S * 0.62)], fill=W_, width=lw)
    elif kind == "coolant":
        d.line([(c, S * 0.12), (c, S * 0.58)], fill=W_, width=lw)
        for k in range(3):
            y = S * (0.20 + 0.11 * k)
            d.line([(c, y), (c + S * 0.14, y)], fill=W_, width=int(lw * 0.7))
        d.ellipse([c - S * 0.09, S * 0.56, c + S * 0.09, S * 0.74], fill=W_)
        for k in range(2):        # waves
            y = S * (0.80 + 0.08 * k)
            pts = [(S * (0.12 + 0.76 * i / 24), y + S * 0.03 * math.sin(i / 24 * 4 * math.pi)) for i in range(25)]
            d.line(pts, fill=W_, width=int(lw * 0.7))
    elif kind in ("air_front", "air_rear"):
        d.ellipse([S * 0.12, S * 0.12, S * 0.88, S * 0.88], outline=W_, width=lw)
        text("AIR", c, S * 0.42, S * 0.24)
        text("1" if kind == "air_front" else "2", c, S * 0.66, S * 0.20)
    elif kind == "park_brake":
        d.ellipse([S * 0.24, S * 0.24, S * 0.76, S * 0.76], outline=W_, width=lw)
        text("P", c, c, S * 0.34)
        d.arc([S * 0.08, S * 0.14, S * 0.92, S * 0.86], 120, 240, fill=W_, width=lw)
        d.arc([S * 0.08, S * 0.14, S * 0.92, S * 0.86], 300, 60, fill=W_, width=lw)
    elif kind == "stop":
        pts = [(c + S * 0.40 * math.cos(math.radians(22.5 + 45 * k)), c + S * 0.40 * math.sin(math.radians(22.5 + 45 * k))) for k in range(8)]
        d.polygon(pts, outline=W_, width=lw)
        text("STOP", c, c, S * 0.20)
    else:
        raise ValueError("no symbol for tell-tale " + kind)
    im.resize((size, size), Image.LANCZOS).save(path)
    return path


def icon_material(kind, texdir):
    """One material per symbol, `icon_<kind>`, shared by every lamp that shows it (the game textures it by name)."""
    name = "icon_" + kind
    m = bpy.data.materials.get(name)
    if m is not None:
        return m
    path = icon_texture(os.path.join(texdir, name + ".png"), kind)
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    b = nt.nodes["Principled BSDF"]
    t = nt.nodes.new("ShaderNodeTexImage")
    t.image = bpy.data.images.load(path, check_existing=True)
    t.image.pack()
    mix = nt.nodes.new("ShaderNodeMix")
    mix.data_type = "RGBA"
    mix.inputs["Factor"].default_value = 0.85
    mix.inputs["B"].default_value = (0.02, 0.02, 0.02, 1)
    nt.links.new(t.outputs["Color"], mix.inputs["A"])
    nt.links.new(mix.outputs["Result"], b.inputs["Base Color"])          # unlit: the symbol faint through the lens
    b.inputs["Roughness"].default_value = 0.25
    return m


def tell_face(name, kind, centre, right, up, w, h, texdir, round_=False):
    """A tell-tale's lens face with its symbol: a quad (or a disc for round jewels) facing right x up, named `name`."""
    centre, right, up = Vector(centre), Vector(right).normalized(), Vector(up).normalized()
    if round_:
        ob = image_disc(name, centre, right, up, w / 2, os.path.join(texdir, "icon_" + kind + ".png") if os.path.exists(os.path.join(texdir, "icon_" + kind + ".png")) else icon_texture(os.path.join(texdir, "icon_" + kind + ".png"), kind), seg=24, glow=0.0)
    else:
        corners = [centre - right * w / 2 - up * h / 2, centre + right * w / 2 - up * h / 2, centre + right * w / 2 + up * h / 2, centre - right * w / 2 + up * h / 2]
        ob = image_quad(name, [tuple(p) for p in corners], icon_texture(os.path.join(texdir, "icon_" + kind + ".png"), kind))
    ob.data.materials.clear()
    ob.data.materials.append(icon_material(kind, texdir))
    return ob


# --------------------------------------------------------------------------------------- instrument faces

def dial_texture(path, label, lo, hi, step, minor=1, red_from=None, unit="", size=256, numbers=True, sweep=270.0, light=False):
    """Draw a round gauge face (white on black) with PIL: ticks clockwise from lower-left over `sweep` degrees."""
    from PIL import Image, ImageDraw, ImageFont
    S = size * 4
    bg, ink, ink2 = ((226, 224, 210), (18, 18, 18), (40, 40, 40)) if light else ((6, 6, 7), (232, 232, 224), (200, 200, 192))
    im = Image.new("RGB", (S, S), bg)
    d = ImageDraw.Draw(im)
    c = S / 2
    def font(px):
        for f in ("/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf", "DejaVuSans-Bold.ttf", "arialbd.ttf"):
            try:
                return ImageFont.truetype(f, px)
            except OSError:
                continue
        return ImageFont.load_default()
    a0 = 90.0 + sweep / 2.0          # start angle, measured anticlockwise from "right" with y up
    n = int(round((hi - lo) / step))
    for i in range(n * minor + 1):
        val = lo + (hi - lo) * i / (n * minor)
        a = math.radians(a0 - sweep * i / (n * minor))
        major = i % minor == 0
        r0, r1 = (0.74 if major else 0.82) * c, 0.92 * c
        col = (200, 30, 22) if red_from is not None and val >= red_from - 1e-6 else ink
        d.line([(c + r0 * math.cos(a), c - r0 * math.sin(a)), (c + r1 * math.cos(a), c - r1 * math.sin(a))], fill=col, width=int(S * (0.016 if major else 0.008)))
        if major and numbers:
            t = f"{val:g}"
            f = font(int(S * 0.105))
            tw = d.textlength(t, font=f)
            rt = 0.58 * c
            d.text((c + rt * math.cos(a) - tw / 2, c - rt * math.sin(a) - S * 0.06), t, fill=ink, font=f)
    if red_from is not None:
        a1 = a0 - sweep * (red_from - lo) / (hi - lo)
        d.arc([c - 0.95 * c, c - 0.95 * c, c + 0.95 * c, c + 0.95 * c], 360 - a1, 360 - (a0 - sweep), fill=(215, 40, 30), width=int(S * 0.02))
    f = font(int(S * 0.075))
    for k, t in enumerate([label, unit]):
        if t:
            tw = d.textlength(t, font=f)
            d.text((c - tw / 2, c + S * (0.14 + 0.10 * k)), t, fill=ink2, font=f)
    d.ellipse([c - S * 0.05, c - S * 0.05, c + S * 0.05, c + S * 0.05], fill=(20, 20, 22))
    if light:      # old dials yellow and stain towards the rim
        ov = Image.new("RGB", (S, S), (150, 120, 70))
        mask = Image.radial_gradient("L").resize((S, S)).point(lambda p: int(max(0, p - 120) * 0.5))
        im = Image.composite(ov, im, mask)
    im.resize((size, size), Image.LANCZOS).save(path)
    return path


def image_disc(name, centre, u, v, radius, image_path, seg=40, glow=0.35):
    """Textured disc (gauge face) with UVs: `u` is the face's right, `v` its up. Emits a little so it stays readable."""
    centre, u, v = Vector(centre), Vector(u).normalized(), Vector(v).normalized()
    bm = bmesh.new()
    uvl = bm.loops.layers.uv.new("UVMap")
    cv = bm.verts.new(centre)
    ring = [bm.verts.new(centre + (u * math.cos(2 * math.pi * k / seg) + v * math.sin(2 * math.pi * k / seg)) * radius) for k in range(seg)]
    for k in range(seg):
        a, b = ring[k], ring[(k + 1) % seg]
        f = bm.faces.new((cv, a, b))
        for lp in f.loops:
            if lp.vert is cv:
                lp[uvl].uv = (0.5, 0.5)
            else:
                rel = lp.vert.co - centre
                lp[uvl].uv = (0.5 + 0.5 * rel.dot(u) / radius, 0.5 + 0.5 * rel.dot(v) / radius)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    m = bpy.data.materials.new("face_" + name)
    m.use_nodes = True
    nt = m.node_tree
    b = nt.nodes["Principled BSDF"]
    t = nt.nodes.new("ShaderNodeTexImage")
    t.image = bpy.data.images.load(image_path, check_existing=True)
    t.image.pack()
    nt.links.new(t.outputs["Color"], b.inputs["Base Color"])
    nt.links.new(t.outputs["Color"], b.inputs["Emission Color"])
    b.inputs["Emission Strength"].default_value = glow
    b.inputs["Roughness"].default_value = 0.35
    me.materials.append(m)
    return ob


def plate_texture(path, kind, size=256):
    """Small printed plates: 'gears' = shift-pattern diagram, 'label' = lines of instruction text (illegible on purpose)."""
    from PIL import Image, ImageDraw, ImageFont
    S = size
    im = Image.new("RGB", (S, S), (10, 10, 11) if kind == "gears" else (205, 200, 180))
    d = ImageDraw.Draw(im)
    if kind == "gears":
        try:
            f = ImageFont.truetype("/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf", S // 7)
        except OSError:
            f = ImageFont.load_default()
        w = (228, 228, 220)
        xs, yt, yb, ym = (S * 0.25, S * 0.5, S * 0.75), S * 0.27, S * 0.73, S * 0.5
        d.line([(xs[0], ym), (xs[2], ym)], fill=w, width=S // 40)
        for x in xs:
            d.line([(x, yt), (x, yb)], fill=w, width=S // 40)
        for (x, y, t) in ((xs[0], yt, "R"), (xs[0], yb, "1"), (xs[1], yt, "2"), (xs[1], yb, "3"), (xs[2], yt, "4"), (xs[2], yb, "5")):
            r = S * 0.085
            d.ellipse([x - r, y - r, x + r, y + r], fill=(10, 10, 11), outline=w, width=S // 64)
            tw = d.textlength(t, font=f)
            d.text((x - tw / 2, y - S / 11), t, fill=w, font=f)
    else:
        d.rectangle([4, 4, S - 5, S - 5], outline=(40, 40, 40), width=3)
        import random
        rnd = random.Random(7)
        y = S * 0.14
        while y < S * 0.86:
            x = S * 0.08
            while x < S * 0.9:
                L = rnd.uniform(0.04, 0.16) * S
                d.line([(x, y), (min(S * 0.92, x + L), y)], fill=(35, 35, 35), width=max(2, S // 50))
                x += L + S * 0.03
            y += S * 0.11
    im.save(path)
    return path


def image_quad(name, corners, image_path, glow=0.0, rough=0.4):
    """Textured quad: corners in order bottom-left, bottom-right, top-right, top-left (as the viewer sees it)."""
    bm = bmesh.new()
    uvl = bm.loops.layers.uv.new("UVMap")
    vs = [bm.verts.new(Vector(c)) for c in corners]
    f = bm.faces.new(vs)
    for lp, uv in zip(f.loops, ((0, 0), (1, 0), (1, 1), (0, 1))):
        lp[uvl].uv = uv
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    m = bpy.data.materials.new("plate_" + name)
    m.use_nodes = True
    nt = m.node_tree
    b = nt.nodes["Principled BSDF"]
    t = nt.nodes.new("ShaderNodeTexImage")
    t.image = bpy.data.images.load(image_path, check_existing=True)
    t.image.pack()
    nt.links.new(t.outputs["Color"], b.inputs["Base Color"])
    if glow:
        nt.links.new(t.outputs["Color"], b.inputs["Emission Color"])
        b.inputs["Emission Strength"].default_value = glow
    b.inputs["Roughness"].default_value = rough
    me.materials.append(m)
    return ob
