"""Optimise a built vehicle and export the game FBX: every mesh is reduced as far as a measured error bound allows.

Usage: python optimize_export.py <model.blend> <out_dir> <name> [--tol-mm 1.0] [--tyre-tol-mm 1.5] [--audit] [--keep-mud] [--keep-tilt]

Per mesh, on the rest shape (before the armature):
  1. lossless clean-up   merge coincident vertices, drop loose and zero-area geometry, and dissolve faces that lie in
                         one plane (0.3 deg; material, UV-seam and sharp edges are kept). No surface point moves.
  2. bounded reduction   edge-collapse at the smallest ratio of a ladder for which the two-sided surface deviation from the
                         original (original points -> reduced surface and reduced points -> original surface) stays
                         under the tolerance. Skin weights follow the collapse and are re-limited to 4 and normalised.
  3. mend               on the mesh exported: slivers of no area and doubled faces go, and faces turned against their
                         neighbours are turned back (fix_faults.py).
The tolerance is absolute (millimetres), so a flat panel collapses to almost nothing while a tyre lug, a lamp bowl
or lettering keeps what its shape needs; a blanket ratio does the opposite. Lenses, glass and gauge faces are only
cleaned. `--audit` reports the topology problems found (non-manifold edges, zero-area faces, doubles, loose
vertices) and what is saved, without exporting.

Writes <name>_game.fbx and optimize_report.json (per-object triangles before/after and the measured deviation).
"""
import json
import math
import os
import sys

import bpy
import bmesh
import numpy as np
from mathutils import Matrix
from mathutils.bvhtree import BVHTree

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from fix_faults import mend          # noqa: E402

args = [a for a in sys.argv[1:] if not a.startswith("--")]
BLEND, OUT, NAME = args[0], args[1], args[2]
opt = lambda k, d: next((float(sys.argv[i + 1]) for i, a in enumerate(sys.argv) if a == k), d)
TOL, TYRE_TOL = opt("--tol-mm", 1.0) / 1000.0, opt("--tyre-tol-mm", 1.5) / 1000.0
AUDIT = "--audit" in sys.argv
KEEP = ("lens_", "bulb_", "body_glass", "cab_glass", "instrument_faces", "dial_", "plate_", "mud_")     # cleaned, never collapsed
os.makedirs(OUT, exist_ok=True)

bpy.ops.wm.open_mainfile(filepath=BLEND)
for col in ("tilt", "mud"):        # the static mud clumps are superseded by the game's own deposits (VehicleMudDeposits)
    c = bpy.data.collections.get(col)
    if c and "--keep-" + col not in sys.argv:
        for o in list(c.objects):
            bpy.data.objects.remove(o, do_unlink=True)
arm = next(o for o in bpy.context.scene.objects if o.type == "ARMATURE")
arm.matrix_world = Matrix.Rotation(math.radians(-90), 4, "Z") @ arm.matrix_world
bpy.context.view_layer.update()


def tris(me):
    return sum(len(p.vertices) - 2 for p in me.polygons)


def tree_and_samples(me, limit=12000):
    bm = bmesh.new()
    bm.from_mesh(me)
    bmesh.ops.triangulate(bm, faces=bm.faces)
    pts = [v.co.copy() for v in bm.verts] + [f.calc_center_median() for f in bm.faces]
    t = BVHTree.FromBMesh(bm)
    bm.free()
    if len(pts) > limit:
        rng = np.random.default_rng(1)
        pts = [pts[i] for i in rng.choice(len(pts), limit, replace=False)]
    return t, pts


def deviation(ta, pa, me_b):
    tb, pb_ = tree_and_samples(me_b)
    d = 0.0
    for p in pa:
        d = max(d, tb.find_nearest(p)[3])
    for p in pb_:
        d = max(d, ta.find_nearest(p)[3])
    return d


def audit(me):
    bm = bmesh.new()
    bm.from_mesh(me)
    r = dict(non_manifold_edges=sum(1 for e in bm.edges if len(e.link_faces) > 2), open_edges=sum(1 for e in bm.edges if len(e.link_faces) == 1),
             zero_area_faces=sum(1 for f in bm.faces if f.calc_area() < 1e-10), loose_verts=sum(1 for v in bm.verts if not v.link_edges))
    n = len(bm.verts)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    r["duplicate_verts"] = n - len(bm.verts)
    bm.free()
    return r


def clean(ob, skinned):
    me = ob.data
    bm = bmesh.new()
    bm.from_mesh(me)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
    bmesh.ops.dissolve_degenerate(bm, edges=bm.edges, dist=1e-6)
    if not skinned:      # a skinned ring must keep its sectors: the tyre bends between them
        bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(0.3), verts=bm.verts, edges=bm.edges, delimit={"MATERIAL", "SEAM", "SHARP", "UV"})
    bm.to_mesh(me)
    bm.free()
    me.update()


def flip_x(me):
    co = np.empty(len(me.vertices) * 3)
    me.vertices.foreach_get("co", co)
    co[0::3] *= -1.0
    me.vertices.foreach_set("co", co)
    me.flip_normals()
    me.update()


