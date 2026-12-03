"""Engines for the vehicle builds: what an open lid shows, sized to the space each truck has for it.

v8_diesel    : water-cooled 90-degree V8 diesel, one head per cylinder, the injection pump in the V with its eight
               steel lines, intake manifold in the V, exhaust manifolds outboard, fan and pulleys in front,
               flywheel housing behind (FORILLA).
v12_aircooled: air-cooled 75-degree V12, separate finned barrels and finned heads, a big axial blower in the V
               with its ducts over the banks (GROG).

Frame: +X forward, +Y left, +Z up; `zc` is the crankshaft height, `xf`/`xr` the front and rear block faces.
Both return a list of mesh objects for the caller to join and hang on its `engine` bone (the game rocks that bone
with the firing pulses and the torque).
`mats` maps: cast, alu, steel, dark, plastic, hose, accent (filler caps, the odd painted part).
"""
import math

from mathutils import Matrix, Vector

import kz_common as K


def _bank_matrix(zc, angle_deg):
    """Bank frame -> vehicle: the bank is built standing up (+Z) over the crank and leaned `angle_deg` about +X."""
    return K.rot_about((0, 0, zc), (1, 0, 0), math.radians(angle_deg))


def _put(ob, Mx):
    return K.transform(ob, Mx)


def v8_diesel(xf, xr, zc, mats, bore_pitch=0.150, vee=90.0, deck=0.10, liner=0.24):
    cast, alu, steel, dark, plastic, hose, accent = (mats[k] for k in ("cast", "alu", "steel", "dark", "plastic", "hose", "accent"))
    out = []
    L = xf - xr
    # crankcase, sump, front cover, flywheel housing
    out += [K.box("crankcase", (xr, xf), (-0.27, 0.27), (zc - 0.17, zc + 0.14), cast, 0.03),
            K.box("sump", (xr + 0.12, xf - 0.08), (-0.21, 0.21), (zc - 0.36, zc - 0.16), cast, 0.03),
            K.box("sump_flange", (xr + 0.11, xf - 0.07), (-0.225, 0.225), (zc - 0.175, zc - 0.16), cast, 0.004),
            K.cyl("drain_plug", (xf - 0.20, 0.0, zc - 0.37), (xf - 0.20, 0.0, zc - 0.35), 0.014, steel, 6),
            K.box("timing_cover", (xf, xf + 0.05), (-0.30, 0.30), (zc - 0.18, zc + 0.30), cast, 0.03),
            K.lathe("flywheel_housing", [(0.0, 0.33), (-0.06, 0.34), (-0.12, 0.30), (-0.17, 0.24)], cast, origin=(xr, 0, zc), axis=(1, 0, 0), seg=28)]
    n = 4
    x0 = xr + 0.05
    inj_points = []
    for s in (1, -1):
        Mb = _bank_matrix(zc, -s * vee / 2)
        off = 0.0 if s > 0 else bore_pitch * 0.18           # the banks are staggered by a rod's width
        bank = [K.box("bank", (x0 - 0.02 + off, x0 + bore_pitch * n + 0.02 + off), (-0.125, 0.125), (zc + deck, zc + deck + liner), cast, 0.02)]
        for i in range(n):
            xa, xb = x0 + off + bore_pitch * i + 0.005, x0 + off + bore_pitch * (i + 1) - 0.005
            top = zc + deck + liner
            bank += [K.box("head", (xa, xb), (-0.135, 0.135), (top, top + 0.10), cast, 0.012),
                     K.box("rocker_cover", (xa + 0.012, xb - 0.012), (-0.105, 0.105), (top + 0.10, top + 0.15), alu, 0.018)]
            bank += [K.cyl("bolt", (xa + dx, dy, top + 0.15), (xa + dx, dy, top + 0.158), 0.008, steel, 6) for dx in (0.03, xb - xa - 0.03) for dy in (-0.07, 0.07)]
            # injector on the inboard side of each head, the exhaust port outboard
            inj = Vector(((xa + xb) / 2, -s * 0.125, top + 0.07))
            bank += [K.cyl("injector", tuple(inj), tuple(inj + Vector((0, -s * 0.03, 0.02))), 0.011, steel, 8)]
            inj_points.append(Mb @ (inj + Vector((0, -s * 0.03, 0.02))))
            bank += [K.tube("exhaust_port", [((xa + xb) / 2, s * 0.13, top + 0.04), ((xa + xb) / 2, s * 0.19, top + 0.02)], 0.026, steel, 10)]
        # exhaust manifold along the outboard side, falling to a downpipe behind
        bank += [K.tube("exhaust_manifold", [(x0 + off - 0.02, s * 0.20, zc + deck + liner + 0.02), (x0 + off + bore_pitch * n + 0.04, s * 0.20, zc + deck + liner + 0.02)], 0.038, steel, 12)]
        # cooling: a water rail along the inboard top of the bank to the front
        bank += [K.tube("water_rail", [(x0 + off, -s * 0.14, zc + deck + liner - 0.03), (xf + 0.02, -s * 0.14, zc + deck + liner - 0.03)], 0.022, cast, 10)]
        out += [_put(b, Mb) for b in bank]
        md = Mb @ Vector((x0 + off - 0.02, s * 0.20, zc + deck + liner + 0.02))
        out.append(K.tube("downpipe", [tuple(md), tuple(md + Vector((-0.10, s * 0.02, -0.08))), (xr - 0.20, s * 0.30, zc - 0.10)], 0.040, steel, 12))
    # intake manifold in the V, runners to every head; injection pump at the front of the V with its eight lines
    out += [K.box("intake_manifold", (x0 + 0.05, xf - 0.26), (-0.075, 0.075), (zc + 0.30, zc + 0.40), alu, 0.025),
            K.tube("air_pipe", [(x0 + 0.20, 0, zc + 0.40), (x0 + 0.10, 0, zc + 0.50), (xr - 0.05, 0.10, zc + 0.52)], 0.055, hose, 14)]
    for i in range(n):
        for s in (1, -1):
            Mb = _bank_matrix(zc, -s * vee / 2)
            off = 0.0 if s > 0 else bore_pitch * 0.18
            xm = x0 + off + bore_pitch * (i + 0.5)
            port = Mb @ Vector((xm, -s * 0.13, zc + deck + liner + 0.03))
            out.append(K.tube("runner", [(xm, s * 0.07, zc + 0.36), tuple(port)], 0.022, alu, 8))
    pump = Vector((xf - 0.13, 0.0, zc + 0.30))
    out += [K.box("injection_pump", (xf - 0.25, xf - 0.02), (-0.075, 0.075), (zc + 0.18, zc + 0.36), steel, 0.02),
            K.box("governor", (xf - 0.30, xf - 0.24), (-0.06, 0.06), (zc + 0.20, zc + 0.32), alu, 0.015),
            K.cyl("pump_drive", (xf - 0.02, 0, zc + 0.27), (xf + 0.02, 0, zc + 0.27), 0.05, cast, 14)]
    for k, p in enumerate(inj_points):
        a = Vector((pump.x - 0.10 + 0.03 * (k % 4), (0.03 if k < 4 else -0.03), pump.z + 0.06))
        out.append(K.tube("injector_line", [tuple(a), tuple(a + Vector((0, 0, 0.05))), tuple((a + p) / 2 + Vector((0, 0, 0.06))), tuple(p)], 0.0045, steel, 6))
    # front: fan on the water pump, crank pulley, belts, alternator high on the left, brake compressor on the right
    fan_c = Vector((xf + 0.10, 0.0, zc + 0.20))
    out += [K.cyl("water_pump", (xf + 0.05, 0, zc + 0.20), (xf + 0.10, 0, zc + 0.20), 0.075, cast, 18),
            K.cyl("fan_hub", (xf + 0.10, 0, zc + 0.20), (xf + 0.16, 0, zc + 0.20), 0.07, dark, 16),
            K.cyl("crank_pulley", (xf + 0.05, 0, zc), (xf + 0.09, 0, zc), 0.12, dark, 24),
            K.tube("belt", [(xf + 0.07, 0.0, zc - 0.125), (xf + 0.07, 0.13, zc), (xf + 0.07, 0.30, zc + 0.36), (xf + 0.07, 0.0, zc + 0.27), (xf + 0.07, -0.12, zc)], 0.008, hose, 6, closed=True),
            K.cyl("alternator", (xf - 0.18, 0.30, zc + 0.36), (xf + 0.04, 0.30, zc + 0.36), 0.085, alu, 18),
            K.cyl("alt_pulley", (xf + 0.04, 0.30, zc + 0.36), (xf + 0.08, 0.30, zc + 0.36), 0.04, dark, 12),
            K.box("compressor", (xr + 0.02, xr + 0.24), (-0.32, -0.18), (zc + 0.30, zc + 0.46), cast, 0.03),
            K.tube("compressor_line", [(xr + 0.13, -0.25, zc + 0.46), (xr + 0.10, -0.22, zc + 0.55), (xr - 0.10, -0.32, zc + 0.40)], 0.012, steel, 8)]
    for k in range(6):          # fan blades, slightly pitched
        a = 2 * math.pi * k / 6
        blade = K.box("blade", (-0.012, 0.012), (-0.045, 0.045), (0.07, 0.30), plastic, 0.006)          # radial along +Z
        blade.data.transform(K.rot_about((0, 0, 0), (0, 0, 1), math.radians(20)))                      # pitched
        blade.data.transform(K.rot_about((0, 0, 0), (1, 0, 0), a - math.pi / 2))                        # round the hub
        blade.data.transform(Matrix.Translation(fan_c + Vector((0.05, 0, 0))))
        out.append(blade)
    # sides: twin oil filters and the starter on the right, fuel filters and the dipstick on the left
    out += [K.cyl("oil_filter", (x, -0.33, zc - 0.10), (x, -0.33, zc + 0.12), 0.06, accent, 16) for x in (xf - 0.20, xf - 0.36)]
    out += [K.box("filter_head", (xf - 0.44, xf - 0.12), (-0.30, -0.26), (zc + 0.10, zc + 0.16), cast, 0.01),
            K.cyl("starter", (xr + 0.02, -0.26, zc - 0.10), (xr + 0.30, -0.26, zc - 0.10), 0.065, dark, 16),
            K.cyl("starter_solenoid", (xr + 0.10, -0.26, zc - 0.01), (xr + 0.26, -0.26, zc - 0.01), 0.035, steel, 12)]
    out += [K.cyl("fuel_filter", (x, 0.33, zc - 0.05), (x, 0.33, zc + 0.15), 0.045, steel, 14) for x in (xr + 0.30, xr + 0.42)]
    out += [K.tube("dipstick", [(xr + 0.50, 0.27, zc - 0.05), (xr + 0.48, 0.32, zc + 0.30), (xr + 0.46, 0.33, zc + 0.42)], 0.006, steel, 6),
            K.lathe("dip_ring", [(-0.008, 0.0), (-0.006, 0.02), (0.006, 0.02), (0.008, 0.0)], accent, origin=(xr + 0.46, 0.33, zc + 0.43), axis=(0, 0, 1), seg=12),
            K.cyl("oil_filler", (xf - 0.05, 0.20, zc + 0.30), (xf - 0.05, 0.20, zc + 0.36), 0.03, accent, 14)]
    # coolant out of the front of the V to the radiator hose, the heater hoses back to the bulkhead
    out += [K.box("thermostat_housing", (xf - 0.04, xf + 0.06), (-0.06, 0.06), (zc + 0.42, zc + 0.50), cast, 0.015),
            K.tube("top_hose", [(xf + 0.06, 0, zc + 0.46), (xf + 0.20, 0, zc + 0.48)], 0.028, hose, 12),
            K.tube("heater_hose", [(xr + 0.20, 0.10, zc + 0.45), (xr + 0.05, 0.14, zc + 0.56), (xr - 0.15, 0.20, zc + 0.60)], 0.014, hose, 8)]
    return out


