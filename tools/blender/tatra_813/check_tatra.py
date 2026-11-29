"""Functional checks for the Tatra 813 rig. Usage: python check_tatra.py <tatra_813.blend>

1. Skinning: weights sum to 1, at most 4 influences.
2. Soft tyres: on flat ground at the laden wheel load every tyre settles at the 590 mm static radius, no tread
   vertex goes under the ground, and the patch is as long as the chord predicts.
3. Wheel clearance: the four steered wheels are swept through lock x swing travel and tested against everything
   that does not move with them. Writes wheel_clearance.json.
4. Attachment: every part is connected to the backbone through a chain of touching parts (6 mm tolerance).
"""
import json
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy
import bmesh
from mathutils import Vector
from mathutils.bvhtree import BVHTree

import tatra_pose

BLEND = sys.argv[1]
OUT = os.path.dirname(os.path.abspath(BLEND))
fails = []
flat = lambda x, y: 0.0


def world_bvh(objs):
    dg = bpy.context.evaluated_depsgraph_get()
    bm = bmesh.new()
    for ob in objs:
        ev = ob.evaluated_get(dg)
        me = ev.to_mesh()
        me.transform(ob.matrix_world)
        bm.from_mesh(me)
        ev.to_mesh_clear()
    bmesh.ops.triangulate(bm, faces=bm.faces)
    tree = BVHTree.FromBMesh(bm)
    bm.free()
    return tree


def world_verts(ob):
    dg = bpy.context.evaluated_depsgraph_get()
    ev = ob.evaluated_get(dg)
    me = ev.to_mesh()
    pts = [ob.matrix_world @ v.co for v in me.vertices]
    ev.to_mesh_clear()
    return pts


# 1 ------------------------------------------------------------------------------------------------ skinning
p = tatra_pose.load(BLEND)
skinned = [o for o in bpy.context.scene.objects if o.type == "MESH" and any(m.type == "ARMATURE" for m in o.modifiers)]
rigid = [o for o in bpy.context.scene.objects if o.type == "MESH" and o.parent_type == "BONE"]
worst_sum = max(abs(sum(g.weight for g in v.groups if g.weight > 1e-4) - 1.0) for ob in skinned for v in ob.data.vertices)
worst_n = max(len([g for g in v.groups if g.weight > 1e-4]) for ob in skinned for v in ob.data.vertices)
print(f"[1] skinning: {len(skinned)} deforming meshes, {len(rigid)} rigid parts, {len(p.arm.data.bones)} bones; max |sum(w)-1| = {worst_sum:.4f}, max influences = {worst_n}")
if worst_sum > 1e-3: fails.append("skin weights not normalised")
if worst_n > 4: fails.append("more than 4 bone influences")

# 2 ------------------------------------------------------------------------------------------------ soft tyres
for pr in (1.0, 0.5, 0.3):
    p = tatra_pose.load(BLEND)
    press = {w: pr for w in p.wheels}
    p.settle(flat, press)
    rep = p.deform_tires(flat, press)
    p.apply()
    line = []
    for wn in ("1L", "3R"):
        pts = world_verts(bpy.data.objects["tire_" + wn])
        hub = p.accumulated(p.wheels[wn]["bone"]) @ Vector(p.wheels[wn]["centre"])
        zmin = min(v.z for v in pts)
        patch = [v for v in pts if v.z < 0.012 and abs(v.y - hub.y) < 0.15]
        length = max(v.x for v in patch) - min(v.x for v in patch) if patch else 0.0
        d = rep[wn]["max_deflection"]
        chord = 2 * math.sqrt(max(0.0, 0.63 ** 2 - (0.63 - d) ** 2))
        camber = math.degrees(math.asin(p.state[wn] / p.bones["halfaxle_" + wn]["limits"]["arm_m"]))
        line.append(f"{wn}: hub {hub.z * 1000:.0f} mm, deflection {d * 1000:.0f} mm, lowest {zmin * 1000:+.1f} mm, patch {length:.3f} m (chord {chord:.3f}), swing {camber:+.2f} deg")
        if zmin < -0.008: fails.append(f"{wn} tread below ground by {zmin:.3f} at pressure {pr}")
        # a soft tyre on a swung half-axle leans, and the leaning patch is shorter
        if abs(length - chord) > (0.10 if pr >= 0.5 else 0.13): fails.append(f"{wn} patch {length:.3f} vs chord {chord:.3f} at pressure {pr}")
        if pr == 1.0 and abs(hub.z - 0.590) > 0.006: fails.append(f"{wn} laden static radius {hub.z:.3f} != 0.590")
    print(f"[2] pressure x{pr:.2f}: " + " | ".join(line))

