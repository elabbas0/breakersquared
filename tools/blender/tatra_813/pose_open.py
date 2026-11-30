"""Open the GROG's front doors and save a copy, to look at the cut and the hinges.
Usage: python pose_open.py <tatra_813.blend> <out.blend> [left_deg right_deg]     (keep the copy beside rig_hierarchy.json)"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy

import tatra_pose

left, right = (float(sys.argv[3]), float(sys.argv[4])) if len(sys.argv) > 4 else (70.0, 35.0)
p = tatra_pose.load(sys.argv[1])
p.hinge("door_L", -left)        # about +Z: the left door opens with a negative angle, the right one with a positive angle
p.hinge("door_R", right)
p.apply()
bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(sys.argv[2]))
