"""Mend the mesh faults mesh_audit.py finds, in a vehicle's source .blend, before optimize_export.py.

Usage: blender -b <model.blend> --python fix_faults.py -- <object> [<object> ...]

Per named mesh object:
  1. zero-area faces are dissolved and faces lying exactly on another face (same vertices) are deleted;
  2. a face turned the wrong way is turned back: one that runs along most of its edges the same way as its neighbour
     and also faces against it (a fold or a back-to-back sheet shows only one of the two, and is left alone).
Objects with shape keys are left alone (bmesh would drop the keys). Prints one line per object: what was mended.
The .blend is saved in place (the vehicles' backup is in backups/).
"""
import sys
import bmesh
import bpy

names = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv and __name__ == "__main__" else []


def mend(o):
    """Mend o's mesh; a version that would leave more faces disagreeing with their neighbours is not kept."""
    me = o.data
    if me.shape_keys:
        return "skipped (shape keys)"
    before = me.copy()
    for turn in (True, False):
        said = _mend(me, turn)
        if _disagreeing(me) <= _disagreeing(before):
            bpy.data.meshes.remove(before)
            return said + ("" if turn else " (no faces turned: turning made it worse)")
        _restore(me, before)
    bpy.data.meshes.remove(before)
    return "left as it was (mending made it worse)"


def _restore(me, src):
    bm = bmesh.new()
    bm.from_mesh(src)
    bm.to_mesh(me)
    bm.free()
    me.update()


def _agrees(f, g, e):
    # Two faces that share an edge agree when they run along it in opposite directions.
    a, b = e.verts
    fa, ga = list(f.verts), list(g.verts)
    fwd_f = (fa.index(b) - fa.index(a)) % len(fa) == 1
    fwd_g = (ga.index(b) - ga.index(a)) % len(ga) == 1
    return fwd_f != fwd_g


def _disagreeing(me):
    bm = bmesh.new()
    bm.from_mesh(me)
    n = sum(1 for e in bm.edges if len(e.link_faces) == 2 and not _agrees(e.link_faces[0], e.link_faces[1], e))
    bm.free()
    return n


def _mend(me, turn):
    bm = bmesh.new()
    bm.from_mesh(me)
    zero_before = sum(1 for f in bm.faces if f.calc_area() < 1e-10)
    bmesh.ops.dissolve_degenerate(bm, dist=1e-6, edges=bm.edges[:])
    bm.verts.index_update()
    # Faces on the very same vertices as another face: keep the first.
    seen, dup = set(), []
    for f in bm.faces:
        ids = [v.index for v in f.verts]
        k = ids.index(min(ids))
        key = tuple(ids[k:] + ids[:k])          # the same vertices in the same turn; the reverse is a back face, kept
        if key in seen:
            dup.append(f)
        else:
            seen.add(key)
    if dup:
        bmesh.ops.delete(bm, geom=dup, context="FACES_ONLY")
    still_zero = [f for f in bm.faces if f.calc_area() < 1e-10]
    if still_zero:
        bmesh.ops.delete(bm, geom=still_zero, context="FACES_ONLY")
    bm.faces.ensure_lookup_table()
    bm.faces.index_update()

    # A face turned the wrong way both runs along its edges the same way as its neighbours and faces against them.
    # A fold or a back-to-back sheet shows only one of the two, so it is left as it is.
    flip = []
    for f in (bm.faces if turn else []):
        bad = good = 0
        for e in f.edges:
            if len(e.link_faces) != 2:
                continue
            g = e.link_faces[1] if e.link_faces[0] == f else e.link_faces[0]
            if not _agrees(f, g, e) and f.normal.dot(g.normal) < -0.2:
                bad += 1
            else:
                good += 1
        if bad > good:
            flip.append(f)
    if flip:
        bmesh.ops.reverse_faces(bm, faces=flip)
    flipped = len(flip)
    bm.to_mesh(me)
    bm.free()
    me.update()
    return f"zero-area {zero_before} dissolved, duplicates {len(dup)} removed, leftover zero-area {len(still_zero)} removed, faces turned {flipped}"


for n in names:
    o = bpy.data.objects.get(n)
    if o is None or o.type != "MESH":
        print(f"FIX {n}: not found")
        continue
    print(f"FIX {n}: {mend(o)}")
if names:
    bpy.ops.wm.save_mainfile()
    print("FIX saved", bpy.data.filepath)
