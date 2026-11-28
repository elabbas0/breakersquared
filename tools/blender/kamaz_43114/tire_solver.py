"""Soft-tyre carcass solver (pure Python, no Blender imports).

Reference implementation of Assets/_Project/Scripts/Vehicle/Sim/TireCarcass.cs: keep the two in step.

The tyre mesh is skinned to a ring of `sectors` bones (`ts_<wheel>_NN`) that are children of the spinning wheel
bone. The solver works in the *hub frame* (does not spin): direction k points at angle phi_k from straight down,
positive towards +X (forward). Input is how far the undeformed tyre would sink into the ground along each
direction, for a few lateral columns across the tread: exactly what the game's WheelContactSampler casts
(N radial x M lateral). Output is one small pose per ring bone:

    radial  inward travel of the tread (m)              -> the contact patch goes flat / wraps over rocks
    roll    tilt about the tangent (rad)                -> the patch follows cross-slope and one-sided obstacles
    bulge   lateral scale (1 = none)                    -> sidewalls balloon where the carcass is squashed
    lat     lateral shift of the tread (m)              -> carcass leans under cornering force
    wind    circumferential shift of the tread (m)      -> carcass winds up under drive/brake torque

Bones and hub directions are different things: bone i sits at rest angle 2*pi*i/sectors and spins with the
wheel, so `bone_poses` resamples the hub-frame result at each bone's current angle.
"""
import math


class TireCarcassParams:
    def __init__(self, radius=0.630, rim_radius=0.292, width=0.425, sectors=32,
                 belt_coupling=0.40, bulge_gain=0.42, lateral_stiffness=3.2e5, wind_stiffness=5.5e5,
                 max_roll=0.30, rim_guard=0.015):
        self.radius = radius                  # unloaded outer radius (m)
        self.rim_radius = rim_radius          # rim flange radius (m)
        self.width = width                    # section width (m)
        self.sectors = sectors                # ring bones per tyre
        self.belt_coupling = belt_coupling    # how much a deflected sector drags its neighbours (0..1)
        self.bulge_gain = bulge_gain          # sidewall scale per unit of (deflection / sidewall height)
        self.lateral_stiffness = lateral_stiffness  # carcass lateral stiffness at nominal pressure (N/m)
        self.wind_stiffness = wind_stiffness        # carcass circumferential stiffness at nominal pressure (N/m)
        self.max_roll = max_roll              # clamp for the patch tilt (rad)
        self.rim_guard = rim_guard            # the tread never gets closer than this to the rim (m)

    @property
    def sidewall(self):
        return self.radius - self.rim_radius


def hub_angle(k, sectors):
    return 2.0 * math.pi * k / sectors


def solve(p, penetration, column_offsets, lateral_force=0.0, long_force=0.0, pressure_ratio=1.0):
    """penetration[k][c] (m, <= 0 when clear) for hub direction k and lateral column c; column_offsets[c] is the
    column's position along the axle (m, + = left). Returns a list of dicts, one per hub direction."""
    n = p.sectors
    limit = p.sidewall - p.rim_guard
    d0 = [0.0] * n
    roll = [0.0] * n
    span = max(column_offsets) - min(column_offsets) if len(column_offsets) > 1 else 0.0
    for k in range(n):
        row = penetration[k]
        d0[k] = min(limit, max(0.0, max(row)))        # the tread may not be inside the ground anywhere across its width
        if span > 1e-6 and d0[k] > 0.0:
            # least-squares slope of penetration across the tread: + = sinks deeper on the left
            my = sum(column_offsets) / len(row); mp = sum(row) / len(row)
            num = sum((y - my) * (v - mp) for y, v in zip(column_offsets, row))
            den = sum((y - my) ** 2 for y in column_offsets)
            roll[k] = max(-p.max_roll, min(p.max_roll, math.atan2(num, den)))
    # Belt coupling: the steel belt cannot kink, so a deflected sector drags its neighbours in.
    g = p.belt_coupling
    d = list(d0)
    for k in range(n):
        d[k] = max(d0[k], g * d0[k - 1], g * d0[(k + 1) % n], g * g * d0[k - 2], g * g * d0[(k + 2) % n])
    dmax = max(d) if d else 0.0
    # Wide smoothing for the sidewall bulge so it fades out ahead of and behind the patch.
    kern = (1, 2, 3, 2, 1)
    bulge = [0.0] * n
    for k in range(n):
        s = sum(w * d[(k + o) % n] for w, o in zip(kern, (-2, -1, 0, 1, 2))) / 9.0
        soft = 1.0 / max(0.25, pressure_ratio)        # a soft tyre balloons more for the same squash
        bulge[k] = 1.0 + p.bulge_gain * min(1.0, s / p.sidewall) * (0.6 + 0.4 * soft)
    klat = p.lateral_stiffness * max(0.25, pressure_ratio)
    kwind = p.wind_stiffness * max(0.25, pressure_ratio)
    lat_max = max(-0.5 * p.sidewall, min(0.5 * p.sidewall, lateral_force / klat))
    wind_max = max(-0.25 * p.sidewall, min(0.25 * p.sidewall, -long_force / kwind))
    out = []
    for k in range(n):
        share = d[k] / dmax if dmax > 1e-6 else 0.0   # only the part of the carcass that is loaded shears
        out.append(dict(radial=d[k], roll=roll[k] * share if dmax > 1e-6 else 0.0, bulge=bulge[k],
                        lat=lat_max * share, wind=wind_max * share))
    return out


def _lerp_ring(vals, key, angle, n):
    f = (angle / (2.0 * math.pi)) % 1.0 * n
    i = int(math.floor(f)) % n
    t = f - math.floor(f)
    return vals[i][key] * (1.0 - t) + vals[(i + 1) % n][key] * t


def bone_poses(p, hub_result, spin_angle):
    """Resample the hub-frame result onto the spinning ring bones. spin_angle: wheel rotation about +Y (rad).
    Bone i rests at hub angle 2*pi*i/sectors. Rotating the wheel by +spin about +Y (rolling forward) moves the
    bottom of the wheel backwards (towards -X), so bone i is found at hub angle rest_i - spin.
    Returns per bone: dict(radial, roll, bulge, lat, wind) to be applied in the wheel's own (spinning) frame
    using the bone's rest radial/tangent directions."""
    n = p.sectors
    res = []
    for i in range(n):
        a = hub_angle(i, n) - spin_angle
        res.append({k: _lerp_ring(hub_result, k, a, n) for k in ("radial", "roll", "bulge", "lat", "wind")})
    return res


def rest_dirs(i, sectors):
    """Bone i rest directions in the wheel frame (x fwd, y left, z up): (radial out, tangent)."""
    a = hub_angle(i, sectors)
    radial = (math.sin(a), 0.0, -math.cos(a))
    tangent = (math.cos(a), 0.0, math.sin(a))
    return radial, tangent


def flat_ground_penetration(p, hub_height, columns=3, slope_lat=0.0):
    """Penetration table for a wheel standing on a plane (used by tests and the settle step)."""
    n = p.sectors
    offs = [(-0.5 + c / (columns - 1)) * p.width * 0.8 for c in range(columns)] if columns > 1 else [0.0]
    table = []
    for k in range(n):
        a = hub_angle(k, n)
        ca = math.cos(a)
        row = []
        for y in offs:
            h = hub_height + y * slope_lat          # plane height under this column, relative to the hub
            row.append(p.radius - h / ca if ca > 1e-3 else -1.0)
        table.append(row)
    return table, offs
