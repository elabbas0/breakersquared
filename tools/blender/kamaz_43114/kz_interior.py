"""Cab interior of the KamAZ-43114 for the first-person view.

No interior drawing or photo was available (the reference sheets show the outside only), so this follows the
general layout of this cab family and is APPROXIMATE: dashboard with a hooded instrument cluster in front of
the driver, switch bank, centre heater panel, glove box, engine cover between the seats, floor gear lever,
pneumatic parking-brake valve, sleeper berth behind the seats. Everything is sized to the measured cab shell.

Game-facing bones: `steering_wheel`, `needle_*` (gauge needles), `stalk_turn`, `stalk_wiper`, `gear_lever`,
`handbrake`, `pedal_*`, `window_crank_L/R`, `visor_L/R`, `glovebox_lid`.
"""
import math
import os

from mathutils import Vector

import kz_common as K


def build(g):
    rig, add, pb, tumble, M = g.rig, g.add, g.pb, g.tumble, K.material
    HW = g.CAB_HALF_W - g.WALL            # inner half-width at the belt
    XR = g.CAB_REAR + g.WALL              # inner rear wall
    TEXDIR = os.path.join(g.OUT, "textures")
    os.makedirs(TEXDIR, exist_ok=True)

    VINYL = M("int_vinyl_black", (0.028, 0.027, 0.026), 0.50, mud=0, bump=0.25, bump_scale=420, dirt=0.3)
    DASH = M("int_dash_plastic", (0.045, 0.045, 0.047), 0.58, mud=0, bump=0.10, bump_scale=600, dirt=0.3)
    PANEL = M("int_dash_insert", (0.105, 0.105, 0.10), 0.5, mud=0, bump=0.1, bump_scale=500, dirt=0.4)
    TRIM = M("int_trim_grey", (0.30, 0.30, 0.275), 0.62, mud=0, bump=0.15, bump_scale=300, dirt=0.5)
    LINER = M("int_headliner", (0.42, 0.41, 0.37), 0.8, mud=0, bump=0.3, bump_scale=900, dirt=0.3)
    MAT = M("int_floor_rubber", (0.02, 0.02, 0.021), 0.7, mud=0.9, mud_top=1.9, mud_pow=1.0, dirt=0.6, bump=0.3, bump_scale=120)
    CLOTH = M("int_seat_cloth", (0.075, 0.068, 0.060), 0.9, mud=0, bump=0.6, bump_scale=1400, dirt=0.4)
    METAL = M("int_metal", (0.33, 0.33, 0.32), 0.38, metal=0.9, mud=0, dirt=0.4)
    KNOB = M("int_knob", (0.015, 0.015, 0.016), 0.35, mud=0)
    BLANKET = M("int_blanket", (0.12, 0.16, 0.13), 0.95, mud=0, bump=0.7, bump_scale=900)
    REDP = M("int_red", (0.45, 0.02, 0.015), 0.4, mud=0, dirt=0.3)
    LAMPS = [M(f"int_tell_{n}", c, 0.3, mud=0, emission=(c, 0.25)) for n, c in
             (("red", (0.6, 0.03, 0.02)), ("amber", (0.7, 0.32, 0.02)), ("green", (0.05, 0.45, 0.08)), ("blue", (0.05, 0.15, 0.6)))]

    # ------------------------------------------------------------------ floor, engine cover, sleeper
    floor = [K.box("f", (0.70, 1.205), (-HW + 0.01, HW - 0.01), (1.225, 1.248), MAT),            # foot wells
             K.box("f", (XR, 0.70), (0.31, HW - 0.01), (1.565, 1.588), MAT),                    # raised floor over the arches, either side of the engine cover
             K.box("f", (XR, 0.70), (-HW + 0.01, -0.31), (1.565, 1.588), MAT),
             K.box("riser", (0.685, 0.705), (-HW + 0.01, HW - 0.01), (1.245, 1.588), MAT),      # step between them
             K.box("pedal_box", (1.07, 1.222), (0.36, 0.90), (1.47, 1.53), DASH, 0.006)]
    for y0 in (-0.98, 0.42):           # ribbed mats in the foot wells
        for k in range(9):
            floor.append(K.box("rib", (0.74 + k * 0.05, 0.765 + k * 0.05), (y0, y0 + 0.56), (1.247, 1.256), MAT))
    add(K.join("cab_interior", floor), "cab")
    # The engine cover: a hollow vinyl hump over the engine, its top a lid hinged at the back that lifts for a look
    # at the engine (the bone `engine_lid`).
    hump = K.prism("h", [(XR, 1.585), (XR, 1.82), (0.55, 1.82), (0.86, 1.70), (1.00, 1.50), (1.00, 1.245), (0.70, 1.245), (0.70, 1.585)], -0.33, 0.33, VINYL, axis="y", bev=0.035, seg=3)
    g.boolean(hump, K.box("hollow", (XR + 0.03, 0.97), (-0.30, 0.30), (1.20, 1.79), VINYL))
    g.boolean(hump, K.box("opening", (-0.145, 0.52), (-0.29, 0.13), (1.70, 1.90), VINYL))      # ahead of the sleeper bunk, clear of the levers on the driver's side
    hump.name = hump.data.name = "int_engine_cover"
    add(hump, "cab")
    LID_X = (-0.14, 0.515)
    rig.bone("engine_lid", (LID_X[0], -0.08, 1.82), "cab", axis=(0, 1, 0), limits=dict(open_deg=(-75, 0)), note="engine cover lid: hinged along its rear edge, the front lifts")
    add(K.join("int_engine_lid", [K.box("lid", LID_X, (-0.285, 0.125), (1.795, 1.822), VINYL, 0.008),
                                  K.box("pad", (LID_X[0] + 0.02, LID_X[1] - 0.02), (-0.27, 0.11), (1.815, 1.835), VINYL, 0.012),
                                  K.box("tray", (0.08, 0.40), (-0.22, 0.02), (1.833, 1.852), DASH, 0.008),
                                  K.box("latch", (LID_X[1] - 0.03, LID_X[1] + 0.005), (-0.05, 0.05), (1.80, 1.84), METAL, 0.004),
                                  K.box("hinge", (LID_X[0] - 0.01, LID_X[0] + 0.03), (-0.25, 0.09), (1.815, 1.826), METAL)]), "engine_lid")
    bunk = K.join("int_sleeper", [
        K.box("base", (XR, -0.16), (-HW + 0.01, HW - 0.01), (1.585, 1.80), TRIM, 0.01),
        K.box("mattress", (XR + 0.01, -0.17), (-HW + 0.03, HW - 0.03), (1.80, 1.89), CLOTH, 0.03, 3),
        K.box("pillow", (XR + 0.03, -0.22), (-HW + 0.06, -HW + 0.50), (1.885, 1.96), LINER, 0.035, 3),
        K.transform(K.box("blanket", (XR + 0.03, -0.20), (0.25, 0.95), (1.888, 1.93), BLANKET, 0.02, 3), K.rot_about((-0.4, 0.6, 1.9), (0, 0, 1), math.radians(4)))])
    add(bunk, "cab")

    # ------------------------------------------------------------------ trims and headliner
    trims = [K.box("headliner", (XR + 0.01, 0.84), (-0.94, 0.94), (2.842, 2.862), LINER),
             K.box("rear", (XR, XR + 0.014), (-HW + 0.03, HW - 0.03), (1.90, 2.62), TRIM),
             K.box("dome_base", (0.04, 0.22), (-0.07, 0.07), (2.836, 2.845), DASH, 0.003)]
    for s in (1, -1):
        trims.append(tumble(K.box("side", (XR + 0.01, 0.03), (s * (HW - 0.014), s * HW), (1.86, 2.02), TRIM)))            # below the sleeper window
        trims.append(tumble(K.box("bpillar", (-0.19, 0.035), (s * (HW - 0.014), s * HW), (2.02, 2.60), TRIM)))            # between door and sleeper window
        trims.append(tumble(K.box("cant", (XR + 0.01, 0.84), (s * (HW - 0.03), s * HW), (2.60, 2.66), TRIM)))             # cant rail above the doors
        trims.append(K.box("kick", (0.70, 1.20), (s * (HW - 0.012), s * HW), (1.25, 1.56), TRIM))                         # foot-well side
    trim_ob = K.join("int_trims", trims)
    add(trim_ob, "cab")
    g.box_lamp("dome", (0.05, 0.21), (-0.06, 0.06), (2.806, 2.838), g.GLASS_LAMP, pb(trim_ob), (0, 0, -1))
    # overhead shelf above the windscreen with the radio slot; sun visors on their own bones
    shelf = tumble(K.join("int_overhead_shelf", [
        K.prism("s", [(0.86, 2.70), (0.86, 2.845), (0.60, 2.845), (0.60, 2.775), (0.70, 2.70)], -0.92, 0.92, TRIM, axis="y", bev=0.012),
        K.box("radio", (0.596, 0.604), (-0.10, 0.10), (2.785, 2.835), DASH, 0.003),
        K.box("grille", (0.596, 0.604), (0.40, 0.64), (2.785, 2.835), DASH, 0.003),
        K.box("grille", (0.596, 0.604), (-0.64, -0.40), (2.785, 2.835), DASH, 0.003)]))
    add(shelf, "cab")
    for s, sn in ((1, "L"), (-1, "R")):
        vb = f"visor_{sn}"
        rig.bone(vb, (0.71, s * 0.48, 2.695), "cab", axis=(0, 1, 0), limits=dict(fold_deg=(-95, 0)), note="hinged along its top edge; folds down towards the screen")
        vis = K.join(f"int_visor_{sn}", [K.box("v", (0.46, 0.70), (s * 0.16, s * 0.80), (2.672, 2.690), VINYL, 0.006),
                                         K.tube("rod", [(0.705, s * 0.14, 2.70), (0.705, s * 0.82, 2.70)], 0.006, METAL, 6)])
        add(vis, vb)

    # ------------------------------------------------------------------ dashboard
    # Character taken from the user's photo of this cab family: flat black metal dash, a framed rectangular
    # instrument panel with small white-faced gauges and rows of square tell-tales, square push switches, a
    # louvred grille, a padded bar with a sub-panel under it. Positions are estimated from that photo.
    import bpy
    from mathutils import Matrix
    CRINKLE = M("int_dash_crinkle", (0.018, 0.018, 0.019), 0.42, mud=0, bump=0.35, bump_scale=900, dirt=0.5, wear=0.5)
    CHROME = M("int_chrome", (0.75, 0.75, 0.74), 0.16, metal=1.0, mud=0, dirt=0.5)
    ICON = M("int_switch_icon", (0.62, 0.62, 0.58), 0.5, mud=0, emission=((0.6, 0.6, 0.55), 0.12))
    BTN = M("int_switch_cap", (0.05, 0.05, 0.052), 0.45, mud=0, dirt=0.4)
    RED_ON = M("int_tell_red_on", (0.7, 0.03, 0.02), 0.3, mud=0, emission=((1.0, 0.05, 0.03), 2.5))
    TELL_OFF = [M(f"int_tell_off_{k}", c, 0.25, mud=0, dirt=0.3) for k, c in enumerate(((0.10, 0.012, 0.01), (0.10, 0.06, 0.008), (0.012, 0.07, 0.02), (0.02, 0.03, 0.10), (0.09, 0.09, 0.08)))]

    dash = K.prism("dashboard", [(1.105, 1.74), (1.118, 2.045), (0.87, 2.098), (0.800, 2.090), (0.800, 1.895), (0.822, 1.86), (0.822, 1.765), (0.90, 1.74)],
                   -HW + 0.02, HW - 0.02, CRINKLE, axis="y", bev=0.010, seg=2)
    add(dash, "cab")
    FC = Vector((0.800, 0.66, 2.000))                       # reference point on the dash face, in front of the driver
    n = Vector((-1.0, 0.0, 0.0))                            # the face is flat and vertical
    r_ = Vector((0, -1, 0))                                 # driver's right
    up = Vector((0, 0, 1))

    def fp(a, b, d=0.0):
        return FC + r_ * a + up * b + n * d

    def fbox(name, a0, a1, b0, b1, d0, d1, mat, bev=0.0):
        vs = [tuple(fp(a, b, d)) for d in (d0, d1) for (a, b) in ((a0, b0), (a1, b0), (a1, b1), (a0, b1))]
        ob = K.mesh_obj(name, vs, [(0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)], mat)
        if bev:
            K.bevel(ob, bev, 2)
        return ob

    def fdisc(name, a, b, d0, d1, rad, mat, seg=20):
        return K.cyl(name, tuple(fp(a, b, d0)), tuple(fp(a, b, d1)), rad, mat, seg)

    bits = [K.box("under", (0.86, 1.10), (-0.36, 0.36), (1.50, 1.75), CRINKLE, 0.03),                         # heater box
            K.tube("hose", [(0.92, -0.20, 1.52), (0.95, -0.50, 1.45), (1.05, -0.80, 1.40)], 0.035, VINYL, 10),
            K.lathe("speaker", [(2.088, 0.0), (2.088, 0.055), (2.096, 0.055), (2.100, 0.045), (2.100, 0.0)], KNOB, origin=(0.95, 0.93, 0), axis=(0, 0, 1), seg=24),
            K.box("pad_bar", (0.772, 0.83), (-HW + 0.03, 0.335), (1.845, 1.897), VINYL, 0.018, 3)]              # padded bar, cluster to passenger door
    for k in range(4):         # demister slots along the screen
        y0 = -0.86 + k * 0.50
        bits.append(K.box("vent", (0.97, 1.05), (y0, y0 + 0.26), (2.060, 2.068 + 0.03), KNOB))
    # ---- switch panel to the right of the instruments: square push switches in two rows, one below, a red button
    bits.append(fbox("switch_panel", 0.345, 0.615, -0.092, 0.085, 0.0, 0.004, PANEL, 0.003))
    sw = [(0.385 + c * 0.058, 0.048 - r * 0.058) for r in range(2) for c in range(4)] + [(0.559, -0.066)]
    SWITCHES = ("lights", "fog", "drive_lamps", "hazard", "wiper", "diff_lock", "low_range", "dome", "search")
    switch_objs = []
    for k, (a, b) in enumerate(sw):
        cap = fbox("btn", a - 0.021, a + 0.021, b - 0.021, b + 0.021, 0.003, 0.014, BTN, 0.003)
        icon = fbox("icon", a - 0.010, a + 0.010, b - 0.009, b + 0.009, 0.014, 0.0148, ICON if SWITCHES[k] != "hazard" else LAMPS[1])
        switch_objs.append(K.join(f"switch_{SWITCHES[k]}", [cap, icon]))
    switch_objs.append(K.join("switch_starter", [fdisc("b", 0.388, -0.066, 0.003, 0.016, 0.014, REDP, 16)]))
    bits.append(fdisc("red_button_ring", 0.388, -0.066, 0.003, 0.008, 0.019, CHROME, 16))
    # ---- louvred grille
    bits.append(fbox("grille_frame", 0.655, 0.765, -0.075, 0.075, 0.0, 0.006, KNOB, 0.003))
    for k in range(9):
        a = 0.667 + k * 0.0108
        bits.append(fbox("slat", a, a + 0.005, -0.066, 0.066, 0.005, 0.012, CRINKLE))
    # ---- sub-panel under the padded bar: small air gauges, toggles, a ball knob, an instruction plate
    bits.append(K.box("sub_panel", (0.812, 0.83), (-0.58, 0.30), (1.768, 1.842), PANEL, 0.004))
    for k, y in enumerate((0.10, 0.04, -0.02)):
        bits.append(K.cyl("toggle_nut", (0.812, y, 1.805), (0.804, y, 1.805), 0.011, CHROME, 6))
        bits.append(K.tube("toggle", [(0.806, y, 1.805), (0.782, y, 1.805 + (0.012 if k % 2 else -0.012))], 0.004, CHROME, 6))
    bits += [K.tube("knob_stem", [(0.812, 0.22, 1.805), (0.775, 0.22, 1.805)], 0.006, METAL, 6),
             K.lathe("knob_ball", [(-0.024, 0.0), (-0.02, 0.014), (-0.008, 0.023), (0.008, 0.023), (0.02, 0.014), (0.024, 0.0)], KNOB, origin=(0.762, 0.22, 1.805), axis=(1, 0, 0), seg=16),
             K.cyl("pull", (0.822, 0.95, 1.80), (0.76, 0.95, 1.80), 0.007, METAL, 8), K.cyl("pull", (0.765, 0.95, 1.80), (0.745, 0.95, 1.80), 0.020, REDP, 12),      # engine stop
             K.cyl("pull", (0.822, 1.01, 1.80), (0.76, 1.01, 1.80), 0.007, METAL, 8), K.cyl("pull", (0.765, 1.01, 1.80), (0.745, 1.01, 1.80), 0.020, KNOB, 12),      # hand throttle
             K.cyl("ignition", (0.822, 0.27, 1.805), (0.800, 0.27, 1.805), 0.017, CHROME, 16)]
    switch_objs_late = [K.box("switch_ignition", (0.776, 0.802), (0.267, 0.273), (1.79, 1.82), METAL)]
    add(K.join("dashboard_fittings", bits), pb(dash))
    for so in switch_objs + switch_objs_late:
        add(so, pb(dash), sub=True)
    label = K.image_quad("int_plate_label", [(0.8115, y, z) for y, z in ((-0.30, 1.778), (-0.46, 1.778), (-0.46, 1.832), (-0.30, 1.832))], K.plate_texture(os.path.join(TEXDIR, "plate_label.png"), "label"))
    add(label, pb(dash), sub=True)
    # ---- glove box: lid with the long recessed pull and the shift-pattern plate
    rig.bone("glovebox_lid", tuple(fp(1.14, -0.092)), "cab", axis=(0, 1, 0), limits=dict(open_deg=(0, 80)), note="hinged along its bottom edge")
    lid = [fbox("lid", 0.80, 1.52, -0.092, 0.080, 0.0, 0.006, PANEL, 0.003),
           fbox("recess", 0.83, 1.49, 0.018, 0.058, 0.004, 0.0075, KNOB),
           fbox("pull", 0.85, 1.47, 0.030, 0.046, 0.006, 0.020, CRINKLE, 0.004)]
    gp = K.image_quad("int_plate_gears", [tuple(fp(a, b, 0.0068)) for a, b in ((1.32, -0.078), (1.40, -0.078), (1.40, 0.002), (1.32, 0.002))], K.plate_texture(os.path.join(TEXDIR, "plate_gears.png"), "gears"))
    add(K.join("int_glovebox_lid", lid), "glovebox_lid")
    add(gp, "glovebox_lid", sub=True)

    # ------------------------------------------------------------------ instrument panel
    panel = [fbox("plate", -0.290, 0.290, -0.108, 0.088, 0.0, 0.003, KNOB)]
    for (a0, a1, b0, b1) in ((-0.298, 0.298, 0.088, 0.098), (-0.298, 0.298, -0.118, -0.108), (-0.298, -0.288, -0.118, 0.098), (0.288, 0.298, -0.118, 0.098)):
        panel.append(fbox("frame", a0, a1, b0, b1, 0.0, 0.012, CRINKLE, 0.003))        # raised surround
    panel.append(fbox("brow", -0.300, 0.300, 0.098, 0.106, 0.0, 0.040, CRINKLE, 0.004))  # short anti-glare lip
    panel.append(fbox("tell_bar_l", -0.272, -0.118, 0.052, 0.080, 0.002, 0.008, CRINKLE, 0.002))
    panel.append(fbox("tell_bar_r", 0.018, 0.182, 0.040, 0.076, 0.002, 0.008, CRINKLE, 0.002))
    add(K.join("instrument_cluster", panel), pb(dash))
    TELL_L = ("turn_left", "turn_right", "high_beam", "lights", "diff_lock", "low_range", "oil", "charge")       # left strip
    TELL_R = ("coolant", "air_front", "air_rear", "park_brake", "stop")                                              # right row
    TELL_COL = dict(turn_left=2, turn_right=2, high_beam=3, lights=2, diff_lock=1, low_range=1, oil=0, charge=0, coolant=0, air_front=0, air_rear=0, park_brake=0, stop=0)
    LIT_AT_REST = ("oil", "charge", "air_front", "air_rear", "park_brake")      # key on, engine off, air tanks empty: as in the photo
    for k, nm in enumerate(TELL_L):
        a = -0.262 + k * 0.0185
        add(fbox(f"bezel_tell_{nm}", a - 0.0085, a + 0.0085, 0.0575, 0.0745, 0.008, 0.0100, KNOB), pb(dash), sub=True)
        add(K.tell_face(f"tell_{nm}", nm, fp(a, 0.066, 0.0102), r_, up, 0.0150, 0.0150, TEXDIR), pb(dash), sub=True)      # its symbol, lit by the game
    for k, nm in enumerate(TELL_R):
        a = 0.038 + k * 0.031
        add(fbox(f"bezel_tell_{nm}", a - 0.0135, a + 0.0135, 0.0445, 0.0715, 0.008, 0.0110, KNOB), pb(dash), sub=True)
        add(K.tell_face(f"tell_{nm}", nm, fp(a, 0.058, 0.0112), r_, up, 0.024, 0.024, TEXDIR), pb(dash), sub=True)
    GAUGES = [  # bone, a, b, radius, light face, label, lo, hi, step, minor, red_from, unit, sweep, depth offset
        ("needle_fuel", -0.215, -0.005, 0.036, True, "FUEL", 0, 1, 0.5, 2, None, "", 180.0, 0.0),
        ("needle_coolant", -0.130, -0.005, 0.036, True, "TEMP", 40, 120, 40, 4, 105, "", 180.0, 0.0),
        ("needle_speed", -0.040, -0.050, 0.050, False, "", 0, 120, 20, 4, None, "km/h", 270.0, 0.0),
        ("needle_oil", 0.045, -0.070, 0.030, False, "OIL", 0, 10, 5, 5, None, "", 180.0, 0.0),
        ("needle_tacho", 0.150, -0.045, 0.052, False, "x100", 0, 30, 5, 5, 26, "RPM", 270.0, 0.0),
        ("needle_volt", 0.240, -0.070, 0.030, False, "VOLT", 16, 32, 8, 4, None, "", 180.0, 0.0),
        ("needle_air_front", 0.775, -0.195, 0.029, True, "AIR 1", 0, 10, 5, 5, None, "", 180.0, -0.012),
        ("needle_air_rear", 0.845, -0.195, 0.029, True, "AIR 2", 0, 10, 5, 5, None, "", 180.0, -0.012),
    ]
    faces, rings = [], []
    for bone, a, b, rad, light, label, lo, hi, step, minor, red, unit, sweep, dz in GAUGES:
        small = rad < 0.045
        path = K.dial_texture(os.path.join(TEXDIR, f"dial_{bone[7:]}.png"), label, lo, hi, step, minor, red, unit, size=256 if not small else 160,
                              numbers=True, sweep=sweep, light=light)
        faces.append(K.image_disc(f"dial_{bone[7:]}", fp(a, b, 0.0045 + dz), r_, up, rad, path, glow=0.12 if light else 0.3))
        rings.append(K.lathe("bezel", [(0.0, rad * 1.00), (0.010, rad * 1.00), (0.013, rad * 1.07), (0.010, rad * 1.14), (0.0, rad * 1.16)], CHROME,
                             origin=tuple(fp(a, b, 0.003 + dz)), axis=tuple(n), seg=36, close_ends=False))
        a0 = math.radians(90.0 + sweep / 2.0)                 # needle rests on the minimum mark
        d_ = r_ * math.cos(a0) + up * math.sin(a0)
        w_ = n.cross(d_).normalized()
        pc = fp(a, b, 0.009 + dz)
        L = rad * 0.84
        vs = [pc - d_ * (rad * 0.18) + w_ * 0.003, pc - d_ * (rad * 0.18) - w_ * 0.003, pc + d_ * L - w_ * 0.001, pc + d_ * L + w_ * 0.001]
        vs += [q + n * 0.0025 for q in vs]
        nd = K.mesh_obj(bone, [tuple(q) for q in vs], [(0, 1, 2, 3), (7, 6, 5, 4), (0, 4, 5, 1), (1, 5, 6, 2), (2, 6, 7, 3), (3, 7, 4, 0)], KNOB if light else g.RED)
        cap = K.cyl("cap", tuple(fp(a, b, 0.004 + dz)), tuple(fp(a, b, 0.013 + dz)), rad * 0.13, KNOB, 14)
        rig.bone(bone, tuple(pc), "cab", axis=tuple(n), limits=dict(sweep_deg=(-sweep, 0)),
                 note=f"gauge needle: rotate about `axis`; 0 = minimum ({lo:g}), -{sweep:g} deg = maximum ({hi:g})")
        add(K.join(bone + "_pointer", [nd, cap]), bone)
    add(K.join("instrument_faces", faces), pb(dash), sub=True)
    add(K.join("instrument_bezels", rings), pb(dash), sub=True)

    # ------------------------------------------------------------------ steering column, wheel, stalks
    SW_C, SW_TILT = Vector((0.600, 0.66, 2.060)), math.radians(24)
    ax = Vector((-math.sin(SW_TILT), 0, math.cos(SW_TILT)))       # column axis, pointing up and back towards the driver
    u = ax.cross(Vector((0, 1, 0))).normalized()                  # in the wheel plane, pointing down towards the driver
    v = Vector((0, 1, 0))
    col_low = SW_C - ax * 0.80
    col = K.join("steering_column", [K.cyl("c", tuple(col_low), tuple(SW_C - ax * 0.05), 0.024, METAL, 14),
                                     K.cyl("shroud", tuple(SW_C - ax * 0.26), tuple(SW_C - ax * 0.06), 0.045, CRINKLE, 20),
                                     K.box("bracket", (0.78, 0.90), (0.60, 0.72), (1.80, 1.87), CRINKLE, 0.01),
                                     K.box("floor_plate", (float(col_low.x) - 0.07, float(col_low.x) + 0.07), (0.59, 0.73), (1.245, 1.262), METAL, 0.004)])
    add(col, "cab")
    rig.bone("steering_wheel", tuple(SW_C), "cab", axis=tuple(ax), limits=dict(turn_deg=(-900, 900)), note="rotate about `axis`")
    RIM = 0.245
    ring = [tuple(SW_C + (u * math.cos(2 * math.pi * k / 56) + v * math.sin(2 * math.pi * k / 56)) * RIM) for k in range(56)]
    hub_c = SW_C - ax * 0.030
    wheel = [K.tube("rim", ring, 0.0135, KNOB, 12, closed=True),                        # thin hard rim
             K.lathe("hub", [(-0.06, 0.040), (-0.02, 0.052), (-0.004, 0.050)], KNOB, origin=tuple(SW_C), axis=tuple(ax), seg=24)]

    def slab(name, pts2d, z0, z1, mat, bev=0.004):
        """Prism in the wheel plane: pts2d are (along v = driver's left, along u = down towards the driver)."""
        ob = K.prism(name, pts2d, z0, z1, mat, axis="z", bev=bev)
        ob.data.transform(Matrix(((v.x, u.x, ax.x, SW_C.x), (v.y, u.y, ax.y, SW_C.y), (v.z, u.z, ax.z, SW_C.z), (0, 0, 0, 1))))
        return ob
    for sgn in (1, -1):        # two broad flat spokes, drooping a little towards the driver
        wheel.append(slab("spoke", [(sgn * 0.03, -0.036), (sgn * 0.03, 0.040), (sgn * (RIM - 0.004), 0.078), (sgn * (RIM - 0.004), 0.030)], -0.030, -0.014, KNOB))
    wheel.append(slab("pad", K.rounded_rect(0.215, 0.092, 0.022, 5, 0.0, 0.004), -0.024, 0.006, VINYL, 0.008))
    letters = []
    for k, ch in enumerate(g.BRAND):
        cu = bpy.data.curves.new("txt", "FONT")
        cu.body = ch; cu.size = 0.030; cu.extrude = 0.0015; cu.offset = 0.0006; cu.align_x = "CENTER"; cu.align_y = "CENTER"
        to = bpy.data.objects.new("txt", cu)
        bpy.context.scene.collection.objects.link(to)
        o = SW_C + v * (0.084 - k * 0.168 / (len(g.BRAND) - 1)) + u * 0.004 + ax * 0.0055         # read left to right by the driver
        to.matrix_world = Matrix(((-v.x, -u.x, ax.x, o.x), (-v.y, -u.y, ax.y, o.y), (-v.z, -u.z, ax.z, o.z), (0, 0, 0, 1)))   # x = driver's right, y = up the wheel, z = towards the driver
        bpy.context.view_layer.update()
        me = bpy.data.meshes.new_from_object(to.evaluated_get(bpy.context.evaluated_depsgraph_get()))
        me.transform(to.matrix_world)
        lo_ = bpy.data.objects.new("letter", me)
        bpy.context.scene.collection.objects.link(lo_)
        me.materials.append(VINYL)
        bpy.data.objects.remove(to, do_unlink=True)
        letters.append(lo_)
    add(K.join("steering_wheel_rim", wheel + letters), "steering_wheel")
    for nm, sgn in (("stalk_turn", 1), ("stalk_wiper", -1)):
        base = SW_C - ax * 0.13
        rig.bone(nm, tuple(base), "cab", axis=tuple(ax), limits=dict(flick_deg=(-12, 12)))
        tip = base + Vector((0, sgn * 0.19, 0)) + ax * 0.02
        add(K.join(nm + "_lever", [K.tube("s", [tuple(base + Vector((0, sgn * 0.035, 0))), tuple(tip)], 0.006, METAL, 8),
                                   K.cyl("k", tuple(tip - Vector((0, sgn * 0.03, 0))), tuple(tip + Vector((0, sgn * 0.012, 0))), 0.011, KNOB, 10)]), nm)

    # ------------------------------------------------------------------ gear lever, parking brake, pedals
    rig.bone("gear_lever", (0.50, 0.22, 1.80), "cab", axis=(0, 1, 0), limits=dict(tilt_deg=(-14, 14)), note="also tilts about X for the gate")
    add(K.join("gear_lever_stick", [K.tube("s", [(0.50, 0.22, 1.80), (0.47, 0.25, 2.00), (0.44, 0.28, 2.14)], 0.012, METAL, 8),       # plain rod, as in the photo
                                    K.lathe("boot", [(1.79, 0.06), (1.82, 0.055), (1.86, 0.03), (1.89, 0.018)], VINYL, origin=(0.50, 0.225, 0), axis=(0, 0, 1), seg=16, close_ends=False),
                                    K.lathe("knob", [(-0.036, 0.0), (-0.032, 0.018), (-0.018, 0.032), (0.0, 0.037), (0.018, 0.032), (0.032, 0.018), (0.036, 0.0)], KNOB,
                                            origin=(0.432, 0.288, 2.172), axis=(-0.21, 0.21, 0.95), seg=22)]), "gear_lever")
    rig.bone("handbrake", (0.22, 0.26, 1.84), "cab", axis=(0, 1, 0), limits=dict(pull_deg=(0, 40)), note="pneumatic parking-brake valve handle")
    add(K.join("handbrake_lever", [K.box("valve", (0.17, 0.27), (0.22, 0.30), (1.816, 1.875), METAL, 0.006),
                                   K.tube("h", [(0.22, 0.26, 1.87), (0.20, 0.26, 1.96)], 0.008, METAL, 8),
                                   K.cyl("k", (0.20, 0.235, 1.965), (0.20, 0.285, 1.965), 0.015, REDP, 12)]), "handbrake")
    for y, nm, wide in ((0.44, "clutch", 0.05), (0.60, "brake", 0.06), (0.82, "throttle", 0.04)):
        rig.bone(f"pedal_{nm}", (1.10, y, 1.50), "cab", axis=(0, 1, 0), limits=dict(press_deg=(0, 22)))
        pad_c = Vector((1.03, y, 1.345))
        pad = K.transform(K.box("p", (pad_c.x - 0.006, pad_c.x + 0.006), (y - wide, y + wide), (pad_c.z - (0.045 if nm != "throttle" else 0.085), pad_c.z + 0.045), MAT, 0.004),
                          K.rot_about(tuple(pad_c), (0, 1, 0), math.radians(-32)))
        add(K.join(f"pedal_{nm}_arm", [K.tube("a", [(1.10, y, 1.50), (1.075, y, 1.42), (1.035, y, 1.35)], 0.009, METAL, 6), pad]), f"pedal_{nm}")

    # ------------------------------------------------------------------ seats
    def seat(name, s, sprung):
        yc = s * 0.66
        parts = []
        if sprung:      # air-suspended driver's seat: box base, bellows, frame
            parts += [K.box("base", (0.10, 0.50), (yc - 0.19, yc + 0.19), (1.585, 1.63), DASH, 0.008),
                      K.lathe("bellows", [(1.625, 0.15), (1.645, 0.165), (1.665, 0.15), (1.685, 0.165), (1.705, 0.15), (1.725, 0.165), (1.74, 0.15)], VINYL, origin=(0.30, yc, 0), axis=(0, 0, 1), seg=20, close_ends=False),
                      K.box("frame", (0.07, 0.55), (yc - 0.23, yc + 0.23), (1.735, 1.765), DASH, 0.008),
                      K.tube("lever", [(0.50, yc + s * 0.24, 1.75), (0.58, yc + s * 0.26, 1.75)], 0.007, METAL, 6)]
        else:
            parts += [K.box("base", (0.10, 0.50), (yc - 0.21, yc + 0.21), (1.585, 1.765), DASH, 0.012)]
        parts += [K.box("cushion", (0.06, 0.57), (yc - 0.25, yc + 0.25), (1.76, 1.855), CLOTH, 0.04, 3),
                  K.box("bolster", (0.08, 0.56), (yc - 0.25, yc - 0.19), (1.80, 1.885), VINYL, 0.025, 3),
                  K.box("bolster", (0.08, 0.56), (yc + 0.19, yc + 0.25), (1.80, 1.885), VINYL, 0.025, 3)]
        tilt = K.rot_about((0.09, 0, 1.84), (0, 1, 0), math.radians(-12))
        back = [K.box("back", (-0.01, 0.10), (yc - 0.24, yc + 0.24), (1.82, 2.44), CLOTH, 0.045, 3),
                K.box("side", (0.02, 0.13), (yc - 0.25, yc - 0.20), (1.86, 2.36), VINYL, 0.025, 3),
                K.box("side", (0.02, 0.13), (yc + 0.20, yc + 0.25), (1.86, 2.36), VINYL, 0.025, 3),
                K.box("headrest", (0.0, 0.085), (yc - 0.13, yc + 0.13), (2.50, 2.66), VINYL, 0.035, 3),
                K.cyl("post", (0.04, yc - 0.07, 2.42), (0.04, yc - 0.07, 2.52), 0.007, METAL, 8), K.cyl("post", (0.04, yc + 0.07, 2.42), (0.04, yc + 0.07, 2.52), 0.007, METAL, 8)]
        parts += [K.transform(b, tilt) for b in back]
        return K.join(name, parts)
    add(seat("seat_driver", 1, True), "cab")
    add(seat("seat_passenger", -1, False), "cab")

    # ------------------------------------------------------------------ door furniture
    for s, sn in ((1, "L"), (-1, "R")):
        db = f"door_{sn}"
        yi = s * (HW - 0.012)                     # inner face of the door card
        inn = -s                                  # direction into the cab
        card = [K.box("armrest", (0.30, 0.78), (yi, yi + inn * 0.055), (1.845, 1.885), VINYL, 0.014, 3),
                K.box("pull", (0.34, 0.74), (yi + inn * 0.02, yi + inn * 0.05), (1.80, 1.85), DASH, 0.01),
                K.box("pocket", (0.18, 0.92), (yi, yi + inn * 0.035), (1.625, 1.74), TRIM, 0.008),
                K.box("handle_cup", (0.20, 0.32), (yi, yi + inn * 0.012), (1.94, 1.99), KNOB, 0.006),
                K.tube("handle", [(0.21, yi + inn * 0.012, 1.965), (0.24, yi + inn * 0.03, 1.965), (0.31, yi + inn * 0.03, 1.965)], 0.007, METAL, 6),
                K.box("lock", (0.10, 0.115), (yi + inn * 0.0, yi + inn * 0.012), (2.005, 2.03), KNOB)]
        add(K.join(f"int_door_card_{sn}", card), db, sub=True)
        wc = f"window_crank_{sn}"
        hubp = Vector((0.86, yi, 1.80))
        rig.bone(wc, tuple(hubp), db, axis=(0, s, 0), limits=dict(turn_deg=(-1800, 1800)))
        add(K.join(wc + "_handle", [K.cyl("hub", tuple(hubp), tuple(hubp + Vector((0, inn * 0.022, 0))), 0.02, METAL, 14),
                                    K.box("arm", (0.855 - 0.012, 0.855 + 0.012), (yi + inn * 0.016, yi + inn * 0.026), (1.80, 1.89), METAL, 0.003),
                                    K.cyl("knob", (0.855, yi + inn * 0.024, 1.88), (0.855, yi + inn * 0.058, 1.88), 0.012, KNOB, 12)]), wc)
    # fire extinguisher in the passenger foot well, first-aid box on the rear wall
    add(K.join("int_extinguisher", [K.lathe("b", [(1.25, 0.0), (1.25, 0.055), (1.52, 0.055), (1.56, 0.03), (1.60, 0.022), (1.60, 0.0)], REDP, origin=(0.80, -HW + 0.085, 0), axis=(0, 0, 1), seg=18),
                                    K.box("clip", (0.74, 0.86), (-HW + 0.012, -HW + 0.035), (1.38, 1.42), METAL),
                                    K.box("valve", (0.775, 0.84), (-HW + 0.07, -HW + 0.10), (1.60, 1.63), KNOB, 0.004)]), "cab")
    add(K.box("int_first_aid", (XR + 0.014, XR + 0.10), (-0.20, 0.10), (2.30, 2.50), M("int_white", (0.65, 0.65, 0.6), 0.5, mud=0, dirt=0.4), 0.01), "cab")

    # ------------------------------------------------------------------ lived in
    # Eyeball vents at the ends of the dash, a little fan on the dash top, the day's delivery notes on a clipboard,
    # curtains tied back either side of the sleeper.
    PAPER = M("int_paper", (0.78, 0.76, 0.68), 0.8, mud=0, dirt=0.5)
    CURTAIN = M("int_curtain", (0.30, 0.10, 0.06), 0.95, mud=0, bump=0.4, bump_scale=700)
    for s in (1, -1):
        c = Vector((0.80, s * (HW - 0.09), 2.00))
        add(K.join(f"int_vent_{'L' if s > 0 else 'R'}", [K.lathe("ring", [(0.0, 0.045), (-0.012, 0.045), (-0.016, 0.040), (-0.016, 0.030)], CRINKLE, origin=tuple(c), axis=(1, 0, 0), seg=20, close_ends=False),
                                                         K.lathe("ball", [(-0.002, 0.0), (-0.004, 0.022), (-0.012, 0.030), (-0.022, 0.022), (-0.024, 0.0)], KNOB, origin=tuple(c), axis=(1, 0, 0), seg=16),
                                                         K.box("vane", (c.x - 0.026, c.x - 0.020), (c.y - 0.022, c.y + 0.022), (c.z - 0.002, c.z + 0.002), CRINKLE)]), pb(dash))
    fc = Vector((0.93, -0.62, 2.09))                                   # the fan, on the passenger's half of the dash top
    cage = [K.tube("cage", [tuple(fc + Vector((0, 0.075 * math.cos(2 * math.pi * k / 16), 0.13 + 0.075 * math.sin(2 * math.pi * k / 16)))) for k in range(16)], 0.0025, METAL, 4, closed=True) for _ in (0,)]
    cage += [K.tube("cage", [tuple(fc + Vector((dx, 0.075 * math.cos(2 * math.pi * k / 16), 0.13 + 0.075 * math.sin(2 * math.pi * k / 16)))) for k in range(16)], 0.0020, METAL, 4, closed=True) for dx in (-0.03, 0.03)]
    cage += [K.tube("spoke", [tuple(fc + Vector((-0.03, 0, 0.13))), tuple(fc + Vector((-0.03, 0.075 * math.cos(a), 0.13 + 0.075 * math.sin(a))))], 0.0018, METAL, 4) for a in (0.3, 1.9, 3.5, 5.1)]
    blades = [K.transform(K.box("blade", (-0.004, 0.004), (-0.012, 0.012), (0.012, 0.065), KNOB, 0.003), K.rot_about((0, 0, 0), (1, 0, 0), a)) for a in (0.0, 2.09, 4.19)]
    for b in blades:
        b.data.transform(Matrix.Translation(fc + Vector((0, 0, 0.13))))
    add(K.join("int_dash_fan", cage + blades + [K.cyl("base", tuple(fc), tuple(fc + Vector((0, 0, 0.012))), 0.05, KNOB, 16),
                                                K.cyl("stem", tuple(fc), tuple(fc + Vector((0, 0, 0.10))), 0.008, METAL, 8),
                                                K.cyl("motor", tuple(fc + Vector((0.055, 0, 0.13))), tuple(fc + Vector((0.005, 0, 0.13))), 0.030, KNOB, 14)]), pb(dash))
    cb = Vector((0.96, -0.18, 2.082))
    clip = [K.box("board", (cb.x - 0.12, cb.x + 0.12), (cb.y - 0.09, cb.y + 0.09), (cb.z, cb.z + 0.006), TRIM, 0.003),
            K.box("clip", (cb.x + 0.07, cb.x + 0.11), (cb.y - 0.04, cb.y + 0.04), (cb.z + 0.006, cb.z + 0.016), METAL, 0.003)]
    clip += [K.transform(K.box("sheet", (cb.x - 0.11, cb.x + 0.105), (cb.y - 0.08, cb.y + 0.08), (cb.z + 0.006 + 0.0012 * k, cb.z + 0.0068 + 0.0012 * k), PAPER),
                         K.rot_about(tuple(cb), (0, 0, 1), math.radians(2.5 * k - 3))) for k in range(4)]
    add(K.join("int_clipboard", clip), pb(dash))
    for s in (1, -1):              # curtains on a rail along the front of the bunk, gathered at each side
        y0 = s * (HW - 0.03)
        folds = [(-0.165 + 0.012 * math.sin(k * 1.7), y0 - s * 0.012 * k) for k in range(14)]
        pts = [(x, y) for x, y in folds] + [(x - 0.012, y) for x, y in folds[::-1]]
        add(K.prism(f"int_curtain_{'L' if s > 0 else 'R'}", pts, 1.84, 2.62, CURTAIN, axis="z"), "cab")
        add(K.box(f"int_curtain_tie_{'L' if s > 0 else 'R'}", (-0.185, -0.145), (min(y0, y0 - s * 0.17), max(y0, y0 - s * 0.17)), (2.10, 2.13), CURTAIN, 0.008), "cab")
    add(K.tube("int_curtain_rail", [(-0.16, HW - 0.02, 2.63), (-0.16, -HW + 0.02, 2.63)], 0.008, METAL, 8), "cab")
