"""Beauty, rig and soft-tyre renders of the KamAZ-43114 (Cycles, CPU).

Usage: python render_kamaz.py <kamaz_43114.blend> <out_dir> <shot>[,<shot>...] [--spp 96] [--res 1600x1000]
       python render_kamaz.py <blend> <out_dir> list
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import bpy
from mathutils import Matrix, Vector, noise

import kz_common as K
import kz_pose

argv = sys.argv[1:]
BLEND, OUT, SHOTS = argv[0], argv[1], argv[2].split(",")
SPP = int(argv[argv.index("--spp") + 1]) if "--spp" in argv else 96
RES = tuple(int(v) for v in argv[argv.index("--res") + 1].split("x")) if "--res" in argv else (1600, 1000)
os.makedirs(OUT, exist_ok=True)

HDRI = os.environ.get("KZ_HDRI", "mud_road_4k")
HDRI_EV = {"mud_road_4k": 1.7, "muddy_autumn_forest_4k": 1.6, "overcast_soil_2k": 1.2, "lush_dirt_path_4k": 0.6}
WHEEL_XY = [(0.0, 1.005), (0.0, -1.005), (-3.34, 1.005), (-3.34, -1.005), (-4.66, 1.005), (-4.66, -1.005)]


# ----------------------------------------------------------------------------------------------- terrain
def flat(x, y):
    return 0.0


def make_rock(x0, y0, h, rx, ry):
    def f(x, y):
        d = ((x - x0) / rx) ** 2 + ((y - y0) / ry) ** 2
        if d >= 1.0:
            return 0.0
        return h * (1 - d) ** 0.75 * (1.0 + 0.10 * noise.noise(Vector((x * 6, y * 6, 3.1))))
    return f


def make_mud(placement, rut_depth=0.16, steer_deg=0.0):
    """Rolling wet ground with the ruts this truck has just cut: `placement` is the vehicle's world matrix."""
    inv = placement.inverted()

    def base(x, y):
        v = Vector((x * 0.11, y * 0.11, 0.0))
        z = 0.22 * noise.fractal(v, 1.0, 2.0, 4) + 0.035 * noise.noise(Vector((x * 1.3, y * 1.3, 7.0)))
        d = math.hypot(x, y)
        return z

    def f(x, y):
        z = base(x, y)
        p = inv @ Vector((x, y, 0.0))
        # ruts follow the tracks behind the front axle, and fade out in front of each front wheel
        for side in (1.005, -1.005):
            dy = abs(p.y - side)
            if dy < 0.42 and p.x < 0.55:
                prof = 1.0 if dy < 0.215 else max(0.0, 1.0 - (dy - 0.215) / 0.205) ** 1.5
                fade = 1.0 if p.x < 0.15 else max(0.0, 1.0 - (p.x - 0.15) / 0.40)
                depth = rut_depth * (0.75 if p.x > -2.7 else 1.0)          # the bogie digs a little deeper
                wob = 1.0 + 0.18 * noise.noise(Vector((p.x * 2.1, side, 1.0)))
                z -= depth * prof * fade * wob
            if 0.30 < dy < 0.62 and p.x < 0.60:                               # squeezed-out berms beside the ruts
                z += 0.045 * math.sin(math.pi * (dy - 0.30) / 0.32) * (1.0 + 0.5 * noise.noise(Vector((p.x * 3.0, p.y * 3.0, 4.0))))
        return z
    return f


TEX = os.path.expanduser(os.environ.get("KZ_TEXTURES", "~/refs/polyhaven"))     # CC0 Poly Haven HDRIs/textures (optional)


