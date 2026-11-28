"""Functional checks for the KamAZ rig (the truck's equivalent of the tank guide's clearance check).

Usage: python check_rig.py <kamaz_43114.blend>

1. Skinning: every deforming vertex has weights summing to 1 and at most 4 influences (Unity's default limit).
2. Soft tyres: on flat ground at the laden wheel load the tyre must settle at the drawing's 590 mm static radius,
   the tread must lie on the ground (no vertex under it) and the patch must be as long as the chord predicts.
3. Wheel clearance: front wheels are swept through steering lock x axle travel x axle roll and tested against
   everything that does not move with the axle (cab, fenders, steps, frame, springs' hangers, tanks).
   Writes wheel_clearance.json: per steer angle, the bump travel available before first contact. The game must
   clamp suspension travel/steer lock to it.
4. Attachment: every part must be connected to the frame rails through a chain of touching parts (6 mm tolerance).
"""
import json
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import bpy
import bmesh  # noqa: E402  (only importable after bpy)
from mathutils import Vector
from mathutils.bvhtree import BVHTree

import kz_pose

BLEND = sys.argv[1]
OUT = os.path.dirname(os.path.abspath(BLEND))
fails = []


def flat(x, y):
    return 0.0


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


# ----------------------------------------------------------------------------------------------- 1. skinning
p = kz_pose.load(BLEND)
arm = p.arm
skinned = [o for o in bpy.context.scene.objects if o.type == "MESH" and any(m.type == "ARMATURE" for m in o.modifiers)]
rigid = [o for o in bpy.context.scene.objects if o.type == "MESH" and o.parent_type == "BONE"]
worst_sum, worst_n = 0.0, 0
for ob in skinned:
    for v in ob.data.vertices:
        ws = [g.weight for g in v.groups if g.weight > 1e-4]
        worst_sum = max(worst_sum, abs(sum(ws) - 1.0))
        worst_n = max(worst_n, len(ws))
print(f"[1] skinning: {len(skinned)} deforming meshes, {len(rigid)} rigid parts, {len(arm.data.bones)} bones; "
      f"max |sum(w)-1| = {worst_sum:.4f}, max influences = {worst_n}")
if worst_sum > 1e-3:
    fails.append("skin weights not normalised")
if worst_n > 4:
    fails.append("more than 4 bone influences on a vertex")

# ----------------------------------------------------------------------------------------------- 2. soft tyres
for pr in (1.0, 0.5, 0.3):
    p = kz_pose.load(BLEND)
    press = {w: pr for w in p.wheels}
    p.settle(flat, press)
    rep = p.deform_tires(flat, press)
    p.apply()
    tire = bpy.data.objects["tire_FL"]
    pts = world_verts(tire)
    zmin = min(v.z for v in pts)
    hub = p.accumulated("axle_1") @ Vector(p.wheels["FL"]["centre"])
    patch = [v for v in pts if v.z < 0.012 and abs(v.y - hub.y) < 0.15]
    length = max(v.x for v in patch) - min(v.x for v in patch) if patch else 0.0
    d = rep["FL"]["max_deflection"]
    chord = 2 * math.sqrt(max(0.0, 0.63 ** 2 - (0.63 - d) ** 2))
    width = max(abs(v.y - hub.y) for v in pts) * 2
    print(f"[2] pressure x{pr:.2f}: hub height {hub.z * 1000:.0f} mm, deflection {d * 1000:.0f} mm, lowest tread vertex {zmin * 1000:+.1f} mm, "
          f"patch length {length:.3f} m (chord {chord:.3f}), section width {width:.3f} m")
    if zmin < -0.006:
        fails.append(f"tread below ground by {zmin:.3f} at pressure {pr}")
    if abs(length - chord) > 0.09:
        fails.append(f"patch length {length:.3f} vs chord {chord:.3f} at pressure {pr}")
    if pr == 1.0 and abs(hub.z - 0.590) > 0.004:
        fails.append(f"laden static radius {hub.z:.3f} != 0.590")

# ----------------------------------------------------------------------------------------------- 3. wheel clearance
p = kz_pose.load(BLEND)
rigid = [o for o in bpy.context.scene.objects if o.type == "MESH" and o.parent_type == "BONE"]
moving = set()
for name, b in p.bones.items():           # everything hanging off axle_1 moves with the wheel
    chain, n = [], name
    while n:
        chain.append(n); n = p.bones[n].get("parent")
    if "axle_1" in chain:
        moving.add(name)
