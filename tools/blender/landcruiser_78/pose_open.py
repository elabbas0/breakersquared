"""Open every hinged part of the BANZ and save a copy, to look at the hinges. Usage: python pose_open.py <lc78.blend> <out.blend>"""
import math
import sys

import bpy

bpy.ops.wm.open_mainfile(filepath=sys.argv[1])
arm = next(o for o in bpy.context.scene.objects if o.type == "ARMATURE")
for name, axis, deg in (("door_L", "Z", -60), ("door_R", "Z", 35), ("hood", "Y", -50), ("rear_door_L", "Z", -80), ("rear_door_R", "Z", 95)):
    pb = arm.pose.bones[name]
    pb.rotation_mode = "XYZ"
    # every bone's rest axes are the vehicle's, but Blender's bone space has Y along the bone: turn about the vehicle axis
    v = {"X": (1, 0, 0), "Y": (0, 1, 0), "Z": (0, 0, 1)}[axis]
    from mathutils import Matrix, Vector
    M = pb.bone.matrix_local.to_3x3()
    local = M.inverted() @ Vector(v)
    pb.rotation_mode = "AXIS_ANGLE"
    pb.rotation_axis_angle = (math.radians(deg), local.x, local.y, local.z)
bpy.context.view_layer.update()
bpy.ops.wm.save_as_mainfile(filepath=sys.argv[2])
