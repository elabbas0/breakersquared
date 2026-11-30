"""Check renders of the driver: turnaround, first person, and posed tests that bend the joints the game bends.

Usage:  blender -b -P render_driver.py -- [out_dir] [shot ...] [--spp=N] [--size=N]
        shots: front side back q34 stand standback fp sit sitfp wheel wheelfp wheelhand walk walk34 fist fistpalm hand backface
        (none given = all)

Reads out_dir/driver.blend (default tools/blender/driver/out), writes out_dir/renders/<shot>.png. Cycles, CPU.
Poses are made the way PlayerBody.cs makes them: bones turned about world axes from the T pose, two-bone reach
for arms and legs, fingers curled about the line across the hand.
"""
import math
import os
import sys

import bpy
from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
opts = {a.split("=")[0]: a.split("=")[1] for a in argv if a.startswith("--") and "=" in a}
args = [a for a in argv if not a.startswith("--")]
OUT = os.path.join(HERE, "out")
if args and (os.path.isdir(args[0]) or os.sep in args[0] or "/" in args[0]):
    OUT = os.path.abspath(args.pop(0))
SPP = int(opts.get("--spp", 40))
SIZE = int(opts.get("--size", 900))

bpy.ops.wm.open_mainfile(filepath=os.path.join(OUT, "driver.blend"))
sc = bpy.context.scene
arm = bpy.data.objects["driver_rig"]
body = bpy.data.objects["driver_body"]
X, Y, Z = Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1))
DIGITS = ("thumb", "index", "middle", "ring", "pinky")


# ------------------------------------------------------------------ posing
def upd():
    bpy.context.view_layer.update()


def reset():
    for pb in arm.pose.bones:
        pb.matrix_basis = Matrix.Identity(4)
    upd()


def at(name):
    return (arm.matrix_world @ arm.pose.bones[name].matrix).translation.copy()


def apply(name, R):
    """Turn a bone by the world rotation R (3x3) about its own joint."""
    pb = arm.pose.bones[name]
    M = arm.matrix_world @ pb.matrix
    h = M.translation.copy()
    pb.matrix = arm.matrix_world.inverted() @ (Matrix.Translation(h) @ R.to_4x4() @ Matrix.Translation(-h) @ M)
    upd()


def rot(name, axis, deg):
    apply(name, Matrix.Rotation(math.radians(deg), 3, Vector(axis).normalized()))


def aim(name, child, direction):
    d0 = (at(child) - at(name)).normalized()
    apply(name, d0.rotation_difference(Vector(direction).normalized()).to_matrix())


def reach(upper, lower, end, target, hint):
    root = at(upper)
    la, lb = (at(lower) - root).length, (at(end) - at(lower)).length
    to = Vector(target) - root
    dist = max(abs(la - lb) + 0.01, min(la + lb - 0.005, to.length))
    d = to.normalized()
    cos = max(-1.0, min(1.0, (la * la + dist * dist - lb * lb) / (2 * la * dist)))
    sin = math.sqrt(1 - cos * cos)
    side = Vector(hint) - d * Vector(hint).dot(d)
    side.normalize()
    mid = root + d * (la * cos) + side * (la * sin)
    aim(upper, lower, mid - root)
    aim(lower, end, root + d * dist - at(lower))


def orient(name, along, back, sign):
    """Hand: fingers along `along`, back of the hand toward `back`. sign = +1 left hand, -1 right."""
    pb = arm.pose.bones[name]
    along = Vector(along).normalized()
    back = (Vector(back) - along * Vector(back).dot(along)).normalized()
    tgt = Matrix((along, back.cross(along), back)).transposed()
    a0 = X * sign
    rest = Matrix((a0, Z.cross(a0), Z)).transposed()
    R = tgt @ rest.transposed()
    M0 = arm.matrix_world @ pb.bone.matrix_local
    h = at(name)
    pb.matrix = arm.matrix_world.inverted() @ (Matrix.Translation(h) @ (R @ M0.to_3x3()).to_4x4())
    upd()


def hand_axes(side):
    """Current (along, back) of a hand in the world."""
    sign = 1 if side == "L" else -1
    pb = arm.pose.bones["hand_" + side]
    R = (arm.matrix_world @ pb.matrix).to_3x3() @ (arm.matrix_world @ pb.bone.matrix_local).to_3x3().inverted()
    return (R @ (X * sign)).normalized(), (R @ Z).normalized()


