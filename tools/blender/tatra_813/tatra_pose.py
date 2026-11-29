"""Pose the Tatra 813 rig: swinging half-axles, two steered axles, soft tyres. Builds on the KamAZ poser."""
import math
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "kamaz_43114"))
import kz_pose
from kz_pose import rot_about
from mathutils import Vector

# laden: 22 t on eight wheels (14 t kerb + 8 t payload), a little more on the rear pairs
kz_pose.WHEEL_LOAD = {"1": 26.0e3, "2": 26.0e3, "3": 28.0e3, "4": 28.0e3}


class TatraPoser(kz_pose.Poser):
    def swing(self, wn, dz):
        """Raise wheel `wn` by dz metres (+ = up from the rest pose): the half-axle turns about the backbone."""
        b = self.bones[f"halfaxle_{wn}"]
        side = self.wheels[wn]["side"]
        arm = b["limits"]["arm_m"]
        ang = math.asin(max(-0.95, min(0.95, dz / arm)))
        self.D[f"halfaxle_{wn}"] = rot_about(b["head"], (1, 0, 0), side * ang)
        self.state[wn] = dz

    def steer(self, angle_deg):
        """Left-turn positive, angle of the first axle's inner wheel; the second axle follows at its own ratio."""
        for wn, w in self.wheels.items():
            if not w.get("knuckle"):
                continue
            b = self.bones[w["knuckle"]]
            lim = math.radians(b["limits"]["steer_deg"][1])
            a = max(-lim, min(lim, math.radians(angle_deg) * w["steer_ratio"]))
            self.D[w["knuckle"]] = rot_about(b["head"], b["axis"], a)
        sw = self.bones["steering_wheel"]
        self.D["steering_wheel"] = rot_about(sw["head"], sw["axis"], math.radians(angle_deg * 22.0))
        self.state["steer"] = angle_deg

    def settle(self, ground, pressure=None, iterations=2, travel=(-0.14, 0.17)):
        pressure = pressure or {}
        for wn in self.wheels:
            self.swing(wn, self.state.get(wn, 0.0))
        for _ in range(iterations):
            for wn in self.wheels:
                z = self.state[wn] + self.settle_wheel(wn, ground, pressure.get(wn, 1.0))
                self.swing(wn, max(travel[0], min(travel[1], z)))

    def finish_drivetrain(self):
        pass


def load(blend=None):
    import bpy
    if blend:
        bpy.ops.wm.open_mainfile(filepath=blend)
    arm = next(o for o in bpy.context.scene.objects if o.type == "ARMATURE")
    return TatraPoser(arm, os.path.join(os.path.dirname(bpy.data.filepath), "rig_hierarchy.json"))