def build_ground(h, kind, centre=(0.0, 0.0)):
    """Grid mesh sampled from h(x, y): fine under the truck, coarser with distance, out to the horizon."""
    def axis(c, fine_lo, fine_hi, fine):
        vals, v = [], c - 500.0
        while v < c + 500.0:
            vals.append(v)
            d = 0.0 if fine_lo <= v - c <= fine_hi else min(abs(v - c - fine_lo), abs(v - c - fine_hi))
            v += fine if d == 0.0 else min(60.0, max(fine * 2, 0.22 * d))
        vals.append(c + 500.0)
        return vals
    cx, cy = centre
    if kind in ("close", "close_hard"):
        xs = axis(cx, -1.3, 1.3, 0.02); ys = axis(cy, -1.1, 1.1, 0.02)
    elif kind == "mud":
        xs = axis(cx, -8.5, 3.5, 0.045); ys = axis(cy, -3.0, 3.0, 0.045)
    else:
        xs = axis(cx, -1, 1, 4.0); ys = axis(cy, -1, 1, 4.0)
    verts = [(x, y, h(x, y)) for y in ys for x in xs]
    nx, ny = len(xs), len(ys)
    faces = [(j * nx + i, j * nx + i + 1, (j + 1) * nx + i + 1, (j + 1) * nx + i) for j in range(ny - 1) for i in range(nx - 1)]
    me = bpy.data.meshes.new("ground")
    me.from_pydata(verts, [], faces)
    for p in me.polygons:
        p.use_smooth = True
    ob = bpy.data.objects.new("ground", me)
    bpy.context.scene.collection.objects.link(ob)
    wet = kind in ("mud", "close")
    m = bpy.data.materials.new("ground_" + kind)
    m.use_nodes = True
    nt = m.node_tree
    b = nt.nodes["Principled BSDF"]
    N, L = nt.nodes.new, nt.links.new
    geo = N("ShaderNodeNewGeometry")
    big = N("ShaderNodeTexNoise"); big.inputs["Scale"].default_value = 0.35; big.inputs["Detail"].default_value = 6
    L(geo.outputs["Position"], big.inputs["Vector"])
    fine = N("ShaderNodeTexNoise"); fine.inputs["Scale"].default_value = 30.0; fine.inputs["Detail"].default_value = 6
    L(geo.outputs["Position"], fine.inputs["Vector"])
    name = "brown_mud_03"
    paths = {k: os.path.join(TEX, f"{name}_{sfx}.jpg") for k, sfx in (("d", "Diffuse"), ("r", "Rough"), ("n", "nor_gl"), ("h", "Displacement"))}
    bump = N("ShaderNodeBump"); bump.inputs["Strength"].default_value = 0.5; bump.inputs["Distance"].default_value = 0.03
    L(fine.outputs["Fac"], bump.inputs["Height"])
    if all(os.path.exists(v) for v in paths.values()):
        def img(path, non_color, scale):
            t = N("ShaderNodeTexImage"); t.image = bpy.data.images.load(path, check_existing=True)
            if non_color:
                t.image.colorspace_settings.name = "Non-Color"
            mp = N("ShaderNodeMapping"); mp.inputs["Scale"].default_value = (scale, scale, scale)
            mp.inputs["Rotation"].default_value = (0, 0, 0.6)
            L(geo.outputs["Position"], mp.inputs["Vector"]); L(mp.outputs["Vector"], t.inputs["Vector"])
            return t.outputs["Color"]
        def mixc(f, a_, b_):
            n = N("ShaderNodeMix"); n.data_type = "RGBA"
            ins = [i for i in n.inputs if i.type == "RGBA"]; fac = [i for i in n.inputs if i.name == "Factor" and i.type == "VALUE"][0]
            if isinstance(f, float): fac.default_value = f
            else: L(f, fac)
            for sock, v in zip(ins, (a_, b_)):
                if isinstance(v, tuple): sock.default_value = v
                else: L(v, sock)
            return [o for o in n.outputs if o.type == "RGBA"][0]
        c1, c2 = img(paths["d"], False, 0.42), img(paths["d"], False, 0.071)      # two scales hide the tiling
        col = mixc(big.outputs["Fac"], c1, c2)
        col = mixc(0.70 if wet else 0.15, col, (0.075, 0.045, 0.024, 1.0) if wet else (0.20, 0.16, 0.12, 1.0))
        L(col, b.inputs["Base Color"])
        rgh = N("ShaderNodeMapRange")
        rgh.inputs["To Min"].default_value = 0.45 if wet else 0.55; rgh.inputs["To Max"].default_value = 0.92 if wet else 0.95
        L(img(paths["r"], True, 0.42), rgh.inputs["Value"])
        if wet:   # standing water in the low spots and ruts
            sep = N("ShaderNodeSeparateXYZ"); L(geo.outputs["Position"], sep.inputs[0])
            low = N("ShaderNodeMapRange"); low.inputs["From Min"].default_value = -0.16; low.inputs["From Max"].default_value = -0.05
            low.inputs["To Min"].default_value = 0.12; low.inputs["To Max"].default_value = 1.0
            L(sep.outputs["Z"], low.inputs["Value"])
            mul = N("ShaderNodeMath"); mul.operation = "MULTIPLY"
            L(rgh.outputs["Result"], mul.inputs[0]); L(low.outputs["Result"], mul.inputs[1])
            L(mul.outputs[0], b.inputs["Roughness"])
        else:
            L(rgh.outputs["Result"], b.inputs["Roughness"])
        nm = N("ShaderNodeNormalMap"); nm.inputs["Strength"].default_value = 1.6 if wet else 0.9
        L(img(paths["n"], True, 0.42), nm.inputs["Color"])
        L(nm.outputs["Normal"], bump.inputs["Normal"])
        L(img(paths["h"], True, 0.42), bump.inputs["Height"])
        bump.inputs["Distance"].default_value = 0.05 if wet else 0.02
    else:
        b.inputs["Base Color"].default_value = (0.06, 0.045, 0.03, 1) if wet else (0.2, 0.19, 0.17, 1)
        b.inputs["Roughness"].default_value = 0.4 if wet else 0.85
    L(bump.outputs["Normal"], b.inputs["Normal"])
    me.materials.append(m)
    return ob


