"""Textures that make a lamp look like a lamp: pressed-glass optics, a hot spot, and the glare of the bulb.

Usage: python make_lamp_textures.py [out_dir]      (default Assets/_Project/Art/Effects)

lens_flutes_n.png   normal map of a headlamp glass: vertical flutes crossed by a few horizontal prisms, with the
                    small waviness pressed glass always has
lens_prism_n.png    normal map of a signal lens: a grid of pillow prisms
lens_hotspot.png    emissive mask of a lit lens: the filament image in the middle of the reflector, a soft bowl of
                    light round it, darker toward the rim, broken up by the flutes (a lit lens is not an even plate)
lamp_glare.png      the bulb seen through the glass by an eye or a camera: a small hot core, a wide soft halo and a
                    faint horizontal streak (alpha = intensity)
"""
import os
import sys

import numpy as np
from PIL import Image

OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "_Project", "Art", "Effects")
os.makedirs(OUT, exist_ok=True)
N = 256
y, x = np.mgrid[0:N, 0:N] / N
rng = np.random.default_rng(3)


def smooth_noise(cells, amp):
    g = rng.normal(0, 1, (cells + 1, cells + 1))
    yi, xi = y * cells, x * cells
    y0, x0 = yi.astype(int), xi.astype(int)
    fy, fx = yi - y0, xi - x0
    fy, fx = fy * fy * (3 - 2 * fy), fx * fx * (3 - 2 * fx)
    return amp * ((g[y0, x0] * (1 - fx) + g[y0, x0 + 1] * fx) * (1 - fy) + (g[y0 + 1, x0] * (1 - fx) + g[y0 + 1, x0 + 1] * fx) * fy)


def normal_map(height, strength):
    dx = (np.roll(height, -1, 1) - np.roll(height, 1, 1)) * N / 2
    dy = (np.roll(height, -1, 0) - np.roll(height, 1, 0)) * N / 2
    n = np.stack([-dx * strength, dy * strength, np.ones_like(height)], -1)
    n /= np.linalg.norm(n, axis=-1, keepdims=True)
    return Image.fromarray(((n * 0.5 + 0.5) * 255).astype(np.uint8))


flutes = 0.5 - 0.5 * np.cos(2 * np.pi * x * 14)                 # 14 round flutes across the glass
prisms = np.abs(((y * 5) % 1.0) - 0.5) * 0.5                     # 5 shallow horizontal prisms
normal_map(flutes * 0.010 + prisms * 0.006 + smooth_noise(24, 0.0006), 1.0).save(os.path.join(OUT, "lens_flutes_n.png"))
pillow = np.sin(np.pi * ((x * 9) % 1.0)) * np.sin(np.pi * ((y * 9) % 1.0))
normal_map(pillow * 0.007 + smooth_noise(24, 0.0005), 1.0).save(os.path.join(OUT, "lens_prism_n.png"))

r = np.hypot(x - 0.5, y - 0.5) * 2
core = np.exp(-(r / 0.16) ** 2)                                 # the filament and its image in the reflector
bowl = np.exp(-(r / 0.62) ** 2) * 0.42
rim = np.clip(1.15 - r, 0, 1) * 0.07
streaks = 0.80 + 0.20 * np.cos(2 * np.pi * x * 14) ** 2          # each flute throws its own bright line
hot = np.clip((core + bowl * streaks + rim) * (1 + smooth_noise(12, 0.05)), 0, 1)
Image.fromarray((hot * 255).astype(np.uint8)).convert("RGB").save(os.path.join(OUT, "lens_hotspot.png"))

G = 256
gy, gx = (np.mgrid[0:G, 0:G] + 0.5) / G - 0.5
gr = np.hypot(gx, gy) * 2
glare = np.exp(-(gr / 0.07) ** 2) + 0.30 * np.exp(-(gr / 0.25) ** 2) + 0.10 * np.exp(-(gr / 0.55) ** 2)
glare += 0.16 * np.exp(-(gy * 2 / 0.022) ** 2) * np.exp(-(gx * 2 / 0.75) ** 2)          # horizontal streak
glare += 0.05 * np.exp(-(gx * 2 / 0.022) ** 2) * np.exp(-(gy * 2 / 0.40) ** 2)
glare *= np.clip((1.0 - gr) / 0.25, 0, 1)                         # nothing at the quad's edge
a = (np.clip(glare, 0, 1) * 255).astype(np.uint8)
Image.fromarray(np.dstack([a, a, a, a])).save(os.path.join(OUT, "lamp_glare.png"))
print("wrote lens_flutes_n, lens_prism_n, lens_hotspot, lamp_glare ->", os.path.abspath(OUT))
