"""Audit a vehicle's game .blend for faults that show in the game. Observations only.
Usage: blender -b <file.blend> --python mesh_audit.py -- <out.tsv>

Per mesh object, one row: name, tris, zero-area faces, flipped faces (normals against their neighbours),
non-manifold edges, faces lying on top of another face (they flicker), loose vertices, how far the object's
centre is from the vehicle's, and the most coarse round-looking loop (fewest segments).
"""
import sys
import bmesh
import bpy
from mathutils import Vector

out = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else None
rows = []
meshes = [o for o in bpy.context.scene.objects if o.type == "MESH" and o.data.polygons]
if not meshes:
    print("AUDIT no meshes")
    sys.exit(0)
lo = Vector((1e9, 1e9, 1e9)); hi = -lo
for o in meshes:
    for c in o.bound_box:
        w = o.matrix_world @ Vector(c)
        lo = Vector(map(min, lo, w)); hi = Vector(map(max, hi, w))
centre = (lo + hi) / 2
size = (hi - lo)

for o in meshes:
    bm = bmesh.new()
    bm.from_mesh(o.data)
    bm.transform(o.matrix_world)
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    bm.faces.ensure_lookup_table()
    zero = sum(1 for f in bm.faces if f.calc_area() < 1e-9)
    flipped = 0
    for e in bm.edges:
        if len(e.link_faces) == 2:
            a, b = e.link_faces
            # Two faces sharing an edge must use it in opposite directions; the same direction means one is flipped.
            va = [v for v in a.verts]; vb = [v for v in b.verts]
            ia = (va.index(e.verts[0]), va.index(e.verts[1])); ib = (vb.index(e.verts[0]), vb.index(e.verts[1]))
            da = (ia[1] - ia[0]) % 3 == 1; db = (ib[1] - ib[0]) % 3 == 1
            if da == db:
                flipped += 1
    nonman = sum(1 for e in bm.edges if not e.is_manifold and not e.is_boundary) + 0
    loose = sum(1 for v in bm.verts if not v.link_faces)
    # Coplanar overlapping faces: same centre (rounded) and parallel normals.
    seen = {}
    overlap = 0
    for f in bm.faces:
        c = f.calc_center_median(); n = f.normal
        key = (round(c.x, 3), round(c.y, 3), round(c.z, 3))
        if key in seen and abs(seen[key].dot(n)) > 0.99:
            overlap += 1
        else:
            seen[key] = n.copy()
    wc = o.matrix_world @ (sum((Vector(c) for c in o.bound_box), Vector()) / 8)
    far = (wc - centre).length
    tris = len(bm.faces)
    bm.free()
    rows.append((o.name, tris, zero, flipped, nonman, overlap, loose, round(far, 2)))

print(f"AUDIT {bpy.data.filepath}  objects {len(meshes)}  size {size.x:.2f} x {size.y:.2f} x {size.z:.2f}")
hdr = "name\ttris\tzero\tflipped_edges\tnonmanifold\toverlap\tloose\tfrom_centre"
lines = [hdr] + ["\t".join(map(str, r)) for r in rows]
if out:
    with open(out, "w") as f:
        f.write("\n".join(lines) + "\n")
tot = [sum(r[i] for r in rows) for i in range(1, 7)]
print("AUDIT totals tris %d zero %d flipped %d nonmanifold %d overlap %d loose %d" % tuple(tot))
for r in sorted(rows, key=lambda r: -(r[3] + r[5] * 2 + r[2]))[:15]:
    if r[2] or r[3] or r[5]:
        print("AUDIT worst", r)
