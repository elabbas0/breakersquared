"""Asserts the contract PlayerBody.cs relies on, on the exported FBX itself.

Usage:  blender -b -P check_driver.py -- [path/to/driver.fbx]      (default: Assets/Resources/Characters/driver.fbx)

The FBX is imported into an empty scene (so this is also the round-trip test) and everything is measured in
Unity's frame: Y up, +Z forward, the character's left = -X. Exit code 1 if anything fails.
"""
import json
import math
import os
import sys

import bpy
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
FBX = os.path.abspath(argv[0]) if argv else os.path.abspath(os.path.join(HERE, "..", "..", "..", "Assets", "Resources", "Characters", "driver.fbx"))

CORE = ["hips", "spine", "chest", "neck", "head"]
SIDED = ["clavicle", "upper_arm", "forearm", "hand", "thigh", "shin", "foot", "toe"]
DIGITS = ["thumb", "index", "middle", "ring", "pinky"]
PARENT = {"spine": "hips", "chest": "spine", "neck": "chest", "head": "neck"}
for s in "LR":
    PARENT.update({f"clavicle_{s}": "chest", f"upper_arm_{s}": f"clavicle_{s}", f"forearm_{s}": f"upper_arm_{s}", f"hand_{s}": f"forearm_{s}",
                   f"thigh_{s}": "hips", f"shin_{s}": f"thigh_{s}", f"foot_{s}": f"shin_{s}", f"toe_{s}": f"foot_{s}"})
    for d in DIGITS:
        PARENT[f"finger_{d}_1_{s}"] = f"hand_{s}"
        PARENT[f"finger_{d}_2_{s}"] = f"finger_{d}_1_{s}"
        PARENT[f"finger_{d}_3_{s}"] = f"finger_{d}_2_{s}"
NAMES = ["hips"] + list(PARENT)

fails = []
notes = {}


def check(ok, what):
    print(("  ok   " if ok else "  FAIL ") + what)
    if not ok:
        fails.append(what)


def unity(v):
    """Blender world (Z up, -Y forward) -> Unity (Y up, +Z forward, X mirrored by the importer)."""
    return Vector((-v.x, v.z, -v.y))


def angle(a, b):
    return math.degrees(a.angle(b))


bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=FBX)
arms = [o for o in bpy.context.scene.objects if o.type == "ARMATURE"]
meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
print(f"checking {FBX}")
check(len(arms) == 1 and len(meshes) >= 1, f"one armature and a mesh ({len(arms)}, {len(meshes)})")
arm = arms[0]
bpy.context.view_layer.update()
# Blender's importer parents the mesh to the rig whatever the file says, so read the node tree from the file:
# with two top-level nodes Unity puts its own identity root above them (a single one would become the root,
# carrying the exporter's axis rotation, which PlayerBody overwrites).
from io_scene_fbx import parse_fbx  # noqa: E402
root, _ = parse_fbx.parse(FBX)
models, top = {}, []
for el in root.elems:
    if el.id == b"Objects":
        for o in el.elems:
            if o.id == b"Model":
                models[o.props[0]] = (o.props[1].split(b"\x00")[0].decode(), o.props[2].decode())
    if el.id == b"Connections":
        top = [c.props[1] for c in el.elems if c.props[0] == b"OO" and c.props[2] == 0]
top_names = sorted(models[i][0] for i in top if i in models)
check(len(top_names) == 2, f"rig and mesh are two top-level nodes in the file: {top_names}")
for o in arms + meshes:
    sc = o.matrix_world.to_scale()
    check(all(abs(c - 1) < 1e-4 for c in sc), f"{o.name}: world scale 1 after import ({sc.x:.4f}, {sc.y:.4f}, {sc.z:.4f})")

bones = arm.data.bones
missing = [n for n in NAMES if n not in bones]
check(not missing, f"all {len(NAMES)} bones present" + (f": missing {missing}" if missing else ""))
extra = [b.name for b in bones if b.name not in NAMES]
check(not extra, "no bones beyond the contract" + (f": {extra}" if extra else ""))
check(not any(o.name in NAMES for o in arms + meshes), "no object shares a bone's name")
if missing:
    sys.exit(1)