# ----------------------------------------------------------------------------------------------- scene
def setup(sun_elev=32.0, sun_rot=130.0, strength=1.0, exposure=-1.15):
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"
    sc.cycles.device = "CPU"
    sc.cycles.samples = SPP
    sc.cycles.use_adaptive_sampling = True
    sc.cycles.adaptive_threshold = 0.03
    sc.cycles.use_denoising = True
    sc.cycles.max_bounces = 6
    sc.cycles.transparent_max_bounces = 8
    sc.cycles.transmission_bounces = 6
    sc.cycles.caustics_reflective = False
    sc.cycles.caustics_refractive = False
    sc.render.resolution_x, sc.render.resolution_y = RES
    sc.render.resolution_percentage = 100
    sc.render.threads_mode = "AUTO"
    sc.render.image_settings.file_format = "PNG"
    sc.view_settings.view_transform = "AgX"
    try:
        sc.view_settings.look = "AgX - Medium High Contrast"
    except TypeError:
        pass
    sc.view_settings.exposure = exposure
    w = bpy.data.worlds.new("sky")
    w.use_nodes = True
    sc.world = w
    nt = w.node_tree
    bg = nt.nodes["Background"]
    hdr = os.path.join(TEX, HDRI + ".hdr")
    if os.path.exists(hdr):
        env = nt.nodes.new("ShaderNodeTexEnvironment")
        env.image = bpy.data.images.load(hdr, check_existing=True)
        mp = nt.nodes.new("ShaderNodeMapping"); tc = nt.nodes.new("ShaderNodeTexCoord")
        mp.inputs["Rotation"].default_value = (0, 0, math.radians(sun_rot))
        nt.links.new(tc.outputs["Generated"], mp.inputs["Vector"]); nt.links.new(mp.outputs["Vector"], env.inputs["Vector"])
        nt.links.new(env.outputs["Color"], bg.inputs["Color"])
        bg.inputs["Strength"].default_value = strength
        sc.view_settings.exposure = exposure + 1.15 + HDRI_EV.get(HDRI, 0.0)
    else:
        sky = nt.nodes.new("ShaderNodeTexSky")
        for t in ("MULTIPLE_SCATTERING", "NISHITA", "HOSEK_WILKIE"):
            try:
                sky.sky_type = t
                break
            except TypeError:
                continue
        try:
            sky.sun_elevation = math.radians(sun_elev)
            sky.sun_rotation = math.radians(sun_rot)
        except AttributeError:
            pass
        nt.links.new(sky.outputs[0], bg.inputs["Color"])
        bg.inputs["Strength"].default_value = 0.22 * strength
    return sc


