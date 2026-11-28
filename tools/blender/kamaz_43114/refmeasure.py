"""Reference-measuring helpers for the KamAZ-43114 sheets (guide section 3.2: numbers come from code).

Usage: python refmeasure.py <image> vlines|hlines x0 y0 x1 y1 [min_len] [thresh]
       python refmeasure.py <image> profile <x> y0 y1          (dark runs down a column)
       python refmeasure.py <image> rowprofile <y> x0 x1       (dark runs along a row)
"""
import sys
import numpy as np
from PIL import Image


def load(path):
    return np.asarray(Image.open(path).convert("L")).astype(int)


def _runs(mask):
    out, start = [], None
    for i, v in enumerate(mask):
        if v and start is None:
            start = i
        elif not v and start is not None:
            out.append((start, i - 1)); start = None
    if start is not None:
        out.append((start, len(mask) - 1))
    return out


def lines(g, x0, y0, x1, y1, min_len=40, thresh=150, vertical=True):
    """Straight dark segments at least min_len long. Returns [(pos, start, end)] merged over adjacent pixels."""
    d = g[y0:y1, x0:x1] < thresh
    if not vertical:
        d = d.T
    found = []
    for c in range(d.shape[1]):
        for a, b in _runs(d[:, c]):
            if b - a + 1 >= min_len:
                found.append((c, a, b))
    merged = []
    for c, a, b in found:
        if merged and c - merged[-1][3] <= 1 and min(b, merged[-1][2]) - max(a, merged[-1][1]) > 0.5 * min_len:
            m = merged[-1]
            merged[-1] = (m[0], min(a, m[1]), max(b, m[2]), c)
        else:
            merged.append((c, a, b, c))
    off_p, off_s = (x0, y0) if vertical else (y0, x0)
    return [((m[0] + m[3]) / 2 + off_p, m[1] + off_s, m[2] + off_s) for m in merged]


def profile(g, x, y0, y1, thresh=150, width=1):
    col = g[y0:y1, x:x + width].min(axis=1) < thresh
    return [(a + y0, b + y0) for a, b in _runs(col)]


if __name__ == "__main__":
    g = load(sys.argv[1])
    cmd = sys.argv[2]
    a = [int(v) for v in sys.argv[3:]]
    if cmd in ("vlines", "hlines"):
        for p, s, e in lines(g, *a[:4], *(a[4:6] or [40]), vertical=cmd == "vlines"):
            print(f"{p:8.1f}  {s:5d}..{e:5d}  len {e - s + 1}")
    elif cmd == "profile":
        print(profile(g, a[0], a[1], a[2]))
    elif cmd == "rowprofile":
        print([(s, e) for s, e in _runs(g[a[0], a[1]:a[2]] < 150)])