wrong = [n for n, p in PARENT.items() if bones[n].parent is None or bones[n].parent.name != p]
check(not wrong and bones["hips"].parent is None, "hierarchy" + (f": wrong parent on {wrong}" if wrong else ""))

J = {n: unity(arm.matrix_world @ bones[n].head_local) for n in NAMES}
LEFT, RIGHT, UP, DOWN, FWD = Vector((-1, 0, 0)), Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, -1, 0)), Vector((0, 0, 1))

# T pose
for s, along in (("L", LEFT), ("R", RIGHT)):
    for a, b_ in (("clavicle", "upper_arm"), ("upper_arm", "forearm"), ("forearm", "hand")):
        d = angle(J[f"{b_}_{s}"] - J[f"{a}_{s}"], along)
        check(d < 1.0, f"{a}_{s} runs along {'-' if s == 'L' else '+'}X ({d:.2f} deg off)")
    for dg in DIGITS[1:]:
        d = angle(J[f"finger_{dg}_3_{s}"] - J[f"finger_{dg}_1_{s}"], along)
        check(d < 6.0, f"finger_{dg}_{s} straight along X ({d:.2f} deg off)")
        check(abs((J[f"finger_{dg}_3_{s}"] - J[f"finger_{dg}_1_{s}"]).y) < 1e-4, f"finger_{dg}_{s} level, so it curls about the line across the hand")
    th = (J[f"finger_thumb_3_{s}"] - J[f"finger_thumb_1_{s}"]).normalized()
    check(th.z > 0.3 and th.dot(along) > 0.3, f"thumb_{s} points forward and outward ({th.x:.2f}, {th.y:.2f}, {th.z:.2f})")
    for a, b_ in (("thigh", "shin"), ("shin", "foot")):
        d = angle(J[f"{b_}_{s}"] - J[f"{a}_{s}"], DOWN)
        check(d < 1.0, f"{a}_{s} straight down ({d:.2f} deg off)")
    ft = J[f"toe_{s}"] - J[f"foot_{s}"]
    check(ft.z > 0.08 and abs(ft.x) < 1e-3, f"foot_{s} points +Z")
    check((J[f"hand_{s}"].x < 0) == (s == "L") and (J[f"foot_{s}"].x < 0) == (s == "L"), f"_{s} is on the character's own {'left (-X)' if s == 'L' else 'right (+X)'}")
check(J["hips"].y < J["spine"].y < J["chest"].y < J["neck"].y < J["head"].y, "hips, spine, chest, neck, head rise in order")
check(0.95 <= J["hips"].y <= 1.0, f"hips at the pelvis centre ({J['hips'].y:.3f} m)")
check(abs(J["foot_L"].x + J["foot_R"].x) < 1e-4 and abs(J["foot_L"].z) < 0.02, "origin between the feet")
check(0.06 < J["foot_L"].y < 0.13, f"foot bone at the ankle ({J['foot_L'].y:.3f} m)")
for n in NAMES:
    if n.endswith("_L"):
        r = J[n[:-1] + "R"]
        check((Vector((-r.x, r.y, r.z)) - J[n]).length < 1e-4, f"{n} mirrors its right twin") if (Vector((-r.x, r.y, r.z)) - J[n]).length >= 1e-4 else None