def camera(pos, target, lens=50.0, dof=None):
    cam = bpy.data.cameras.new("cam")
    cam.lens = lens
    cam.clip_start = 0.05
    cam.clip_end = 2000
    ob = bpy.data.objects.new("cam", cam)
    bpy.context.scene.collection.objects.link(ob)
    d = Vector(target) - Vector(pos)
    ob.matrix_world = Matrix.Translation(pos) @ d.to_track_quat("-Z", "Y").to_matrix().to_4x4()
    if dof:
        cam.dof.use_dof = True
        cam.dof.focus_distance = d.length
        cam.dof.aperture_fstop = dof
    bpy.context.scene.camera = ob
    return ob


def hide_tilt(p, hide=True):
    col = bpy.data.collections.get("tilt")
    if col:
        col.hide_render = hide


def render(name):
    path = os.path.join(OUT, name + ".png")
    bpy.context.scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    print("rendered", path)


def stand(p, ground, pressure=None, **kw):
    p.settle(ground, pressure)
    rep = p.deform_tires(ground, pressure, **kw)
    p.apply()
    return rep


def add_cargo():
    """A few crates and drums on the platform so the open bed reads as a working hauler."""
    wood = K.material("crate_wood", (0.36, 0.25, 0.13), 0.75, dirt=0.4, bump=0.3, bump_scale=25)
    drum = K.material("drum_blue", (0.03, 0.10, 0.25), 0.45, dirt=0.4, wear=0.8)
    z = 1.525
    for (x, y, sx, sy, sz, rot) in ((-2.1, 0.45, 1.1, 0.9, 0.8, 4), (-2.2, -0.62, 0.9, 0.8, 0.6, -6), (-3.5, 0.0, 1.2, 1.6, 0.7, 2), (-3.45, 0.1, 0.8, 0.8, 0.55, 14)):
        zz = z if not (x == -3.45) else z + 0.7
        b = K.box("crate", (-sx / 2, sx / 2), (-sy / 2, sy / 2), (0, sz), wood, 0.012)
        b.matrix_world = Matrix.Translation((x, y, zz)) @ Matrix.Rotation(math.radians(rot), 4, "Z")
    for (x, y) in ((-4.9, 0.6), (-4.95, -0.05), (-5.5, 0.55), (-5.55, -0.45), (-4.85, -0.75)):
        K.lathe("drum", [(0.0, 0.0), (0.0, 0.285), (0.02, 0.292), (0.30, 0.292), (0.31, 0.30), (0.33, 0.292), (0.58, 0.292), (0.59, 0.30), (0.61, 0.292),
                         (0.86, 0.292), (0.88, 0.285), (0.88, 0.0)], drum, origin=(x, y, z), axis=(0, 0, 1), seg=28)


# ----------------------------------------------------------------------------------------------- shots
def studio(p, tilt=False, steer=0.0, cargo=False):
    hide_tilt(p, not tilt)
    p.steer(steer)
    stand(p, flat)
    build_ground(flat, "studio")
    if cargo:
        add_cargo()


def shot_front34(p):
    setup(34, 115)
    studio(p, steer=14, cargo=True)
    camera((8.6, 6.4, 2.25), (-1.9, 0.0, 1.45), 46)


def shot_side(p):
    setup(40, 100)
    studio(p)
    camera((-2.3, 17.0, 1.9), (-2.3, 0.0, 1.55), 62)


def shot_rear34(p):
    setup(30, 250)
    studio(p, cargo=True)
    camera((-12.2, 6.3, 2.9), (-2.6, 0.0, 1.3), 48)


def shot_tilt34(p):
    setup(34, 115)
    studio(p, tilt=True, steer=-10)
    camera((8.2, -7.0, 2.6), (-2.0, 0.0, 1.6), 44)


def shot_top(p):
    setup(55, 120)
    studio(p, cargo=True)
    camera((-2.2, 3.5, 15.5), (-2.3, 0.0, 1.0), 50)


def shot_cab(p):
    setup(30, 105)
    studio(p, steer=18)
    camera((3.9, 2.9, 1.95), (0.55, 0.25, 1.75), 50)


def shot_mirrors(p):
    """Both mirror brackets and the bumper carriers, from the front-right."""
    setup(30, 105)
    studio(p)
    camera((4.6, -3.1, 2.35), (0.9, -0.2, 1.75), 42)