def v12_aircooled(xf, xr, zc, mats, bore_pitch=0.165, vee=75.0):
    cast, alu, steel, dark, plastic, hose, accent = (mats[k] for k in ("cast", "alu", "steel", "dark", "plastic", "hose", "accent"))
    out = []
    n = 6
    x0 = xr + 0.05
    out += [K.box("crankcase", (xr, xf), (-0.23, 0.23), (zc - 0.13, zc + 0.12), alu, 0.03),
            K.box("sump", (xr + 0.10, xf - 0.10), (-0.18, 0.18), (zc - 0.22, zc - 0.12), alu, 0.03),
            K.box("front_cover", (xf, xf + 0.05), (-0.25, 0.25), (zc - 0.14, zc + 0.22), alu, 0.03),
            K.lathe("flywheel_housing", [(0.0, 0.29), (-0.06, 0.30), (-0.12, 0.26)], alu, origin=(xr, 0, zc), axis=(1, 0, 0), seg=28)]
    # a finned barrel: a lathe of alternating fin and root radii along the bore
    fins = []
    for k in range(13):
        a = 0.012 * k
        fins += [(a, 0.060), (a + 0.002, 0.082), (a + 0.006, 0.082), (a + 0.008, 0.060)]
    for s in (1, -1):
        Mb = _bank_matrix(zc, -s * vee / 2)
        off = 0.0 if s > 0 else bore_pitch * 0.2
        bank = []
        for i in range(n):
            xm = x0 + off + bore_pitch * (i + 0.5)
            base = zc + 0.13
            bank.append(K.lathe("barrel", fins, cast, origin=(xm, 0, base), axis=(0, 0, 1), seg=20, smooth=0))
            top = base + 0.158
            head = [K.box("head", (xm - 0.072, xm + 0.072), (-0.085, 0.085), (top, top + 0.05), alu, 0.01)]
            head += [K.box("head_fin", (xm - 0.075, xm + 0.075), (-0.088, 0.088), (top + 0.05 + 0.014 * k, top + 0.055 + 0.014 * k), alu, 0.002) for k in range(5)]
            head += [K.box("rocker_box", (xm - 0.055, xm + 0.055), (-0.06, 0.06), (top + 0.12, top + 0.16), cast, 0.012),
                     K.cyl("injector", (xm, -s * 0.07, top + 0.05), (xm, -s * 0.09, top + 0.11), 0.010, steel, 8),
                     K.tube("exhaust_port", [(xm, s * 0.08, top + 0.03), (xm, s * 0.14, top + 0.01)], 0.022, steel, 10)]
            bank += head
        bank.append(K.tube("exhaust_manifold", [(x0 + off - 0.03, s * 0.15, zc + 0.30), (x0 + off + bore_pitch * n + 0.03, s * 0.15, zc + 0.30)], 0.034, steel, 12))
        # the air duct over the inboard side of the bank: sheet steel from the blower, open where the fins breathe
        bank.append(K.box("air_duct", (x0 + off - 0.02, x0 + off + bore_pitch * n), (-0.13, -0.03) if s > 0 else (0.03, 0.13), (zc + 0.29, zc + 0.47), dark, 0.01))
        out += [_put(b, Mb) for b in bank]
        md = Mb @ Vector((x0 + off - 0.03, s * 0.15, zc + 0.30))
        out.append(K.tube("downpipe", [tuple(md), tuple(md + Vector((-0.10, s * 0.03, -0.12))), (xr - 0.25, s * 0.26, zc - 0.05)], 0.036, steel, 12))
    # the blower: a big axial fan in a drum at the front of the V, a belt down to the crank
    bc = Vector((xf - 0.10, 0.0, zc + 0.48))
    out += [K.cyl("blower_drum", tuple(bc - Vector((0.18, 0, 0))), tuple(bc + Vector((0.10, 0, 0))), 0.20, dark, 28),
            K.lathe("blower_intake", [(0.0, 0.20), (0.04, 0.22), (0.07, 0.235)], dark, origin=tuple(bc + Vector((0.10, 0, 0))), axis=(1, 0, 0), seg=28, close_ends=False),
            K.cyl("blower_hub", tuple(bc + Vector((0.05, 0, 0))), tuple(bc + Vector((0.13, 0, 0))), 0.06, alu, 16),
            K.box("blower_plenum", (xr + 0.10, xf - 0.26), (-0.16, 0.16), (zc + 0.36, zc + 0.56), dark, 0.03)]
    for k in range(9):
        a = 2 * math.pi * k / 9
        out.append(K.tube("blower_blade", [tuple(bc + Vector((0.09, 0.06 * math.cos(a), 0.06 * math.sin(a)))), tuple(bc + Vector((0.07, 0.185 * math.cos(a + 0.25), 0.185 * math.sin(a + 0.25))))], 0.010, alu, 6))
    out += [K.cyl("crank_pulley", (xf + 0.05, 0, zc), (xf + 0.09, 0, zc), 0.11, dark, 24),
            K.tube("blower_belt", [(xf + 0.07, 0.0, zc - 0.115), (xf + 0.07, 0.10, zc + 0.05), (xf + 0.07, 0.05, zc + 0.48), (xf + 0.07, -0.05, zc + 0.48), (xf + 0.07, -0.10, zc + 0.05)], 0.008, hose, 6, closed=True),
            K.cyl("alternator", (xf - 0.15, -0.27, zc + 0.20), (xf + 0.06, -0.27, zc + 0.20), 0.08, alu, 18),
            K.box("injection_pump", (xr + 0.10, xr + 0.50), (-0.07, 0.07), (zc + 0.13, zc + 0.30), steel, 0.02),
            K.box("oil_cooler", (xf - 0.30, xf - 0.04), (-0.15, 0.15), (zc + 0.57, zc + 0.64), alu, 0.01),
            K.cyl("oil_filler", (xr + 0.20, 0.18, zc + 0.20), (xr + 0.20, 0.18, zc + 0.27), 0.03, accent, 14),
            K.cyl("starter", (xr + 0.02, 0.24, zc - 0.08), (xr + 0.30, 0.24, zc - 0.08), 0.065, dark, 16),
            K.tube("intake_pipe", [(xr + 0.15, 0.0, zc + 0.56), (xr - 0.05, 0.0, zc + 0.62), (xr - 0.30, 0.10, zc + 0.62)], 0.06, hose, 14)]
    return out
