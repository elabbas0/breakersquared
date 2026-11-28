"""Pose the KamAZ rig the way the game will: steering, solid-axle travel, bogie balancers, prop shafts, hinged
parts and the soft tyres. Used by the render and check scripts, and as the reference for the Unity adapter.

Every bone's rest axes equal the vehicle axes, so a pose is given per bone as a rigid (or, for tyre ring bones,
scaled) transform expressed in the vehicle rest frame, applied *before* the parent's own motion:
    M_bone = A_parent * D_bone * R_bone          (R = rest matrix, A = accumulated motion of the parent)
"""
import json
import math
import os

import bpy
from mathutils import Matrix, Vector

import tire_solver as TS

TIRE = TS.TireCarcassParams()
RADIAL_STIFFNESS = 640e3      # N/m at nominal pressure: 25 kN wheel load -> 39 mm, the drawing's 630 -> 590 mm
WHEEL_LOAD = {"F": 25.0e3, "M": 25.5e3, "R": 25.5e3}   # laden (GVW 15.45 t: 5.1 t front axle, 10.35 t bogie)
COLUMNS = (-0.15, 0.0, 0.15)  # lateral cast columns across the tread (m)


def rot_about(point, axis, angle):
    p = Vector(point)
    return Matrix.Translation(p) @ Matrix.Rotation(angle, 4, Vector(axis).normalized()) @ Matrix.Translation(-p)


