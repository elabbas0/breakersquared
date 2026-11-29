"""Smoke sprite sheet for the exhaust: 2 x 2 different wisps, white with alpha. numpy only.

Usage: python make_smoke_texture.py [out.png]      (default Assets/_Project/Art/Effects/smoke_wisp.png)

A round soft blob makes a plume look like a string of balls however many are drawn. These sprites are ragged:
fractal noise eaten away towards the edge, so overlapping copies at random rotations never line up into circles.
"""
import os
import struct
import sys
import zlib

import numpy as np

N = 128
rng = np.random.default_rng(740)


def value_noise(n, cells):
    g = rng.random((cells + 1, cells + 1))
    y, x = np.mgrid[0:n, 0:n] / n * cells
    x0, y0 = np.floor(x).astype(int), np.floor(y).astype(int)
    tx, ty = x - x0, y - y0
    tx, ty = tx * tx * (3 - 2 * tx), ty * ty * (3 - 2 * ty)
    return (g[y0, x0] * (1 - tx) + g[y0, x0 + 1] * tx) * (1 - ty) + (g[y0 + 1, x0] * (1 - tx) + g[y0 + 1, x0 + 1] * tx) * ty


def wisp():
    fbm = sum(value_noise(N, c) * a for c, a in ((3, 0.45), (6, 0.27), (12, 0.16), (24, 0.08), (48, 0.04)))
    fbm = (fbm - fbm.min()) / (fbm.max() - fbm.min())
    y, x = np.mgrid[0:N, 0:N]
    u, v = (x + 0.5) / N * 2 - 1, (y + 0.5) / N * 2 - 1
    # an off-centre, slightly squashed body so no two sprites share an outline
    cx, cy, sq = rng.uniform(-0.12, 0.12), rng.uniform(-0.12, 0.12), rng.uniform(0.85, 1.2)
    r = np.sqrt(((u - cx) * sq) ** 2 + ((v - cy) / sq) ** 2)
    body = np.clip(1.0 - r / 0.92, 0, 1) ** 1.3
    a = np.clip((body * (0.35 + 1.25 * fbm) - 0.16) / 0.62, 0, 1)        # noise erodes the edge into tatters
    a = a * a * (3 - 2 * a)
    a *= np.clip((1 - np.maximum(np.abs(u), np.abs(v))) / 0.10, 0, 1)    # nothing reaches the tile border
    shade = 0.82 + 0.18 * fbm
    return shade, a


def write_png(path, rgba):
    h, w, _ = rgba.shape
    raw = b"".join(b"\x00" + rgba[y].astype(np.uint8).tobytes() for y in range(h))

    def chunk(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF)
    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b""))


def sheet():
    out = np.zeros((2 * N, 2 * N, 4))
    for i in range(4):
        shade, a = wisp()
        r, c = divmod(i, 2)
        out[r * N:(r + 1) * N, c * N:(c + 1) * N] = np.dstack([shade * 255] * 3 + [a * 255])
    return out


if __name__ == "__main__":
    path = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "_Project", "Art", "Effects", "smoke_wisp.png")
    os.makedirs(os.path.dirname(path), exist_ok=True)
    write_png(path, np.clip(sheet(), 0, 255))
    print("wrote", os.path.abspath(path))
