"""Compare the built model with the reference sheet: silhouette IoU, diff images, outline overlays, column profiles.

Usage: python compare_reference.py <config.json> <model.blend> <out_dir> [--no-tilt] [--profile <view> h1 h2 ...]

The model is rasterised straight into the reference image's pixel grid using each view's own calibration, so the
overlay needs no alignment step. Diff colours: red = only in the reference, blue = only in the model.
Reference silhouette = everything the flood fill from the view border (and from the config's `outside` polygons,
which mark space the drawing's construction lines would otherwise close off) cannot reach.
"""
import json
import os
import sys

import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage as ndi

args = sys.argv[1:]
cfg = json.load(open(args[0]))
blend, out = args[1], args[2]
no_tilt = "--no-tilt" in args
profiles = {}
if "--profile" in args:
    i = args.index("--profile")
    profiles[args[i + 1]] = [float(v) for v in args[i + 2:] if not v.startswith("--")]
os.makedirs(out, exist_ok=True)

import bpy  # noqa: E402

bpy.ops.wm.open_mainfile(filepath=blend)
dg = bpy.context.evaluated_depsgraph_get()
tris = []
for ob in bpy.context.scene.objects:
    if ob.type != "MESH" or ob.name.startswith("mud_"):
        continue
    ev = ob.evaluated_get(dg)
    me = ev.to_mesh()
    me.calc_loop_triangles()
    co = np.empty(len(me.vertices) * 3)
    me.vertices.foreach_get("co", co)
    co = co.reshape(-1, 3)
    mw = np.array(ob.matrix_world)
    co = co @ mw[:3, :3].T + mw[:3, 3]
    idx = np.empty(len(me.loop_triangles) * 3, dtype=np.int32)
    me.loop_triangles.foreach_get("vertices", idx)
    tris.append((ob.name, co[idx.reshape(-1, 3)]))
    ev.to_mesh_clear()
img = Image.open(cfg["image"]).convert("L")
G = np.asarray(img).astype(int)
AX = {"side": (0, 2), "front": (1, 2), "rear": (1, 2), "top": (0, 1)}


def to_px(v, h, w):
    return v["h0_px"] + v["h_sign"] * h * v["px_per_m"], v["v0_px"] - v["v_sign"] * w * v["px_per_m_v"]


def clean(mask, min_area):
    m = ndi.binary_opening(mask, iterations=2)       # drops dimension lines, leaders, mirror stays
    lab, n = ndi.label(m)
    if n:
        sizes = ndi.sum(m, lab, range(1, n + 1))
        m = np.isin(lab, [i + 1 for i, s in enumerate(sizes) if s >= min_area])
    return m


report = {}
for name, v in cfg["views"].items():
    (h0, h1), (w0, w1) = v["bbox_h"], v["bbox_v"]
    xa, ya = to_px(v, h0, w1); xb, yb = to_px(v, h1, w0)
    x0, x1 = int(round(min(xa, xb))), int(round(max(xa, xb)))
    y0, y1 = int(round(min(ya, yb))), int(round(max(ya, yb)))
    x0, y0, x1, y1 = max(0, x0), max(0, y0), min(G.shape[1], x1), min(G.shape[0], y1)
    Wd, Ht = x1 - x0, y1 - y0
    # ---- model mask
    skip = tuple(v.get("exclude", [])) + (("tilt_",) if no_tilt else ())
    T = np.concatenate([t for n_, t in tris if not (skip and n_.startswith(skip))])
    a, b = AX[name]
    px = v["h0_px"] + v["h_sign"] * T[:, :, a] * v["px_per_m"] - x0
    py = v["v0_px"] - v["v_sign"] * T[:, :, b] * v["px_per_m_v"] - y0
    mm = Image.new("1", (Wd, Ht), 0)
    d = ImageDraw.Draw(mm)
    for k in range(len(T)):
        d.polygon([(px[k, 0], py[k, 0]), (px[k, 1], py[k, 1]), (px[k, 2], py[k, 2])], fill=1, outline=1)
    model = np.asarray(mm).astype(bool)
    # ---- reference mask
    g = G[y0:y1, x0:x1]
    dark = ndi.binary_dilation(g < v.get("threshold", 205), iterations=v.get("dilate", 1))   # faint anti-aliased strokes must still close outlines
    free = ~dark
    seed = np.zeros_like(free)
    seed[0, :] = seed[-1, :] = True
    seed[:, 0] = seed[:, -1] = True
    if v.get("ground", True):
        seed[-1, :] = False              # the ground line closes the bottom; under-body space comes from `outside`
    forced = Image.new("1", (Wd, Ht), 0)
    fd = ImageDraw.Draw(forced)
    for poly in v.get("outside", []):
        fd.polygon([(to_px(v, p[0], p[1])[0] - x0, to_px(v, p[0], p[1])[1] - y0) for p in poly], fill=1)
    forced = np.asarray(forced).astype(bool)
    free |= forced
    seed |= forced
    outside = ndi.binary_propagation(seed & free, mask=free)
    ref = ~outside
    if v.get("dilate", 1) > 1:           # a wide closing stroke fattens the silhouette: take the extra back
        ref = ndi.binary_erosion(ref, iterations=v["dilate"] - 1)
    if v.get("ground", True):            # compare above the ground line only (the drawing draws tyres through it)
        gy = int(round(to_px(v, 0, 0.015)[1] - y0))
        ref[gy:, :] = False
        model[gy:, :] = False
    min_area = int(0.008 * v["px_per_m"] ** 2)
    ref = clean(ref, min_area)
    model = clean(model, min_area)
    inter, union = (ref & model).sum(), (ref | model).sum()
    iou = inter / union
    report[name] = dict(iou=round(float(iou), 4), ref_px=int(ref.sum()), model_px=int(model.sum()),
                        ref_only_px=int((ref & ~model).sum()), model_only_px=int((model & ~ref).sum()))
    # ---- images
    base = np.stack([g] * 3, -1).astype(np.uint8)
    diff = (base * 0.35 + 255 * 0.65).astype(np.uint8)
    diff[ref & model] = (150, 150, 150)
    diff[ref & ~model] = (230, 40, 40)
    diff[model & ~ref] = (40, 80, 230)
    Image.fromarray(diff).save(os.path.join(out, f"diff_{name}.png"))
    edge = model & ~ndi.binary_erosion(model, iterations=2)
    ov = base.copy()
    ov[edge] = (0, 110, 255)
    Image.fromarray(ov).save(os.path.join(out, f"overlay_{name}.png"))
    if name in profiles:
        print(f"-- column profiles, view {name} (runs of the vertical axis in metres: reference | model)")
        for h in profiles[name]:
            cx = int(round(to_px(v, h, 0)[0] - x0))
            def runs(m):
                col = m[:, cx]
                r, s = [], None
                for i, val in enumerate(col):
                    if val and s is None:
                        s = i
                    elif not val and s is not None:
                        r.append((s, i - 1)); s = None
                if s is not None:
                    r.append((s, len(col) - 1))
                vz = lambda p: (v["v0_px"] - (p + y0)) / (v["v_sign"] * v["px_per_m_v"])
                return [tuple(sorted((round(vz(a_), 3), round(vz(b_), 3)))) for a_, b_ in r if b_ - a_ > 2]
            print(f"  {h:7.3f}:  ref {runs(ref)}\n            mdl {runs(model)}")

json.dump(report, open(os.path.join(out, "iou.json"), "w"), indent=1)
for k, r in report.items():
    print(f"{k:6s} IoU {r['iou']:.3f}   ref-only {r['ref_only_px']:6d} px   model-only {r['model_only_px']:6d} px")
