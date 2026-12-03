"""Renders of the BANZ scout, Cycles on the CPU. Usage: python render_banz.py <banz.blend> <out_dir> [shot ...] [--samples N] [--size WxH]
Shots: front34 side rear34 front rear interior interior_rear chassis. HDRI and ground textures come from ~/refs/polyhaven if present."""
import math
import os
import sys

import bpy
from mathutils import Vector

_vals = {i + 1 for i, a in enumerate(sys.argv) if a in ("--samples", "--size", "--hide")}
args = [a for i, a in enumerate(sys.argv) if i >= 1 and not a.startswith("--") and i not in _vals]
BLEND, OUT = args[0], args[1]
SHOTS = args[2:] or ["front34", "side", "rear34"]
opt = lambda k, d: next((sys.argv[i + 1] for i, a in enumerate(sys.argv) if a == k), d)
SAMPLES = int(opt("--samples", "48"))
W_, H_ = map(int, opt("--size", "1600x900").split("x"))
TEX = os.path.expanduser("~/refs/polyhaven")
os.makedirs(OUT, exist_ok=True)

CAMS = {   # name: (position, target, lens mm, ortho scale or None)
    "front34": ((6.2, 5.2, 2.2), (-1.6, 0, 0.95), 50, None),
    "rear34": ((-10.5, -5.6, 2.5), (-1.9, 0, 0.95), 55, None),
    "side": ((-1.5, 30, 1.0), (-1.5, 0, 1.0), 50, 5.6),
    "front": ((30, 0, 1.05), (0, 0, 1.05), 50, 2.6),
    "rear": ((-30, 0, 1.05), (0, 0, 1.05), 50, 2.6),
    "interior": ((-1.43, 0.37, 1.47), (-0.60, 0.25, 1.22), 20, None),          # the driver's eyes
    "interior_rear": ((-3.30, 0.0, 1.45), (-0.60, 0.0, 1.20), 18, None),
    "chassis": ((2.6, 4.4, 0.35), (-1.6, 0, 0.5), 35, None),
    "bay": ((1.9, 1.2, 2.3), (0.05, 0, 0.85), 30, None),
}


def setup():
    bpy.ops.wm.open_mainfile(filepath=BLEND)
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"
    sc.cycles.samples = SAMPLES
    sc.cycles.use_denoising = True
    sc.render.resolution_x, sc.render.resolution_y = W_, H_
    sc.view_settings.view_transform = "AgX" if "AgX" in [i.identifier for i in type(sc.view_settings).bl_rna.properties["view_transform"].enum_items] else "Filmic"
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
    bpy.ops.mesh.primitive_plane_add(size=160, location=(-1.5, 0, 0))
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
HIDE = [p for p in opt("--hide", "").split(",") if p]
for shot in SHOTS:
    if "=" in shot:      # name=px,py,pz:tx,ty,tz:lens  (any vehicle: a camera given on the command line)
        shot, spec = shot.split("=")
        a, b, c = spec.split(":")
        CAMS[shot] = (tuple(map(float, a.split(","))), tuple(map(float, b.split(","))), float(c), None)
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
    for o in sc.objects:
        if o.name.startswith("hood"):
            o.hide_render = shot == "bay"         # the bay shot looks in with the bonnet off
    for o in sc.objects:
        if any(o.name.startswith(p) for p in HIDE):
            o.hide_render = True
    sc.view_settings.exposure = 1.6 if shot.startswith("interior") else 0.0      # eyes adapt inside a cab; a camera needs telling
    sc.render.filepath = os.path.join(OUT, f"banz_{shot}.png")
    bpy.ops.render.render(write_still=True)
    print("rendered", sc.render.filepath)
