"""Renders of the Tatra 813 (Cycles, CPU). Usage: python render_tatra.py <tatra_813.blend> <out_dir> [shot ...] [--samples N] [--size WxH] [--no-tilt]
Shots: front34 side rear34 top front rear cab door door_rear door_R interior interior_rear interior_levers chassis. HDRI and ground textures come from ~/refs/polyhaven if present."""
import math
import os
import sys

import bpy
from mathutils import Vector

_vals = {i + 1 for i, a in enumerate(sys.argv) if a in ("--samples", "--size")}
args = [a for i, a in enumerate(sys.argv) if i >= 1 and not a.startswith("--") and i not in _vals]
BLEND, OUT = args[0], args[1]
SHOTS = args[2:] or ["front34", "side", "rear34"]
opt = lambda k, d: next((sys.argv[i + 1] for i, a in enumerate(sys.argv) if a == k), d)
SAMPLES = int(opt("--samples", "48"))
W_, H_ = map(int, opt("--size", "1600x900").split("x"))
TEX = os.path.expanduser("~/refs/polyhaven")
os.makedirs(OUT, exist_ok=True)

CAMS = {   # name: (position, target, lens mm, ortho scale or None)
    "front34": ((9.5, 7.5, 3.3), (-2.2, 0, 1.45), 50, None),
    "rear34": ((-15.5, -8.0, 3.6), (-2.6, 0, 1.4), 55, None),
    "side": ((-2.45, 30, 1.65), (-2.45, 0, 1.65), 50, 10.4),
    "top": ((-2.45, 0, 30), (-2.45, 0, 0), 50, 10.4),
    "front": ((30, 0, 1.7), (0, 0, 1.7), 50, 4.2),
    "rear": ((-30, 0, 1.7), (0, 0, 1.7), 50, 4.2),
    "cab": ((4.6, 3.4, 2.5), (0.4, 0, 1.75), 60, None),
    "interior": ((0.20, 0.72, 2.24), (1.30, 0.50, 1.86), 17, None),          # the driver's eyes
    "interior_rear": ((-1.02, 0.12, 2.30), (1.40, -0.02, 1.90), 13, None),     # from the rear bench, as in the reference photo
    "door": ((2.9, 4.6, 2.45), (0.55, 1.15, 1.85), 50, None),                  # the driver's door and its opening (pose it open with pose_open.py)
    "door_rear": ((-2.4, 3.6, 2.2), (0.6, 1.2, 1.85), 50, None),               # the same from behind: the jamb and the door's inner face
    "door_R": ((2.9, -4.6, 2.45), (0.55, -1.15, 1.85), 50, None),
    "interior_levers": ((0.22, 0.76, 2.30), (0.95, 0.50, 1.80), 14, None),     # the driver looks down at the column, the levers and the console
    "chassis": ((3.5, 6.5, 0.55), (-2.6, 0, 0.75), 35, None),
}


def setup():
    bpy.ops.wm.open_mainfile(filepath=BLEND)
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"
    sc.cycles.samples = SAMPLES
    sc.cycles.use_denoising = True
    sc.render.resolution_x, sc.render.resolution_y = W_, H_
    sc.view_settings.view_transform = "AgX" if "AgX" in [i.identifier for i in type(sc.view_settings).bl_rna.properties["view_transform"].enum_items] else "Filmic"
    if "--no-tilt" in sys.argv:
        for o in bpy.data.collections["tilt"].objects:
            o.hide_render = True
    world = bpy.data.worlds.new("w")
    sc.world = world
    world.use_nodes = True
    nt = world.node_tree
    bg = nt.nodes["Background"]
    hdr = os.path.join(TEX, "mud_road_4k.hdr")
    if os.path.exists(hdr):
        env = nt.nodes.new("ShaderNodeTexEnvironment")
        env.image = bpy.data.images.load(hdr)
        mp = nt.nodes.new("ShaderNodeMapping")
        mp.inputs["Rotation"].default_value = (0, 0, math.radians(200))
        tc = nt.nodes.new("ShaderNodeTexCoord")
        nt.links.new(tc.outputs["Generated"], mp.inputs["Vector"])
        nt.links.new(mp.outputs["Vector"], env.inputs["Vector"])
        nt.links.new(env.outputs["Color"], bg.inputs["Color"])
        bg.inputs["Strength"].default_value = 1.1
    else:
        bg.inputs["Color"].default_value = (0.75, 0.82, 0.95, 1)
        sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN"))
        sun.data.energy = 4
        sun.rotation_euler = (math.radians(50), 0, math.radians(120))
        sc.collection.objects.link(sun)
    bpy.ops.mesh.primitive_plane_add(size=160, location=(-2.5, 0, 0))
    g = bpy.context.object
    m = bpy.data.materials.new("ground")
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Roughness"].default_value = 0.9
    d = os.path.join(TEX, "brown_mud_03_Diffuse.jpg")
    if os.path.exists(d):
        t = m.node_tree.nodes.new("ShaderNodeTexImage")
        t.image = bpy.data.images.load(d)
        mp = m.node_tree.nodes.new("ShaderNodeMapping")
        mp.inputs["Scale"].default_value = (40, 40, 40)
        tc = m.node_tree.nodes.new("ShaderNodeTexCoord")
        m.node_tree.links.new(tc.outputs["UV"], mp.inputs["Vector"])
        m.node_tree.links.new(mp.outputs["Vector"], t.inputs["Vector"])
        m.node_tree.links.new(t.outputs["Color"], b.inputs["Base Color"])
    else:
        b.inputs["Base Color"].default_value = (0.22, 0.18, 0.13, 1)
    g.data.materials.append(m)
    return sc


sc = setup()
for shot in SHOTS:
    pos, tgt, lens, ortho = CAMS[shot]
    cam = bpy.data.objects.new("cam_" + shot, bpy.data.cameras.new("cam_" + shot))
    sc.collection.objects.link(cam)
    cam.location = pos
    cam.rotation_euler = (Vector(tgt) - Vector(pos)).to_track_quat("-Z", "Y").to_euler()
    cam.data.lens = lens
    cam.data.clip_start = 0.05
    if ortho:
        cam.data.type = "ORTHO"
        cam.data.ortho_scale = ortho
    sc.camera = cam
    sc.view_settings.exposure = 1.6 if shot.startswith("interior") else 0.0      # eyes adapt inside a cab; a camera needs telling
    sc.render.filepath = os.path.join(OUT, f"tatra_{shot}.png")
    bpy.ops.render.render(write_still=True)
    print("rendered", sc.render.filepath)