# mesh
tris = 0
lo, hi = Vector((9, 9, 9)), Vector((-9, -9, -9))
mats = []
bad_count = bad_sum = bad_head = unweighted = 0
nail_n = Vector((0, 0, 0))
eye = Vector((0, 0, 0))
eye_n = 0
head_low = 9.0
high_not_head = 0
for ob in meshes:
    me = ob.data
    tris += sum(len(p.vertices) - 2 for p in me.polygons)
    mats += [m.name for m in me.materials if m and m.name not in mats]
    gname = {g.index: g.name for g in ob.vertex_groups}
    check(all(n in NAMES for n in gname.values()), f"{ob.name}: every vertex group is a bone")
    check(any(m.type == "ARMATURE" and m.object == arm for m in ob.modifiers), f"{ob.name}: skinned to the rig after the round trip")
    hw = {}
    for v in me.vertices:
        p = unity(ob.matrix_world @ v.co)
        for i in range(3):
            lo[i] = min(lo[i], p[i])
            hi[i] = max(hi[i], p[i])
        g = [(gname[e.group], e.weight) for e in v.groups if e.weight > 1e-5]
        if not g:
            unweighted += 1
            continue
        if len(g) > 4:
            bad_count += 1
        if abs(sum(w for _, w in g) - 1) > 1e-3:
            bad_sum += 1
        d = dict(g)
        h = d.get("head", 0.0)
        hw[v.index] = h
        if h > 0:
            head_low = min(head_low, p.y)
            if h < 0.999 or len(g) != 1:
                bad_head += 1
        elif p.y > J["head"].y + 0.02:
            high_not_head += 1
    nm = ob.matrix_world.to_3x3()
    for poly in me.polygons:
        mname = me.materials[poly.material_index].name
        if mname.startswith("nail"):
            grp = [gname[e.group] for e in me.vertices[poly.vertices[0]].groups if e.weight > 0.5]
            if grp and "thumb" not in grp[0]:
                nail_n += unity(nm @ poly.normal) * poly.area
        if mname.startswith("dark") and hw.get(poly.vertices[0], 0) > 0.5:
            eye += unity(ob.matrix_world @ poly.center)
            eye_n += 1
check(tris <= 25000, f"triangles {tris} <= 25000")
check(abs(lo.y) < 0.002, f"soles on the ground (lowest point {lo.y * 1000:.1f} mm)")
check(abs(hi.y - 1.80) <= 0.01, f"height {hi.y:.4f} m = 1.80 +- 0.01")
check(abs(lo.x + hi.x) < 0.002, f"symmetric about X (span {hi.x - lo.x:.3f} m)")
check(unweighted == 0, f"every vertex weighted ({unweighted} are not)")
check(bad_count == 0, f"at most 4 influences per vertex ({bad_count} over)")
check(bad_sum == 0, f"weights normalised ({bad_sum} are not)")
check(bad_head == 0, f"anything on the head bone is on it alone ({bad_head} shared)")
check(high_not_head == 0, f"everything above the head joint is on the head bone ({high_not_head} are not)")
check(head_low > J["neck"].y, f"head bone's skin starts above the neck joint ({head_low:.3f} m)")
nail_n.normalize()
check(nail_n.y > 0.9, f"backs of the hands face up: fingernail normals ({nail_n.x:.2f}, {nail_n.y:.2f}, {nail_n.z:.2f})")
if eye_n:
    eye /= eye_n
    check(eye.z > J["head"].z + 0.05, f"face looks +Z (eyes at height {eye.y:.3f}, {eye.z - J['head'].z:.3f} m ahead of the head joint)")
print("materials:", ", ".join(mats))


def L(a, b_):
    return round((J[a] - J[b_]).length, 4)


facts = dict(file=FBX, triangles=tris, height=round(hi.y, 4), arm_span=round(hi.x - lo.x, 4), hips_height=round(J["hips"].y, 4),
             hip_joint_height=round(J["thigh_L"].y, 4), hip_joint_spacing=round(J["thigh_R"].x - J["thigh_L"].x, 4),
             thigh_length=L("thigh_L", "shin_L"), shin_length=L("shin_L", "foot_L"), ankle_height=round(J["foot_L"].y, 4),
             shoulder_height=round(J["upper_arm_L"].y, 4), shoulder_joint_width=round(J["upper_arm_R"].x - J["upper_arm_L"].x, 4),
             upper_arm_length=L("upper_arm_L", "forearm_L"), forearm_length=L("forearm_L", "hand_L"),
             hand_length=round(-J["finger_middle_3_L"].x + J["hand_L"].x + 0.024, 4), head_joint_height=round(J["head"].y, 4),
             eye_height=round(eye.y, 4) if eye_n else None, materials=mats)
print("FACTS", json.dumps(facts))
print(f"\n{'FAILED: ' + str(len(fails)) if fails else 'ALL CHECKS PASSED'}")
sys.exit(1 if fails else 0)