# 3 ------------------------------------------------------------------------------------------------ clearance
p = tatra_pose.load(BLEND)
moving = set()
for name in p.bones:
    n, chain = name, []
    while n:
        chain.append(n); n = p.bones[n].get("parent")
    if any(c.startswith("halfaxle_1") or c.startswith("halfaxle_2") for c in chain):
        moving.add(name)
rigid = [o for o in bpy.context.scene.objects if o.type == "MESH" and o.parent_type == "BONE"]
p.apply()
static = [o for o in rigid if o.parent_bone not in moving and not o.name.startswith(("tilt_", "bed_", "tailgate"))]
near = [o for o in static if min((o.matrix_world @ Vector(c)).x for c in o.bound_box) < 1.0 and max((o.matrix_world @ Vector(c)).x for c in o.bound_box) > -2.7]
trees = [(o.name, world_bvh([o])) for o in near]
print(f"[3] wheel clearance: steered wheels against {len(near)} chassis/cab parts")
table, first = {}, []
for steer in (0, 10, 20, 25):
    limit = None
    for travel_mm in range(0, 161, 20):
        hit = False
        for sgn in (1, -1):
            p.steer(sgn * steer)
            for wn in ("1L", "1R", "2L", "2R"):
                p.swing(wn, travel_mm / 1000.0)
            p.apply()
            tw = world_bvh([bpy.data.objects["tire_" + w] for w in ("1L", "1R", "2L", "2R")])
            found = [n for n, t in trees if tw.overlap(t)]
            if found:
                hit, first = True, found
                break
        if hit:
            limit = travel_mm - 20
            break
    table[steer] = 160 if limit is None else limit
    print(f"    steer {steer:2d} deg: bump travel clear to {'>=160' if limit is None else limit} mm" + (f"  (first contact: {', '.join(first[:3])})" if limit is not None else ""))
json.dump(dict(note="bump travel (mm above the laden position) of the steered wheels that stays clear of the body, per first-axle steering angle (deg, either direction)",
               clear_travel_mm={str(k): v for k, v in table.items()}), open(os.path.join(OUT, "wheel_clearance.json"), "w"), indent=1)
if table[0] < 100: fails.append(f"straight-ahead bump travel only {table[0]} mm")
if table[25] < 60: fails.append(f"only {table[25]} mm of bump travel at full lock")

# 4 ------------------------------------------------------------------------------------------------ attachment
p = tatra_pose.load(BLEND)
p.apply()
GAP = 0.006
info = {}
for o in [o for o in bpy.context.scene.objects if o.type == "MESH" and not o.name.startswith("mud_")]:
    pts = world_verts(o)
    lo = Vector((min(v.x for v in pts), min(v.y for v in pts), min(v.z for v in pts)))
    hi = Vector((max(v.x for v in pts), max(v.y for v in pts), max(v.z for v in pts)))
    info[o.name] = (o, lo, hi, pts[::max(1, len(pts) // 500)])
trees = {}
tree_of = lambda n: trees.setdefault(n, world_bvh([info[n][0]]))


def touching(a, b):
    _, lo, hi, pts = info[a]
    _, lo2, hi2, pts2 = info[b]
    if any(lo[i] > hi2[i] + GAP or hi[i] < lo2[i] - GAP for i in range(3)):
        return False
    ta, tb = tree_of(a), tree_of(b)
    return bool(ta.overlap(tb)) or any(tb.find_nearest(v, GAP)[0] is not None for v in pts) or any(ta.find_nearest(v, GAP)[0] is not None for v in pts2)


reached, frontier = {"backbone"}, ["backbone"]
while frontier:
    cur = frontier.pop()
    for n in info:
        if n not in reached and touching(cur, n):
            reached.add(n); frontier.append(n)
floating = sorted(n for n in info if n not in reached)
print(f"[4] attachment: {len(info)} parts, {len(reached)} connected to the backbone, not connected: {floating if floating else 'none'}")
if floating: fails.append(f"{len(floating)} part(s) not connected: {', '.join(floating[:12])}")

print("RESULT:", "PASS" if not fails else "FAIL: " + "; ".join(fails))
sys.exit(1 if fails else 0)