def _lamps(p, on):
    setup(30, 105, exposure=-1.15 - (1.6 if on else 0.0))
    studio(p)
    if on:      # tungsten at ~3000 K: enough emission that the reflector and lens carry the light, as in the game
        m = bpy.data.materials.get("lamp_filament")
        b = m.node_tree.nodes["Principled BSDF"]
        b.inputs["Emission Strength"].default_value = 9000.0
    camera((3.35, 2.05, 1.38), (1.45, 0.78, 1.18), 52)


def shot_lamps_off(p):
    _lamps(p, False)


def shot_lamps_on(p):
    _lamps(p, True)


def shot_chassis(p):
    setup(26, 80)
    studio(p)
    camera((-0.6, 5.2, 0.62), (-3.0, 0.0, 0.85), 30)


def shot_interior(p):
    """Driver's eye: the game is first-person only."""
    setup(38, 20, strength=1.3, exposure=0.55)
    studio(p)
    camera((0.17, 0.66, 2.40), (2.2, 0.30, 2.02), 15)


def shot_interior_dash(p):
    """Instrument cluster and steering wheel, from just behind the driver's shoulder."""
    setup(38, 20, strength=1.3, exposure=0.9)
    studio(p, steer=6)
    camera((0.10, 0.50, 2.34), (0.85, 0.60, 2.02), 30)


def shot_interior_wide(p):
    """Across the cab from the passenger door."""
    setup(38, 200, strength=1.3, exposure=0.9)
    studio(p)
    p.hinge("door_R", 70)
    p.apply()
    camera((0.42, -1.02, 2.36), (0.55, 0.9, 1.90), 14)


def shot_interior_photo(p):
    """Same viewpoint as the user's reference photo: from the passenger side, looking across the dash at the wheel."""
    setup(38, 20, strength=1.3, exposure=0.9)
    studio(p)
    camera((0.22, 0.12, 2.36), (0.90, 0.42, 1.92), 17)


def shot_interior_rear(p):
    """Seats and sleeper, looking back from the windscreen."""
    setup(38, 20, strength=1.3, exposure=1.0)
    studio(p)
    camera((0.84, -0.05, 2.50), (-0.6, 0.15, 1.95), 13)


def shot_rig_pose(p):
    setup(36, 120)
    hide_tilt(p, True)
    p.steer(28)
    p.hinge("cab", 40)
    p.hinge("door_L", -62)
    p.hinge("roof_hatch", -50)
    p.hinge("sideboard_L1", -178)
    p.hinge("sideboard_L2", -95)
    p.hinge("tailgate", 120)
    p.hinge("mirror_L", 35)
    p.hinge("wiper_L", 60); p.hinge("wiper_R", 60)
    p.hinge("searchlight", 40)
    bump = make_rock(0.0, 1.0, 0.24, 0.75, 0.6)
    bump2 = make_rock(-4.66, -1.0, 0.20, 0.8, 0.6)
    g = lambda x, y: bump(x, y) + bump2(x, y)
    stand(p, g)
    build_ground(g, "mud")
    camera((7.6, 7.4, 3.3), (-1.9, 0.0, 1.5), 42)


def shot_exploded(p):
    setup(45, 120, strength=1.2)
    hide_tilt(p, False)
    centre = Vector((-2.3, 0.0, 1.5))
    for name, b in p.bones.items():
        if b["kind"] == "tire_sector":
            continue
        par = b.get("parent")
        if not par:
            continue
        h, hp = Vector(b["head"]), Vector(p.bones[par]["head"])
        d = (h - centre)
        off = Vector((d.x * 0.22, d.y * 0.55, max(-0.1, d.z - 1.0) * 0.55)) if b["kind"] == "part" else (h - hp) * 0.45 + Vector((0, d.y * 0.25, 0))
        if name in ("cab", "bed"):
            off = Vector((0.6 if name == "cab" else -0.5, 0, 1.3))
        if name == "tilt":
            off = Vector((0, 0, 1.6))
        if name.startswith("axle_"):
            off = Vector((0, 0, -0.75))
        p.set(name, Matrix.Translation(off))
    p.root = Matrix.Translation((0, 0, 1.6))
    p.apply()
    build_ground(flat, "studio")
    camera((11.5, 12.5, 7.0), (-2.2, 0.0, 2.4), 40)


