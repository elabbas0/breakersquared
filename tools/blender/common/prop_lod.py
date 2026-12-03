"""A far version of a scanned prop: the model reduced to about a target number of triangles, UVs kept.

Usage: blender -b --factory-startup --python prop_lod.py -- <in.fbx> <out.fbx> <target triangles>

The props the terrain plants among its trees (rocks, a stump, branches, ferns, shrubs) come as scans of 6 000 to 63 000
triangles with one level of detail; a few hundred of them in view cost more than the forest. This writes the second
level: the same objects, same names and transforms, collapsed to the target (Blender's edge-collapse decimation, which
keeps the UV layout). WorldProps (the editor) puts it in each prop's LODGroup. Prints the triangles before and after.
"""
import sys

import bpy

args = sys.argv[sys.argv.index("--") + 1:]
src, dst, target = args[0], args[1], int(args[2])
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=src)
meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]


def tris(o):
    return sum(len(p.vertices) - 2 for p in o.data.polygons)


before = sum(tris(o) for o in meshes)
ratio = min(1.0, target / max(1, before))
for o in meshes:
    m = o.modifiers.new("lod", "DECIMATE")
    m.decimate_type = "COLLAPSE"
    m.ratio = ratio
    m.use_collapse_triangulate = True
    bpy.context.view_layer.objects.active = o
    bpy.ops.object.modifier_apply(modifier=m.name)
after = sum(tris(o) for o in meshes)
bpy.ops.object.select_all(action="SELECT")
bpy.ops.export_scene.fbx(filepath=dst, use_selection=True, object_types={"MESH", "EMPTY"}, add_leaf_bones=False, bake_anim=False,
                         mesh_smooth_type="FACE", apply_scale_options="FBX_SCALE_NONE")
print(f"PROPLOD {src} {before} -> {after}")