static = []
for ob in rigid:
    if ob.parent_bone not in moving and not ob.name.startswith(("tilt_", "bed_", "sideboard", "tailgate", "mud_")):
        static.append(ob)
p.apply()
static += [bpy.data.objects[n] for n in ("spring_front_L", "spring_front_R", "shock_front_L", "shock_front_R")]   # deform with the axle
print(f"[3] wheel clearance: front wheels against {len(static)} chassis/cab parts")
near = [o for o in static if min((o.matrix_world @ Vector(c)).x for c in o.bound_box) < 1.0 and max((o.matrix_world @ Vector(c)).x for c in o.bound_box) > -1.0]
table = {}
first_hit = []
for steer in (0, 10, 20, 26):
    limit = None
    for travel_mm in range(0, 181, 20):
        hit = False
        for sgn in (1, -1):
            for roll in (0.0, 0.08, -0.08):
                p.steer(sgn * steer)
                z = travel_mm / 1000.0
                p.axle(1, z + roll, z - roll)
                p.finish_drivetrain()
                for w in ("FL", "FR"):
                    c = Vector(p.wheels[w]["centre"])
                    p.set(p.wheels[w]["bone"], kz_pose.rot_about(c, (0, 1, 0), 0.0))
                p.apply()
                tw = world_bvh([bpy.data.objects["tire_FL"], bpy.data.objects["tire_FR"]])
                trees = [(o.name, world_bvh([o])) for o in near]
                found = [n for n, t in trees if tw.overlap(t)]
                if found:
                    hit = True
                    first_hit = found
                    break
            if hit:
                break
        if hit:
            limit = travel_mm - 20
            break
    table[steer] = limit if limit is not None else 180
    print(f"    steer {steer:2d} deg: bump travel clear to {'>=180' if limit is None else limit} mm above the laden position" + (f"  (first contact: {', '.join(first_hit[:3])})" if limit is not None else ""))
json.dump(dict(note="front axle bump travel (mm above the laden static position) that stays clear of the body, per steering angle (deg, either direction), with +-80 mm side-to-side articulation",
               clear_travel_mm={str(k): v for k, v in table.items()}), open(os.path.join(OUT, "wheel_clearance.json"), "w"), indent=1)
if table[0] < 100:
    fails.append(f"straight-ahead bump travel only {table[0]} mm")
if table[26] < 60:
    fails.append(f"only {table[26]} mm of bump travel at full lock")

# ----------------------------------------------------------------------------------------------- 4. nothing floats
# Parts are nodes, "touching" (overlapping or within GAP) is an edge. Everything must be reachable from the frame
# rails, so a group of parts that only hold on to each other is caught too.
p = kz_pose.load(BLEND)
p.apply()
objs = [o for o in bpy.context.scene.objects if o.type == "MESH" and not o.name.startswith("mud_")]
GAP = 0.006
info = {}
for o in objs:
    pts = world_verts(o)
    lo = Vector((min(v.x for v in pts), min(v.y for v in pts), min(v.z for v in pts)))
    hi = Vector((max(v.x for v in pts), max(v.y for v in pts), max(v.z for v in pts)))
    info[o.name] = (o, lo, hi, pts[::max(1, len(pts) // 500)])
trees = {}


def tree_of(name):
    if name not in trees:
        trees[name] = world_bvh([info[name][0]])
    return trees[name]


def touching(a, b):
    _, lo, hi, pts = info[a]
    _, lo2, hi2, pts2 = info[b]
    if any(lo[i] > hi2[i] + GAP or hi[i] < lo2[i] - GAP for i in range(3)):
        return False
    ta, tb = tree_of(a), tree_of(b)
    if ta.overlap(tb):
        return True
    return any(tb.find_nearest(v, GAP)[0] is not None for v in pts) or any(ta.find_nearest(v, GAP)[0] is not None for v in pts2)


names = list(info)
reached, frontier = {"frame_rails"}, ["frame_rails"]
while frontier:
    cur = frontier.pop()
    for n in names:
        if n not in reached and touching(cur, n):
            reached.add(n); frontier.append(n)
floating = sorted(n for n in names if n not in reached)
print(f"[4] attachment: {len(names)} parts, {len(reached)} connected to the frame, not connected: {floating if floating else 'none'}")
if floating:
    fails.append(f"{len(floating)} part(s) not connected to the frame: {', '.join(floating[:10])}")

print("RESULT:", "PASS" if not fails else "FAIL: " + "; ".join(fails))
sys.exit(1 if fails else 0)