def _mud(p, steer, yaw, cam, tgt, lens, sun=(24, 60), tilt=False, pressure=None, cargo=True):
    setup(sun[0], sun[1], strength=1.0)
    hide_tilt(p, not tilt)
    p.steer(steer)
    place = Matrix.Rotation(math.radians(yaw), 4, "Z")
    ground = make_mud(place)
    # body rides at the mean terrain level under the wheels
    zs = [ground(*(place @ Vector((x, y, 0))).to_2d()) for x, y in WHEEL_XY]
    p.root = Matrix.Translation((0, 0, sum(zs) / 6.0)) @ place
    spin = {wn: 0.9 + i * 0.37 for i, wn in enumerate(p.wheels)}
    drive = {wn: 9000.0 for wn in p.wheels}
    rep = stand(p, ground, pressure, spin=spin, drive=drive)
    print("tyres:", {k: (round(v["max_deflection"], 3), v["patch_sectors"]) for k, v in rep.items()})
    build_ground(ground, "mud")
    if cargo:
        add_cargo()
        for o in bpy.data.objects:
            if o.name.startswith(("crate", "drum")):
                o.matrix_world = p.root @ o.matrix_world
    camera(cam, tgt, lens)


def shot_mud_hero(p):
    _mud(p, 16, 0, (7.9, 5.6, 1.25), (-1.4, 0.0, 1.35), 40, pressure={k: 0.55 for k in ("FL", "FR", "ML", "MR", "RL", "RR")})


def shot_mud_rear(p):
    _mud(p, -12, 0, (-10.5, -6.2, 1.9), (-2.4, 0.0, 1.2), 44, sun=(22, 300), pressure={k: 0.55 for k in ("FL", "FR", "ML", "MR", "RL", "RR")})


def _tyre(p, ground, kind, pressure, cam=(2.55, 3.35, 0.62), tgt=(0.05, 1.0, 0.50), lens=58, lateral=0.0, sun=(28, 75)):
    setup(sun[0], sun[1], strength=1.1)
    hide_tilt(p, True)
    pr = {"FL": pressure, "FR": pressure}
    rep = stand(p, ground, pr, lateral={"FL": lateral, "FR": lateral})
    build_ground(ground, kind, centre=(0.0, 1.0))
    camera(cam, tgt, lens)
    r = rep["FL"]
    print(f"FL tyre: pressure x{pressure:.2f}  deflection {r['max_deflection'] * 1000:.0f} mm  bulge x{r['max_bulge']:.3f}  patch sectors {r['patch_sectors']}  axle_1 travel {p.state['axle_1']}")


def shot_tyre_flat_nominal(p):
    _tyre(p, flat, "close_hard", 1.0)


def shot_tyre_flat_soft(p):
    _tyre(p, flat, "close_hard", 0.30)


ROCK = make_rock(0.10, 1.02, 0.17, 0.26, 0.36)


def shot_tyre_rock_nominal(p):
    _tyre(p, ROCK, "close", 1.0)


def shot_tyre_rock_soft(p):
    _tyre(p, ROCK, "close", 0.30)


EDGE = make_rock(0.0, 1.30, 0.16, 0.42, 0.22)     # obstacle under the outer shoulder only


def shot_tyre_edge(p):
    _tyre(p, EDGE, "close", 0.45, cam=(3.4, 1.35, 0.50), tgt=(0.0, 1.02, 0.42), lens=60)


def shot_tyre_side_load(p):
    _tyre(p, flat, "close_hard", 0.45, cam=(3.6, 1.2, 0.45), tgt=(0.0, 1.02, 0.42), lens=62, lateral=-22000.0)


SHOT_FUNCS = {k[5:]: v for k, v in list(globals().items()) if k.startswith("shot_")}

if SHOTS == ["list"]:
    print("\n".join(SHOT_FUNCS))
    sys.exit(0)
for s in SHOTS:
    p = kz_pose.load(BLEND)
    SHOT_FUNCS[s](p)
    render(s)
