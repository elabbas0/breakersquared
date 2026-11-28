"""Crop a view of a reference sheet with a labelled metric grid (vehicle frame) for *finding* features.
Usage: python refgrid.py <config.json> <view> <h0> <h1> <v0> <v1> <scale> <out.png>
h/v are the view's horizontal/vertical world axes in metres (side: x,z; front/rear: y,z; top: x,y)."""
import json, sys
from PIL import Image, ImageDraw, ImageFont


def view_px(v, h, w):
    """World (h, v) -> pixel for a calibrated view dict."""
    return v["h0_px"] + v["h_sign"] * h * v["px_per_m"], v["v0_px"] - v["v_sign"] * w * v["px_per_m_v"]


def main():
    cfg = json.load(open(sys.argv[1])); v = cfg["views"][sys.argv[2]]
    h0, h1, v0, v1, sc = map(float, sys.argv[3:8])
    im = Image.open(cfg["image"]).convert("RGB")
    xa, ya = view_px(v, h0, v1); xb, yb = view_px(v, h1, v0)
    box = (int(min(xa, xb)), int(min(ya, yb)), int(max(xa, xb)), int(max(ya, yb)))
    c = im.crop(box); c = c.resize((int(c.width * sc), int(c.height * sc)), Image.LANCZOS)
    d = ImageDraw.Draw(c, "RGBA"); f = ImageFont.load_default(size=15)
    def tick(lo, hi):
        k = int(round(min(lo, hi) * 10)) - 1
        while k / 10 <= max(lo, hi) + 0.1:
            yield k / 10, k % 5 == 0
            k += 1
    for h, major in tick(h0, h1):
        x = (view_px(v, h, 0)[0] - box[0]) * sc
        d.line([(x, 0), (x, c.height)], fill=(255, 0, 0, 150) if major else (0, 120, 255, 70), width=1)
        if major:
            d.text((x + 2, 2), f"{h:g}", fill=(220, 0, 0, 255), font=f); d.text((x + 2, c.height - 18), f"{h:g}", fill=(220, 0, 0, 255), font=f)
    for w, major in tick(v0, v1):
        y = (view_px(v, 0, w)[1] - box[1]) * sc
        d.line([(0, y), (c.width, y)], fill=(255, 0, 0, 150) if major else (0, 120, 255, 70), width=1)
        if major:
            d.text((2, y + 1), f"{w:g}", fill=(220, 0, 0, 255), font=f); d.text((c.width - 34, y + 1), f"{w:g}", fill=(220, 0, 0, 255), font=f)
    c.save(sys.argv[8]); print(sys.argv[8], c.size)


if __name__ == "__main__":
    main()