def collapse(ob, ratio, mirrored=False):
    """Collapsed copy of ob's mesh (rest shape, weights carried). The collapse is not mirror-symmetric: one hand of a
    left/right pair regularly comes out several times heavier, so the caller also tries the mirror image."""
    if mirrored:
        flip_x(ob.data)
        try:
            me = collapse(ob, ratio)
        finally:
            flip_x(ob.data)
        flip_x(me)
        return me
    md = ob.modifiers.new("opt", "DECIMATE")
    md.ratio, md.use_collapse_triangulate = ratio, True
    bpy.context.view_layer.objects.active = ob
    while ob.modifiers[0].name != "opt":
        bpy.ops.object.modifier_move_up(modifier="opt")
    shown = [(m, m.show_viewport) for m in ob.modifiers if m.name != "opt"]
    for m, _ in shown:
        m.show_viewport = False
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg), preserve_all_data_layers=True, depsgraph=dg)
    for m, s in shown:
        m.show_viewport = s
    ob.modifiers.remove(md)
    return me


def limit_weights(ob):
    drop = [(g.group, v.index) for v in ob.data.vertices for g in sorted(v.groups, key=lambda g: -g.weight)[4:]]
    for gi, vi in drop:
        ob.vertex_groups[gi].remove([vi])
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.vertex_group_normalize_all(lock_active=False)


report, problems, remaining, mended = {}, {}, {}, {}
objs = [o for o in bpy.context.scene.objects if o.type == "MESH"]
shared = {}
for ob in objs:
    skinned = any(m.type == "ARMATURE" for m in ob.modifiers)
    before = tris(ob.data)
    a = audit(ob.data)
    if any(a[k] for k in ("non_manifold_edges", "zero_area_faces", "loose_verts", "duplicate_verts")):
        problems[ob.name] = {k: v for k, v in a.items() if v and k != "open_edges"}
    ref = ob.data.copy()
    ta, pa = tree_and_samples(ref)
    clean(ob, skinned)
    cleaned = tris(ob.data)
    dev, ratio = deviation(ta, pa, ob.data), 1.0
    if dev > 2e-5:        # the planar dissolve must not move anything: if it did, take it back
        ob.data = ref.copy()
        clean_me = ob.data
        bm = bmesh.new(); bm.from_mesh(clean_me); bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5); bm.to_mesh(clean_me); bm.free()
        cleaned, dev = tris(ob.data), 0.0
    if cleaned > 300 and not ob.name.startswith(KEEP):
        tol = TYRE_TOL if skinned else TOL
        best = None
        for ratio_try in (0.03, 0.045, 0.07, 0.10, 0.15, 0.22, 0.32, 0.45, 0.62, 0.8):      # the smallest that passes; a collapse is not monotonic, so no bisection
            for mirrored in (False, True):
                me = collapse(ob, ratio_try, mirrored)
                d = deviation(ta, pa, me)
                if d <= tol and tris(me) > 12:
                    best = (me, d, ratio_try)
                    break
                bpy.data.meshes.remove(me)
            if best:
                break
        if best and tris(best[0]) < cleaned * 0.97:
            ob.data = best[0]
            dev, ratio = max(dev, best[1]), best[2]
            if skinned: limit_weights(ob)
    bpy.data.meshes.remove(ref)
    # The collapse and the triangulation can leave slivers of no area, doubled faces and faces turned against their
    # neighbours (they show as holes or dark patches): mend them on the mesh that is exported.
    mended[ob.name] = mend(ob)
    left = audit(ob.data)
    if any(left[k] for k in ("non_manifold_edges", "zero_area_faces", "loose_verts")):
        remaining[ob.name] = {k: v for k, v in left.items() if v and k not in ("open_edges", "duplicate_verts")}
    report[ob.name] = dict(before=before, cleaned=cleaned, after=tris(ob.data), deviation_mm=round(dev * 1000, 3), ratio=round(ratio, 3))

total_b, total_c, total_a = (sum(r[k] for r in report.values()) for k in ("before", "cleaned", "after"))
worst = max(report.items(), key=lambda kv: kv[1]["deviation_mm"])
summary = dict(model=NAME, tolerance_mm=TOL * 1000, tyre_tolerance_mm=TYRE_TOL * 1000, objects=len(objs), triangles_before=total_b, triangles_after_lossless=total_c,
               triangles_after=total_a, worst_deviation_mm=worst[1]["deviation_mm"], worst_object=worst[0], topology_problems_found=problems, topology_problems_remaining=remaining)
print(json.dumps({k: v for k, v in summary.items() if not k.startswith("topology")}, indent=1))
print("topology problems found in", len(problems), "objects, remaining after clean-up in", len(remaining), ":", json.dumps(dict(list(remaining.items())[:6])))
for n, r in sorted(report.items(), key=lambda kv: -kv[1]["after"])[:12]:
    print(f"  {n:28s} {r['before']:8d} -> {r['cleaned']:8d} -> {r['after']:8d}   dev {r['deviation_mm']:.2f} mm")
json.dump(dict(summary=summary, objects=report, mended=mended), open(os.path.join(OUT, "optimize_report.json"), "w"), indent=1)
if not AUDIT:
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, NAME + "_game.blend"))
    bpy.ops.object.select_all(action="SELECT")
    path = os.path.join(OUT, NAME + "_game.fbx")
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"ARMATURE", "MESH"}, add_leaf_bones=False, bake_anim=False, mesh_smooth_type="FACE",
                             use_armature_deform_only=False, apply_scale_options="FBX_SCALE_UNITS", axis_forward="-Z", axis_up="Y", use_mesh_modifiers=False)
    print("wrote", path, os.path.getsize(path))