class Poser:
    def __init__(self, arm, rig_json):
        self.arm = arm
        self.info = json.load(open(rig_json))
        self.bones = self.info["bones"]
        self.wheels = self.info["wheels"]
        self.D = {}                      # bone -> delta matrix (vehicle rest frame)
        self.root = Matrix.Identity(4)   # whole-vehicle placement
        self.state = {}

    # ------------------------------------------------------------------ basic setters
    def set(self, bone, M):
        self.D[bone] = M

    def head(self, bone):
        return Vector(self.bones[bone]["head"])

    def hinge(self, bone, angle_deg, axis=None):
        b = self.bones[bone]
        self.D[bone] = rot_about(b["head"], axis or b["axis"], math.radians(angle_deg))

    def accumulated(self, bone):
        chain = []
        b = bone
        while b:
            chain.append(b)
            b = self.bones[b].get("parent")
        A = self.root.copy()
        for n in reversed(chain):
            A = A @ self.D.get(n, Matrix.Identity(4))
        return A

    def apply(self):
        acc = {}
        for name in self.bones:           # insertion order = parents first
            par = self.bones[name].get("parent")
            A = (acc[par] if par else self.root) @ self.D.get(name, Matrix.Identity(4))
            acc[name] = A
        for name, A in acc.items():
            pb = self.arm.pose.bones[name]
            R = pb.bone.matrix_local
            par = self.bones[name].get("parent")
            Ap = acc[par] if par else Matrix.Identity(4)
            pb.matrix_basis = R.inverted() @ Ap.inverted() @ A @ R
        bpy.context.view_layer.update()
        return acc

    # ------------------------------------------------------------------ running gear
    def steer(self, angle_deg):
        """Left-turn positive. Ackermann: the outer wheel turns less."""
        L, T = 3.34 + 0.66, 2.01 - 0.27
        a = math.radians(angle_deg)
        for sn, s in (("L", 1), ("R", -1)):
            if abs(a) < 1e-5:
                ang = 0.0
            else:
                Rturn = L / math.tan(a)
                ang = math.atan(L / (Rturn - s * T / 2))
                lim = math.radians(self.bones[f"knuckle_{sn}"]["limits"]["steer_deg"][1])
                ang = max(-lim, min(lim, ang))
            b = self.bones[f"knuckle_{sn}"]
            self.D[f"knuckle_{sn}"] = rot_about(b["head"], b["axis"], ang)
        self.D["steering_wheel"] = rot_about(self.bones["steering_wheel"]["head"], self.bones["steering_wheel"]["axis"], math.radians(angle_deg * 20.0))
        self.state["steer"] = angle_deg

    def axle(self, index, z_left, z_right):
        """Solid axle from the vertical travel of its two wheels (m, + = up from the rest pose)."""
        name = f"axle_{index}"
        h = self.head(name)
        roll = math.atan2(z_left - z_right, 2.01)
        self.D[name] = Matrix.Translation((0, 0, (z_left + z_right) / 2)) @ rot_about(h, (1, 0, 0), roll)
        self.state[name] = (z_left, z_right)

    def finish_drivetrain(self):
        """Bogie balancers and prop shafts follow the axles."""
        z2, z3 = self.state.get("axle_2", (0, 0)), self.state.get("axle_3", (0, 0))
        for i, sn in enumerate(("L", "R")):
            b = self.bones[f"bogie_{sn}"]
            self.D[f"bogie_{sn}"] = rot_about(b["head"], (0, 1, 0), math.atan2(z3[i] - z2[i], 1.32) * -1.0)
        for name, b in self.bones.items():
            if "aim" not in b:
                continue
            p0, p1 = Vector(b["head"]), Vector(b["aim"])
            tgt = self.D.get(b["aim_bone"], Matrix.Identity(4)) @ p1 if b["aim_bone"] != "frame" else p1
            d0, d1 = (p1 - p0).normalized(), (tgt - p0).normalized()
            q = d0.rotation_difference(d1).to_matrix().to_4x4()
            spin = Matrix.Rotation(self.state.get("shaft_spin", 0.0), 4, d0)
            self.D[name] = Matrix.Translation(p0) @ q @ spin @ Matrix.Translation(-p0)

    # ------------------------------------------------------------------ soft tyres
    def wheel_frame(self, wn):
        """World matrix of the wheel hub *without spin* (steer + axle motion + vehicle placement)."""
        w = self.wheels[wn]
        parent = self.bones[w["bone"]]["parent"]
        return self.accumulated(parent), Vector(w["centre"])

    def penetration_table(self, wn, ground, dz=0.0):
        A, c = self.wheel_frame(wn)
        hub = A @ c + Vector((0, 0, dz))
        Rm = A.to_3x3()
        yv = (Rm @ Vector((0, 1, 0))).normalized()
        n = TIRE.sectors
        table = []
        for k in range(n):
            a = TS.hub_angle(k, n)
            d = (Rm @ Vector((math.sin(a), 0.0, -math.cos(a)))).normalized()
            row = []
            for off in COLUMNS:
                o = hub + yv * off
                r_free = TIRE.radius - (0.004 if off else 0.0)
                if d.z > -0.05:               # pointing sideways/up: only walls could touch, ignored here
                    row.append(-1.0)
                    continue
                # march along the ray until it dips below the height field, then refine
                t0, hit = 0.20, None
                steps = 44
                for i in range(1, steps + 1):
                    t = 0.20 + (r_free + 0.02 - 0.20) * i / steps
                    p = o + d * t
                    if p.z <= ground(p.x, p.y):
                        lo, hi = t0, t
                        for _ in range(12):
                            mid = (lo + hi) / 2
                            q = o + d * mid
                            if q.z <= ground(q.x, q.y):
                                hi = mid
                            else:
                                lo = mid
                        hit = hi
                        break
                    t0 = t
                row.append(r_free - hit if hit is not None else -1.0)
            table.append(row)
        return table

    @staticmethod
    def effective_deflection(table):
        col_max = sorted((max(r) for r in table), reverse=True)
        top3 = [max(0.0, v) for v in col_max[:3]]
        return 0.5 * top3[0] + 0.5 * sum(top3) / 3.0

    def settle_wheel(self, wn, ground, pressure_ratio=1.0, load_scale=1.0):
        """Vertical hub offset (m) at which the tyre spring carries the wheel load on this ground."""
        target = 0.905 * WHEEL_LOAD[wn[0]] * load_scale / (RADIAL_STIFFNESS * max(0.2, pressure_ratio))
        target = min(target, TIRE.sidewall - TIRE.rim_guard)
        lo, hi = -0.6, 0.9
        for _ in range(26):
            mid = (lo + hi) / 2
            if self.effective_deflection(self.penetration_table(wn, ground, mid)) > target:
                lo = mid
            else:
                hi = mid
        return (lo + hi) / 2

    def settle(self, ground, pressure=None, iterations=2, travel=(-0.16, 0.18)):
        """Stand the truck on `ground` (callable h(x, y)): every axle follows its two wheels."""
        pressure = pressure or {}
        for i in (1, 2, 3):
            self.axle(i, *self.state.get(f"axle_{i}", (0.0, 0.0)))
        for _ in range(iterations):
            for i, row in ((1, "F"), (2, "M"), (3, "R")):
                zl0, zr0 = self.state[f"axle_{i}"]
                zl = zl0 + self.settle_wheel(row + "L", ground, pressure.get(row + "L", 1.0))
                zr = zr0 + self.settle_wheel(row + "R", ground, pressure.get(row + "R", 1.0))
                zl = max(travel[0], min(travel[1], zl)); zr = max(travel[0], min(travel[1], zr))
                self.axle(i, zl, zr)
        self.finish_drivetrain()

    def deform_tires(self, ground, pressure=None, spin=None, lateral=None, drive=None):
        """Run the carcass solver for every road wheel and pose the ring bones. Returns per-wheel diagnostics."""
        pressure, spin, lateral, drive = pressure or {}, spin or {}, lateral or {}, drive or {}
        report = {}
        for wn, w in self.wheels.items():
            table = self.penetration_table(wn, ground)
            pr = pressure.get(wn, 1.0)
            hub_res = TS.solve(TIRE, table, COLUMNS, lateral.get(wn, 0.0), drive.get(wn, 0.0), pr)
            ang = spin.get(wn, 0.0)
            c = Vector(w["centre"])
            self.D[w["bone"]] = rot_about(c, (0, 1, 0), ang)
            poses = TS.bone_poses(TIRE, hub_res, ang)
            for i, ps in enumerate(poses):
                radial, tangent = TS.rest_dirs(i, TIRE.sectors)
                rv, tv = Vector(radial), Vector(tangent)
                name = f"{w['ring_prefix']}_{i:02d}"
                pivot = self.head(name)
                # +roll tilts the tread down on the left (+Y): rotate about the tangent; mirrored wheels share the frame.
                local = Matrix.Rotation(ps["roll"], 4, tv) @ Matrix.Diagonal((1.0, ps["bulge"], 1.0, 1.0))
                tr = -rv * ps["radial"] + Vector((0, 1, 0)) * ps["lat"] + tv * ps["wind"]
                self.D[name] = Matrix.Translation(tr) @ Matrix.Translation(pivot) @ local @ Matrix.Translation(-pivot)
            report[wn] = dict(max_deflection=max(r["radial"] for r in hub_res), max_bulge=max(r["bulge"] for r in hub_res),
                              patch_sectors=sum(1 for r in hub_res if r["radial"] > 1e-4), pressure_ratio=pr)
        return report


def load(blend=None):
    if blend:
        bpy.ops.wm.open_mainfile(filepath=blend)
    arm = next(o for o in bpy.context.scene.objects if o.type == "ARMATURE")
    rig_json = os.path.join(os.path.dirname(bpy.data.filepath), "rig_hierarchy.json")
    return Poser(arm, rig_json)