def curl(side, angles, digits=DIGITS[1:], thumb=None):
    along, back = hand_axes(side)
    axis = back.cross(along)
    for d in digits:
        for k, a in enumerate(angles):
            rot(f"finger_{d}_{k + 1}_{side}", axis, a)
    if thumb:
        # the thumb closes about an axis that leans between the back of the hand and the line of the fingers
        # (PlayerBody's 0.6 / 0.4 axis, carried into this frame; mirror image on the right hand)
        ta = (axis * 0.4 + back * (0.6 if side == "L" else -0.6)).normalized()
        for k, a in enumerate(thumb):
            rot(f"finger_thumb_{k + 1}_{side}", ta, a)


def arms_down(deg=74, fwd=6, elbow=12):
    for s, sg in (("L", 1), ("R", -1)):
        rot("upper_arm_" + s, Y, deg * sg)
        rot("upper_arm_" + s, X, fwd)
        # turn the arm in so the palm faces the thigh
        a = (at("forearm_" + s) - at("upper_arm_" + s)).normalized()
        rot("upper_arm_" + s, a, 12 * sg)
        rot("forearm_" + s, X, -elbow)
        curl(s, (18, 28, 18), thumb=(8, 8, 8))


def sit(spread=7, hip=82, knee=80):
    for s, sg in (("L", 1), ("R", -1)):
        rot("thigh_" + s, X, -hip)
        rot("thigh_" + s, Z, spread * sg)
        k = at("shin_" + s)
        aim("shin_" + s, "foot_" + s, Vector((0.02 * sg, -math.sin(math.radians(hip - knee)) - 0.12, -1)))
        aim("foot_" + s, "toe_" + s, Vector((0.1 * sg, -1, -0.12)))


WHEEL_C, WHEEL_R, RIM_R = Vector((0, -0.385, 1.150)), 0.235, 0.0135
WHEEL_N = Vector((0, 0.5, 0.866)).normalized()


def add_wheel():
    m = bpy.data.materials.new("wheel")
    m.diffuse_color = (0.02, 0.02, 0.02, 1)
    m.use_nodes = True
    bs = next(nd for nd in m.node_tree.nodes if nd.type == "BSDF_PRINCIPLED")
    bs.inputs["Base Color"].default_value = (0.02, 0.02, 0.02, 1)
    bs.inputs["Roughness"].default_value = 0.45
    bpy.ops.mesh.primitive_torus_add(major_radius=WHEEL_R, minor_radius=RIM_R, major_segments=64, minor_segments=14)
    t = bpy.context.object
    t.matrix_world = Matrix.Translation(WHEEL_C) @ Z.rotation_difference(WHEEL_N).to_matrix().to_4x4()
    t.data.materials.append(m)
    bpy.ops.object.shade_smooth()
    return t


def grip_wheel(clock=(-58, 58)):
    e1 = X
    e2 = WHEEL_N.cross(e1)                # toward six o'clock
    for (s, sg), ang in zip((("L", 1), ("R", -1)), (clock[1], clock[0])):
        a = math.radians(ang)
        P = WHEEL_C + WHEEL_R * (math.sin(a) * e1 * 1.0 - math.cos(a) * e2)
        radial = (P - WHEEL_C).normalized()
        tangent = WHEEL_N.cross(radial)
        back = (radial * 0.55 + WHEEL_N * 0.85).normalized()
        along = tangent.cross(back)
        if along.y > 0:
            along = -along
        along.normalize()
        wrist = P + back * (RIM_R + 0.0125) - along * 0.094
        reach("upper_arm_" + s, "forearm_" + s, "hand_" + s, wrist, Vector((0.9 * sg, 0.25, -1.0)))
        orient("hand_" + s, along, back, sg)
        curl(s, (62, 80, 52), thumb=(26, 22, 30))


def fist(side="L"):
    curl(side, (84, 98, 62), thumb=(34, 30, 48))


def walk():
    # left leg forward at heel strike, right leg behind pushing off
    rot("hips", Z, -6)
    rot("spine", Z, 4)
    rot("chest", Z, 6)
    rot("thigh_L", X, -27)
    rot("shin_L", X, 8)
    rot("foot_L", X, -12)
    rot("thigh_R", X, 16)
    rot("shin_R", X, 24)
    rot("foot_R", X, -14)
    rot("toe_R", X, -32)
    for s, sg, sw in (("L", 1, 1), ("R", -1, -1)):
        rot("upper_arm_" + s, Y, 76 * sg)
        a = (at("forearm_" + s) - at("upper_arm_" + s)).normalized()
        rot("upper_arm_" + s, a, 12 * sg)
        rot("upper_arm_" + s, X, 22 * sw)          # left arm back while the left leg is forward
        rot("forearm_" + s, X, -14 - (0 if sw > 0 else 22))
        curl(s, (22, 32, 20), thumb=(8, 8, 8))


