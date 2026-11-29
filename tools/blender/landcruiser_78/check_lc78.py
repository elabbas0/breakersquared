"""Functional checks for the BANZ (Land Cruiser 78) rig. Usage: python check_lc78.py <lc78.blend>

1. Skinning: tyre weights sum to 1, at most 4 influences.
2. Wheel clearance: the front tyres are swept through steering lock x bump travel and tested against everything
   that does not move with the axle. Writes wheel_clearance.json.
3. Attachment: every part is connected to the frame through a chain of touching parts (6 mm tolerance).
"""
import json
import math
import os
import sys

import bpy
import bmesh
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

BLEND = sys.argv[1]
OUT = os.path.dirname(os.path.abspath(BLEND))
bpy.ops.wm.open_mainfile(filepath=BLEND)
RIG = json.load(open(os.path.join(OUT, "rig_hierarchy.json")))
BONES = RIG["bones"]
fails = []
objs = [o for o in bpy.context.scene.objects if o.type == "MESH" and not o.name.startswith("mud_")]


def verts(ob):
    return [ob.matrix_world @ v.co for v in ob.data.vertices]


def bvh(obs, M=None):
    bm = bmesh.new()
    for ob in obs:
        me = ob.data.copy()
        me.transform(ob.matrix_world if M is None else M @ ob.matrix_world)
        bm.from_mesh(me)
        bpy.data.meshes.remove(me)
    bmesh.ops.triangulate(bm, faces=bm.faces)
    t = BVHTree.FromBMesh(bm)
    bm.free()
    return t


# 1 ---------------------------------------------------------------------------------------------------- skinning
skinned = [o for o in objs if any(m.type == "ARMATURE" for m in o.modifiers)]
worst_sum = max(abs(sum(g.weight for g in v.groups if g.weight > 1e-4) - 1.0) for ob in skinned for v in ob.data.vertices)
worst_n = max(len([g for g in v.groups if g.weight > 1e-4]) for ob in skinned for v in ob.data.vertices)
print(f"[1] skinning: {len(skinned)} deforming meshes, {len(objs) - len(skinned)} rigid parts, {len(BONES)} bones; max |sum(w)-1| = {worst_sum:.4f}, max influences = {worst_n}")
if worst_sum > 1e-3: fails.append("skin weights not normalised")
if worst_n > 4: fails.append("more than 4 bone influences")

# 2 ---------------------------------------------------------------------------------------------------- clearance
def chain(o):
    n, c = o.parent_bone if o.parent_type == "BONE" else "", []
    while n:
        c.append(n); n = BONES[n].get("parent")
    return c


static = [o for o in objs if o not in skinned and "axle_1" not in chain(o)]
trees = [(o.name, bvh([o])) for o in static if max(v.x for v in verts(o)) > -0.9 and min(v.x for v in verts(o)) < 0.9]
table, first = {}, []
for steer in (0, 10, 20, 32):
    limit = None
    for travel in range(0, 121, 20):
        hit = False
        for sgn in (1, -1):
            for sn in "LR":
                k = BONES["knuckle_" + sn]
                h, ax = Vector(k["head"]), Vector(k["axis"])
                M = Matrix.Translation((0, 0, travel / 1000.0)) @ Matrix.Translation(h) @ Matrix.Rotation(math.radians(sgn * steer), 4, ax) @ Matrix.Translation(-h)
                tw = bvh([bpy.data.objects["tire_F" + sn]], M)
                found = [n for n, t in trees if tw.overlap(t)]
                if found:
                    hit, first = True, found
            if hit: break
        if hit:
            limit = travel - 20
            break
    table[steer] = 120 if limit is None else limit
    print(f"[2] steer {steer:2d} deg: bump travel clear to {'>=120' if limit is None else limit} mm" + (f"  (first contact: {', '.join(first[:3])})" if limit is not None else ""))
json.dump(dict(note="bump travel (mm above the laden position) of the front wheels that stays clear of the body, per steering angle (deg, either direction)",
               clear_travel_mm={str(k): v for k, v in table.items()}), open(os.path.join(OUT, "wheel_clearance.json"), "w"), indent=1)
if table[0] < 80: fails.append(f"straight-ahead bump travel only {table[0]} mm")
if table[32] < 40: fails.append(f"only {table[32]} mm of bump travel at full lock")

# 3 ---------------------------------------------------------------------------------------------------- attachment
GAP = 0.006
info = {}
for o in objs:
    pts = verts(o)
    info[o.name] = (o, Vector((min(v.x for v in pts), min(v.y for v in pts), min(v.z for v in pts))), Vector((max(v.x for v in pts), max(v.y for v in pts), max(v.z for v in pts))), pts[::max(1, len(pts) // 500)])
cache = {}
tree_of = lambda n: cache.setdefault(n, bvh([info[n][0]]))


def touching(a, b):
    _, lo, hi, pts = info[a]
    _, lo2, hi2, pts2 = info[b]
    if any(lo[i] > hi2[i] + GAP or hi[i] < lo2[i] - GAP for i in range(3)):
        return False
    ta, tb = tree_of(a), tree_of(b)
    return bool(ta.overlap(tb)) or any(tb.find_nearest(v, GAP)[0] is not None for v in pts) or any(ta.find_nearest(v, GAP)[0] is not None for v in pts2)


reached, frontier = {"frame_rails"}, ["frame_rails"]
while frontier:
    cur = frontier.pop()
    for n in info:
        if n not in reached and touching(cur, n):
            reached.add(n); frontier.append(n)
floating = sorted(n for n in info if n not in reached)
print(f"[3] attachment: {len(info)} parts, {len(reached)} connected to the frame, not connected: {floating if floating else 'none'}")
if floating: fails.append(f"{len(floating)} part(s) not connected: {', '.join(floating[:14])}")
print("RESULT:", "PASS" if not fails else "FAIL: " + "; ".join(fails))
sys.exit(1 if fails else 0)
