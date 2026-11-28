"""Export the built truck for Unity: FBX (and GLB) with the armature, rigid parts as bone children and the
skinned parts (tyres, leaf springs, shocks, torque rods, mud flaps).

Usage: python export_unity.py <kamaz_43114.blend> [out_dir] [--keep-mud] [--keep-tilt]

Writes  kamaz_43114.fbx / .glb        full-resolution source mesh
        kamaz_43114_lod1.fbx          every mesh over 1500 triangles collapsed to ~22 %
        kamaz_43114_game.fbx          the LOD with the mud clump meshes kept: the one the game uses
                                      (copy to Assets/_Project/Art/Vehicles/Kamaz43114/)
        export_summary.json           triangle counts per file

The whole model is yawed so that vehicle +X (forward) leaves Blender along -Y, which Unity's FBX importer
turns into +Z forward / +Y up. Bone names are unchanged; rig_hierarchy.json stays in the vehicle frame.
Procedural Cycles materials do not survive export: only base colour/metallic/roughness do. Bake before shipping.
"""
import json
import math
import os
import sys

import bpy
from mathutils import Matrix

args = [a for a in sys.argv[1:] if not a.startswith("--")]
BLEND = args[0]
OUT = args[1] if len(args) > 1 else os.path.dirname(os.path.abspath(BLEND))
os.makedirs(OUT, exist_ok=True)


def tri_count():
    return sum(len(p.vertices) - 2 for o in bpy.context.scene.objects if o.type == "MESH" for p in o.data.polygons)


def prepare(keep=()):
    bpy.ops.wm.open_mainfile(filepath=BLEND)
    for col, flag in (("mud", "--keep-mud"), ("tilt", "--keep-tilt")):
        c = bpy.data.collections.get(col)
        if c and flag not in sys.argv and col not in keep:
            for o in list(c.objects):
                bpy.data.objects.remove(o, do_unlink=True)
    arm = next(o for o in bpy.context.scene.objects if o.type == "ARMATURE")
    arm.matrix_world = Matrix.Rotation(math.radians(-90), 4, "Z") @ arm.matrix_world
    bpy.context.view_layer.update()
    return arm


def export(name, glb=False):
    bpy.ops.object.select_all(action="SELECT")
    path = os.path.join(OUT, name + ".fbx")
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"ARMATURE", "MESH"}, add_leaf_bones=False,
                             bake_anim=False, mesh_smooth_type="FACE", use_armature_deform_only=False,
                             apply_scale_options="FBX_SCALE_UNITS", axis_forward="-Z", axis_up="Y", use_mesh_modifiers=False)
    out = {name + ".fbx": dict(triangles=tri_count(), bytes=os.path.getsize(path))}
    if glb:
        gpath = os.path.join(OUT, name + ".glb")
        try:
            bpy.ops.export_scene.gltf(filepath=gpath, export_format="GLB", use_selection=True, export_animations=False, export_apply=False)
            out[name + ".glb"] = dict(triangles=tri_count(), bytes=os.path.getsize(gpath))
        except Exception as e:      # Draco/meshopt availability varies between bpy builds
            out[name + ".glb"] = dict(error=str(e)[:200])
    return out


summary = {}
prepare()
summary.update(export("kamaz_43114", glb=True))

prepare()
for o in [o for o in bpy.context.scene.objects if o.type == "MESH"]:
    if sum(len(p.vertices) - 2 for p in o.data.polygons) > 1500:
        md = o.modifiers.new("lod", "DECIMATE")
        md.ratio = 0.22
        md.use_collapse_triangulate = True
        # the decimate must run before the armature, on the rest shape
        bpy.context.view_layer.objects.active = o
        while o.modifiers[0].name != "lod":
            bpy.ops.object.modifier_move_up(modifier="lod")
        bpy.ops.object.modifier_apply(modifier="lod")
summary.update(export("kamaz_43114_lod1"))


def decimate_all():
    for o in [o for o in bpy.context.scene.objects if o.type == "MESH"]:
        if sum(len(p.vertices) - 2 for p in o.data.polygons) > 1500:
            md = o.modifiers.new("lod", "DECIMATE")
            md.ratio = 0.22
            md.use_collapse_triangulate = True
            bpy.context.view_layer.objects.active = o
            while o.modifiers[0].name != "lod":
                bpy.ops.object.modifier_move_up(modifier="lod")
            bpy.ops.object.modifier_apply(modifier="lod")


prepare(keep=("mud",))
decimate_all()
summary.update(export("kamaz_43114_game"))
json.dump(summary, open(os.path.join(OUT, "export_summary.json"), "w"), indent=1)
print(json.dumps(summary, indent=1))