def hide_head():
    arm.pose.bones["head"].scale = (0.0001, 0.0001, 0.0001)
    upd()


# ------------------------------------------------------------------ scene
def setup():
    sc.render.engine = "CYCLES"
    sc.cycles.device = "CPU"
    sc.cycles.samples = SPP
    sc.cycles.use_denoising = True
    sc.render.film_transparent = False
    sc.view_settings.view_transform = "Standard"
    sc.view_settings.look = "None"
    w = bpy.data.worlds.new("sky")
    w.use_nodes = True
    bg = next(nd for nd in w.node_tree.nodes if nd.type == "BACKGROUND")
    bg.inputs[0].default_value = (0.62, 0.66, 0.72, 1)
    bg.inputs[1].default_value = 0.85
    sc.world = w
    sun = bpy.data.lights.new("sun", "SUN")
    sun.energy = 3.2
    sun.angle = math.radians(6)
    so = bpy.data.objects.new("sun", sun)
    sc.collection.objects.link(so)
    so.rotation_euler = (math.radians(52), 0, math.radians(-38))
    bpy.ops.mesh.primitive_plane_add(size=30)
    g = bpy.context.object
    g.name = "ground"
    gm = bpy.data.materials.new("ground")
    gm.use_nodes = True
    bs = next(nd for nd in gm.node_tree.nodes if nd.type == "BSDF_PRINCIPLED")
    bs.inputs["Base Color"].default_value = (0.20, 0.20, 0.19, 1)
    bs.inputs["Roughness"].default_value = 0.9
    g.data.materials.append(gm)
    return g, so


GROUND, SUN = setup()
CAM = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
sc.collection.objects.link(CAM)
sc.camera = CAM


def camera(pos, target, lens=50.0, w=None, h=None, sun=None):
    d = Vector(target) - Vector(pos)
    CAM.matrix_world = Matrix.Translation(pos) @ d.to_track_quat("-Z", "Y").to_matrix().to_4x4()
    CAM.data.lens = lens
    CAM.data.clip_start = 0.02
    sc.render.resolution_x = w or int(SIZE * 0.75)
    sc.render.resolution_y = h or SIZE
    SUN.rotation_euler = (math.radians(sun[0]), 0, math.radians(sun[1])) if sun else (math.radians(52), 0, math.radians(-38))


def render(name):
    os.makedirs(os.path.join(OUT, "renders"), exist_ok=True)
    sc.render.filepath = os.path.join(OUT, "renders", name + ".png")
    bpy.ops.render.render(write_still=True)
    print("RENDERED", sc.render.filepath)


# ------------------------------------------------------------------ shots
def shot_front():
    camera((0, -4.6, 1.0), (0, 0, 0.92), 78, w=SIZE, h=SIZE)


def shot_side():
    camera((4.6, 0, 1.0), (0, 0, 0.92), 82, sun=(52, 50))


def shot_back():
    camera((0, 4.6, 1.0), (0, 0, 0.92), 78, w=SIZE, h=SIZE, sun=(52, 150))


def shot_q34():
    camera((2.4, -3.6, 1.5), (0, 0, 0.95), 72, w=SIZE, h=SIZE)


def shot_stand():
    arms_down()
    camera((1.5, -3.0, 1.45), (0, 0, 0.93), 55)


def shot_standback():
    arms_down()
    camera((-1.6, 2.9, 1.5), (0, 0, 0.93), 55, sun=(52, 150))


def shot_fp():
    arms_down(deg=70, fwd=16, elbow=30)
    hide_head()
    camera((0, -0.18, 1.67), (0, -0.42, 0.55), 18, w=SIZE, h=SIZE)


def shot_sit():
    sit()
    arms_down(deg=66, fwd=22, elbow=62)
    camera((3.2, -1.4, 1.25), (0, -0.2, 0.85), 70)


def shot_sitfp():
    sit()
    arms_down(deg=66, fwd=22, elbow=62)
    hide_head()
    camera((0, -0.18, 1.67), (0, -0.62, 0.55), 15, w=SIZE, h=SIZE)


def shot_wheel():
    sit()
    add_wheel()
    grip_wheel()
    camera((1.9, -2.0, 1.75), (0, -0.25, 1.05), 50)


def shot_wheelfp():
    sit()
    add_wheel()
    grip_wheel()
    hide_head()
    camera((0, -0.18, 1.67), (0, -0.75, 0.80), 15, w=SIZE, h=SIZE)


def shot_wheelhand():
    sit()
    add_wheel()
    grip_wheel()
    p = at("hand_L")
    camera(p + Vector((0.28, 0.20, 0.30)), p + Vector((0, -0.05, 0)), 50, w=SIZE, h=SIZE)


def shot_wheelside():
    sit()
    add_wheel()
    grip_wheel()
    camera((2.6, -0.3, 1.35), (0, -0.25, 1.15), 70)


def shot_walk():
    walk()
    camera((4.4, -0.2, 1.0), (0, 0, 0.92), 80, sun=(52, 50))


def shot_walk34():
    walk()
    camera((-2.2, -3.4, 1.4), (0, 0, 0.93), 80)


def shot_fist():
    fist("L")
    p = at("hand_L") + Vector((0.07, 0, 0))
    camera(p + Vector((0.20, -0.30, 0.26)), p, 60, w=SIZE, h=SIZE)


def shot_fistpalm():
    fist("L")
    p = at("hand_L") + Vector((0.06, 0, 0))
    camera(p + Vector((0.16, -0.26, -0.30)), p, 60, w=SIZE, h=SIZE, sun=(140, -30))


def shot_hand():
    p = at("hand_L") + Vector((0.09, 0, 0))
    camera(p + Vector((0.05, -0.16, 0.42)), p, 60, w=SIZE, h=SIZE)


def shot_handpalm():
    p = at("hand_L") + Vector((0.09, 0, 0))
    camera(p + Vector((0.05, -0.12, -0.42)), p, 60, w=SIZE, h=SIZE, sun=(150, -30))


def shot_elbow():
    rot("forearm_L", Z, -95)
    rot("forearm_R", Z, 120)
    rot("hand_L", Y, 50)
    rot("hand_R", Z, 45)
    camera((0.0, -2.3, 2.3), (0, -0.1, 1.42), 50, w=SIZE, h=int(SIZE * 0.6))


def shot_face():
    camera((0.45, -0.75, 1.70), (0, 0, 1.66), 60, w=SIZE, h=SIZE)


def shot_boots():
    camera((0.75, -0.85, 0.45), (0.02, -0.05, 0.14), 50, w=SIZE, h=SIZE)


def shot_backface():
    """Faces seen from behind glow red: Unity culls those, Cycles would hide the mistake."""
    for m in body.data.materials:
        nt = m.node_tree
        out = next(nd for nd in nt.nodes if nd.type == "OUTPUT_MATERIAL")
        bsdf = next(nd for nd in nt.nodes if nd.type == "BSDF_PRINCIPLED")
        geo = nt.nodes.new("ShaderNodeNewGeometry")
        em = nt.nodes.new("ShaderNodeEmission")
        em.inputs[0].default_value = (1, 0, 0, 1)
        em.inputs[1].default_value = 6
        mix = nt.nodes.new("ShaderNodeMixShader")
        nt.links.new(geo.outputs["Backfacing"], mix.inputs[0])
        nt.links.new(bsdf.outputs[0], mix.inputs[1])
        nt.links.new(em.outputs[0], mix.inputs[2])
        nt.links.new(mix.outputs[0], out.inputs[0])
    arms_down(deg=40, fwd=0, elbow=0)
    camera((2.2, -3.4, 1.9), (0, 0, 0.95), 50, w=SIZE, h=SIZE)
    render("backface_a")
    camera((-2.0, 3.2, 0.25), (0, 0, 0.95), 50, w=SIZE, h=SIZE)
    render("backface_b")
    p = at("hand_L")
    camera(p + Vector((0.25, -0.25, -0.25)), p, 50, w=SIZE, h=SIZE)


ALL = ["front", "side", "back", "q34", "stand", "standback", "fp", "sit", "sitfp", "wheel", "wheelfp", "wheelhand", "wheelside", "walk", "walk34",
       "fist", "fistpalm", "hand", "handpalm", "elbow", "face", "boots", "backface"]
for name in (args or ALL):
    reset()
    arm.pose.bones["head"].scale = (1, 1, 1)
    for o in [o for o in sc.objects if o.name.startswith("Torus")]:
        bpy.data.objects.remove(o, do_unlink=True)
    globals()["shot_" + name]()
    render(name)
    if name == "backface":
        break       # its materials stay red: it must run last
